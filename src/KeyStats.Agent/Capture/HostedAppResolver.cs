using KeyStats.Agent.Interop;

namespace KeyStats.Agent.Capture;

/// <summary>
/// Appli du Store dans le cadre au premier plan (<see cref="HostedApp"/>). Une appli en lancement n'a pas
/// encore sa fenêtre enfant : la recherche est refaite par minuterie du thread de capture, 10 s au plus,
/// puis le cadre reste jugé exclu. Un cadre détruit entre-temps arrête les essais. Sur le thread de capture.
/// </summary>
/// <param name="retryCallback">Rappel de la minuterie, qui appelle <see cref="Tick"/>.</param>
internal sealed unsafe class HostedAppResolver(nint retryCallback) : IDisposable
{
    private const uint RetryMs = 250;
    private const int Retries = 40; // 10 s : au-delà, le cadre reste jugé exclu

    private nuint _timer;
    private int _retriesLeft;

    /// <summary>Le processus au premier plan est un cadre du Store.</summary>
    public bool FrameHost { get; private set; }

    /// <summary>Processus de l'appli hébergée, 0 tant qu'elle n'est pas trouvée (ou hors cadre).</summary>
    public uint HostedPid { get; private set; }

    /// <summary>Une minuterie attend le prochain essai.</summary>
    internal bool Retrying => _timer != 0;

    private bool Pending => FrameHost && HostedPid == 0;

    /// <summary>Autre processus au premier plan : recherche oubliée, essais rendus.</summary>
    public void Reset(bool frameHost)
    {
        Stop();
        FrameHost = frameHost;
        HostedPid = 0;
        _retriesLeft = Retries;
    }

    /// <summary>Vrai si l'appli hébergée vient d'être trouvée dans <paramref name="frame"/>.</summary>
    public bool TryAdopt(nint frame, uint framePid)
    {
        if (!Pending) return false;
        uint hosted = HostedApp.Find(frame, framePid);
        if (hosted == 0) return false;
        HostedPid = hosted;
        return true;
    }

    /// <summary>Arme la minuterie tant que l'appli manque, l'arrête sinon. Faux si elle n'a pas pu s'armer.</summary>
    public bool Schedule()
    {
        if (!Pending)
        {
            Stop();
            return true;
        }
        if (_timer != 0 || _retriesLeft <= 0) return true;
        _timer = Timers.SetTimer(0, 0, RetryMs, retryCallback);
        return _timer != 0;
    }

    /// <summary>Un essai de la minuterie. Vrai si le cadre doit être relu.</summary>
    public bool Tick(nint frame)
    {
        if (--_retriesLeft <= 0) Stop();
        if (!Pending) return false;
        if (IsAlive(frame)) return true;
        // Cadre détruit : le relire publierait un marqueur exclu de plus, pour une fenêtre morte.
        Stop();
        return false;
    }

    public void Dispose() => Stop();

    internal static bool IsAlive(nint hwnd)
    {
        if (hwnd == 0 || WinEvents.IsWindow(hwnd) == 0) return false;
        uint pid;
        _ = WinEvents.GetWindowThreadProcessId(hwnd, &pid);
        return pid != 0;
    }

    private void Stop()
    {
        if (_timer != 0) _ = Timers.KillTimer(0, _timer);
        _timer = 0;
    }
}
