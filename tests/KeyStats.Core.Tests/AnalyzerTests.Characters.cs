using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Text;

namespace KeyStats.Core.Tests;

/// <summary>Touches mortes, codes Alt, chiffres, verrous et comptage par touche.</summary>
public sealed partial class AnalyzerTests
{
    [Fact]
    public void Accent_circonflexe_puis_e_donne_e_circonflexe()
    {
        var stats = new Typist().Type("fête").Analyze();

        Assert.Equal(1, CharCount(stats, 'ê'));
        Assert.Equal(0, CharCount(stats, '^'));
        Assert.Equal(4, Metric(stats, DayMetric.CharsTyped));
    }

    [Fact]
    public void Trema_par_touche_morte_avec_maj()
    {
        var stats = new Typist().Type("Noël").Analyze();
        Assert.Equal(1, CharCount(stats, 'ë'));
    }

    [Fact]
    public void Touche_morte_sans_composition_sort_l_accent_puis_la_lettre()
    {
        // ^ puis x : Windows écrit « ^x ».
        var stats = new Typist().Key(0x1A).Key(0x2D).Analyze();

        Assert.Equal(1, CharCount(stats, '^'));
        Assert.Equal(1, CharCount(stats, 'x'));
    }

    [Fact]
    public void Alt_0156_donne_oe()
    {
        var stats = new Typist().AltCode("0156").Analyze();

        Assert.Equal(1, CharCount(stats, 'œ'));
        Assert.Empty(stats.Shortcuts);
    }

    [Fact]
    public void Alt_144_donne_E_accent_aigu_en_page_OEM()
    {
        var stats = new Typist().AltCode("144").Analyze();
        Assert.Equal(1, CharCount(stats, 'É'));
    }

    [Fact]
    public void Pave_numerique_avec_verr_num_donne_des_chiffres()
    {
        var stats = new Typist().Reset(LockKeys.NumLock).Key(KeyCode.Num1).Key(KeyCode.Num2).Analyze();
        Assert.Equal(1, CharCount(stats, '1'));
        Assert.Equal(1, CharCount(stats, '2'));
    }

    [Fact]
    public void Chiffres_comptes_selon_la_rangee_du_haut_ou_le_pave()
    {
        var stats = new Typist().Reset(LockKeys.NumLock).Type("112").Key(KeyCode.Num1).Key(KeyCode.Num0)
            .AltCode("0156").Analyze();

        Assert.Equal(2, Metric(stats, DayMetric.TopRowDigit0 + 1));
        Assert.Equal(1, Metric(stats, DayMetric.TopRowDigit0 + 2));
        Assert.Equal(1, Metric(stats, DayMetric.NumpadDigit0 + 1));
        Assert.Equal(1, Metric(stats, DayMetric.NumpadDigit0));
        // Les chiffres d'un code Alt ne sont pas tapés : ils composent un autre caractère.
        Assert.Equal(5, Enumerable.Range(0, 10).Sum(d =>
            Metric(stats, DayMetric.TopRowDigit0 + d) + Metric(stats, DayMetric.NumpadDigit0 + d)));
    }

    [Fact]
    public void Verr_num_presse_dans_une_appli_exclue_reste_suivi()
    {
        var t = new Typist().Reset(LockKeys.None).Key(KeyCode.NumLock);
        var stats = new StatsAccumulator(new LocalDayClock(TimeZoneInfo.Utc));
        var analyzer = new Analyzer(stats);
        analyzer.SetFocus(new FocusInfo(Typist.Start - 1000, 1, 0, null, FocusState.NewWindow | FocusState.Excluded));
        foreach (var e in t.Events) analyzer.Process(e);

        int from = t.Events.Count;
        analyzer.SetFocus(new FocusInfo(t.Ms, 2, 0, null, FocusState.NewWindow));
        t.Key(KeyCode.Num1).Key(KeyCode.Num2);
        for (int i = from; i < t.Events.Count; i++) analyzer.Process(t.Events[i]);
        analyzer.EndAll();

        Assert.Equal(2, Metric(stats, DayMetric.CharPresses));
    }

    [Fact]
    public void Tab_et_touches_du_pave_sont_comptees_par_touche()
    {
        var stats = new Typist().Key(KeyCode.Tab).Key(KeyCode.Tab).Key(KeyCode.NumEnter).Analyze();

        Assert.Equal(2, stats.KeyMinutes.Where(kv => kv.Key.Key == KeyCode.Tab).Sum(kv => kv.Value.Presses));
        Assert.Equal(1, stats.KeyMinutes.Where(kv => kv.Key.Key == KeyCode.NumEnter).Sum(kv => kv.Value.Presses));
    }

    [Fact]
    public void Touches_chevauchees_sont_comptees()
    {
        // Step plus court que la durée d'appui : chaque touche est enfoncée avant que la précédente soit relâchée.
        var stats = new Typist { Step = 60, HoldMs = 90 }.Type("azerty").Analyze();
        Assert.Equal(5, Metric(stats, DayMetric.Overlaps));
    }
}
