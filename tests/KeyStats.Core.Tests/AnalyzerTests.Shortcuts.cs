using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Text;

namespace KeyStats.Core.Tests;

/// <summary>Raccourcis, modificateurs et relâchements perdus.</summary>
public sealed partial class AnalyzerTests
{
    [Fact]
    public void AltGr_a_donne_arobase_et_pas_un_raccourci()
    {
        var stats = new Typist().Type("@").Analyze();

        Assert.Empty(stats.Shortcuts);
        Assert.Equal(1, CharCount(stats, '@'));
        // Le faux Ctrl gauche que Windows ajoute à AltGr n'est pas compté comme une touche.
        Assert.DoesNotContain(stats.KeyMinutes.Keys, k => k.Key == KeyCode.LeftCtrl);
        Assert.Contains(stats.KeyMinutes.Keys, k => k.Key == KeyCode.RightAlt);
    }

    [Fact]
    public void Ctrl_C_est_un_raccourci()
    {
        var stats = new Typist().Combo(KeyCode.LeftCtrl, 0x2E).Analyze();

        Assert.Equal(1, stats.Shortcuts[(Day(Typist.Start), Loose, ShortcutModifiers.Ctrl, 0x2E)]);
        Assert.Equal(0, CharCount(stats, 'c'));
        Assert.Contains(stats.KeyMinutes.Keys, k => k.Key == KeyCode.LeftCtrl);
    }

    [Fact]
    public void Ctrl_Maj_T_garde_tous_ses_modificateurs()
    {
        var stats = new Typist().Combo(KeyCode.LeftCtrl, KeyCode.LeftShift, 0x14).Analyze();

        var key = Assert.Single(stats.Shortcuts.Keys);
        Assert.Equal(ShortcutModifiers.Ctrl | ShortcutModifiers.Shift, key.Mods);
        Assert.Equal(0x14, key.Key);
    }

    [Fact]
    public void Majuscules_et_chiffres_de_la_rangee_du_haut_ne_sont_pas_des_raccourcis()
    {
        var stats = new Typist().Type("Paris 2026").Analyze();

        Assert.Empty(stats.Shortcuts);
        Assert.Equal(1, CharCount(stats, 'P'));
        Assert.Equal(2, CharCount(stats, '2'));
    }

    [Fact]
    public void Relachement_de_Win_perdu_puis_remise_a_zero_pas_de_faux_raccourcis()
    {
        var stats = new Typist().Down(KeyCode.LeftWin).Reset().Type("ceci est du texte").Analyze();

        Assert.Empty(stats.Shortcuts);
        Assert.Equal(2, CharCount(stats, 'c'));
    }

    [Fact]
    public void Sans_remise_a_zero_Win_reste_enfonce()
    {
        var stats = new Typist().Down(KeyCode.LeftWin).Type("cv").Analyze();
        Assert.Equal(2, Metric(stats, DayMetric.Shortcuts));
    }

    [Fact]
    public void Relachement_force_de_Ctrl_n_est_pas_un_raccourci_ensuite()
    {
        var stats = new Typist().Down(KeyCode.RightCtrl).ForcedUp(KeyCode.RightCtrl).Type("cv").Analyze();

        Assert.Empty(stats.Shortcuts);
        Assert.Equal(1, CharCount(stats, 'v'));
    }

    [Fact]
    public void Win_seul_ouvre_le_menu_demarrer()
    {
        var stats = new Typist().Key(KeyCode.LeftWin).Analyze();
        Assert.Equal(1, stats.Shortcuts[(Day(Typist.Start), Loose, ShortcutModifiers.Win, KeyCode.LeftWin)]);
    }
}
