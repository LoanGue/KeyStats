using System.Text;
using KeyStats.Core.Analysis;
using KeyStats.Core.Crypto;
using KeyStats.Core.Input;
using KeyStats.Core.Stats;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class KeystrokeExportTests : IDisposable
{
    private const ushort A = 0x10, E = 0x12;
    private const int Day = 20261102;
    private const string Header = "heure locale;horodatage UTC (ms);clavier;application;événement;touche;code";
    private static readonly long Midnight = new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private readonly TempDb _tmp = new();
    private readonly MasterKey _key = MasterKey.Generate();
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-frappes-").FullName;
    private readonly LocalDayClock _clock = new(TimeZoneInfo.Utc);
    private readonly long _focus;
    private readonly ushort _keyboard;

    public KeystrokeExportTests()
    {
        int word = _tmp.Db.GetOrAddApp("winword.exe");
        _tmp.Db.Exec($"INSERT INTO focus (ts_ms, app_id) VALUES ({Midnight}, {word})");
        _focus = (long)_tmp.Db.Scalar("SELECT MAX(id) FROM focus")!;
        _keyboard = (ushort)_tmp.Db.GetOrAddDevice([1, 2, 3], "Clavier interne", 1);
    }

    public void Dispose()
    {
        _key.Dispose();
        _tmp.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private void Write(params InputEvent[] events)
    {
        using var writer = new RawArchiveWriter(_tmp.Db, _key.PublicKey, new TitleHasher(TitleHasher.NewKey()));
        writer.WriteBlock(events, _focus, events[^1].Ms);
    }

    private InputEvent Key(long ms, EventKind kind, ushort key) => new(Midnight + ms, kind, key, _keyboard);

    private (KeystrokeFile File, string[] Lines) Export(int from = Day, int to = Day, LocalDayClock? clock = null)
    {
        var file = Assert.IsType<KeystrokeFile>(KeystrokeExport.Write(_tmp.Db, _key, clock ?? _clock, new DayRange(from, to), _folder));
        var bytes = File.ReadAllBytes(Path.Combine(_folder, file.Name));
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        return (file, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n")[..^1]);
    }

    [Fact]
    public void Chaque_evenement_clavier_dans_l_ordre_avec_son_heure_a_la_milliseconde()
    {
        Write(Key(1_000, EventKind.KeyDown, E), Key(1_005, EventKind.MouseDown, MouseButton.Left), Key(1_080, EventKind.KeyUp, E),
            Key(2_000, EventKind.KeyDown, A), Key(2_500, EventKind.KeyDown, A), Key(2_600, EventKind.ForcedUp, A));

        var (file, lines) = Export();

        Assert.Equal(new KeystrokeFile("keystats-frappes-2026-11-02_2026-11-02.csv", 5, 0), file);
        Assert.Equal(
        [
            Header,
            $"2026-11-02T00:00:01.000+00:00;{Midnight + 1_000};Clavier interne;winword.exe;appui;E;0x012",
            $"2026-11-02T00:00:01.080+00:00;{Midnight + 1_080};Clavier interne;winword.exe;relâchement;E;0x012",
            $"2026-11-02T00:00:02.000+00:00;{Midnight + 2_000};Clavier interne;winword.exe;appui;A;0x010",
            $"2026-11-02T00:00:02.500+00:00;{Midnight + 2_500};Clavier interne;winword.exe;répétition;A;0x010",
            $"2026-11-02T00:00:02.600+00:00;{Midnight + 2_600};Clavier interne;winword.exe;relâchement forcé;A;0x010",
        ], lines);
    }

    [Fact]
    public void Heure_locale_avec_le_decalage_du_fuseau_de_l_horloge()
    {
        Write(Key(1_000, EventKind.KeyDown, E));

        var (_, lines) = Export(clock: new LocalDayClock(TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris")));

        Assert.Equal($"2026-11-02T01:00:01.000+01:00;{Midnight + 1_000};Clavier interne;winword.exe;appui;E;0x012", lines[1]);
    }

    [Fact]
    public void Seuls_les_evenements_de_la_periode_y_compris_un_bloc_commence_la_veille()
    {
        Write(Key(-2_000, EventKind.KeyDown, E), Key(-1_000, EventKind.KeyUp, E), Key(500, EventKind.KeyDown, A));
        Write(Key(86_400_000 + 10, EventKind.KeyDown, E));

        var (file, lines) = Export();

        Assert.Equal(1, file.Rows);
        Assert.EndsWith(";appui;A;0x010", lines[1]);
    }

    [Fact]
    public void Bloc_illisible_compte_et_laisse_de_cote()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        Write(Key(5_000, EventKind.KeyDown, A));
        _tmp.Db.Exec("UPDATE raw_block SET payload = zeroblob(length(payload)) WHERE id = (SELECT MIN(id) FROM raw_block)");

        var (file, lines) = Export();

        Assert.Equal((1L, 1), (file.Rows, file.Unreadable));
        Assert.EndsWith(";A;0x010", lines[1]);
    }

    [Fact]
    public void Remplace_l_export_precedent_sans_fichier_temporaire()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        File.WriteAllText(Path.Combine(_folder, "keystats-frappes-2026-11-02_2026-11-02.csv"), new string('x', 10_000));

        var (_, lines) = Export();

        Assert.Equal(2, lines.Length);
        Assert.Equal(["keystats-frappes-2026-11-02_2026-11-02.csv"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Echec_en_cours_d_ecriture_efface_le_fichier()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        _key.Dispose();

        Assert.ThrowsAny<Exception>(() => KeystrokeExport.Write(_tmp.Db, _key, _clock, new DayRange(Day, Day), _folder));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Cle_reprise_jour_apres_jour_un_verrouillage_en_cours_efface_le_fichier()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        Write(Key(86_400_000 + 1_000, EventKind.KeyDown, A));
        int calls = 0;

        var file = KeystrokeExport.Write(_tmp.Db, use => ++calls < 3 ? use(_key) : null, _clock, new DayRange(Day, Day + 1), _folder);

        Assert.Null(file);
        Assert.Equal(3, calls);
        Assert.Empty(Directory.GetFiles(_folder));
        var (whole, lines) = Export(Day, Day + 1);
        Assert.Equal(2, whole.Rows);
        Assert.Equal(3, lines.Length);
    }

    [Fact]
    public void Effacement_refuse_le_fichier_laisse_est_nomme()
    {
        Write(Key(1_000, EventKind.KeyDown, E));

        var left = new KeystrokeLeft("keystats-frappes-2026-11-02_2026-11-02.csv");

        Assert.Equal(left, KeystrokeExport.Write(_tmp.Db, _ => null, _clock, new DayRange(Day, Day), _folder, erase: _ => false));
        _key.Dispose();
        Assert.Equal(left, KeystrokeExport.Write(_tmp.Db, use => use(_key), _clock, new DayRange(Day, Day), _folder, erase: _ => false));
        Assert.Equal([left.Name], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Fichier_du_meme_nom_ouvert_ailleurs_ni_efface_ni_nomme_comme_laisse()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        string path = Path.Combine(_folder, "keystats-frappes-2026-11-02_2026-11-02.csv");
        File.WriteAllText(path, "autre");
        int erased = 0;

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<IOException>(() =>
                KeystrokeExport.Write(_tmp.Db, use => use(_key), _clock, new DayRange(Day, Day), _folder, erase: _ => ++erased < 0));

        Assert.Equal(0, erased);
        Assert.Equal("autre", File.ReadAllText(path));
    }

    [Fact]
    public void Session_verrouillee_rien_n_est_ecrit()
    {
        Write(Key(1_000, EventKind.KeyDown, E));
        using var session = new KeySession();

        Assert.Null(KeystrokeExport.Write(_tmp.Db, session, _clock, new DayRange(Day, Day), _folder));
        Assert.Empty(Directory.GetFiles(_folder));
    }
}
