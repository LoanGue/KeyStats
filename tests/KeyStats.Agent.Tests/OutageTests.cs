using KeyStats.Agent.Diagnostics;

namespace KeyStats.Agent.Tests;

public sealed class OutageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("keystats-outage-").FullName;

    private string LogPath => Path.Combine(_folder, "agent.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string[] Events() => File.Exists(LogPath)
        ? File.ReadAllLines(LogPath).Select(l => l[(l.IndexOf(' ') + 1)..]).ToArray()
        : [];

    [Fact]
    public void Premier_echec_seul_puis_retour_avec_le_compte()
    {
        var outage = new Outage(LogPath, "backup-failed", "backup-ok");
        outage.Failed("IOException");
        outage.Failed("IOException");
        outage.Failed("UnauthorizedAccessException");
        outage.Succeeded();
        Assert.Equal(["backup-failed IOException", "backup-ok 3"], Events());
    }

    [Fact]
    public void Succes_sans_panne_n_ecrit_rien()
    {
        var outage = new Outage(LogPath, "backup-failed", "backup-ok");
        outage.Succeeded();
        Assert.Empty(Events());
    }

    [Fact]
    public void Nouvelle_panne_apres_un_retour()
    {
        var outage = new Outage(LogPath, "backup-failed", "backup-ok");
        outage.Failed("IOException");
        outage.Succeeded();
        outage.Failed("SqliteException");
        Assert.Equal(["backup-failed IOException", "backup-ok 1", "backup-failed SqliteException"], Events());
    }
}
