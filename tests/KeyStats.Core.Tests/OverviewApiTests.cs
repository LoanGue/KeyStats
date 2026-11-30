using KeyStats.Core.Analysis;
using KeyStats.Core.Stats;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

public sealed class OverviewApiTests : IDisposable
{
    private const int Today = 20261127; // un vendredi
    private readonly TempDb _temp = new();

    public OverviewApiTests()
    {
        var db = _temp.Db;
        int word = db.GetOrAddApp("winword.exe"), code = db.GetOrAddApp("code.exe");
        int keyboard = db.GetOrAddDevice([1], "Clavier", 1);
        // Jour, appli, nature, caractères nets, tapés, fautes, temps actif, touches ; chaque session dure 1 min par 250 caractères.
        Add(20261126, word, keyboard, SessionKind.Prose, 250, 260, 13, 50_000, 300, 60_000);
        Add(20261125, code, keyboard, SessionKind.Code, 150, 160, 0, 40_000, 200, 60_000);
        Add(20261118, word, keyboard, SessionKind.Prose, 500, 500, 25, 100_000, 600, 120_000);
        // Appuis par jour, appli, nature et clavier : ceux des sessions, d'autres hors session (nature 0), et une ligne
        // d'avant le schéma v4, sans dimension.
        db.Exec($"""
            INSERT INTO day_metric(day, app_id, kind, device_id, metric, value) VALUES
                (20261126, {word}, {(int)SessionKind.Prose}, {keyboard}, 1, 300), (20261126, {word}, 0, {keyboard}, 1, 500),
                (20261125, {code}, {(int)SessionKind.Code}, {keyboard}, 1, 200), (20261118, 0, 0, 0, 1, 700), (20261118, 0, 0, 0, 3, 9)
            """);
    }

    private void Add(int day, int app, int device, SessionKind kind, int chars, int typed, int typos, long activeMs, int keys, long durationMs) =>
        _temp.Db.Exec($"""
            INSERT INTO session (day, start_ms, end_ms, app_id, device_id, kind, chars, typed, deleted, keys, text_keys, repeats,
                active_ms, gross_cpm, net_cpm, real_cpm, typos, collateral, corrections, unanalyzed, retyped, reformulations, overlaps, kspc)
            VALUES ({day}, 0, {durationMs}, {app}, {device}, {(int)kind}, {chars}, {typed}, 0, {keys}, {keys}, 0,
                {activeMs}, 0, 0, 0, {typos}, 0, 0, 0, 0, 0, 0, 1)
            """);

    private Overview Read(string query, int today = Today) => OverviewApi.Read(_temp.Db, StatsFilter.Parse(WebQuery.Parse(query), today, () => 20261101)!);

    [Fact]
    public void Chiffres_de_la_semaine_et_de_la_precedente()
    {
        var o = Read("period=week");
        Assert.Equal(("2026-11-21", "2026-11-27"), (o.From, o.To));
        Assert.Equal(new OverviewTotals(1000, 2, 80, 90_000, 40, 0.95), o.Current);
        Assert.Equal(new OverviewTotals(700, 1, 100, 100_000, 50, 0.95), o.Previous);
    }

    [Fact]
    public void Ecarts_types_d_une_session_a_l_autre()
    {
        // Semaine : 50 et 30 mots/min sur 1 min chacune, une seule session de texte. Mois : plus 50 mots/min sur 2 min,
        // moyenne pondérée 45 ; précisions 0,95 et 0,95.
        var week = Read("period=week").Spread;
        Assert.Equal(10, week.RealWpmSd!.Value, 9);
        Assert.Null(week.AccuracySd);
        var month = Read("period=month").Spread;
        Assert.Equal(Math.Sqrt(75), month.RealWpmSd!.Value, 9);
        Assert.Equal(0, month.AccuracySd!.Value, 9);
        Assert.Equal(new OverviewSpread(null, null), Read("period=day").Spread);
    }

    [Fact]
    public void Filtre_de_nature_compte_les_touches_de_cette_nature_et_sans_texte_pas_de_precision()
    {
        var o = Read("period=week&kind=code");
        Assert.Equal(new OverviewTotals(200, 1, 30, 40_000, 30, null), o.Current);
        Assert.Equal(new OverviewTotals(0, 0, 0, 0, null, null), o.Previous);
    }

    [Fact]
    public void Filtre_d_appli_compte_aussi_les_touches_hors_session()
    {
        int word = _temp.Db.GetOrAddApp("winword.exe");
        var o = Read($"period=week&app={word}");
        Assert.Equal((800L, 1), (o.Current.Keys, o.Current.Sessions));
        Assert.Equal(0, o.Previous!.Keys);
    }

    [Fact]
    public void Douze_semaines_du_lundi_la_derniere_en_cours()
    {
        var weeks = Read("period=day").Weeks;
        Assert.Equal(OverviewApi.WeekCount, weeks.Count);
        Assert.Equal("2026-09-07", weeks[0].Monday);
        Assert.Equal(new OverviewWeek("2026-11-23", true, 90_000, 40, 0.95), weeks[^1]);
        Assert.Equal(new OverviewWeek("2026-11-16", false, 100_000, 50, 0.95), weeks[^2]);
        Assert.All(weeks.SkipLast(2), w => Assert.Equal((0L, (double?)null), (w.WritingMs, w.RealWpm)));
    }

    [Fact]
    public void Semaines_filtrees_comme_les_sessions()
    {
        var weeks = Read("period=week&kind=code").Weeks;
        Assert.Equal(new OverviewWeek("2026-11-23", true, 40_000, 30, null), weeks[^1]);
        Assert.Equal(0, weeks[^2].WritingMs);
    }

    [Fact]
    public void Un_dimanche_la_semaine_est_complete()
    {
        var weeks = Read("period=day", 20261129).Weeks;
        Assert.Equal(("2026-09-07", "2026-11-23", false), (weeks[0].Monday, weeks[^1].Monday, weeks[^1].Partial));
    }

    [Fact]
    public void Semaines_de_toute_l_annee()
    {
        var weeks = Read("period=year").Weeks;
        Assert.Equal(("2025-11-24", "2026-11-23", 53), (weeks[0].Monday, weeks[^1].Monday, weeks.Count));
    }

    [Fact]
    public void Jours_de_la_periode_le_dernier_en_cours()
    {
        var days = Read("period=week").Days;
        Assert.Equal(7, days.Count);
        Assert.Equal("2026-11-21", days[0].Day);
        Assert.Equal(new OverviewDay("2026-11-27", true, 0, null, null), days[^1]);
        Assert.Equal(new OverviewDay("2026-11-26", false, 50_000, 50, 0.95), days[^2]);
        Assert.Equal(new OverviewDay("2026-11-25", false, 40_000, 30, null), days[^3]);
    }

    [Fact]
    public void Jours_filtres_comme_les_sessions()
    {
        var days = Read("period=week&kind=code").Days;
        Assert.Equal((0L, 40_000L), (days[^2].WritingMs, days[^3].WritingMs));
    }

    [Theory]
    [InlineData("period=day", 7, "2026-11-21")]
    [InlineData("period=month", 30, "2026-10-29")]
    [InlineData("period=all", 27, "2026-11-01")]
    public void Au_moins_sept_jours_sinon_ceux_de_la_periode(string query, int count, string first)
    {
        var days = Read(query).Days;
        Assert.Equal((count, first, "2026-11-27"), (days.Count, days[0].Day, days[^1].Day));
    }

    [Fact]
    public void Appli_et_nature_combinees()
    {
        int word = _temp.Db.GetOrAddApp("winword.exe");
        Assert.Equal(1, Read($"period=week&app={word}&kind=prose").Current.Sessions);
        Assert.Equal(0, Read($"period=week&app={word}&kind=code").Current.Sessions);
    }

    [Fact]
    public void Tout_sans_periode_precedente() => Assert.Null(Read("period=all").Previous);

    public void Dispose() => _temp.Dispose();
}
