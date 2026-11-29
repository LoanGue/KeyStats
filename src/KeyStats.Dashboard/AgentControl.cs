using System.Diagnostics;
using KeyStats.Core.Control;
using KeyStats.Core.Web;

namespace KeyStats.Dashboard;

/// <param name="Quit">L'agent écrit ce qui est en attente avant de rendre son mutex.</param>
/// <param name="Poll">Intervalle entre deux lectures du mutex.</param>
internal sealed record AgentTimings(TimeSpan Quit, TimeSpan Start, TimeSpan Poll)
{
    public static readonly AgentTimings Default =
        new(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(100));
}

/// <summary>
/// L'agent de cette base, vu du tableau de bord : relecture des réglages et redémarrage par le tube
/// nommé, puis relance du même <c>KeyStats.Agent.exe</c> que celui qui tournait.
/// </summary>
internal sealed class AgentControl(IAgentProcess agent, AgentTimings timings) : IAgentControl
{
    // Deux enregistrements rapprochés ne croisent pas deux arrêts et deux relances.
    private static readonly SemaphoreSlim Restart = new(1, 1);

    // Exécutable de l'agent qu'un redémarrage a arrêté sans le relancer, repris par le bouton Relancer.
    private string? _stopped;

    public AgentControl(string dbPath) : this(new AgentProcess(dbPath), AgentTimings.Default)
    {
    }

    public bool IsRunning => agent.IsRunning;

    public async Task<bool> ReloadAsync() =>
        await agent.SendAsync(AgentCommand.Reload).ConfigureAwait(true) == AgentReply.Ok;

    /// <summary>
    /// Un agent arrêté par l'utilisateur reste arrêté : seul un agent qui tourne est relancé. Son exécutable
    /// est celui du processus qui tient cette base, trouvé avant l'arrêt ; sans lui, rien n'est arrêté et
    /// les seuils attendent le prochain démarrage. Arrêté mais pas relancé à temps : <see cref="AgentRestart.Stopped"/>.
    /// </summary>
    public async Task<AgentRestart> RestartAsync()
    {
        await Restart.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!agent.IsRunning || agent.RunningAgentPath() is not { } exe) return AgentRestart.NotStopped;
            if (await agent.SendAsync(AgentCommand.Quit).ConfigureAwait(true) != AgentReply.Ok)
                return AgentRestart.NotStopped;
            // Quit accepté : l'agent s'arrête, même s'il rend son mutex après le délai, sans être relancé.
            bool restarted = await WaitAsync(running: false, timings.Quit).ConfigureAwait(true)
                && agent.Start(exe) && await WaitAsync(running: true, timings.Start).ConfigureAwait(true);
            _stopped = restarted ? null : exe;
            return restarted ? AgentRestart.Restarted : AgentRestart.Stopped;
        }
        finally
        {
            Restart.Release();
        }
    }

    /// <summary>
    /// Bouton Relancer : lance l'agent de cette base s'il ne tourne pas, avec l'exécutable de l'agent qu'un
    /// redémarrage a arrêté, puis, s'il ne se lance pas ou ne prend pas la base à temps, celui installé à côté
    /// du tableau de bord ; vrai si un agent tourne ensuite.
    /// </summary>
    public async Task<bool> StartAsync()
    {
        await Restart.WaitAsync().ConfigureAwait(true);
        try
        {
            // Un agent relancé hors du tableau de bord remplace celui qui avait été arrêté.
            if (agent.IsRunning)
            {
                _stopped = null;
                return true;
            }
            string? installed = agent.InstalledAgentPath();
            foreach (string? exe in (string?[])[_stopped, installed == _stopped ? null : installed])
            {
                if (exe is null || !agent.Start(exe) || !await WaitAsync(running: true, timings.Start).ConfigureAwait(true))
                    continue;
                _stopped = null;
                return true;
            }
            return false;
        }
        finally
        {
            Restart.Release();
        }
    }

    private async Task<bool> WaitAsync(bool running, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (agent.IsRunning != running)
        {
            if (deadline.Elapsed > timeout) return false;
            await Task.Delay(timings.Poll).ConfigureAwait(true);
        }
        return true;
    }
}
