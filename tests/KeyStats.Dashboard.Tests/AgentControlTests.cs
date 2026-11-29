using KeyStats.Core.Control;
using KeyStats.Core.Web;

namespace KeyStats.Dashboard.Tests;

public sealed class AgentControlTests
{
    private const string Dev = @"C:\dev\KeyStats.Agent.exe";
    private const string Installed = @"C:\Programs\KeyStats\KeyStats.Agent.exe";

    private static readonly AgentTimings Fast =
        new(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(5));

    /// <summary>Agent factice : quit l'arrête, un lancement réussi le fait tourner.</summary>
    private sealed class FakeAgent : IAgentProcess
    {
        public bool IsRunning { get; set; } = true;
        public string? Running { get; set; } = Dev;
        public string? Installed { get; set; } = AgentControlTests.Installed;
        public AgentReply? QuitReply { get; set; } = AgentReply.Ok;
        public bool StopsOnQuit { get; set; } = true;
        public bool StartWorks { get; set; } = true;
        public List<string> Started { get; } = [];

        public Task<AgentReply?> SendAsync(AgentCommand command)
        {
            if (command == AgentCommand.Quit && QuitReply == AgentReply.Ok && StopsOnQuit) IsRunning = false;
            return Task.FromResult(command == AgentCommand.Quit ? QuitReply : AgentReply.Ok);
        }

        public string? RunningAgentPath() => IsRunning ? Running : null;

        public string? InstalledAgentPath() => Installed;

        public bool Start(string exe)
        {
            Started.Add(exe);
            if (StartWorks) IsRunning = true;
            return StartWorks;
        }
    }

    [Fact]
    public async Task Agent_arrete_puis_relance_avec_son_executable()
    {
        var fake = new FakeAgent();
        Assert.Equal(AgentRestart.Restarted, await new AgentControl(fake, Fast).RestartAsync());
        Assert.Equal([Dev], fake.Started);
    }

    [Fact]
    public async Task Agent_absent_ou_introuvable_n_est_pas_arrete()
    {
        Assert.Equal(AgentRestart.NotStopped, await new AgentControl(new FakeAgent { IsRunning = false }, Fast).RestartAsync());
        var unknown = new FakeAgent { Running = null };
        Assert.Equal(AgentRestart.NotStopped, await new AgentControl(unknown, Fast).RestartAsync());
        Assert.True(unknown.IsRunning);
    }

    [Fact]
    public async Task Quit_refuse_ou_sans_reponse_n_arrete_rien()
    {
        foreach (AgentReply? reply in (AgentReply?[])[null, AgentReply.Failed])
        {
            var fake = new FakeAgent { QuitReply = reply };
            Assert.Equal(AgentRestart.NotStopped, await new AgentControl(fake, Fast).RestartAsync());
            Assert.Empty(fake.Started);
        }
    }

    [Fact]
    public async Task Mutex_garde_apres_le_delai_arrete_sans_relancer()
    {
        var fake = new FakeAgent { StopsOnQuit = false };
        Assert.Equal(AgentRestart.Stopped, await new AgentControl(fake, Fast).RestartAsync());
        Assert.Empty(fake.Started);
    }

    [Fact]
    public async Task Relance_refusee_laisse_l_agent_arrete()
    {
        var fake = new FakeAgent { StartWorks = false };
        Assert.Equal(AgentRestart.Stopped, await new AgentControl(fake, Fast).RestartAsync());
        Assert.False(fake.IsRunning);
    }

    [Fact]
    public async Task Relancer_sans_redemarrage_prend_l_executable_installe()
    {
        var fake = new FakeAgent { IsRunning = false };
        Assert.True(await new AgentControl(fake, Fast).StartAsync());
        Assert.Equal([Installed], fake.Started);
    }
}
