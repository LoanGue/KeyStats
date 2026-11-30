using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class StatsDimsTests
{
    private const int Day = 20261102;
    private const long Ms = 1_793_620_800_000; // 2026-11-02 12:00 UTC

    private static StatsAccumulator NewStats() => new(new LocalDayClock(TimeZoneInfo.Utc));

    private static int[] Hist(TempDb tmp, int app, SessionKind kind)
    {
        using var cmd = tmp.Db.Command(
            "SELECT data FROM day_hist WHERE day = $d AND app_id = $a AND kind = $k AND device_id = 2", Day, app, (int)kind);
        return HistogramCodec.Decode((byte[])cmd.ExecuteScalar()!, StatsAccumulator.ChordBuckets);
    }

    private static long Latencies(TempDb tmp, int app)
    {
        using var cmd = tmp.Db.Command("SELECT lat FROM day_bigram WHERE day = $d AND app_id = $a", Day, app);
        return HistogramCodec.Decode((byte[])cmd.ExecuteScalar()!, LogScale.Buckets).Sum();
    }

    [Fact]
    public void Lignes_rangees_par_appli_nature_et_clavier_puis_fusionnees_sur_la_cle_entiere()
    {
        using var tmp = new TempDb();
        var writer = new StatsWriter(tmp.Db);
        for (int i = 0; i < 2; i++)
        {
            var stats = NewStats();
            foreach (int app in (int[])[5, 7])
            {
                stats.SetDims(app, 2);
                stats.AddKeyPress(Ms, 30, 3, repeat: false, appId: app);
                stats.AddChar(Day, SessionKind.Prose, 'a');
                stats.AddWordLength(Day, SessionKind.Code, 4);
                stats.AddShortcut(Day, ShortcutModifiers.Ctrl, 0x53);
                stats.AddErrorPair(Day, 'q', 'a', ErrorType.Substitution);
                stats.AddBigram(Day, 'e', 's', 120);
                stats.AddHistogram(Day, HistogramKind.Chord, 0, 2, app);
            }
            writer.Write(stats);
        }

        foreach (int app in (int[])[5, 7])
        {
            Assert.Equal(2, tmp.Count($"SELECT presses FROM key_minute WHERE app_id = {app} AND kind = 0 AND device_id = 3 AND key = 30"));
            Assert.Equal(2, tmp.Count($"SELECT n FROM day_char WHERE app_id = {app} AND kind = 1 AND device_id = 2"));
            Assert.Equal(2, tmp.Count($"SELECT n FROM day_wordlen WHERE app_id = {app} AND kind = 3 AND device_id = 2"));
            Assert.Equal(2, tmp.Count($"SELECT n FROM day_shortcut WHERE app_id = {app} AND kind = 0 AND device_id = 2"));
            Assert.Equal(2, tmp.Count($"SELECT n FROM day_error_pair WHERE app_id = {app} AND kind = 0 AND device_id = 2"));
            Assert.Equal(2, tmp.Count($"SELECT value FROM day_metric WHERE app_id = {app} AND device_id = 2 AND metric = {(int)DayMetric.Shortcuts}"));
            Assert.Equal(2, tmp.Count($"SELECT n FROM day_bigram WHERE app_id = {app} AND kind = 0 AND device_id = 2"));
            Assert.Equal(2, Latencies(tmp, app));
            Assert.Equal(2 * app, Hist(tmp, app, SessionKind.None)[2]);
        }
        Assert.Equal(0, tmp.Count("SELECT count(*) FROM day_shortcut WHERE app_id = 0"));
    }

    [Fact]
    public void Ajouts_d_une_session_pris_sous_sa_nature_a_la_fermeture()
    {
        var none = new StatsDims(5, SessionKind.None, 2);
        var code = none with { Kind = SessionKind.Code };
        var stats = NewStats();
        stats.SetDims(5, 2);
        stats.AddShortcut(Day, ShortcutModifiers.Ctrl, 0x53);
        for (int i = 0; i < 2; i++)
        {
            stats.OpenSessionScope();
            stats.AddKeyPress(Ms, 30, 2, repeat: false, appId: 5);
            stats.AddShortcut(Day, ShortcutModifiers.Ctrl, 0x53);
            stats.AddBigram(Day, 'e', 's', 120);
            stats.AddBigramError(Day, 'e', 's');
            stats.AddHistogram(Day, HistogramKind.Chord, 0, 2);
            Assert.True(stats.InSessionScope);
            Assert.Equal(i, stats.Shortcuts.GetValueOrDefault((Day, code, ShortcutModifiers.Ctrl, (ushort)0x53)));
            stats.CloseSessionScope(SessionKind.Code);
        }

        Assert.False(stats.InSessionScope);
        Assert.Equal(1, stats.Shortcuts[(Day, none, ShortcutModifiers.Ctrl, 0x53)]);
        Assert.Equal(2, stats.Shortcuts[(Day, code, ShortcutModifiers.Ctrl, 0x53)]);
        Assert.Equal(2, stats.KeyMinutes[(LocalDayClock.MinuteOf(Ms), code, 30)].Presses);
        Assert.Equal(3, stats.Metrics[(Day, code, DayMetric.Shortcuts)] + stats.Metrics[(Day, none, DayMetric.Shortcuts)]);
        var bigram = stats.Bigrams[(Day, code, 'e', 's')];
        Assert.Equal((2, 2, 2), (bigram.N, bigram.Errors, bigram.Latency!.Sum()));
        Assert.Equal(2, stats.Histograms[(Day, code, HistogramKind.Chord, 0)][2]);
    }

    [Fact]
    public void Ecriture_pendant_une_session_garde_sa_part_et_l_ecrit_ensuite_sous_sa_nature()
    {
        using var tmp = new TempDb();
        var writer = new StatsWriter(tmp.Db);
        var stats = NewStats();
        stats.SetDims(5, 2);
        stats.OpenSessionScope();
        stats.AddShortcut(Day, ShortcutModifiers.Ctrl, 0x53);
        stats.AddHistogram(Day, HistogramKind.Chord, 0, 2);
        stats.AddChar(Day, SessionKind.Prose, 'a');

        writer.Write(stats);
        stats.Clear();
        Assert.Equal(1, tmp.Count("SELECT n FROM day_char WHERE app_id = 5 AND kind = 1"));
        Assert.Equal(0, tmp.Count("SELECT count(*) FROM day_shortcut"));
        Assert.Equal(0, tmp.Count("SELECT count(*) FROM day_hist"));

        stats.CloseSessionScope(SessionKind.Prose);
        Assert.False(stats.IsEmpty);
        writer.Write(stats);
        stats.Clear();
        Assert.Equal(1, tmp.Count("SELECT n FROM day_shortcut WHERE app_id = 5 AND kind = 1 AND device_id = 2"));
        Assert.Equal(1, Hist(tmp, 5, SessionKind.Prose)[2]);
        Assert.Equal(1, tmp.Count("SELECT n FROM day_char WHERE app_id = 5 AND kind = 1"));
        Assert.True(stats.IsEmpty);
    }
}
