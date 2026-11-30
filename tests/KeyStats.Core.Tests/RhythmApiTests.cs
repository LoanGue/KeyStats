using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Stats;
using KeyStats.Core.Text;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

public sealed class RhythmApiTests : IDisposable
{
    private const int Today = 20261127;
    private static readonly LogScale s_lat = LogScale.BigramLatency;
    private readonly TempDb _temp = new();

    public RhythmApiTests()
    {
        // Toutes les occurrences ont un délai mesuré, dans une seule case.
        AddBigram(20261126, 'q', 'u', 100, 0, 16);
        AddBigram(20261126, 'e', 's', 30, 3, 20);
        AddBigram(20261125, 'e', 's', 20, 2, 20);
        AddBigram(20261126, 'c', 'e', 20, 4, 24);
        AddBigram(20261126, 'a', 'b', 5, 5, 28);
        AddBigram(20261126, ' ', 'l', 10, 0, 16);
        AddBigram(20261126, 'x', '\n', 50, 0, 30);
        AddBigram(20261118, 'z', 'z', 900, 0, 31);

        AddHold(20261126, KeyOf('e'), 5, 30);
        AddHold(20261126, KeyCode.Space, 6, 20);
        AddHold(20261126, KeyCode.LeftShift, 15, 10);
        AddHold(20261118, KeyOf('p'), 25, 999);

        AddMetric(20261126, DayMetric.CharPresses, 400);
        AddMetric(20261126, DayMetric.Overlaps, 60);
        AddMetric(20261126, DayMetric.ShiftOppositeCapitals, 7);
        AddMetric(20261126, DayMetric.ShiftSameSideCapitals, 2);
        AddMetric(20261125, DayMetric.CapsLockCapitals, 1);
    }

    private static ushort KeyOf(char c) =>
        LayoutTable.FrenchAzerty.TryFindKey(c, out ushort key, out _) ? key : throw new ArgumentException(c.ToString());

    /// <summary>Histogramme d'une seule case, en littéral SQLite.</summary>
    private static string OneBucket(int bucket, int n)
    {
        var counts = new int[LogScale.Buckets];
        counts[bucket] = n;
        return $"X'{Convert.ToHexString(HistogramCodec.Encode(counts))}'";
    }

    private void AddBigram(int day, char a, char b, int n, int errors, int bucket) =>
        _temp.Db.Exec($"INSERT INTO day_bigram(day, a, b, n, errors, lat) VALUES ({day}, {(int)a}, {(int)b}, {n}, {errors}, {OneBucket(bucket, n)})");

    private void AddHold(int day, ushort key, int bucket, int n) =>
        _temp.Db.Exec($"INSERT INTO day_hist(day, hist, sub, data) VALUES ({day}, {(int)HistogramKind.HoldMs}, {key}, {OneBucket(bucket, n)})");

    private void AddMetric(int day, DayMetric metric, long value) =>
        _temp.Db.Exec($"INSERT INTO day_metric(day, metric, value) VALUES ({day}, {(int)metric}, {value})");

    private Rhythm Read(string query) => RhythmApi.Read(_temp.Db, StatsFilter.Parse(WebQuery.Parse(query), Today, () => 20261101)!);

    [Fact]
    public void Bigrammes_classes_par_gain_possible()
    {
        var r = Read("period=week");
        Assert.Equal(("2026-11-21", "2026-11-27"), (r.From, r.To));
        // 110 des 185 délais mesurés tombent dans la case 16 et aucun plus bas : la médiane est le milieu de cette case.
        Assert.Equal(s_lat.Middle(16), r.MedianDelayMs!.Value, 6);
        // « ab » (5 fois) et « x↵ » (caractère de contrôle) sont écartés ; la semaine précédente ne compte pas. Chaque
        // bigramme tient dans une case, donc sans gain : restent les plus lents que d'habitude, fautifs aussi, dans l'ordre ordinal.
        // « qu » et « ␣l », à la médiane et sans faute, n'y sont pas.
        Assert.Equal(["ce", "es"], r.Bigrams.Select(b => b.A + b.B));
        var ce = r.Bigrams[0];
        Assert.Equal(20, ce.Count);
        // Lu dans la case 24 : la médiane en est le milieu, et le délai rapide la rejoint.
        Assert.Equal(s_lat.Middle(24), ce.MedianMs, 6);
        Assert.Equal((ce.MedianMs, 0.0), (ce.FastMs, ce.GainMs));
        Assert.Equal(4.0 / 24, ce.ErrorRate, 6);
        Assert.Equal((50, 5.0 / 55), (r.Bigrams[1].Count, r.Bigrams[1].ErrorRate));
        // Plus lent que d'habitude : « ce » (case 24), puis « es » (case 20).
        Assert.True(ce.Slowness > r.Bigrams[1].Slowness && r.Bigrams[1].Slowness > 0);
    }

    [Fact]
    public void Meme_doigt_et_alternance_hors_espace()
    {
        var flow = Read("period=week").Flow;
        // qu 100 (alternance), es 50 (même main), ce 20 (même doigt), ab 5 (même main) ; « ␣l » n'a pas de main.
        Assert.Equal(new RhythmFlow(175, 20, 100), flow);
    }

    [Fact]
    public void Durees_d_appui_des_touches_qui_ecrivent_et_charge_par_doigt()
    {
        var r = Read("period=week");
        // Maj est exclue de la durée d'appui : 30 appuis de « e » et 20 de l'espace.
        Assert.Equal(50, r.Hold.Bins.Sum(b => b.Count));
        Assert.Equal(LogScale.Hold.Middle(5), r.Hold.MedianMs!.Value, 6);
        // Quartiles : le 13e appui sur 50 tombe dans la case 5, le 38e dans la case 6.
        Assert.Equal((LogScale.Hold.Middle(5), LogScale.Hold.Middle(6)), (r.Hold.Q1Ms!.Value, r.Hold.Q3Ms!.Value));
        var fingers = r.Fingers.ToDictionary(f => f.Finger, f => f.Presses);
        Assert.Equal(10, fingers.Count);
        Assert.Equal((30, 10, 20, 0), (fingers["leftMiddle"], fingers["leftPinky"], fingers["rightThumb"], fingers["rightPinky"]));
        Assert.Equal(("leftPinky", "rightPinky"), (r.Fingers[0].Finger, r.Fingers[9].Finger));
    }

    [Fact]
    public void Chevauchement_et_cote_de_la_touche_Maj()
    {
        var r = Read("period=week");
        Assert.Equal((400, 60), (r.CharPresses, r.Overlaps));
        Assert.Equal(new RhythmCapitals(7, 2, 1), r.Capitals);
    }

    [Fact]
    public void Filtre_d_appli_sur_toute_la_page()
    {
        // Lignes du schéma v4 rangées sous une appli ; celles du constructeur, plus anciennes, n'en ont pas.
        int app = _temp.Db.GetOrAddApp("winword.exe");
        _temp.Db.Exec($"INSERT INTO day_bigram(day, app_id, a, b, n, errors, lat) VALUES (20261126, {app}, {(int)'o'}, {(int)'u'}, 12, 0, {OneBucket(20, 12)})");
        _temp.Db.Exec($"INSERT INTO day_hist(day, app_id, hist, sub, data) VALUES (20261126, {app}, {(int)HistogramKind.HoldMs}, {0x10}, {OneBucket(LogScale.Hold.Bucket(100), 4)})");
        _temp.Db.Exec($"INSERT INTO day_metric(day, app_id, metric, value) VALUES (20261126, {app}, {(int)DayMetric.CharPresses}, 30)");
        _temp.Db.Exec($"INSERT INTO day_metric(day, app_id, metric, value) VALUES (20261126, {app}, {(int)DayMetric.RhythmIntervals}, 25)");

        var r = Read($"period=week&app={app}");

        Assert.Equal(s_lat.Middle(20), r.MedianDelayMs!.Value, 6);
        Assert.Equal(4, r.Hold.Bins.Sum(b => b.Count));
        Assert.Equal((30, 0), (r.CharPresses, r.Overlaps));
        Assert.Equal(new RhythmCapitals(0, 0, 0), r.Capitals);
        Assert.Equal(25, r.Regularity.Intervals);
        Assert.Equal(25, r.Regularity.Days.Single(d => d.Day == "2026-11-26").Intervals);
        Assert.Equal(0, Read("period=week&app=" + _temp.Db.GetOrAddApp("code.exe")).CharPresses);
    }

    [Fact]
    public void Regularite_par_jour_et_sur_la_periode()
    {
        var ratio = LogScale.IntervalRatio;
        int one = ratio.Bucket(1);
        // Le 26 : 70 intervalles au rythme habituel, 30 deux fois plus lents ; le 25 : 50, tous réguliers.
        var counts = new int[LogScale.Buckets];
        counts[one] = 70;
        counts[ratio.Bucket(2)] = 30;
        _temp.Db.Exec($"INSERT INTO day_hist(day, hist, sub, data) VALUES (20261126, {(int)HistogramKind.IntervalRatio}, 0, X'{Convert.ToHexString(HistogramCodec.Encode(counts))}')");
        _temp.Db.Exec($"INSERT INTO day_hist(day, hist, sub, data) VALUES (20261125, {(int)HistogramKind.IntervalRatio}, 0, {OneBucket(one, 50)})");
        AddMetric(20261126, DayMetric.RhythmIntervals, 100);
        AddMetric(20261126, DayMetric.RhythmHitches, 4);
        AddMetric(20261126, DayMetric.RhythmWordStarts, 30);
        AddMetric(20261126, DayMetric.RhythmWordStartHesitations, 3);
        AddMetric(20261125, DayMetric.RhythmIntervals, 50);

        var g = Read("period=week").Regularity;

        Assert.Equal((150, 4, 30, 3), (g.Intervals, g.Hitches, g.WordStarts, g.Hesitations));
        Assert.Equal(7, g.Days.Count);
        var d26 = Assert.Single(g.Days, d => d.Day == "2026-11-26");
        Assert.Equal(0.04, d26.HitchRate!.Value, 6);
        // Quartile haut dans la case « deux fois », bas et médiane dans la case « une fois ».
        double m = ratio.Middle(one);
        Assert.Equal((ratio.Middle(ratio.Bucket(2)) - m) / (2 * m), d26.Spread!.Value, 6);
        var d25 = Assert.Single(g.Days, d => d.Day == "2026-11-25");
        Assert.Equal((0.0, 0.0), (d25.HitchRate, d25.Spread));
        // Sur la semaine, 120 des 150 au rythme habituel : le quartile haut y reste.
        Assert.Equal(0, g.Spread!.Value, 6);
        Assert.All(g.Days.Where(d => d.Day is not ("2026-11-25" or "2026-11-26")), d => Assert.Equal((0, null, null), (d.Intervals, d.HitchRate, d.Spread)));
    }

    [Fact]
    public void Periode_vide()
    {
        var r = Read("period=day");
        Assert.Null(r.MedianDelayMs);
        Assert.Empty(r.Bigrams);
        Assert.Equal((null, 0), (r.Hold.MedianMs, r.Hold.Bins.Count));
        Assert.Equal(new RhythmFlow(0, 0, 0), r.Flow);
        Assert.All(r.Fingers, f => Assert.Equal(0, f.Presses));
        Assert.Equal((0, null), (r.Regularity.Intervals, r.Regularity.Spread));
    }

    [Fact]
    public void Route_repond_en_json()
    {
        var router = new WebRouter(Path.GetTempPath());
        RhythmApi.Register(router, new StatsContext(_temp.Db, () => 1_795_000_000_000, TimeZoneInfo.Utc));
        var response = router.Handle("GET", WebRouter.Origin + RhythmApi.Path + "?period=week");
        Assert.Equal(200, response.Status);
        Assert.Contains("\"medianDelayMs\":", System.Text.Encoding.UTF8.GetString(response.Body), StringComparison.Ordinal);
    }

    public void Dispose() => _temp.Dispose();
}
