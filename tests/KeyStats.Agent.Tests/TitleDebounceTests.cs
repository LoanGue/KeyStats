using KeyStats.Agent.Capture;
using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;

namespace KeyStats.Agent.Tests;

public class TitleDebounceTests
{
    private static FocusChange Change(long ms, string title, FocusState flags = FocusState.None) =>
        new() { Ms = ms, Exe = "app.exe", Title = title, Flags = flags };

    [Fact]
    public void Nouvelle_fenetre_publiee_aussitot()
    {
        var d = new TitleDebounce();
        Assert.NotNull(d.Offer(Change(0, "a", FocusState.NewWindow), 0));
        Assert.False(d.Holding);
    }

    [Fact]
    public void Titre_reecrit_en_continu_ne_laisse_que_le_dernier_stable()
    {
        var d = new TitleDebounce();
        _ = d.Offer(Change(0, "t0", FocusState.NewWindow), 0);
        int published = 0;
        for (long ms = 250; ms <= 10_000; ms += 250)
        {
            if (d.Offer(Change(ms, $"t{ms}"), ms) is not null) published++;
            if (d.Due(ms) is not null) published++;
        }
        Assert.Equal(0, published);
        Assert.Null(d.Due(10_000 + TitleDebounce.StableMs - 1));
        var stable = d.Due(10_000 + TitleDebounce.StableMs);
        Assert.NotNull(stable);
        Assert.Equal("t10000", stable.Title);
        Assert.Equal(10_000 + TitleDebounce.StableMs, stable.Ms);
        Assert.False(d.Holding);
    }

    [Fact]
    public void Changement_de_fenetre_ecarte_le_titre_retenu()
    {
        var d = new TitleDebounce();
        _ = d.Offer(Change(0, "a", FocusState.NewWindow), 0);
        Assert.Null(d.Offer(Change(100, "a2"), 100));
        Assert.NotNull(d.Offer(Change(200, "b", FocusState.NewWindow), 200));
        Assert.Null(d.Due(10_000));
    }

    [Theory]
    [InlineData(FocusState.Excluded)]
    [InlineData(FocusState.Elevated)]
    public void Changement_de_drapeaux_publie_aussitot(FocusState flag)
    {
        var d = new TitleDebounce();
        _ = d.Offer(Change(0, "a", FocusState.NewWindow), 0);
        Assert.Null(d.Offer(Change(100, "a2"), 100));
        var change = d.Offer(Change(200, "a2", flag), 200);
        Assert.NotNull(change);
        Assert.False(d.Holding);
        // Revenir aux drapeaux d'avant est aussi un changement de drapeaux.
        Assert.NotNull(d.Offer(Change(300, "a2"), 300));
    }

    [Fact]
    public void Retour_au_titre_publie_ecarte()
    {
        var d = new TitleDebounce();
        Assert.NotNull(d.Offer(Change(0, "A", FocusState.NewWindow), 0));
        Assert.Null(d.Offer(Change(100, "B"), 100));
        Assert.Null(d.Offer(Change(200, "A"), 200));
        Assert.Null(d.Due(200 + TitleDebounce.StableMs));
        Assert.False(d.Holding);
    }
}
