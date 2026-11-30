using System.Numerics;
using System.Runtime.InteropServices;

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

    /// <summary>Ajoute <paramref name="from"/> à <paramref name="to"/> (ou le reprend tel quel) ; renvoie l'histogramme gardé.</summary>
    public int[]? Merge(int[]? to, int[]? from)
    {
        if (to is null || from is null) return to ?? from;
        for (int i = 0; i < to.Length; i++) to[i] += from[i];
        Return(from);
        return to;
    }
}

/// <summary>
/// Tables alimentées frappe par frappe, dont la nature n'est connue qu'à la fin de la session : une instance pour les
/// lignes prêtes à écrire, une autre pour celles d'une session encore ouverte, renommées d'un bloc à sa fermeture.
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

    /// <summary>Verse tout dans <paramref name="to"/> sous la nature <paramref name="kind"/>, puis se vide.</summary>
    public void MoveTo(ScopedTables to, SessionKind kind, HistogramPool pool)
    {
        Move(KeyMinutes, to.KeyMinutes, kind, static (k, kind) => (k.Minute, k.Dims with { Kind = kind }, k.Key));
        Move(Shortcuts, to.Shortcuts, kind, static (k, kind) => (k.Day, k.Dims with { Kind = kind }, k.Mods, k.Key));
        Move(ErrorPairs, to.ErrorPairs, kind, static (k, kind) => (k.Day, k.Dims with { Kind = kind }, k.Typed, k.Wanted, k.Type));
        Move(Metrics, to.Metrics, kind, static (k, kind) => (k.Day, k.Dims with { Kind = kind }, k.Metric));
        foreach (var (k, t) in Bigrams)
        {
            ref BigramTotal b = ref CollectionsMarshal.GetValueRefOrAddDefault(to.Bigrams, (k.Day, k.Dims with { Kind = kind }, k.A, k.B), out _);
            b.N += t.N;
            b.Errors += t.Errors;
            b.Latency = pool.Merge(b.Latency, t.Latency);
        }
        foreach (var (k, h) in Histograms)
        {
            ref int[]? m = ref CollectionsMarshal.GetValueRefOrAddDefault(to.Histograms, (k.Day, k.Dims with { Kind = kind }, k.Kind, k.Sub), out _);
            m = pool.Merge(m, h);
        }
        Bigrams.Clear();
        Histograms.Clear();
    }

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

    private static void Move<TKey, TValue>(Dictionary<TKey, TValue> from, Dictionary<TKey, TValue> to, SessionKind kind,
        Func<TKey, SessionKind, TKey> rekey)
        where TKey : struct
        where TValue : IAdditionOperators<TValue, TValue, TValue>
    {
        foreach (var (k, v) in from)
        {
            ref TValue? t = ref CollectionsMarshal.GetValueRefOrAddDefault(to, rekey(k, kind), out bool exists);
            t = exists ? t! + v : v;
        }
        from.Clear();
    }
}
