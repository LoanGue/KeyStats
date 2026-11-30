using KeyStats.Core.Analysis;

namespace KeyStats.Core.Tests;

public sealed class LogScaleTests
{
    private static readonly LogScale s_scale = LogScale.IntervalRatio;

    [Fact]
    public void Quartiles_dans_des_cases_differentes_de_la_mediane()
    {
        // 100 valeurs : 30 dans la case a, 30 dans b, 40 dans c ; Q25 tombe dans a, la médiane dans b, Q75 dans c.
        int a = s_scale.Bucket(0.5), b = s_scale.Bucket(1), c = s_scale.Bucket(2);
        var counts = new int[LogScale.Buckets];
        counts[a] = 30;
        counts[b] = 30;
        counts[c] = 40;

        Assert.Equal(s_scale.Middle(a), s_scale.Quantile(counts, 0.25));
        Assert.Equal(s_scale.Middle(b), s_scale.Median(counts));
        Assert.Equal(s_scale.Middle(c), s_scale.Quantile(counts, 0.75));
        // Q60 est la dernière valeur de b, Q61 la première de c.
        Assert.Equal((s_scale.Middle(b), s_scale.Middle(c)), (s_scale.Quantile(counts, 0.6), s_scale.Quantile(counts, 0.61)));
    }

    [Fact]
    public void Quantile_d_un_histogramme_vide_est_NaN() =>
        Assert.True(double.IsNaN(s_scale.Quantile(new int[LogScale.Buckets], 0.5)));

    [Fact]
    public void Quantile_interpole_dans_sa_case_sur_l_echelle_logarithmique()
    {
        // 40 valeurs dans a puis 40 dans b : Q25 au milieu de a, la médiane au haut de a, Q75 au milieu de b.
        int a = s_scale.Bucket(0.5), b = s_scale.Bucket(1);
        var counts = new int[LogScale.Buckets];
        counts[a] = 40;
        counts[b] = 40;

        Assert.Equal(s_scale.Middle(a), s_scale.InterpolatedQuantile(counts, 0.25), 9);
        Assert.Equal(s_scale.UpperBound(a), s_scale.InterpolatedQuantile(counts, 0.5), 9);
        Assert.Equal(s_scale.Middle(b), s_scale.InterpolatedQuantile(counts, 0.75), 9);
        Assert.True(double.IsNaN(s_scale.InterpolatedQuantile(new int[LogScale.Buckets], 0.5)));
    }
}
