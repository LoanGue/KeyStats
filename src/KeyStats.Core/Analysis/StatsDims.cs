namespace KeyStats.Core.Analysis;

/// <summary>
/// Dimensions d'une ligne de statistiques (colonnes <c>app_id</c>, <c>kind</c>, <c>device_id</c> du schéma v4).
/// 0 partout : le paquet inconnu, compté dans les totaux sans filtre.
/// </summary>
internal readonly record struct StatsDims(int App, SessionKind Kind, ushort Device) : IComparable<StatsDims>
{
    public int CompareTo(StatsDims other) =>
        App != other.App ? App.CompareTo(other.App)
        : Kind != other.Kind ? Kind.CompareTo(other.Kind)
        : Device.CompareTo(other.Device);
}

/// <summary>Histogrammes recyclés, par taille.</summary>
internal sealed class HistogramPool
{
    private readonly Stack<int[]> _log = new(), _chord = new();

    public int[] Rent(int size)
    {
        var pool = size == StatsAccumulator.ChordBuckets ? _chord : _log;
        return pool.Count > 0 ? pool.Pop() : new int[size];
    }

    public void Return(int[] a)
    {
        Array.Clear(a);
        (a.Length == StatsAccumulator.ChordBuckets ? _chord : _log).Push(a);
    }
}

/// <summary>
/// Tables alimentées frappe par frappe, dont la nature n'est connue qu'à la fin de la session.
/// </summary>
internal sealed class ScopedTables
{
    public Dictionary<(long Minute, StatsDims Dims, ushort Key), KeyCount> KeyMinutes { get; } = new();
    public Dictionary<(int Day, StatsDims Dims, char A, char B), BigramTotal> Bigrams { get; } = new();
    public Dictionary<(int Day, StatsDims Dims, ShortcutModifiers Mods, ushort Key), int> Shortcuts { get; } = new();
    public Dictionary<(int Day, StatsDims Dims, char Typed, char Wanted, ErrorType Type), int> ErrorPairs { get; } = new();
    public Dictionary<(int Day, StatsDims Dims, DayMetric Metric), long> Metrics { get; } = new();
    public Dictionary<(int Day, StatsDims Dims, HistogramKind Kind, int Sub), int[]> Histograms { get; } = new();

    public bool IsEmpty =>
        KeyMinutes.Count == 0 && Bigrams.Count == 0 && Shortcuts.Count == 0 && ErrorPairs.Count == 0
        && Metrics.Count == 0 && Histograms.Count == 0;

    /// <summary>Vide tout ; les histogrammes retournent au recyclage.</summary>
    public void Clear(HistogramPool pool)
    {
        foreach (var t in Bigrams.Values) if (t.Latency is not null) pool.Return(t.Latency);
        foreach (var h in Histograms.Values) pool.Return(h);
        KeyMinutes.Clear();
        Bigrams.Clear();
        Shortcuts.Clear();
        ErrorPairs.Clear();
        Metrics.Clear();
        Histograms.Clear();
    }
}
