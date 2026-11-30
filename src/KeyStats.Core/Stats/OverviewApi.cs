using KeyStats.Core.Analysis;
using KeyStats.Core.Storage;
using KeyStats.Core.Web;

namespace KeyStats.Core.Stats;

/// <param name="Keys">
/// Touches pressées, en session ou non, sous les filtres. Hors session, une touche n'a pas de nature : avec un filtre de
/// nature, seules celles des sessions de cette nature comptent.
/// </param>
/// <param name="Words">Mots de 5 caractères nets écrits en session.</param>
/// <param name="WritingMs">Temps actif des sessions, pauses de plus de 2 s exclues.</param>
/// <param name="RealWpm">Mots nets par minute sur la durée réelle des sessions, pauses comprises ; null sans session.</param>
/// <param name="Accuracy">1 − fautes / caractères tapés, sur les sessions de texte ; null sans texte analysé.</param>
public sealed record OverviewTotals(long Keys, int Sessions, long Words, long WritingMs, double? RealWpm, double? Accuracy);

/// <param name="Monday">Lundi de la semaine (aaaa-mm-jj).</param>
/// <param name="Partial">Semaine en cours, pas encore finie.</param>
public sealed record OverviewWeek(string Monday, bool Partial, long WritingMs, double? RealWpm, double? Accuracy);

/// <param name="Day">Jour local (aaaa-mm-jj).</param>
/// <param name="Partial">Jour en cours : le dernier de la période, qui finit aujourd'hui.</param>
public sealed record OverviewDay(string Day, bool Partial, long WritingMs, double? RealWpm, double? Accuracy);

/// <summary>
/// Écart type d'une session à l'autre sur la période, null sous deux sessions mesurées. Chaque session pèse comme dans
/// la moyenne affichée : l'écart se mesure autour de cette moyenne, une session courte ne compte pas autant qu'une longue.
/// </summary>
/// <param name="RealWpmSd">Vitesse réelle de chaque session qui a une durée, pondérée par sa durée, en mots nets par minute.</param>
/// <param name="AccuracySd">Précision de chaque session de texte, pondérée par ses caractères tapés, de 0 à 1.</param>
public sealed record OverviewSpread(double? RealWpmSd, double? AccuracySd);

/// <param name="Previous">Même nombre de jours juste avant ; null pour « tout ».</param>
/// <param name="Weeks">
/// Semaines calendaires (lundi à dimanche) qui couvrent la période, au moins les 12 dernières, filtres d'appli, de nature
/// et de clavier appliqués.
/// </param>
/// <param name="Days">Jours de la période, au moins les 7 derniers, sous les mêmes filtres.</param>
/// <param name="Spread">Dispersion de la vitesse et de la précision des sessions de la période.</param>
public sealed record Overview(
    string From, string To, OverviewTotals Current, OverviewTotals? Previous, IReadOnlyList<OverviewWeek> Weeks,
    IReadOnlyList<OverviewDay> Days, OverviewSpread Spread);

/// <summary>Route <c>/api/overview</c> : chiffres clés de la période et progression jour par jour et semaine par semaine.</summary>
public static class OverviewApi
{
    public const string Path = "/api/overview";
    public const int WeekCount = 12;
    public const int DayCount = 7;

    public static void Register(WebRouter router, StatsContext stats)
    {
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(stats);
        router.Get(Path, q => stats.Respond(q, f => Read(stats.Db, f), StatsJson.Default.Overview));
    }

    public static Overview Read(KeyStatsDb db, StatsFilter filter)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(filter);
        return new Overview(
            StatsFilter.Iso(filter.Range.FromDay),
            StatsFilter.Iso(filter.Range.ToDay),
            TotalsOf(db, filter, filter.Range),
            filter.Previous is { } previous ? TotalsOf(db, filter, previous) : null,
            WeeksOf(db, filter),
            DaysOf(db, filter),
            SpreadOf(db, filter));
    }

    /// <summary>Écarts types pondérés des sessions de la période, par Σp, Σp·x et Σp·x² en une requête.</summary>
    private static OverviewSpread SpreadOf(KeyStatsDb db, StatsFilter filter)
    {
        var scope = filter.Where(filter.Range);
        using var cmd = db.Command(
            "SELECT COUNT(w), TOTAL(d), TOTAL(d * w), TOTAL(d * w * w), COUNT(a), TOTAL(t), TOTAL(t * a), TOTAL(t * a * a) FROM (SELECT "
            + "CASE WHEN end_ms > start_ms THEN end_ms - start_ms END AS d, "
            + "CASE WHEN end_ms > start_ms THEN chars * 12000.0 / (end_ms - start_ms) END AS w, "
            + $"CASE WHEN kind = {(int)SessionKind.Prose} AND typed > 0 THEN typed END AS t, "
            + $"CASE WHEN kind = {(int)SessionKind.Prose} AND typed > 0 THEN 1.0 - CAST(typos AS REAL) / typed END AS a "
            + "FROM session WHERE " + scope.Sql + ")", scope.Values);
        using var r = cmd.ExecuteReader();
        r.Read();
        return new OverviewSpread(
            Sd(r.GetInt64(0), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3)),
            Sd(r.GetInt64(4), r.GetDouble(5), r.GetDouble(6), r.GetDouble(7)));
    }

    /// <summary>Écart type pondéré depuis n, Σp, Σp·x et Σp·x² ; null sous deux valeurs.</summary>
    private static double? Sd(long n, double weights, double sum, double squares)
    {
        if (n < 2 || weights <= 0) return null;
        double mean = sum / weights;
        return Math.Sqrt(Math.Max(0, squares / weights - mean * mean));
    }

    private static OverviewTotals TotalsOf(KeyStatsDb db, StatsFilter filter, DayRange range)
    {
        var scope = filter.Where(range);
        using var cmd = db.Command("SELECT " + SessionSums + " FROM session WHERE " + scope.Sql, scope.Values);
        using var r = cmd.ExecuteReader();
        r.Read();
        var sums = Sums.Read(r);
        return new OverviewTotals(DayKeys(db, scope), sums.Sessions, sums.Chars / 5, sums.ActiveMs, sums.RealWpm, sums.Accuracy);
    }

    private static List<OverviewWeek> WeeksOf(KeyStatsDb db, StatsFilter filter)
    {
        var calendar = CalendarWeeks.Covering(filter.Range, WeekCount);
        var weeks = new Sums[calendar.Count];
        foreach (var (day, sums) in DaySums(db, filter, calendar.Range))
        {
            int index = calendar.IndexOf(day);
            weeks[index] = weeks[index].Add(sums);
        }
        var list = new List<OverviewWeek>(calendar.Count);
        for (int i = 0; i < calendar.Count; i++)
            list.Add(new OverviewWeek(calendar.Monday(i), calendar.Partial(i), weeks[i].ActiveMs, weeks[i].RealWpm, weeks[i].Accuracy));
        return list;
    }

    private static List<OverviewDay> DaysOf(KeyStatsDb db, StatsFilter filter)
    {
        DateTime to = LocalDayClock.DateOf(filter.Range.ToDay);
        DateTime from = LocalDayClock.DateOf(filter.Range.FromDay);
        if ((to - from).TotalDays < DayCount - 1) from = to.AddDays(1 - DayCount);
        var range = new DayRange(LocalDayClock.KeyOf(from), filter.Range.ToDay);
        var days = new Sums[range.Days];
        foreach (var (day, sums) in DaySums(db, filter, range))
            days[(int)(LocalDayClock.DateOf(day) - from).TotalDays] = sums;
        var list = new List<OverviewDay>(days.Length);
        for (int i = 0; i < days.Length; i++)
        {
            string iso = StatsFilter.Iso(LocalDayClock.KeyOf(from.AddDays(i)));
            list.Add(new OverviewDay(iso, i == days.Length - 1, days[i].ActiveMs, days[i].RealWpm, days[i].Accuracy));
        }
        return list;
    }

    /// <summary>Sommes des sessions de chaque jour de <paramref name="range"/> qui en a, sous les filtres.</summary>
    private static List<(int Day, Sums Sums)> DaySums(KeyStatsDb db, StatsFilter filter, DayRange range)
    {
        var (where, values) = filter.Where(range);
        using var cmd = db.Command("SELECT day, " + SessionSums + " FROM session WHERE " + where + " GROUP BY day", values);
        using var r = cmd.ExecuteReader();
        var list = new List<(int, Sums)>();
        while (r.Read())
            list.Add((r.GetInt32(0), Sums.Read(r, 1)));
        return list;
    }

    /// <summary>Appuis de la période sous les filtres, en session ou non.</summary>
    private static long DayKeys(KeyStatsDb db, DayScope scope)
    {
        using var cmd = db.Command($"SELECT TOTAL(value) FROM day_metric WHERE {scope.Sql} AND metric = {(int)DayMetric.KeyPresses}",
            scope.Values);
        return (long)(double)cmd.ExecuteScalar()!;
    }

    /// <summary>Colonnes des sommes lues par <see cref="Sums.Read"/>, dans son ordre.</summary>
    private static readonly string SessionSums =
        "COUNT(*), TOTAL(chars), TOTAL(end_ms - start_ms), TOTAL(active_ms), TOTAL(keys), "
        + $"TOTAL(CASE WHEN kind = {(int)SessionKind.Prose} THEN typed END), TOTAL(CASE WHEN kind = {(int)SessionKind.Prose} THEN typos END)";

    /// <summary>Sommes sur des sessions ; les moyennes se calculent après, jamais en moyennant des moyennes.</summary>
    private readonly record struct Sums(int Sessions, long Chars, long DurationMs, long ActiveMs, long Keys, long ProseTyped, long ProseTypos)
    {
        public double? RealWpm => DurationMs > 0 ? Chars / 5.0 / (DurationMs / 60000.0) : null;

        public double? Accuracy => ProseTyped > 0 ? 1 - (double)ProseTypos / ProseTyped : null;

        public Sums Add(Sums o) => new(Sessions + o.Sessions, Chars + o.Chars, DurationMs + o.DurationMs, ActiveMs + o.ActiveMs,
            Keys + o.Keys, ProseTyped + o.ProseTyped, ProseTypos + o.ProseTypos);

        public static Sums Read(Microsoft.Data.Sqlite.SqliteDataReader r, int at = 0) => new(
            r.GetInt32(at), (long)r.GetDouble(at + 1), (long)r.GetDouble(at + 2), (long)r.GetDouble(at + 3),
            (long)r.GetDouble(at + 4), (long)r.GetDouble(at + 5), (long)r.GetDouble(at + 6));
    }
}
