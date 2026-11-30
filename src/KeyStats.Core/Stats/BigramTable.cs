using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Storage;
using KeyStats.Core.Text;

namespace KeyStats.Core.Stats;

/// <param name="A">Premier caractère.</param>
/// <param name="B">Caractère tapé juste après <paramref name="A"/>.</param>
/// <param name="Count">Fois où l'enchaînement a été tapé dans une session.</param>
/// <param name="MedianMs">Délai médian de l'enchaînement, lu dans ses propres mesures (sans pause).</param>
/// <param name="FastMs">
/// Son premier quartile, le délai atteint une fois sur quatre, rapproché de la médiane d'un quart de case : l'écart que
/// l'interpolation crée à l'intérieur d'une case n'est pas mesuré. Égal à la médiane quand tous les délais tiennent dans une case.
/// </param>
/// <param name="GainMs">
/// Gain possible sur la période : <paramref name="Count"/> × (<paramref name="MedianMs"/> − <paramref name="FastMs"/>), le temps
/// gagné si chaque passage était tapé comme les bons. Les délais ne portent que sur les enchaînements mesurés, le compte sur tous.
/// </param>
/// <param name="Slowness">
/// Lenteur anormale, sans la fréquence : écart entre le logarithme de <paramref name="MedianMs"/> et la moyenne des logarithmes
/// de tous les délais mesurés de la période, en écarts types. Positive s'il est plus lent que d'habitude.
/// </param>
/// <param name="ErrorRate">
/// Part des tentatives ratées : fautes sur <paramref name="B"/> juste après <paramref name="A"/>, rapportées aux fautes plus
/// <paramref name="Count"/>. Les fautes ne sont relevées qu'en prose, alors que <paramref name="Count"/> couvre toutes les sessions.
/// </param>
public sealed record RhythmBigram(
    string A, string B, long Count, double MedianMs, double FastMs, double GainMs, double Slowness, double ErrorRate);

/// <param name="Bigrams">Enchaînements de deux touches de lettres, chiffres ou ponctuation, hors pouces.</param>
/// <param name="SameFinger">Parmi eux, deux touches différentes tapées par le même doigt.</param>
/// <param name="Alternating">Parmi eux, passage d'une main à l'autre.</param>
public sealed record RhythmFlow(long Bigrams, long SameFinger, long Alternating);

/// <summary>Bigrammes de la période (table <c>day_bigram</c>), sommés sur les jours.</summary>
internal sealed class BigramTable
{
    private readonly Dictionary<(char A, char B), Totals> _pairs = [];

    // Moyenne et écart type des logarithmes de tous les délais mesurés, pour la lenteur anormale.
    private double _logMean, _logSd;

    private BigramTable() { }

    /// <summary>Délai médian de tous les enchaînements mesurés ; null sans mesure.</summary>
    public double? MedianMs { get; private set; }

    public static BigramTable Read(KeyStatsDb db, DayRange range)
    {
        var table = new BigramTable();
        var all = new int[LogScale.Buckets];
        using (var cmd = db.Command("SELECT a, b, n, errors, lat FROM day_bigram WHERE day >= $from AND day <= $to", range.FromDay, range.ToDay))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                char a = (char)r.GetInt32(0), b = (char)r.GetInt32(1);
                if (char.IsControl(a) || char.IsControl(b)) continue;
                if (!table._pairs.TryGetValue((a, b), out var t)) table._pairs[(a, b)] = t = new Totals();
                t.Count += r.GetInt64(2);
                t.Errors += r.GetInt64(3);
                var lat = KeyStatsDb.Blob(r, 4);
                HistogramCodec.AddTo(lat, t.Latency);
                HistogramCodec.AddTo(lat, all);
            }
        }
        double median = LogScale.BigramLatency.Median(all);
        table.MedianMs = double.IsNaN(median) ? null : median;
        (table._logMean, table._logSd) = LogMoments(all);
        return table;
    }

    /// <summary>
    /// Parmi ceux dont au moins <paramref name="minCount"/> délais sont mesurés : les <paramref name="max"/> au plus fort gain
    /// possible, les <paramref name="max"/> à la plus forte lenteur anormale positive et les <paramref name="max"/> au plus fort
    /// taux de faute non nul ; du plus fort gain au plus faible. Les quantiles sont lus à l'intérieur des cases.
    /// </summary>
    public List<RhythmBigram> Ranked(int minCount, int max)
    {
        var scale = LogScale.BigramLatency;
        var rows = _pairs
            .Where(p => Sum(p.Value.Latency) >= minCount)
            .Select(p =>
            {
                // Dans une case, l'interpolation met un quart de case entre Q25 et Q50 sans rien en savoir : on le retire.
                double median = scale.InterpolatedQuantile(p.Value.Latency, 0.5);
                double q25 = scale.InterpolatedQuantile(p.Value.Latency, 0.25);
                double fast = q25 * Math.Exp(scale.LogWidth(scale.Bucket(q25)) / 4);
                if (fast > median * (1 - 1e-9)) fast = median; // arrondis du calcul, pour un gain exactement nul
                double slowness = _logSd > 0 ? (Math.Log(median) - _logMean) / _logSd : 0;
                return new RhythmBigram(p.Key.A.ToString(), p.Key.B.ToString(), p.Value.Count, median, fast,
                    p.Value.Count * (median - fast), slowness, (double)p.Value.Errors / (p.Value.Count + p.Value.Errors));
            })
            .ToList();
        var byGain = Ordered(rows.Where(b => b.GainMs > 0).OrderByDescending(b => b.GainMs)).Take(max);
        var bySlowness = Ordered(rows.Where(b => b.Slowness > 0).OrderByDescending(b => b.Slowness)).Take(max);
        var byErrors = Ordered(rows.Where(b => b.ErrorRate > 0).OrderByDescending(b => b.ErrorRate).ThenByDescending(b => b.Count)).Take(max);
        return [.. Ordered(byGain.Union(bySlowness).Union(byErrors).OrderByDescending(b => b.GainMs))];
    }

    /// <summary>
    /// Moyenne et écart type du logarithme des délais, chaque case comptée à son milieu. La médiane d'un bigramme est
    /// interpolée, mais les deux coïncident pour un bigramme tenu dans une case.
    /// </summary>
    private static (double Mean, double Sd) LogMoments(int[] counts)
    {
        var scale = LogScale.BigramLatency;
        double sum = 0, squares = 0;
        long n = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            double ln = Math.Log(scale.Middle(i));
            sum += counts[i] * ln;
            squares += counts[i] * ln * ln;
            n += counts[i];
        }
        if (n == 0) return (0, 0);
        double mean = sum / n;
        return (mean, Math.Sqrt(Math.Max(0, squares / n - mean * mean)));
    }

    private static long Sum(int[] counts)
    {
        long n = 0;
        foreach (int c in counts) n += c;
        return n;
    }

    private static IOrderedEnumerable<RhythmBigram> Ordered(IOrderedEnumerable<RhythmBigram> rows) =>
        rows.ThenBy(b => b.A, StringComparer.Ordinal).ThenBy(b => b.B, StringComparer.Ordinal);

    /// <summary>
    /// Même doigt et alternance des mains, selon le doigté AZERTY standard. Seuls comptent les enchaînements de deux
    /// touches tenues par les doigts : l'espace, au pouce, n'appartient à aucune main. Un caractère est rattaché à la première
    /// touche qui l'écrit sans touche morte ; ceux composés par une touche morte (ê, â…) sont laissés de côté.
    /// </summary>
    public RhythmFlow Flow()
    {
        long total = 0, same = 0, alternating = 0;
        foreach (var (pair, t) in _pairs)
        {
            if (!Placed(pair.A, out var ka) || !Placed(pair.B, out var kb)) continue;
            total += t.Count;
            if (ka.Finger == kb.Finger && ka.Code != kb.Code) same += t.Count;
            if (ka.IsLeftHand != kb.IsLeftHand) alternating += t.Count;
        }
        return new RhythmFlow(total, same, alternating);
    }

    private static bool Placed(char c, out KeyPlacement placement)
    {
        placement = default;
        return LayoutTable.FrenchAzerty.TryFindKey(c, out ushort key, out _) && KeyboardGeometry.TryFind(key, out placement)
            && placement.Finger is not (Finger.None or Finger.LeftThumb or Finger.RightThumb);
    }

    private sealed class Totals
    {
        public long Count;
        public long Errors;
        public readonly int[] Latency = new int[LogScale.Buckets];
    }
}
