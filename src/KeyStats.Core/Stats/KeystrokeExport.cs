using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Input;
using KeyStats.Core.Recording;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Stats;

/// <summary>Issue d'un export touche par touche : fichier écrit, ou fichier partiel laissé.</summary>
/// <param name="Name">Nom du fichier dans le dossier choisi.</param>
public abstract record KeystrokeResult(string Name);

/// <param name="Rows">Événements clavier écrits.</param>
/// <param name="Unreadable">Blocs du brut qui n'ont pas pu être déchiffrés (époque perdue, bloc altéré), laissés de côté.</param>
public sealed record KeystrokeFile(string Name, long Rows, int Unreadable) : KeystrokeResult(Name);

/// <summary>Export interrompu (échec, verrouillage) dont le fichier partiel n'a pas pu être effacé : il reste à nommer.</summary>
public sealed record KeystrokeLeft(string Name) : KeystrokeResult(Name);

/// <summary>
/// Export CSV touche par touche, déchiffré depuis le brut : la seule écriture en clair de ce qui a été tapé, sur
/// demande explicite, après déverrouillage et avertissement (règle 1 de <c>CLAUDE.md</c>). Le fichier s'écrit au
/// fil de l'eau à son emplacement final, sans fichier temporaire ; un échec efface ce qui a été écrit. Les frappes
/// déchiffrées sont effacées de la mémoire bloc après bloc. Seule la période est prise en compte : le brut ne porte
/// ni les applis exclues ni les champs de mot de passe. La clé est reprise jour après jour : verrouiller le tableau de
/// bord pendant un long export n'attend que la fin du jour en cours.
/// </summary>
public static class KeystrokeExport
{
    public const string Prefix = "keystats-frappes-";
    private const long DayMs = 86_400_000;

    /// <summary>
    /// Écrit le fichier de la période dans <paramref name="folder"/> ; un export de la même période remplace le précédent.
    /// Un échec efface le fichier et remonte, ou rend <see cref="KeystrokeLeft"/> si le système refuse l'effacement.
    /// </summary>
    public static KeystrokeResult Write(KeyStatsDb db, MasterKey key, LocalDayClock clock, DayRange range, string folder)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Write(db, use => use(key), clock, range, folder)!;
    }

    /// <summary>
    /// Comme l'autre surcharge, la clé prise sous le verrou de <paramref name="session"/> un jour à la fois ;
    /// <c>null</c> si la session se verrouille en cours de route : le fichier commencé est alors effacé, ou rendu
    /// avec <see cref="KeystrokeLeft"/> si l'effacement est refusé.
    /// </summary>
    public static KeystrokeResult? Write(KeyStatsDb db, KeySession session, LocalDayClock clock, DayRange range, string folder) =>
        Write(db, session, clock, range, folder, erase: null);

    /// <param name="erase">Effacement d'un fichier interrompu, faux s'il est refusé ; <see cref="TryErase"/> par défaut.</param>
    internal static KeystrokeResult? Write(KeyStatsDb db, KeySession session, LocalDayClock clock, DayRange range, string folder,
        Func<string, bool>? erase)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Write(db, session.TryUse<Totals>, clock, range, folder, erase);
    }

    /// <param name="withKey">Appelle la fonction reçue avec la clé, ou rend <c>null</c> si la clé n'est plus disponible.</param>
    /// <param name="erase">Effacement d'un fichier interrompu, faux s'il est refusé ; <see cref="TryErase"/> par défaut.</param>
    internal static KeystrokeResult? Write(KeyStatsDb db, Func<Func<MasterKey, Totals>, Totals?> withKey, LocalDayClock clock,
        DayRange range, string folder, Func<string, bool>? erase = null)
    {
        erase ??= TryErase;
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        string name = $"{Prefix}{StatsFilter.Iso(range.FromDay)}_{StatsFilter.Iso(range.ToDay)}.csv";
        string path = Path.Combine(folder, name);
        long fromMs = clock.MidnightUtcMs(LocalDayClock.DateOf(range.FromDay));
        long toMs = clock.MidnightUtcMs(LocalDayClock.DateOf(range.ToDay).AddDays(1));
        Totals? totals;
        // Ouvert hors du bloc gardé : un fichier du même nom ouvert ailleurs fait échouer l'export sans que ce fichier,
        // qui n'est pas le sien, soit effacé ni nommé comme laissé par lui.
        var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            using (var writer = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
                totals = Rows(db, withKey, clock, fromMs, toMs, writer);
        }
        catch
        {
            // Un fichier à moitié écrit ne reste pas sur le disque, ou pas à l'insu de l'utilisateur.
            if (!erase(path)) return new KeystrokeLeft(name);
            throw;
        }
        // Verrouillé en cours de route : rien de la période ne reste en clair, ou le fichier est nommé.
        if (totals is null) return erase(path) ? null : new KeystrokeLeft(name);
        return new KeystrokeFile(name, totals.Rows, totals.Unreadable);
    }

    /// <summary>Efface le fichier ; faux si le système le refuse (fichier ouvert ailleurs, droits).</summary>
    internal static bool TryErase(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Lignes écrites et blocs illisibles, cumulés d'un jour à l'autre.</summary>
    internal sealed class Totals
    {
        public long Rows;
        public int Unreadable;
    }

    private static Totals? Rows(KeyStatsDb db, Func<Func<MasterKey, Totals>, Totals?> withKey, LocalDayClock clock, long fromMs,
        long toMs, TextWriter writer)
    {
        var csv = new CsvTable(writer, "heure locale", "horodatage UTC (ms)", "clavier", "application", "événement", "touche", "code");
        var apps = db.GetApps();
        var devices = CsvExport.Devices(db);
        var focusApps = FocusApps(db, fromMs - HistoryReplay.BlockMarginMs, toMs);
        var down = new HashSet<(ushort Device, ushort Key)>();
        var totals = new Totals();
        // Un jour de brut à la fois : l'historique entier ne tient pas forcément en mémoire, et la clé n'est tenue que
        // le temps d'un jour.
        for (long t = fromMs - HistoryReplay.BlockMarginMs; t < toMs; t += DayMs)
        {
            long dayStart = t;
            var done = withKey(key =>
            {
                using var reader = new RawArchiveReader(db, key);
                foreach (var block in db.GetRawBlocks(dayStart, Math.Min(dayStart + DayMs, toMs)))
                {
                    string? app = block.FocusId is { } f && focusApps.TryGetValue(f, out int appId) ? apps.GetValueOrDefault(appId) : null;
                    Block(reader, block, app, csv, devices, clock, fromMs, toMs, down, totals);
                }
                return totals;
            });
            if (done is null) return null;
        }
        return totals;
    }

    private static void Block(RawArchiveReader reader, StoredRawBlock block, string? app, CsvTable csv, Dictionary<int, string> devices,
        LocalDayClock clock, long fromMs, long toMs, HashSet<(ushort, ushort)> down, Totals totals)
    {
        InputEvent[] events;
        try
        {
            events = reader.ReadBlock(block);
        }
        catch (Exception e) when (e is CryptographicException or InvalidDataException)
        {
            totals.Unreadable++;
            return;
        }
        try
        {
            foreach (ref readonly var e in events.AsSpan())
            {
                if (e.Kind == EventKind.Reset) down.Clear();
                if (!e.IsKeyboard) continue;
                string kind = Kind(e, down);
                if (e.Ms < fromMs || e.Ms >= toMs) continue;
                csv.Text(CsvExport.Local(clock, e.Ms)).Number(e.Ms).Text(devices.GetValueOrDefault(e.Device)).Text(app).Text(kind)
                    .Text(KeyCode.Name(e.Key)).Text("0x" + e.Key.ToString("X3", CultureInfo.InvariantCulture));
                totals.Rows++;
            }
        }
        finally
        {
            // Les frappes déchiffrées ne restent pas en mémoire, d'où elles pourraient finir dans le fichier d'échange.
            Array.Clear(events);
        }
    }

    /// <summary>Appui, répétition (touche déjà enfoncée), relâchement, ou relâchement perdu constaté par le système.</summary>
    private static string Kind(in InputEvent e, HashSet<(ushort, ushort)> down)
    {
        if (e.Kind == EventKind.KeyDown) return down.Add((e.Device, e.Key)) ? "appui" : "répétition";
        down.Remove((e.Device, e.Key));
        return e.Kind == EventKind.KeyUp ? "relâchement" : "relâchement forcé";
    }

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
