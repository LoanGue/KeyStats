using System.Diagnostics;
using KeyStats.Core.Control;
using KeyStats.Core.Web;

namespace KeyStats.Dashboard;

/// <summary>
/// L'agent de cette base, vu du tableau de bord : relecture des réglages et redémarrage par le tube
/// nommé, puis relance du même <c>KeyStats.Agent.exe</c> que celui qui tournait.
/// </summary>
internal sealed class AgentControl(string dbPath) : IAgentControl
{
    private const string AgentExe = "KeyStats.Agent.exe";
    private static readonly TimeSpan PipeTimeout = TimeSpan.FromSeconds(3);
    // L'agent écrit ce qui est en attente avant de rendre son mutex.
    private static readonly TimeSpan QuitTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(10);
    // Deux enregistrements rapprochés ne croisent pas deux arrêts et deux relances.
    private static readonly SemaphoreSlim Restart = new(1, 1);

    private static readonly int Session = CurrentSession();

    private string PipeName => ControlProtocol.PipeName(Session, dbPath);

    public bool IsRunning
    {
        get
        {
            if (!Mutex.TryOpenExisting(ControlProtocol.MutexName(dbPath), out var mutex)) return false;
            mutex.Dispose();
            return true;
        }
    }

    public async Task<bool> ReloadAsync() =>
        await ControlClient.SendAsync(PipeName, AgentCommand.Reload, PipeTimeout).ConfigureAwait(true) == AgentReply.Ok;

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
            if (!IsRunning || RunningAgentPath() is not { } exe) return AgentRestart.NotStopped;
            if (await ControlClient.SendAsync(PipeName, AgentCommand.Quit, PipeTimeout).ConfigureAwait(true) != AgentReply.Ok)
                return AgentRestart.NotStopped;
            // Quit accepté : l'agent s'arrête, même s'il rend son mutex après le délai, sans être relancé.
            if (!await WaitAsync(running: false, QuitTimeout).ConfigureAwait(true)) return AgentRestart.Stopped;
            return Start(exe) && await WaitAsync(running: true, StartTimeout).ConfigureAwait(true)
                ? AgentRestart.Restarted
                : AgentRestart.Stopped;
        }
        finally
        {
            Restart.Release();
        }
    }

    /// <summary>
    /// Bouton Relancer : lance l'agent de cette base s'il ne tourne pas, avec l'exécutable installé à côté du
    /// tableau de bord ; vrai si un agent tourne ensuite.
    /// </summary>
    public async Task<bool> StartAsync()
    {
        await Restart.WaitAsync().ConfigureAwait(true);
        try
        {
            if (IsRunning) return true;
            return InstalledAgentPath() is { } exe && Start(exe) && await WaitAsync(running: true, StartTimeout).ConfigureAwait(true);
        }
        finally
        {
            Restart.Release();
        }
    }

    /// <summary>
    /// Exécutable de l'agent de cette session dont la ligne de commande désigne cette base, null si aucun
    /// ne la désigne : un agent de développement (<c>--db</c>) à côté de l'agent installé ne fournit pas
    /// son exécutable à l'autre.
    /// </summary>
    private string? RunningAgentPath()
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AgentExe)))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == Session
                        && ProcessArguments.Of(process.Id) is { } arguments
                        && ControlProtocol.RunsOn(arguments, dbPath, DashboardDb.DefaultPath)
                        && process.MainModule?.FileName is { } path && File.Exists(path))
                        return path;
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Processus terminé entre-temps ou inaccessible : au suivant.
                }
            }
        }
        return null;
    }

    /// <summary>Exécutable posé à côté du tableau de bord une fois installé, null s'il n'existe pas.</summary>
    private static string? InstalledAgentPath()
    {
        string installed = Path.Combine(AppContext.BaseDirectory, AgentExe);
        return File.Exists(installed) ? installed : null;
    }

    private static int CurrentSession()
    {
        using var self = Process.GetCurrentProcess();
        return self.SessionId;
    }

    private bool Start(string exe)
    {
        var info = new ProcessStartInfo(exe, ControlProtocol.StartArguments(dbPath, DashboardDb.DefaultPath))
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task<bool> WaitAsync(bool running, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (IsRunning != running)
        {
            if (deadline.Elapsed > timeout) return false;
            await Task.Delay(100).ConfigureAwait(true);
        }
        return true;
    }
}
