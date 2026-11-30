using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Stats;

/// <param name="ToMs">Borne haute exclue ; null pour la dernière case, sans borne.</param>
public sealed record HistogramBin(double FromMs, double? ToMs, long Count);

/// <param name="MedianMs">Médiane approchée de l'histogramme ; null s'il est vide.</param>
/// <param name="Q1Ms">Premier quartile, approché comme la médiane ; null si vide.</param>
/// <param name="Q3Ms">Troisième quartile, approché comme la médiane ; null si vide.</param>
/// <param name="Bins">Cases logarithmiques, de la plus courte à la dernière non vide.</param>
public sealed record TimeDistribution(double? MedianMs, double? Q1Ms, double? Q3Ms, IReadOnlyList<HistogramBin> Bins)
{
    public static TimeDistribution Of(LogScale scale, ReadOnlySpan<int> counts)
    {
        ArgumentNullException.ThrowIfNull(scale);
        int last = counts.LastIndexOfAnyExcept(0);
        var bins = new List<HistogramBin>(last + 1);
        for (int i = 0; i <= last; i++)
        {
            double upper = scale.UpperBound(i);
            bins.Add(new HistogramBin(scale.LowerBound(i), double.IsPositiveInfinity(upper) ? null : upper, counts[i]));
        }
        return new TimeDistribution(
            Known(scale.Quantile(counts, 0.5)), Known(scale.Quantile(counts, 0.25)), Known(scale.Quantile(counts, 0.75)), bins);
    }

    private static double? Known(double v) => double.IsNaN(v) ? null : v;
}

/// <summary>Lecture de la table <c>day_hist</c> sur une période et ses filtres.</summary>
internal static class DayHistograms
{
    /// <summary>Somme des histogrammes <paramref name="kind"/> de la période, toutes sous-clés confondues.</summary>
    public static int[] Sum(KeyStatsDb db, DayScope scope, HistogramKind kind)
    {
        var counts = new int[StatsAccumulator.HistogramSize(kind)];
        foreach (var (_, data) in Rows(db, scope, kind)) HistogramCodec.AddTo(data, counts);
        return counts;
    }

    /// <summary>Histogrammes <paramref name="kind"/> de la période, sommés par sous-clé.</summary>
    public static Dictionary<int, int[]> BySub(KeyStatsDb db, DayScope scope, HistogramKind kind)
    {
        var map = new Dictionary<int, int[]>();
        int size = StatsAccumulator.HistogramSize(kind);
        foreach (var (sub, data) in Rows(db, scope, kind))
        {
            if (!map.TryGetValue(sub, out var counts)) map[sub] = counts = new int[size];
            HistogramCodec.AddTo(data, counts);
        }
        return map;
    }

    /// <summary>Histogrammes <paramref name="kind"/> de la période, sommés par jour, sous-clés confondues.</summary>
    public static Dictionary<int, int[]> ByDay(KeyStatsDb db, DayScope scope, HistogramKind kind)
    {
        var map = new Dictionary<int, int[]>();
        int size = StatsAccumulator.HistogramSize(kind);
        using var cmd = db.Command($"SELECT day, data FROM day_hist WHERE {scope.Sql} AND hist = {(int)kind}", scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            int day = r.GetInt32(0);
            if (!map.TryGetValue(day, out var counts)) map[day] = counts = new int[size];
            HistogramCodec.AddTo(KeyStatsDb.Blob(r, 1), counts);
        }
        return map;
    }

    private static IEnumerable<(int Sub, byte[] Data)> Rows(KeyStatsDb db, DayScope scope, HistogramKind kind)
    {
        using var cmd = db.Command($"SELECT sub, data FROM day_hist WHERE {scope.Sql} AND hist = {(int)kind}", scope.Values);
        using var r = cmd.ExecuteReader();
        while (r.Read()) yield return (r.GetInt32(0), KeyStatsDb.Blob(r, 1));
    }
}
