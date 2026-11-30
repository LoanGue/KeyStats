using System.Runtime.InteropServices;

namespace KeyStats.Core.Analysis;

internal struct KeyCount : System.Numerics.IAdditionOperators<KeyCount, KeyCount, KeyCount>
{
    public int Presses;
    public int Repeats;

    public static KeyCount operator +(KeyCount a, KeyCount b) => new() { Presses = a.Presses + b.Presses, Repeats = a.Repeats + b.Repeats };
}

internal struct MinuteTotal
{
    public int Keys, Chars, Backspaces, Clicks, WritingMs, ExcludedKeys;
}

internal struct AppHourTotal
{
    public int Keys, Chars, WritingMs, Sessions;
}

internal struct BigramTotal
{
    public int N, Errors;
    public int[]? Latency;
}

/// <summary>
/// Statistiques en attente d'écriture, additionnées en mémoire entre deux enregistrements.
/// Pas d'allocation en régime établi : clés en tuples de valeurs, histogrammes recyclés.
/// Chaque ligne par jour et à la minute porte ses dimensions (<see cref="StatsDims"/>) : l'appli et le clavier
/// courants (<see cref="SetDims"/>), et la nature de la session. Les ajouts faits frappe par frappe pendant une
/// session (<see cref="OpenSessionScope"/>) restent à part et prennent sa nature à la fermeture
/// (<see cref="CloseSessionScope"/>) ; hors session, ils gardent la nature 0.
/// </summary>
public sealed class StatsAccumulator
{
    public const int ChordBuckets = 16;

    private readonly LocalDayClock _clock;
    private readonly HistogramPool _pool = new();
    private readonly ScopedTables _ready = new(), _pending = new();
    private ScopedTables _target;
    private StatsDims _dims;

    public StatsAccumulator(LocalDayClock clock)
    {
        _clock = clock;
        _target = _ready;
    }

    internal Dictionary<(long Minute, StatsDims Dims, ushort Key), KeyCount> KeyMinutes => _ready.KeyMinutes;
    internal Dictionary<long, MinuteTotal> Minutes { get; } = new();
    internal Dictionary<(long Hour, int App), AppHourTotal> AppHours { get; } = new();
    internal List<SessionRecord> Sessions { get; } = new();
    internal Dictionary<(int Day, StatsDims Dims, char Ch), int> Chars { get; } = new();
    internal Dictionary<(int Day, StatsDims Dims, char A, char B), BigramTotal> Bigrams => _ready.Bigrams;
    internal Dictionary<(int Day, StatsDims Dims, int Length), int> WordLengths { get; } = new();
    internal Dictionary<(int Day, StatsDims Dims, ShortcutModifiers Mods, ushort Key), int> Shortcuts => _ready.Shortcuts;
    internal Dictionary<(int Day, StatsDims Dims, char Typed, char Wanted, ErrorType Type), int> ErrorPairs => _ready.ErrorPairs;
    internal Dictionary<(int Day, StatsDims Dims, DayMetric Metric), long> Metrics => _ready.Metrics;
    internal Dictionary<(int Day, StatsDims Dims, HistogramKind Kind, int Sub), int[]> Histograms => _ready.Histograms;

    /// <summary>Rien à écrire. La part d'une session encore ouverte n'est pas comptée : elle attend sa fermeture.</summary>
    public bool IsEmpty =>
        Minutes.Count == 0 && AppHours.Count == 0 && Sessions.Count == 0
        && Chars.Count == 0 && WordLengths.Count == 0 && _ready.IsEmpty;

    /// <summary>Une session est ouverte : les ajouts frappe par frappe attendent sa nature.</summary>
    public bool InSessionScope => _target == _pending;

    public IReadOnlyList<SessionRecord> PendingSessions => Sessions;

    public static int HistogramSize(HistogramKind kind) => kind == HistogramKind.Chord ? ChordBuckets : LogScale.Buckets;

    public int DayKey(long ms) => _clock.DayKey(ms);

    public int UtcOffsetMinutes(long ms) => _clock.UtcOffsetMinutes(ms);

    /// <summary>Appli et clavier des ajouts qui suivent ; 0 : inconnu.</summary>
    public void SetDims(int app, ushort device) => _dims = new StatsDims(app, SessionKind.None, device);

    /// <summary>Ouvre une session : les ajouts frappe par frappe sont gardés à part jusqu'à sa fermeture.</summary>
    public void OpenSessionScope() => _target = _pending;

    /// <summary>
    /// Ferme la session : ses ajouts prennent la nature <paramref name="kind"/> et deviennent prêts à écrire.
    /// Un seul passage par session ; sans session ouverte, rien ne change.
    /// </summary>
    public void CloseSessionScope(SessionKind kind)
    {
        if (!InSessionScope) return;
        _target = _ready;
        _pending.MoveTo(_ready, kind, _pool);
    }

    /// <summary>Une touche ; <c>key_minute</c> prend <paramref name="device"/>, l'appli reste celle de <see cref="SetDims"/>.</summary>
    public void AddKeyPress(long ms, ushort key, ushort device, bool repeat, int appId)
    {
        long minute = LocalDayClock.MinuteOf(ms);
        var dims = _dims with { Device = device };
        ref KeyCount kc = ref CollectionsMarshal.GetValueRefOrAddDefault(_target.KeyMinutes, (minute, dims, key), out _);
        int day = _clock.DayKey(ms);
        if (repeat)
        {
            kc.Repeats++;
            AddMetric(day, DayMetric.Repeats, 1);
            return;
        }
        kc.Presses++;
        Minute(minute).Keys++;
        AppHour(LocalDayClock.HourOf(ms), appId).Keys++;
        AddMetric(day, DayMetric.KeyPresses, 1);
    }

    public void AddChars(long ms, int appId, int n)
    {
        Minute(LocalDayClock.MinuteOf(ms)).Chars += n;
        AppHour(LocalDayClock.HourOf(ms), appId).Chars += n;
        AddMetric(_clock.DayKey(ms), DayMetric.CharsTyped, n);
    }

    /// <summary>Un retour arrière ; <paramref name="repeat"/> : répétition automatique de l'appui maintenu.</summary>
    public void AddBackspace(long ms, bool repeat)
    {
        Minute(LocalDayClock.MinuteOf(ms)).Backspaces++;
        int day = _clock.DayKey(ms);
        AddMetric(day, DayMetric.Backspaces, 1);
        if (repeat) AddMetric(day, DayMetric.BackspaceRepeats, 1);
    }

    /// <summary>Ctrl+Retour arrière ; <paramref name="chars"/> : caractères connus effacés, 0 sur un tampon inconnu.</summary>
    public void AddWordBackspace(long ms, int chars, bool repeat)
    {
        Minute(LocalDayClock.MinuteOf(ms)).Backspaces++;
        int day = _clock.DayKey(ms);
        AddMetric(day, DayMetric.WordBackspaces, 1);
        if (repeat) AddMetric(day, DayMetric.WordBackspaceRepeats, 1);
        if (chars > 0) AddMetric(day, DayMetric.WordBackspaceChars, chars);
        else AddMetric(day, DayMetric.WordBackspaceUnknown, 1);
    }

    public void AddClick(long ms)
    {
        Minute(LocalDayClock.MinuteOf(ms)).Clicks++;
        AddMetric(_clock.DayKey(ms), DayMetric.MouseClicks, 1);
    }

    public void AddExcludedKey(long ms)
    {
        Minute(LocalDayClock.MinuteOf(ms)).ExcludedKeys++;
        AddMetric(_clock.DayKey(ms), DayMetric.ExcludedKeys, 1);
    }

    public void AddWritingMs(long minute, int appId, int ms)
    {
        Minute(minute).WritingMs += ms;
        AppHour(Math.DivRem(minute, 60, out long r) - (r < 0 ? 1 : 0), appId).WritingMs += ms;
    }

    public void AddSessionToHour(long hour, int appId) => AppHour(hour, appId).Sessions++;

    public void AddMetric(int day, DayMetric metric, long value)
    {
        if (value == 0) return;
        CollectionsMarshal.GetValueRefOrAddDefault(_target.Metrics, (day, _dims, metric), out _) += value;
    }

    public void AddChar(int day, SessionKind kind, char c) =>
        CollectionsMarshal.GetValueRefOrAddDefault(Chars, (day, _dims with { Kind = kind }, c), out _)++;

    /// <summary>Un bigramme a→b ; <paramref name="latencyMs"/> négatif si la latence n'est pas exploitable.</summary>
    public void AddBigram(int day, char a, char b, int latencyMs)
    {
        ref BigramTotal t = ref CollectionsMarshal.GetValueRefOrAddDefault(_target.Bigrams, (day, _dims, a, b), out _);
        t.N++;
        if (latencyMs >= 0)
        {
            t.Latency ??= _pool.Rent(LogScale.Buckets);
            t.Latency[LogScale.BigramLatency.Bucket(latencyMs)]++;
        }
    }

    public void AddBigramError(int day, char a, char b) =>
        CollectionsMarshal.GetValueRefOrAddDefault(_target.Bigrams, (day, _dims, a, b), out _).Errors++;

    public void AddWordLength(int day, SessionKind kind, int length, int n = 1) =>
        CollectionsMarshal.GetValueRefOrAddDefault(WordLengths, (day, _dims with { Kind = kind }, length), out _) += n;

    public void AddShortcut(int day, ShortcutModifiers mods, ushort key)
    {
        CollectionsMarshal.GetValueRefOrAddDefault(_target.Shortcuts, (day, _dims, mods, key), out _)++;
        AddMetric(day, DayMetric.Shortcuts, 1);
    }

    public void AddErrorPair(int day, char typed, char wanted, ErrorType type) =>
        CollectionsMarshal.GetValueRefOrAddDefault(_target.ErrorPairs, (day, _dims, typed, wanted, type), out _)++;

    public void AddHistogram(int day, HistogramKind kind, int sub, int bucket, int n = 1)
    {
        ref int[]? h = ref CollectionsMarshal.GetValueRefOrAddDefault(_target.Histograms, (day, _dims, kind, sub), out _);
        int size = HistogramSize(kind);
        h ??= _pool.Rent(size);
        h[Math.Clamp(bucket, 0, size - 1)] += n;
    }

    public void AddSession(SessionRecord session) => Sessions.Add(session);

    /// <summary>
    /// Vide ce qui a été écrit, après un enregistrement réussi ; les histogrammes retournent au recyclage.
    /// La part d'une session encore ouverte est gardée pour un enregistrement suivant.
    /// </summary>
    public void Clear()
    {
        _ready.Clear(_pool);
        Minutes.Clear();
        AppHours.Clear();
        Sessions.Clear();
        Chars.Clear();
        WordLengths.Clear();
    }

    private ref MinuteTotal Minute(long minute) =>
        ref CollectionsMarshal.GetValueRefOrAddDefault(Minutes, minute, out _);

    private ref AppHourTotal AppHour(long hour, int appId) =>
        ref CollectionsMarshal.GetValueRefOrAddDefault(AppHours, (hour, appId), out _);
}
