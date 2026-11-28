namespace KeyStats.Core.Analysis;

/// <summary>
/// Régularité du rythme d'une session d'écriture, mesurée à son enregistrement sur les intervalles
/// déjà relevés. Chaque intervalle entre deux lettres d'un même mot est divisé par la médiane de la
/// session : la mesure ne dépend pas de la vitesse. Un accroc est un intervalle dans un mot au moins
/// <see cref="HitchRatio"/> fois plus long que la médiane et d'au moins <see cref="HitchMinMs"/> ;
/// au début d'un mot (après une espace), le même écart est une hésitation, comptée à part : c'est
/// le temps de chercher le mot, pas un raté de la main.
/// </summary>
internal sealed class RhythmMeter
{
    public const double HitchRatio = 3;
    public const int HitchMinMs = 400;
    /// <summary>En dessous, la médiane de la session n'est pas assez sûre : rien n'est compté.</summary>
    public const int MinIntervals = 20;

    private short[] _buffer = new short[256];

    public void Commit(StatsAccumulator stats, int day, List<CharObservation> chars)
    {
        int n = 0;
        foreach (var o in chars)
        {
            if (!InWord(o)) continue;
            if (n == _buffer.Length) Array.Resize(ref _buffer, n * 2);
            _buffer[n++] = o.GapMs;
        }
        if (n < MinIntervals) return;
        var gaps = _buffer.AsSpan(0, n);
        gaps.Sort();
        double median = n % 2 == 1 ? gaps[n / 2] : (gaps[n / 2 - 1] + gaps[n / 2]) / 2.0;
        if (median <= 0) return;
        double limit = Math.Max(HitchRatio * median, HitchMinMs);

        int hitches = 0, starts = 0, hesitations = 0;
        foreach (var o in chars)
        {
            if (InWord(o))
            {
                stats.AddHistogram(day, HistogramKind.IntervalRatio, 0, LogScale.IntervalRatio.Bucket(o.GapMs / median));
                if (o.GapMs >= limit) hitches++;
            }
            else if (WordStart(o))
            {
                starts++;
                if (o.GapMs >= limit) hesitations++;
            }
        }
        stats.AddMetric(day, DayMetric.RhythmIntervals, n);
        stats.AddMetric(day, DayMetric.RhythmHitches, hitches);
        stats.AddMetric(day, DayMetric.RhythmWordStarts, starts);
        stats.AddMetric(day, DayMetric.RhythmWordStartHesitations, hesitations);
    }

    private static bool InWord(CharObservation o) =>
        o.GapMs >= 0 && CharClass.IsWordLetter(o.Prev) && CharClass.IsWordLetter(o.C);

    private static bool WordStart(CharObservation o) =>
        o.GapMs >= 0 && CharClass.IsWhitespace(o.Prev) && CharClass.IsWordLetter(o.C);
}
