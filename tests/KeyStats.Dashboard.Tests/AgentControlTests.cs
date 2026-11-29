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
        /// <summary>Exécutable que le système refuse de lancer (supprimé entre-temps).</summary>
        public string? Rejects { get; set; }
        /// <summary>Exécutable qui se lance mais s'arrête sans prendre le mutex.</summary>
        public string? Dies { get; set; }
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
            bool works = StartWorks && exe != Rejects;
            if (works && exe != Dies) IsRunning = true;
            return works;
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

    [Fact]
    public async Task Relancer_apres_un_echec_reprend_l_executable_arrete()
    {
        var fake = new FakeAgent { StartWorks = false };
        var control = new AgentControl(fake, Fast);
        Assert.Equal(AgentRestart.Stopped, await control.RestartAsync());
        fake.StartWorks = true;
        fake.Installed = null;
        Assert.True(await control.StartAsync());
        Assert.Equal([Dev, Dev], fake.Started);
    }

    [Fact]
    public async Task Executable_arrete_disparu_repli_sur_l_installe()
    {
        var fake = new FakeAgent { StartWorks = false };
        var control = new AgentControl(fake, Fast);
        Assert.Equal(AgentRestart.Stopped, await control.RestartAsync());
        fake.Started.Clear();
        fake.StartWorks = true;
        fake.Rejects = Dev;
        Assert.True(await control.StartAsync());
        Assert.Equal([Dev, Installed], fake.Started);
    }

    [Fact]
    public async Task Executable_arrete_qui_ne_prend_pas_la_base_repli_sur_l_installe()
    {
        var fake = new FakeAgent { StartWorks = false };
        var control = new AgentControl(fake, Fast);
        Assert.Equal(AgentRestart.Stopped, await control.RestartAsync());
        fake.Started.Clear();
        fake.StartWorks = true;
        fake.Dies = Dev;
        Assert.True(await control.StartAsync());
        Assert.Equal([Dev, Installed], fake.Started);
    }
}
