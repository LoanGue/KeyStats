using KeyStats.Core.Analysis;
using KeyStats.Core.Input;
using KeyStats.Core.Text;

namespace KeyStats.Core.Tests;

/// <summary>Fautes, effacements et latences de bigramme.</summary>
public sealed partial class AnalyzerTests
{
    [Fact]
    public void Session_chqt_compte_une_faute_q_pour_a_et_un_effacement_collateral()
    {
        var stats = new Typist().Type("le chqt").Backspace(2).Type("at dort sur le canapé du salon depuis ce matin").Analyze();

        var s = Assert.Single(stats.PendingSessions);
        Assert.Equal(SessionKind.Prose, s.Kind);
        Assert.Equal(1, s.Typos);
        Assert.Equal(1, s.Collateral);
        Assert.Equal(1, s.Corrections);
        int day = Day(Typist.Start);
        Assert.Equal(1, stats.ErrorPairs[(day, InProse, 'q', 'a', ErrorType.Substitution)]);
        Assert.Equal(1, stats.Bigrams[(day, InProse, 'h', 'a')].Errors);
        Assert.Equal(1, Metric(stats, DayMetric.Typos));
        Assert.Equal(1, Metric(stats, DayMetric.Substitutions));
        Assert.Equal(2, Metric(stats, DayMetric.Backspaces));
    }

    [Fact]
    public void Faute_tapee_apres_minuit_comptee_dans_le_jour_de_sa_frappe()
    {
        // La session commence avant minuit ; la faute et sa correction viennent après, comme ses caractères.
        long midnight = (Typist.Start / 86_400_000 + 1) * 86_400_000;
        var stats = new Typist(midnight - 3_000).Type("le chat dort sur le chqt").Backspace(2)
            .Type("at du salon depuis ce matin").Analyze();

        var s = Assert.Single(stats.PendingSessions);
        Assert.Equal(Day(midnight - 1), s.Day);
        int after = Day(midnight);
        Assert.Equal(1, stats.ErrorPairs[(after, InProse, 'q', 'a', ErrorType.Substitution)]);
        Assert.Equal(1, stats.Bigrams[(after, InProse, 'h', 'a')].Errors);
        Assert.DoesNotContain(stats.ErrorPairs.Keys, k => k.Day != after);
    }

    [Fact]
    public void Faute_tapee_avant_minuit_et_retapee_apres_reste_dans_le_jour_de_la_touche_fautive()
    {
        long midnight = (Typist.Start / 86_400_000 + 1) * 86_400_000;
        var typist = new Typist(midnight - 3_000).Type("le chqt").Backspace(2);
        Assert.True(typist.Ms < midnight);
        typist.Ms = midnight + 1_000;
        var stats = typist.Type("at du salon depuis ce matin").Analyze();

        int before = Day(midnight - 1);
        Assert.Equal(1, stats.ErrorPairs[(before, InProse, 'q', 'a', ErrorType.Substitution)]);
        Assert.Equal(1, stats.Bigrams[(before, InProse, 'h', 'a')].Errors);
        Assert.DoesNotContain(stats.ErrorPairs.Keys, k => k.Day != before);
    }

    [Fact]
    public void Latence_de_bigramme_au_dela_de_32767_ms_n_est_pas_tronquee()
    {
        // 70 s tronqués en short donneraient 4,5 s, une latence plausible mais fausse.
        var settings = new AnalysisSettings { ActiveGapMs = 100_000, SessionGapMs = 120_000, BigramMaxLatencyMs = 100_000 };
        var stats = new Typist().Type("le chat dort sur le ca").Wait(70_000).Type("napé du salon depuis ce matin").Analyze(settings);

        var an = stats.Bigrams[(Day(Typist.Start), InProse, 'a', 'n')];
        Assert.Equal(1, an.N);
        Assert.Null(an.Latency);
    }

    [Fact]
    public void Retour_arriere_maintenu_est_compte()
    {
        var stats = new Typist().Type("le chat dort sur le canapé xxxxxxx").HoldKey(KeyCode.Backspace, repeats: 6)
            .Type(" du salon depuis ce matin").Analyze();

        Assert.Equal(1, Metric(stats, DayMetric.HeldBackspace));
        Assert.Equal(6, Metric(stats, DayMetric.Repeats));
        Assert.Equal(7, Metric(stats, DayMetric.Backspaces));
        Assert.Equal(6, Metric(stats, DayMetric.BackspaceRepeats));
    }

    [Fact]
    public void Ctrl_retour_arriere_n_est_pas_un_raccourci()
    {
        var stats = new Typist().Type("le chat dort sur le canapé bleu").Combo(KeyCode.LeftCtrl, KeyCode.Backspace)
            .Type("du salon depuis ce matin").Analyze();

        Assert.Empty(stats.Shortcuts);
        Assert.Equal(1, Metric(stats, DayMetric.WordBackspaces));
        Assert.Equal(1, Metric(stats, DayMetric.WordDeletes));
        Assert.Equal(4, Metric(stats, DayMetric.WordBackspaceChars));
    }

    [Fact]
    public void Ctrl_retour_arriere_maintenu_compte_ses_repetitions_a_part()
    {
        var stats = new Typist().Type("le chat dort sur le canapé bleu vert").Down(KeyCode.LeftCtrl)
            .HoldKey(KeyCode.Backspace, repeats: 2).Up(KeyCode.LeftCtrl).Type(" du salon depuis ce matin").Analyze();

        // « vert », « bleu » et « canapé » avec l'espace qui les précède : 4 + 5 + 7 caractères.
        Assert.Equal(3, Metric(stats, DayMetric.WordBackspaces));
        Assert.Equal(2, Metric(stats, DayMetric.WordBackspaceRepeats));
        Assert.Equal(16, Metric(stats, DayMetric.WordBackspaceChars));
        Assert.Equal(0, Metric(stats, DayMetric.WordBackspaceUnknown));
    }

    [Fact]
    public void Ctrl_retour_arriere_sur_un_tampon_inconnu_compte_a_part_sans_caractere()
    {
        var stats = new Typist().Type("le chat dort sur le canapé bleu").Click().Combo(KeyCode.LeftCtrl, KeyCode.Backspace)
            .Type("du salon depuis ce matin").Analyze();

        Assert.Equal(1, Metric(stats, DayMetric.WordBackspaces));
        Assert.Equal(1, Metric(stats, DayMetric.WordBackspaceUnknown));
        Assert.Equal(0, Metric(stats, DayMetric.WordBackspaceChars));
    }
}
