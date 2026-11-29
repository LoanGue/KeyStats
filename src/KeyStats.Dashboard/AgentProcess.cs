using System.Diagnostics;
using KeyStats.Core.Control;

namespace KeyStats.Dashboard;

/// <summary>Ce que <see cref="AgentControl"/> demande au système : mutex, tube nommé et processus de l'agent.</summary>
internal interface IAgentProcess
{
    /// <summary>Un agent tient le mutex de cette base.</summary>
    bool IsRunning { get; }

    /// <summary>Envoie une commande par le tube ; null sans réponse à temps.</summary>
    Task<AgentReply?> SendAsync(AgentCommand command);

    /// <summary>Exécutable de l'agent qui tourne sur cette base, null si aucun ne la désigne.</summary>
    string? RunningAgentPath();

    /// <summary>Exécutable posé à côté du tableau de bord une fois installé, null s'il n'existe pas.</summary>
    string? InstalledAgentPath();

    /// <summary>Lance <paramref name="exe"/> sur cette base ; faux si le système refuse.</summary>
    bool Start(string exe);
}

/// <summary>L'agent de cette base, vu du système : mutex, tube nommé de la session, processus.</summary>
internal sealed class AgentProcess(string dbPath) : IAgentProcess
{
    private const string AgentExe = "KeyStats.Agent.exe";
    private static readonly TimeSpan PipeTimeout = TimeSpan.FromSeconds(3);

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

    public Task<AgentReply?> SendAsync(AgentCommand command) => ControlClient.SendAsync(PipeName, command, PipeTimeout);

    /// <summary>
    /// Agent de cette session dont la ligne de commande désigne cette base : un agent de développement
    /// (<c>--db</c>) à côté de l'agent installé ne fournit pas son exécutable à l'autre.
    /// </summary>
    public string? RunningAgentPath()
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

    public string? InstalledAgentPath()
    {
        string installed = Path.Combine(AppContext.BaseDirectory, AgentExe);
        return File.Exists(installed) ? installed : null;
    }

    public bool Start(string exe)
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

    private static int CurrentSession()
    {
        using var self = Process.GetCurrentProcess();
        return self.SessionId;
    }
}
