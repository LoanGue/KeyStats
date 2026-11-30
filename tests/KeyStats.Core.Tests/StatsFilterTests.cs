using System.Text;
using KeyStats.Core.Analysis;
using KeyStats.Core.Stats;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

public sealed class StatsFilterTests : IDisposable
{
    private const int Today = 20261127;
    private readonly TempDb _temp = new();

    [Fact]
    public void Parametres_decodes_premiere_valeur_gardee()
    {
        var q = WebQuery.Parse("?period=week&app=3&app=4&note=a%20b+c&vide");
        Assert.Equal("week", q["period"]);
        Assert.Equal("3", q["app"]);
        Assert.Equal("a b c", q["note"]);
        Assert.Equal("", q["vide"]);
        Assert.Null(q["absent"]);
        Assert.Null(WebQuery.Parse("?a=" + new string('x', WebQuery.MaxLength))["a"]);
    }

    [Theory]
    [InlineData("", StatsPeriod.Week, 20261121, 20261114, 20261120)]
    [InlineData("period=day", StatsPeriod.Day, 20261127, 20261126, 20261126)]
    [InlineData("period=month", StatsPeriod.Month, 20261029, 20260929, 20261028)]
    [InlineData("period=year", StatsPeriod.Year, 20251128, 20241128, 20251127)]
    public void Periode_glissante_et_precedente(string query, StatsPeriod period, int from, int prevFrom, int prevTo)
    {
        var f = StatsFilter.Parse(WebQuery.Parse(query), Today, () => 20200101)!;
        Assert.Equal(period, f.Period);
        Assert.Equal(new DayRange(from, Today), f.Range);
        Assert.Equal(new DayRange(prevFrom, prevTo), f.Previous);
        Assert.Equal(f.Range.Days, f.Previous!.Value.Days);
    }

    [Theory]
    [InlineData("period=day", 0)]
    [InlineData("period=week", 0)]
    [InlineData("period=year&app=3", 0)]
    [InlineData("period=all", 1)]
    [InlineData("period=all&app=x", 0)]
    public void Premier_jour_lu_seulement_pour_tout(string query, int reads)
    {
        int n = 0;
        StatsFilter.Parse(WebQuery.Parse(query), Today, () => { n++; return 20200101; });
        Assert.Equal(reads, n);
    }

    [Fact]
    public void Tout_part_du_premier_jour_sans_periode_precedente()
    {
        var f = StatsFilter.Parse(WebQuery.Parse("period=all"), Today, () => 20260301)!;
        Assert.Equal(new DayRange(20260301, Today), f.Range);
        Assert.Null(f.Previous);
        Assert.Equal(new DayRange(Today, Today), StatsFilter.Parse(WebQuery.Parse("period=all"), Today, () => null)!.Range);
    }

    [Theory]
    [InlineData("period=decade")]
    [InlineData("app=0")]
    [InlineData("app=-2")]
    [InlineData("device=1e3")]
    [InlineData("app=99999999999")]
    public void Parametre_invalide_refuse(string query) =>
        Assert.Null(StatsFilter.Parse(WebQuery.Parse(query), Today, () => null));

    [Fact]
    public void Condition_sur_les_sessions()
    {
        var f = StatsFilter.Parse(WebQuery.Parse("app=3&kind=code&device=2"), Today, () => null)!;
        Assert.True(f.HasSessionFilter);
        var (sql, values) = f.Where(f.Range);
        Assert.Equal("day >= $from AND day <= $to AND app_id = $app AND device_id = $device", sql);
        Assert.Equal([20261121, Today, 3, 2], values);
        Assert.False(StatsFilter.Parse(WebQuery.Empty, Today, () => null)!.HasSessionFilter);
    }

    [Fact]
    public void Condition_sur_les_minutes_en_jours_locaux()
    {
        var f = StatsFilter.Parse(WebQuery.Parse("period=day&device=4"), Today, () => null)!;
        var (sql, values) = f.MinuteWhere(new LocalDayClock(TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris")), f.Range);
        Assert.Equal("ts_min >= $from AND ts_min < $to AND device_id = $device", sql);
        // 27 novembre 2026 à minuit heure de Paris : 26 novembre, 23 h UTC.
        long from = LocalDayClock.MinuteOf(new DateTimeOffset(2026, 11, 26, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
        Assert.Equal([from, from + 24 * 60, 4], values);
    }

    [Fact]
    public void Route_des_filtres()
    {
        var db = _temp.Db;
        int word = db.GetOrAddApp("winword.exe"), code = db.GetOrAddApp("code.exe", "Visual Studio Code");
        int old = db.GetOrAddApp("ancien.exe");
        db.GetOrAddApp("jamais.exe");
        int keyboard = db.GetOrAddDevice([1], "Clavier du portable", 1), usb = db.GetOrAddDevice([3], "Clavier USB", 1);
        db.GetOrAddDevice([2], "Souris", 2);
        db.Exec($"INSERT INTO day_metric(day, app_id, kind, device_id, metric, value) VALUES "
            + $"(20261030, {old}, 1, {keyboard}, 1, 5), (20261125, {code}, 1, {keyboard}, 1, 7), (20261126, {word}, 1, {usb}, 1, 3)");
        long now = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var stats = new StatsContext(db, () => now, TimeZoneInfo.Utc);
        var router = new WebRouter(Path.GetTempPath());
        FiltersApi.Register(router, stats);
        string Get(string query) => Encoding.UTF8.GetString(router.Handle("GET", WebRouter.Origin + FiltersApi.Path + query).Body);

        Assert.Equal(
            $$"""{"apps":[{"id":{{code}},"name":"Visual Studio Code"},{"id":{{word}},"name":"winword"}],"devices":[{"id":{{usb}},"name":"Clavier USB"},{"id":{{keyboard}},"name":"Clavier du portable"}],"firstDay":"2026-10-30","today":"2026-11-27"}""",
            Get(""));
        Assert.Contains($$"""{"apps":[{"id":{{old}},"name":"ancien"},{"id":{{code}},"name":"Visual Studio Code"},{"id":{{word}},"name":"winword"}]""", Get("?period=all"));
        // Le filtre d'appli ne réduit pas la liste ; l'appli choisie y reste sans données dans la période.
        Assert.Contains($$"""{"apps":[{"id":{{code}},"name":"Visual Studio Code"}]""", Get($"?device={keyboard}&app={code}"));
        Assert.Contains($$"""{"apps":[{"id":{{old}},"name":"ancien"},{"id":{{code}},"name":"Visual Studio Code"}]""", Get($"?device={keyboard}&app={old}"));
        Assert.Equal(400, router.Handle("GET", WebRouter.Origin + FiltersApi.Path + "?period=siecle").Status);

        Assert.Equal(new DayRange(20261030, Today), stats.Filter(WebQuery.Parse("period=all"))!.Range);

        // Jour d'avant le schéma v4 : day_metric n'y porte pas l'appli, la session si.
        int notes = db.GetOrAddApp("notepad.exe");
        db.Exec("INSERT INTO day_metric(day, app_id, kind, device_id, metric, value) VALUES (20260601, 0, 0, 0, 1, 9)");
        db.Exec($"""
            INSERT INTO session (day, start_ms, end_ms, app_id, title_id, device_id, kind, chars, typed, deleted, keys, text_keys, repeats,
                active_ms, gross_cpm, net_cpm, real_cpm, peak_cpm, typos, collateral, corrections, unanalyzed, retyped, reformulations, overlaps, kspc)
            VALUES (20260601, 0, 1, {notes}, NULL, {keyboard}, 1, 100, 100, 0, 100, 100, 0, 60000, 300, 0, 250, NULL, 0, 0, 0, 0, 0, 0, 0, 1)
            """);
        Assert.Contains($$"""{"id":{{notes}},"name":"notepad"}""", Get("?period=all"));
        Assert.DoesNotContain("notepad", Get(""));
    }

    [Theory]
    [InlineData("code.exe", null, "code")]
    [InlineData("WINWORD.EXE", "", "WINWORD")]
    [InlineData("code.exe", "Visual Studio Code", "Visual Studio Code")]
    [InlineData(".exe", null, ".exe")]
    [InlineData("outil", null, "outil")]
    public void Nom_affiche_d_une_appli(string exe, string? product, string expected) =>
        Assert.Equal(expected, FiltersApi.DisplayName(exe, product));

    [Fact]
    public void Route_recoit_les_parametres_et_refuse_les_filtres_invalides()
    {
        var stats = new StatsContext(_temp.Db, () => 0, TimeZoneInfo.Utc);
        var router = new WebRouter(Path.GetTempPath());
        router.Get("/api/essai", q => stats.Respond(q, f => new FilterOptions([], [], null, StatsFilter.Iso(f.Range.FromDay)), StatsJson.Default.FilterOptions));

        Assert.Contains("\"today\":\"1969-12-26\"", Encoding.UTF8.GetString(router.Handle("GET", WebRouter.Origin + "/api/essai?period=week").Body));
        Assert.Equal(400, router.Handle("GET", WebRouter.Origin + "/api/essai?period=siecle").Status);
    }

    public void Dispose() => _temp.Dispose();
}
