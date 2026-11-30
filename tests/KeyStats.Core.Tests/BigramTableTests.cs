using KeyStats.Core.Analysis;
using KeyStats.Core.Stats;
using KeyStats.Core.Storage;

namespace KeyStats.Core.Tests;

public sealed class BigramTableTests : IDisposable
{
    private static readonly LogScale s_lat = LogScale.BigramLatency;
    private readonly TempDb _temp = new();

    public BigramTableTests()
    {
        // 180 délais mesurés, dont 100 dans la case 10 : la médiane est le milieu de cette case.
        Add('q', 'u', 100, 0, (10, 100));
        // 30 passages, dont 20 mesurés : 10 dans la case 12 et 10 dans la case 20.
        Add('m', 'o', 30, 1, (12, 10), (20, 10));
        Add('c', 'd', 40, 0, (14, 40));
        Add('a', 'b', 20, 10, (11, 20));
    }

    private void Add(char a, char b, int n, int errors, params (int Bucket, int N)[] latency) =>
        AddOn(20261126, a, b, n, errors, latency);

    private void AddOn(int day, char a, char b, int n, int errors, params (int Bucket, int N)[] latency)
    {
        var counts = new int[LogScale.Buckets];
        foreach (var (bucket, k) in latency) counts[bucket] = k;
        string blob = Convert.ToHexString(HistogramCodec.Encode(counts));
        _temp.Db.Exec($"INSERT INTO day_bigram(day, a, b, n, errors, lat) VALUES ({day}, {(int)a}, {(int)b}, {n}, {errors}, X'{blob}')");
    }

    private BigramTable Read() => BigramTable.Read(_temp.Db, DayScope.Of(new DayRange(20261121, 20261127)));

    [Fact]
    public void Gain_lu_dans_les_seuls_delais_mesures()
    {
        // 20 délais mesurés : la médiane tombe au haut de la case 12, le premier quartile en son milieu, remonté d'un quart de case.
        var mo = Read().Ranked(10, 20).Single(b => b.A + b.B == "mo");
        Assert.Equal(s_lat.UpperBound(12), mo.MedianMs, 6);
        Assert.Equal(Math.Sqrt(s_lat.Middle(12) * s_lat.UpperBound(12)), mo.FastMs, 6);
        Assert.Equal(30 * (mo.MedianMs - mo.FastMs), mo.GainMs, 6);
        Assert.Equal(1.0 / 31, mo.ErrorRate, 6);
    }

    [Fact]
    public void Union_des_trois_classements_sans_doublon()
    {
        // Gain : « mo » seul, les autres tiennent dans une case ; lenteur : « cd » puis « mo » ; taux de faute : « ab » (10 sur 30)
        // puis « mo ». Les gains nuls suivent dans l'ordre ordinal.
        var ranked = Read().Ranked(10, 2);
        Assert.Equal(["mo", "ab", "cd"], ranked.Select(b => b.A + b.B));
        Assert.Equal(10.0 / 30, ranked[1].ErrorRate, 6);
    }

    [Fact]
    public void Bigramme_regulier_et_lent_sous_un_frequent_irregulier()
    {
        // « zy » est toujours lent (case 25) mais régulier ; « es », fréquent, va de la case 8 à la case 16.
        AddOn(20261201, 'z', 'y', 20, 0, (25, 20));
        AddOn(20261201, 'e', 's', 180, 0, (8, 20), (9, 20), (10, 20), (11, 20), (12, 20), (13, 20), (14, 20), (15, 20), (16, 20));
        // « le », rapide, fréquent et régulier, n'entre au tableau que par sa faute.
        AddOn(20261201, 'l', 'e', 500, 1, (0, 500)); // case ouverte, plus large que les autres
        var ranked = BigramTable.Read(_temp.Db, DayScope.Of(new DayRange(20261201, 20261201))).Ranked(10, 20);
        Assert.Equal(["es", "le", "zy"], ranked.Select(b => b.A + b.B));
        // Réguliers, « le » et « zy » n'ont rien à gagner, malgré leur fréquence ou leur lenteur.
        Assert.True(ranked[0].GainMs > 0);
        Assert.Equal((0.0, 0.0), (ranked[1].GainMs, ranked[2].GainMs));
        // La lenteur anormale ne dépend pas de la fréquence : « zy » y passe en tête.
        Assert.Equal("zy", ranked.MaxBy(b => b.Slowness) is { } top ? top.A + top.B : null);
    }

    [Fact]
    public void Egalites_departagees_par_ordre_ordinal()
    {
        // Un jour plus tard, donc lus après leurs égaux : sans départage, l'ordre de lecture l'emporterait.
        AddOn(20261127, 'b', 'd', 40, 0, (14, 40));
        AddOn(20261127, 'c', 'a', 40, 0, (14, 40));
        AddOn(20261127, 'a', 'a', 20, 10, (11, 20));
        var table = Read();
        Assert.Equal(["mo", "aa", "ab", "bd", "ca", "cd"], table.Ranked(10, 20).Select(b => b.A + b.B));
        // Un seul bigramme par classement : « mo » au gain, « bd » à la lenteur devant ses égaux, et « aa » passe devant « ab », à taux et nombre égaux.
        Assert.Equal(["mo", "aa", "bd"], table.Ranked(10, 1).Select(b => b.A + b.B));
    }

    [Fact]
    public void Meme_doigt_et_alternance_selon_le_doigte_standard()
    {
        // « qu » change de main ; « cd » reste au majeur gauche ; « mo » et « ab » restent sur une main, à deux doigts.
        Assert.Equal(new RhythmFlow(190, 40, 100), Read().Flow());
    }

    public void Dispose() => _temp.Dispose();
}
