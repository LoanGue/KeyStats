using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Stats;

/// <param name="Intervals">Intervalles entre deux lettres d'un même mot mesurés ce jour-là.</param>
/// <param name="HitchRate">Part de ces intervalles qui sont des accrocs ; null sans intervalle.</param>
/// <param name="Spread">Écart typique autour du rythme de la session, voir <see cref="RhythmRegularity.Spread"/>.</param>
public sealed record RhythmRegularityDay(string Day, long Intervals, double? HitchRate, double? Spread);

/// <summary>Régularité du rythme (<c>RhythmMeter</c>) : accrocs dans les mots, hésitations avant un mot, dispersion.</summary>
/// <param name="Hitches">Intervalles dans un mot au moins trois fois plus longs que la médiane de la session, et d'au moins 400 ms.</param>
/// <param name="Hesitations">Le même écart au début d'un mot, parmi <paramref name="WordStarts"/>.</param>
/// <param name="Spread">
/// Demi-écart interquartile des intervalles divisés par la médiane de leur session, rapporté à la médiane :
/// 0,2 veut dire que la moitié des intervalles restent à ±20 % du rythme habituel. Null sans intervalle.
/// </param>
/// <param name="Days">Chaque jour de la période, du plus ancien au plus récent.</param>
public sealed record RhythmRegularity(
    long Intervals, long Hitches, long WordStarts, long Hesitations, double? Spread, IReadOnlyList<RhythmRegularityDay> Days);

internal static class RhythmRegularityTable
{
    /// <summary>Lit sous <paramref name="scope"/> ; <paramref name="range"/> donne les jours de la série.</summary>
    public static RhythmRegularity Read(KeyStatsDb db, DayScope scope, DayRange range)
    {
        var metrics = new Dictionary<(int Day, DayMetric Metric), long>();
        using (var cmd = db.Command(
            $"SELECT day, metric, TOTAL(value) FROM day_metric WHERE {scope.Sql} "
            + $"AND metric BETWEEN {(int)DayMetric.RhythmIntervals} AND {(int)DayMetric.RhythmWordStartHesitations} GROUP BY day, metric",
            scope.Values))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read()) metrics[(r.GetInt32(0), (DayMetric)r.GetInt32(1))] = (long)r.GetDouble(2);
        }
        var ratios = DayHistograms.ByDay(db, scope, HistogramKind.IntervalRatio);
        var all = new int[StatsAccumulator.HistogramSize(HistogramKind.IntervalRatio)];
        var days = new List<RhythmRegularityDay>(range.Days);
        long intervals = 0, hitches = 0;
        for (var d = LocalDayClock.DateOf(range.FromDay); d <= LocalDayClock.DateOf(range.ToDay); d = d.AddDays(1))
        {
            int day = LocalDayClock.KeyOf(d);
            long n = metrics.GetValueOrDefault((day, DayMetric.RhythmIntervals)), h = metrics.GetValueOrDefault((day, DayMetric.RhythmHitches));
            intervals += n;
            hitches += h;
            double? spread = null;
            if (ratios.TryGetValue(day, out var counts))
            {
                spread = Spread(counts);
                for (int i = 0; i < counts.Length; i++) all[i] += counts[i];
            }
            days.Add(new RhythmRegularityDay(StatsFilter.Iso(day), n, n > 0 ? (double)h / n : null, spread));
        }
        long Total(DayMetric m) => metrics.Where(kv => kv.Key.Metric == m).Sum(kv => kv.Value);
        return new RhythmRegularity(intervals, hitches, Total(DayMetric.RhythmWordStarts), Total(DayMetric.RhythmWordStartHesitations),
            Spread(all), days);
    }

    public static double? Spread(ReadOnlySpan<int> counts)
    {
        var scale = LogScale.IntervalRatio;
        double median = scale.Median(counts);
        if (double.IsNaN(median)) return null;
        return (scale.Quantile(counts, 0.75) - scale.Quantile(counts, 0.25)) / (2 * median);
    }
}
