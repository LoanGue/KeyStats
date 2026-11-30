using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Text;

namespace KeyStats.Core.Tests;

public sealed partial class AnalyzerTests
{
    private const string Prose = "le chat dort sur le canapé du salon depuis ce matin";

    /// <summary>Appli et clavier du <see cref="Typist"/>, hors session ou dans une session de prose.</summary>
    private static readonly StatsDims Loose = new(1, SessionKind.None, 1), InProse = Loose with { Kind = SessionKind.Prose };

    private static int Day(long ms) => new LocalDayClock(TimeZoneInfo.Utc).DayKey(ms);

    private static int CharCount(StatsAccumulator stats, char c) =>
        stats.Chars.Where(kv => kv.Key.Ch == c).Sum(kv => kv.Value);

    private static long Metric(StatsAccumulator stats, DayMetric metric) =>
        stats.Metrics.Where(kv => kv.Key.Metric == metric).Sum(kv => kv.Value);

    [Fact]
    public void Texte_regulier_a_300_ms_par_touche_donne_200_cpm_soit_40_wpm()
    {
        var stats = new Typist().Type(Prose).Analyze();

        var s = Assert.Single(stats.PendingSessions);
        Assert.Equal(SessionKind.Prose, s.Kind);
        Assert.Equal(Prose.Length, s.Chars);
        Assert.Equal(200, s.GrossCpm, 6);
        Assert.Equal(40, s.GrossCpm / 5, 6);
        Assert.Equal(200, s.RealCpm, 6);
        Assert.Equal((Prose.Length - 1) * 300L, s.ActiveMs);
        Assert.Equal(1, s.AppId);
        Assert.Equal(1, s.DeviceId);
    }

    [Fact]
    public void Session_ouverte_avant_l_identification_de_l_appareil_prend_le_premier_connu()
    {
        // Base qui refusait la ligne device : les premières frappes arrivent sans appareil (0).
        var t = new Typist { Device = 0 }.Type("le chat ");
        t.Device = 7;
        var s = Assert.Single(t.Type(Prose).Analyze().PendingSessions);

        Assert.Equal(7, s.DeviceId);
    }

    [Fact]
    public void Session_ouverte_sans_appareil_garde_le_premier_connu()
    {
        var t = new Typist { Device = 0 }.Type("le chat ");
        t.Device = 7;
        t.Type(Prose);
        t.Device = 9;
        var s = Assert.Single(t.Type(" encore").Analyze().PendingSessions);

        Assert.Equal(7, s.DeviceId);
    }

    [Fact]
    public void Code_Alt_donne_son_appareil_a_une_session_ouverte_sans()
    {
        var t = new Typist { Device = 0 }.Type(Prose);
        t.Device = 7;
        var s = Assert.Single(t.AltCode("0156").Analyze().PendingSessions);

        Assert.Equal(7, s.DeviceId);
    }

    [Fact]
    public void Pause_de_plus_de_2_s_exclue_du_temps_actif_mais_pas_du_debit_reel()
    {
        const string a = "le chat dort sur le canapé ", b = "du salon depuis ce matin";
        var stats = new Typist().Type(a).Wait(3000).Type(b).Analyze();

        var s = Assert.Single(stats.PendingSessions);
        int n = a.Length + b.Length;
        Assert.Equal((n - 2) * 300L, s.ActiveMs);
        Assert.Equal((n - 1) * 300L + 3000, s.DurationMs);
        Assert.Equal(200, s.GrossCpm, 6);
        Assert.True(s.RealCpm < 190);
    }

    [Fact]
    public void Pause_de_plus_de_5_s_coupe_la_session()
    {
        var stats = new Typist().Type(Prose).Wait(6000).Type(Prose).Analyze();
        Assert.Equal(2, stats.PendingSessions.Count);
    }

    [Fact]
    public void Cinq_frappes_isolees_ne_font_pas_de_session()
    {
        var t = new Typist();
        foreach (char c in "abcde") t.TypeChar(c).Wait(10_000);
        var stats = t.Analyze();

        Assert.Empty(stats.PendingSessions);
        Assert.Equal(5, Metric(stats, DayMetric.CharsTyped));
        Assert.Equal(1, stats.Chars[(Day(Typist.Start), Loose, 'a')]);
    }

    [Fact]
    public void Martelement_zqsd_ne_fait_pas_de_session()
    {
        var t = new Typist { Step = 150 };
        for (int i = 0; i < 40; i++) t.Type("zqsd");
        t.HoldKey(0x11, repeats: 30); // z maintenu
        var stats = t.Analyze();

        Assert.Empty(stats.PendingSessions);
    }

    [Fact]
    public void Changement_de_fenetre_termine_la_session_et_les_corrections()
    {
        var t = new Typist().Type(Prose);
        var stats = new StatsAccumulator(new LocalDayClock(TimeZoneInfo.Utc));
        var analyzer = new Analyzer(stats);
        analyzer.SetFocus(new FocusInfo(Typist.Start - 1000, 1, 0, null, FocusState.NewWindow));
        foreach (var e in t.Events) analyzer.Process(e);
        Assert.True(analyzer.InSession);

        analyzer.SetFocus(new FocusInfo(t.Ms, 2, 0, null, FocusState.NewWindow));

        Assert.False(analyzer.InSession);
        Assert.Single(stats.PendingSessions);
    }

    [Fact]
    public void Tick_termine_une_session_sans_frappe_depuis_5_s()
    {
        var t = new Typist().Type(Prose);
        var stats = new StatsAccumulator(new LocalDayClock(TimeZoneInfo.Utc));
        var analyzer = new Analyzer(stats);
        foreach (var e in t.Events) analyzer.Process(e);

        analyzer.Tick(t.Ms + 1000);
        Assert.True(analyzer.InSession);
        analyzer.Tick(t.Ms + 6000);
        Assert.False(analyzer.InSession);
    }

    [Fact]
    public void Code_est_reconnu_a_ses_symboles()
    {
        var stats = new Typist().Type("if (a == b) { x = y[0] + z; } else { return; }").Analyze();
        Assert.Equal(SessionKind.Code, Assert.Single(stats.PendingSessions).Kind);
    }

    [Fact]
    public void Rejouer_le_meme_flux_donne_les_memes_statistiques()
    {
        var events = new Typist().Type("le chqt").Backspace(2).Type("at dort sur le canapé, ").Combo(KeyCode.LeftCtrl, 0x2E)
            .Type("du salon depuis ce matin @ midi").ToArray();

        var a = Typist.Analyze(events);
        var b = Typist.Analyze(events);

        Assert.Equal(a.Metrics.OrderBy(kv => kv.Key), b.Metrics.OrderBy(kv => kv.Key));
        Assert.Equal(a.Chars.OrderBy(kv => kv.Key), b.Chars.OrderBy(kv => kv.Key));
    }

    [Fact]
    public void Frappes_d_une_session_rangees_sous_sa_nature_premiere_touche_comprise()
    {
        var stats = new Typist().Type(Prose).Wait(6000).Combo(KeyCode.LeftCtrl, 0x2E).Analyze();

        Assert.Equal(SessionKind.Prose, Assert.Single(stats.PendingSessions).Kind);
        int Presses(StatsDims dims) => stats.KeyMinutes.Where(kv => kv.Key.Dims == dims).Sum(kv => kv.Value.Presses);
        Assert.Equal(Prose.Length, Presses(InProse));
        Assert.Equal(2, Presses(Loose)); // Ctrl+C, après la session
        Assert.Equal(Prose.Length + 2, stats.KeyMinutes.Values.Sum(v => v.Presses));
        Assert.Equal(1, stats.Metrics[(Day(Typist.Start), InProse, DayMetric.Sessions)]);
        Assert.Equal(1, stats.Shortcuts[(Day(Typist.Start), Loose, ShortcutModifiers.Ctrl, 0x2E)]);
    }

    [Fact]
    public void Chaque_appli_et_chaque_clavier_ont_leurs_lignes()
    {
        var t = new Typist { Device = 3 }.Type(Prose);
        var stats = new StatsAccumulator(new LocalDayClock(TimeZoneInfo.Utc));
        var analyzer = new Analyzer(stats);
        analyzer.SetFocus(new FocusInfo(Typist.Start - 1000, 1, 0, null, FocusState.NewWindow));
        foreach (var e in t.Events) analyzer.Process(e);

        int from = t.Events.Count;
        analyzer.SetFocus(new FocusInfo(t.Ms, 2, 0, null, FocusState.NewWindow));
        t.Device = 4;
        t.Type(Prose);
        for (int i = from; i < t.Events.Count; i++) analyzer.Process(t.Events[i]);
        analyzer.EndAll();

        int day = Day(Typist.Start);
        foreach (var (app, device) in (ReadOnlySpan<(int, ushort)>)[(1, 3), (2, 4)])
        {
            var dims = new StatsDims(app, SessionKind.Prose, device);
            Assert.Equal(1, stats.Metrics[(day, dims, DayMetric.Sessions)]);
            Assert.Equal(Prose.Length, stats.Metrics[(day, dims, DayMetric.KeyPresses)]);
            Assert.Equal(3, stats.Chars[(day, dims, 'l')]);
        }
        Assert.DoesNotContain(stats.KeyMinutes.Keys, k => k.Dims.App == 0 || k.Dims.Device is not (3 or 4));
    }

    [Fact]
    public void Lignes_de_session_sous_son_clavier_frappes_sous_le_leur()
    {
        var t = new Typist { Device = 3 }.Type("le chat dort sur le ");
        t.Device = 4;
        t.Type("c");
        t.Device = 3;
        var stats = t.Type("anapé du salon depuis ce matin").Analyze();

        int day = Day(Typist.Start);
        StatsDims on3 = InProse with { Device = 3 }, on4 = InProse with { Device = 4 };
        Assert.Single(stats.PendingSessions);
        Assert.Equal(1, stats.Metrics[(day, on3, DayMetric.Sessions)]);
        Assert.Equal(Prose.Length, stats.Chars.Where(kv => kv.Key.Dims == on3).Sum(kv => kv.Value));
        Assert.Equal(1, stats.KeyMinutes.Where(kv => kv.Key.Dims == on4).Sum(kv => kv.Value.Presses));
        Assert.Equal(1, stats.Metrics[(day, on4, DayMetric.KeyPresses)]);
    }

    [Fact]
    public void Touche_qui_suit_une_session_close_par_la_pause_prend_son_propre_clavier()
    {
        var t = new Typist { Device = 3 }.Type(Prose).Wait(6000);
        t.Device = 4;
        var stats = t.Combo(KeyCode.LeftCtrl, 0x2E).Analyze();

        int day = Day(Typist.Start);
        var after = Loose with { Device = 4 };
        Assert.Equal(1, stats.Metrics[(day, InProse with { Device = 3 }, DayMetric.Sessions)]);
        Assert.Equal(1, stats.Shortcuts[(day, after, ShortcutModifiers.Ctrl, 0x2E)]);
        Assert.Equal(2, stats.KeyMinutes.Where(kv => kv.Key.Dims == after).Sum(kv => kv.Value.Presses));
        Assert.DoesNotContain(stats.KeyMinutes.Keys, k => k.Dims.Device == 4 && k.Dims.Kind != SessionKind.None);
    }
}
