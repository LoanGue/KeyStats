using KeyStats.Agent.Capture;
using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;

namespace KeyStats.Agent.Tests;

public class HostedAppTests
{
    [Theory]
    [InlineData("ApplicationFrameHost.exe", true)]
    [InlineData("applicationframehost.EXE", true)]
    [InlineData("notepad.exe", false)]
    [InlineData("", false)]
    public void Cadre_du_Store_reconnu_sans_casse(string exe, bool expected) =>
        Assert.Equal(expected, HostedApp.IsFrameHost(exe));

    [Theory]
    [InlineData(10u, 20u, true)]
    [InlineData(10u, 10u, false)]
    [InlineData(10u, 0u, false)]
    public void Seul_un_enfant_d_un_autre_processus_est_l_appli_hebergee(uint frame, uint child, bool expected) =>
        Assert.Equal(expected, HostedApp.IsHosted(frame, child));

    [Theory]
    [InlineData("ApplicationFrameHost.exe", "")]
    [InlineData("notepad.exe", "notepad.exe")]
    public void Cadre_juge_inconnu_tant_que_l_appli_n_est_pas_trouvee(string exe, string expected) =>
        Assert.Equal(expected, HostedApp.Judged(exe));

    [Fact]
    public void Cadre_sans_appli_trouvee_exclu_meme_sans_liste()
    {
        var tracker = new FocusTracker(new ExclusionList([]));
        var change = tracker.Observe(new ForegroundWindow(0, 1, 10, HostedApp.Judged(HostedApp.FrameHost), "Titre", false));
        Assert.NotNull(change);
        Assert.True(change.Flags.HasFlag(FocusState.Excluded));
        Assert.Null(change.Title);
    }

    [Fact]
    [Trait("Category", "integration")]
    public void Enumeration_sans_parent_trouve_une_fenetre_d_un_autre_processus()
    {
        // Prouve seulement l'appel et le rappel natifs : sans parent, EnumChildWindows parcourt les fenêtres
        // de premier niveau du bureau (explorateur, barre des tâches), pas les enfants d'un cadre du Store.
        uint self = (uint)Environment.ProcessId;
        uint found = HostedApp.Find(0, self);
        Assert.NotEqual(0u, found);
        Assert.NotEqual(self, found);
    }
}
