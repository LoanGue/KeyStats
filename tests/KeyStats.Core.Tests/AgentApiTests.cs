using System.Text;
using KeyStats.Core.Web;

namespace KeyStats.Core.Tests;

public sealed class AgentApiTests
{
    private bool _running;
    private int _starts;

    private async Task<string> Post(bool startSucceeds)
    {
        var router = new WebRouter(AppContext.BaseDirectory);
        AgentApi.Register(router, () => _running, () =>
        {
            _starts++;
            _running = startSucceeds;
            return Task.FromResult(startSucceeds);
        });
        var response = await router.HandleAsync("POST", WebRouter.Origin + AgentApi.StartPath, "{}"u8.ToArray());
        Assert.Equal(200, response.Status);
        return Encoding.UTF8.GetString(response.Body);
    }

    [Fact]
    public async Task Agent_arrete_lance_par_la_demande()
    {
        Assert.Equal("""{"outcome":"started","agentRunning":true}""", await Post(startSucceeds: true));
        Assert.Equal(1, _starts);
    }

    [Fact]
    public async Task Agent_qui_tourne_deja_n_est_pas_lance_une_seconde_fois()
    {
        _running = true;
        Assert.Equal("""{"outcome":"running","agentRunning":true}""", await Post(startSucceeds: true));
        Assert.Equal(0, _starts);
    }

    [Fact]
    public async Task Lancement_impossible_signale_sans_agent()
    {
        Assert.Equal("""{"outcome":"failed","agentRunning":false}""", await Post(startSucceeds: false));
    }

    [Fact]
    public async Task Agent_apparu_apres_le_delai_signale_l_echec_et_l_agent_qui_tourne()
    {
        var router = new WebRouter(AppContext.BaseDirectory);
        AgentApi.Register(router, () => _running, () =>
        {
            _running = true;
            return Task.FromResult(false);
        });
        var response = await router.HandleAsync("POST", WebRouter.Origin + AgentApi.StartPath, "{}"u8.ToArray());
        Assert.Equal("""{"outcome":"failed","agentRunning":true}""", Encoding.UTF8.GetString(response.Body));
    }

    [Fact]
    public async Task Lecture_de_la_route_refusee()
    {
        var router = new WebRouter(AppContext.BaseDirectory);
        AgentApi.Register(router, () => false, () => Task.FromResult(true));
        Assert.NotEqual(200, (await router.HandleAsync("GET", WebRouter.Origin + AgentApi.StartPath, [])).Status);
    }
}
