using KeyStats.Agent.Capture;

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

    [Fact]
    [Trait("Category", "integration")]
    public void Recherche_trouve_une_fenetre_d_un_autre_processus()
    {
        // Sans parent, EnumChildWindows parcourt les fenêtres de premier niveau du bureau, dont celles
        // d'autres processus (explorateur, barre des tâches) dans une session ouverte.
        uint self = (uint)Environment.ProcessId;
        uint found = HostedApp.Find(0, self);
        Assert.NotEqual(0u, found);
        Assert.NotEqual(self, found);
    }
}
