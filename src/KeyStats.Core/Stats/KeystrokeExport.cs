using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Input;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Stats;

/// <param name="Name">Nom du fichier écrit dans le dossier choisi.</param>
/// <param name="Rows">Événements clavier écrits.</param>
/// <param name="Unreadable">Blocs du brut qui n'ont pas pu être déchiffrés (époque perdue, bloc altéré), laissés de côté.</param>
public sealed record KeystrokeFile(string Name, long Rows, int Unreadable);

/// <summary>
/// Export CSV touche par touche, déchiffré depuis le brut : la seule écriture en clair de ce qui a été tapé, sur
/// demande explicite, après déverrouillage et avertissement (règle 1 de <c>CLAUDE.md</c>). Le fichier s'écrit au
/// fil de l'eau à son emplacement final, sans fichier temporaire ; un échec efface ce qui a été écrit. Les frappes
/// déchiffrées sont effacées de la mémoire bloc après bloc. Seule la période est prise en compte : le brut ne porte
/// ni les applis exclues ni les champs de mot de passe.
/// </summary>
public static class KeystrokeExport
{
    public const string Prefix = "keystats-frappes-";
    private const long DayMs = 86_400_000;

    /// <summary>Écrit le fichier de la période dans <paramref name="folder"/> ; un export de la même période remplace le précédent.</summary>
    public static KeystrokeFile Write(KeyStatsDb db, MasterKey key, LocalDayClock clock, DayRange range, string folder)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(clock);
        string name = $"{Prefix}{StatsFilter.Iso(range.FromDay)}_{StatsFilter.Iso(range.ToDay)}.csv";
        string path = Path.Combine(folder, name);
        long fromMs = clock.MidnightUtcMs(LocalDayClock.DateOf(range.FromDay));
        long toMs = clock.MidnightUtcMs(LocalDayClock.DateOf(range.ToDay).AddDays(1));
        try
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var (rows, unreadable) = Rows(db, key, clock, fromMs, toMs, writer);
            return new KeystrokeFile(name, rows, unreadable);
        }
        catch
        {
            // Un fichier à moitié écrit ne reste pas sur le disque.
            File.Delete(path);
            throw;
        }
    }

    private static (long Rows, int Unreadable) Rows(KeyStatsDb db, MasterKey key, LocalDayClock clock, long fromMs, long toMs, TextWriter writer)
    {
        var csv = new CsvTable(writer, "heure locale", "horodatage UTC (ms)", "clavier", "application", "événement", "touche", "code");
        var apps = db.GetApps();
        var devices = CsvExport.Devices(db);
        var focusApps = FocusApps(db, fromMs - HistoryReplay.BlockMarginMs, toMs);
        var down = new HashSet<(ushort Device, ushort Key)>();
        long rows = 0;
        int unreadable = 0;
        using var reader = new RawArchiveReader(db, key);
        // Un jour de brut à la fois : l'historique entier ne tient pas forcément en mémoire.
        for (long t = fromMs - HistoryReplay.BlockMarginMs; t < toMs; t += DayMs)
        {
            foreach (var block in db.GetRawBlocks(t, Math.Min(t + DayMs, toMs)))
            {
                InputEvent[] events;
                try
                {
                    events = reader.ReadBlock(block);
                }
                catch (Exception e) when (e is CryptographicException or InvalidDataException)
                {
                    unreadable++;
                    continue;
                }
                try
                {
                    string? app = block.FocusId is { } f && focusApps.TryGetValue(f, out int appId) ? apps.GetValueOrDefault(appId) : null;
                    foreach (ref readonly var e in events.AsSpan())
                    {
                        if (e.Kind == EventKind.Reset) down.Clear();
                        if (!e.IsKeyboard) continue;
                        string kind = Kind(e, down);
                        if (e.Ms < fromMs || e.Ms >= toMs) continue;
                        csv.Text(Local(clock, e.Ms)).Number(e.Ms).Text(devices.GetValueOrDefault(e.Device)).Text(app).Text(kind)
                            .Text(KeyCode.Name(e.Key)).Text("0x" + e.Key.ToString("X3", CultureInfo.InvariantCulture));
                        rows++;
                    }
                }
                finally
                {
                    // Les frappes déchiffrées ne restent pas en mémoire, d'où elles pourraient finir dans le fichier d'échange.
                    Array.Clear(events);
                }
            }
        }
        return (rows, unreadable);
    }

    /// <summary>Appui, répétition (touche déjà enfoncée), relâchement, ou relâchement perdu constaté par le système.</summary>
    private static string Kind(in InputEvent e, HashSet<(ushort, ushort)> down)
    {
        if (e.Kind == EventKind.KeyDown) return down.Add((e.Device, e.Key)) ? "appui" : "répétition";
        down.Remove((e.Device, e.Key));
        return e.Kind == EventKind.KeyUp ? "relâchement" : "relâchement forcé";
    }

    private static string Local(LocalDayClock clock, long ms) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, clock.Zone)
            .ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>Application de chaque fenêtre active des blocs de la période.</summary>
    private static Dictionary<long, int> FocusApps(KeyStatsDb db, long fromMs, long toMs)
    {
        var map = new Dictionary<long, int>();
        using var cmd = db.Command(
            "SELECT DISTINCT f.id, f.app_id FROM raw_block b JOIN focus f ON f.id = b.focus_id WHERE b.start_ms >= $f AND b.start_ms < $t",
            fromMs, toMs);
        using var r = cmd.ExecuteReader();
        while (r.Read()) map[r.GetInt64(0)] = r.GetInt32(1);
        return map;
    }
}
