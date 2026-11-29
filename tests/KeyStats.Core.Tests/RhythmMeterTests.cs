using KeyStats.Core.Analysis;

namespace KeyStats.Core.Tests;

public sealed class RhythmMeterTests
{
    // 30 intervalles entre deux lettres d'un même mot, 10 débuts de mot.
    private const string Prose = "le chat dort sur le canapé du salon depuis ce matin";

    private static long Metric(StatsAccumulator stats, DayMetric metric) =>
        stats.Metrics.Where(kv => kv.Key.Metric == metric).Sum(kv => kv.Value);

    private static int[] Ratios(StatsAccumulator stats) =>
        Assert.Single(stats.Histograms, kv => kv.Key.Kind == HistogramKind.IntervalRatio).Value;

    [Fact]
    public void Rythme_regulier_sans_accroc_ni_hesitation()
    {
        var stats = new Typist().Type(Prose).Analyze();

        Assert.Equal(30, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
        Assert.Equal(10, Metric(stats, DayMetric.RhythmWordStarts));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmWordStartHesitations));
        Assert.Equal(30, Ratios(stats)[LogScale.IntervalRatio.Bucket(1)]);
    }

    [Fact]
    public void Session_de_code_pas_de_mesure_du_rythme()
    {
        var stats = new Typist().Type("if (counter == maximum) { result = compute(value) + offset; } else { return previous; }").Analyze();

        Assert.Equal(SessionKind.Code, Assert.Single(stats.PendingSessions).Kind);
        Assert.Equal(0, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmWordStarts));
        Assert.DoesNotContain(stats.Histograms, kv => kv.Key.Kind == HistogramKind.IntervalRatio);
    }

    [Fact]
    public void Lettre_composee_avec_une_touche_morte_hors_des_intervalles()
    {
        // 25 intervalles dans les mots, dont 3 qui finissent sur ê (touche morte puis e) : deux appuis pour une lettre.
        var stats = new Typist().Type("la fête du chat dort même sur la tête du salon").Analyze();

        Assert.Equal(SessionKind.Prose, Assert.Single(stats.PendingSessions).Kind);
        Assert.Equal(22, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(22, Ratios(stats)[LogScale.IntervalRatio.Bucket(1)]);
    }

    [Fact]
    public void Mot_qui_commence_par_une_lettre_composee_hors_des_debuts_de_mot()
    {
        // L'écart entre l'espace et le ê d'« être » couvre la touche morte et le e : pas de début de mot mesuré.
        const string Debut = "le chat va ", Fin = " sur la table de la cuisine ce soir avant le repas";
        var compose = new Typist().Type(Debut + "être" + Fin).Analyze();
        var simple = new Typist().Type(Debut + "etre" + Fin).Analyze();

        Assert.Equal(Metric(simple, DayMetric.RhythmWordStarts) - 1, Metric(compose, DayMetric.RhythmWordStarts));
    }

    [Fact]
    public void Arret_au_milieu_d_un_mot_est_un_accroc()
    {
        var stats = new Typist().Type("le chat dort sur le ca").Wait(1200).Type("napé du salon depuis ce matin").Analyze();

        Assert.Equal(1, Metric(stats, DayMetric.RhythmHitches));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmWordStartHesitations));
        Assert.Equal(1, Ratios(stats)[LogScale.IntervalRatio.Bucket(1500 / 300.0)]);
    }

    [Fact]
    public void Arret_avant_un_mot_est_une_hesitation_pas_un_accroc()
    {
        var stats = new Typist().Type("le chat dort ").Wait(1200).Type("sur le canapé du salon depuis ce matin").Analyze();

        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
        Assert.Equal(1, Metric(stats, DayMetric.RhythmWordStartHesitations));
    }

    [Fact]
    public void Ecart_de_plus_de_2_s_est_une_pause_pas_un_accroc()
    {
        var stats = new Typist().Type("le chat dort sur le ca").Wait(2500).Type("napé du salon depuis ce matin").Analyze();

        Assert.Equal(29, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
    }

    [Fact]
    public void Ecart_au_dela_de_32767_ms_reste_une_pause_avec_un_temps_actif_long()
    {
        // Un écart de 70,3 s tronqué en short donnerait 4,8 s : il serait compté comme un accroc.
        var settings = new AnalysisSettings { ActiveGapMs = 100_000, SessionGapMs = 120_000 };
        var stats = new Typist().Type("le chat dort sur le ca").Wait(70_000).Type("napé du salon depuis ce matin").Analyze(settings);

        Assert.Equal(29, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
    }

    [Fact]
    public void Longue_session_agrandit_le_tampon()
    {
        var stats = new Typist().Type(string.Join(' ', Enumerable.Repeat(Prose, 10))).Analyze();

        Assert.Equal(300, Metric(stats, DayMetric.RhythmIntervals));
        Assert.Equal(109, Metric(stats, DayMetric.RhythmWordStarts));
        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
    }

    [Fact]
    public void Seuil_minimal_de_400_ms_en_frappe_rapide()
    {
        // À 100 ms par touche, 3 fois la médiane ferait 300 ms : un écart de 350 ms n'est pas un accroc.
        var stats = new Typist { Step = 100 }.Type("le chat dort sur le ca").Wait(250).Type("napé du salon depuis ce matin").Analyze();

        Assert.Equal(0, Metric(stats, DayMetric.RhythmHitches));
    }

    [Fact]
    public void Session_trop_courte_pour_une_mediane_ne_compte_rien()
    {
        var stats = new Typist().Type("le chat dort sur le tapis rouge").Analyze();

        Assert.Single(stats.PendingSessions);
        Assert.Equal(0, Metric(stats, DayMetric.RhythmIntervals));
        Assert.DoesNotContain(stats.Histograms, kv => kv.Key.Kind == HistogramKind.IntervalRatio);
    }
}
