using System.Runtime.InteropServices;
using KeyStats.Agent.Interop;
using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;

namespace KeyStats.Agent.Capture;

/// <summary>Compteurs du suivi de fenêtre, sans nom ni titre.</summary>
internal struct FocusCounters
{
    public long Foreground, NameChanges, Changes, Excluded, Elevated, MarkersDropped, Unreadable, HookErrors, CallbackErrors, TitlesHeld;
}

/// <summary>
/// Suit la fenêtre au premier plan par <c>SetWinEventHook</c>, sans sondage : passage à une autre
/// fenêtre, et changement de titre de celle-ci (crochet limité à son processus, refait à chaque
/// changement de processus). Vit sur le thread de capture, dont la boucle de messages livre les
/// événements. Le titre d'une appli exclue n'est même pas lu.
/// </summary>
internal sealed unsafe class ForegroundWatcher(FocusChannel channel, ExclusionList exclusions, EventRing ring, EventClock clock, EventWaitHandle signal) : IDisposable
{
    private const int TitleMax = 512, PathMax = 1024, ERROR_ACCESS_DENIED = 5;
    private const uint HostedRetryMs = 250;
    private const int HostedRetries = 40; // 10 s : au-delà, le cadre reste jugé exclu
    private const uint TitleCheckMs = 500;
    private static ForegroundWatcher? s_current;

    private readonly FocusTracker _tracker = new(exclusions);
    private readonly TitleDebounce _titles = new();
    private nuint _titleTimer;
    private FocusCounters _counters;
    private nint _foregroundHook, _nameHook, _window;
    private uint _pid = uint.MaxValue; // aucun processus lu
    private uint _hostedPid; // appli du Store dans le cadre au premier plan, 0 sinon
    private nuint _hostedTimer;
    private int _hostedRetriesLeft;
    private string _exe = "";
    private bool _elevated, _excluded, _frameHost;

    public FocusCounters Counters => _counters;

    /// <summary>Un titre retenu attend sa minuterie.</summary>
    internal bool TitleTimerRunning => _titleTimer != 0;

    /// <summary>Sur le thread de capture. Lit tout de suite la fenêtre active.</summary>
    public void Start()
    {
        Attach();
        _foregroundHook = WinEvents.SetWinEventHook(WinEvents.EVENT_SYSTEM_FOREGROUND, WinEvents.EVENT_SYSTEM_FOREGROUND, 0,
            &OnEvent, 0, 0, WinEvents.WINEVENT_OUTOFCONTEXT | WinEvents.WINEVENT_SKIPOWNPROCESS);
        if (_foregroundHook == 0) _counters.HookErrors++;
        try
        {
            Observe(WinEvents.GetForegroundWindow());
        }
        catch (Exception)
        {
            _counters.CallbackErrors++;
        }
    }

    /// <summary>Rend ce suivi joignable par les rappels Win32, qui sont statiques.</summary>
    internal void Attach()
    {
        if (Interlocked.CompareExchange(ref s_current, this, null) is not null)
            throw new InvalidOperationException("Un suivi de fenêtre tourne déjà.");
    }

    /// <summary>
    /// Sur le thread de capture. La fenêtre active est relue comme si elle venait d'un autre processus :
    /// une appli nouvellement exclue l'est dès maintenant, sans attendre un changement de fenêtre. Un échec
    /// de cette relecture compte avec le suivi de la fenêtre active, pas avec la capture des frappes.
    /// </summary>
    public void SetExclusions(ExclusionList exclusions)
    {
        _tracker.Exclusions = exclusions;
        _pid = uint.MaxValue;
        try
        {
            // La fenêtre active d'abord : la dernière vue a pu être détruite depuis.
            nint hwnd = WinEvents.GetForegroundWindow();
            Observe(hwnd != 0 ? hwnd : _window);
        }
        catch (Exception)
        {
            _counters.CallbackErrors++;
        }
    }

    /// <summary>Sur le thread de capture, avant la fin de sa boucle de messages.</summary>
    public void Dispose()
    {
        StopHostedRetry();
        StopTitleTimer();
        Unhook(ref _nameHook);
        Unhook(ref _foregroundHook);
        s_current = null;
    }

    [UnmanagedCallersOnly]
    private static void OnEvent(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (s_current is not { } w || hwnd == 0 || idObject != WinEvents.OBJID_WINDOW || idChild != WinEvents.CHILDID_SELF) return;
        try
        {
            if (ev == WinEvents.EVENT_SYSTEM_FOREGROUND)
            {
                w._counters.Foreground++;
                w.Observe(hwnd);
            }
            else if (hwnd == w._window)
            {
                w._counters.NameChanges++;
                w.Observe(hwnd);
            }
        }
        catch (Exception)
        {
            w._counters.CallbackErrors++;
        }
    }

    private void Observe(nint hwnd)
    {
        if (hwnd == 0) return;
        uint pid;
        _ = WinEvents.GetWindowThreadProcessId(hwnd, &pid);
        // Un autre cadre du Store héberge une autre appli : relu comme un autre processus.
        if (pid != _pid || (_frameHost && hwnd != _window)) SwitchProcess(pid);
        if (_frameHost && _hostedPid == 0) AdoptHosted(hwnd);
        _window = hwnd;
        if (_frameHost && _hostedPid == 0) StartHostedRetry();
        else StopHostedRetry();
        string title = _excluded ? "" : ReadTitle(hwnd);
        uint owner = _hostedPid != 0 ? _hostedPid : pid;
        long now = clock.NowMs();
        if (_tracker.Observe(new ForegroundWindow(now, hwnd, (int)owner, _exe, title, _elevated)) is { } change) Route(change, now);
    }

    /// <summary>Publie le changement, ou le retient et arme la minuterie s'il ne touche que le titre.</summary>
    internal void Route(FocusChange change, long now)
    {
        if (_titles.Offer(change, now) is not { } ready)
        {
            _counters.TitlesHeld++;
            StartTitleTimer();
            return;
        }
        StopTitleTimer();
        Publish(ready);
    }

    private void Publish(FocusChange change)
    {
        _counters.Changes++;
        if (change.Flags.HasFlag(FocusState.Excluded)) _counters.Excluded++;
        if (change.Flags.HasFlag(FocusState.Elevated)) _counters.Elevated++;
        if (!channel.Publish(change, ring)) _counters.MarkersDropped++;
        signal.Set();
    }

    private void SwitchProcess(uint pid)
    {
        _pid = pid;
        _hostedPid = 0;
        StopHostedRetry();
        _hostedRetriesLeft = HostedRetries;
        ReadProcess(pid);
        _frameHost = HostedApp.IsFrameHost(_exe);
        _exe = HostedApp.Judged(_exe);
        _excluded = _tracker.IsExcluded(_exe);
        Unhook(ref _nameHook);
        if (!_excluded) HookNames();
    }

    private void HookNames()
    {
        if (_pid == 0) return;
        _nameHook = WinEvents.SetWinEventHook(WinEvents.EVENT_OBJECT_NAMECHANGE, WinEvents.EVENT_OBJECT_NAMECHANGE, 0,
            &OnEvent, _pid, 0, WinEvents.WINEVENT_OUTOFCONTEXT);
        if (_nameHook == 0) _counters.HookErrors++;
    }

    /// <summary>
    /// Cadre du Store : nom, élévation et exclusion pris de l'appli hébergée dès qu'elle a sa fenêtre
    /// enfant. Jusque-là le cadre est jugé exclu, et la recherche refaite par minuterie. Le crochet des
    /// titres se pose alors sur le cadre, qui porte le titre.
    /// </summary>
    private void AdoptHosted(nint frame)
    {
        uint hosted = HostedApp.Find(frame, _pid);
        if (hosted == 0) return;
        _hostedPid = hosted;
        ReadProcess(hosted);
        _excluded = _tracker.IsExcluded(_exe);
        if (!_excluded && _nameHook == 0) HookNames();
    }

    /// <summary>Titre retenu : relu par minuterie du thread de capture jusqu'à ce qu'il ait tenu.</summary>
    private void StartTitleTimer()
    {
        if (_titleTimer != 0) return;
        _titleTimer = Timers.SetTimer(0, 0, TitleCheckMs, (nint)(delegate* unmanaged<nint, uint, nuint, uint, void>)&OnTitleCheck);
        if (_titleTimer == 0) _counters.HookErrors++;
    }

    private void StopTitleTimer()
    {
        if (_titleTimer != 0) _ = Timers.KillTimer(0, _titleTimer);
        _titleTimer = 0;
    }

    [UnmanagedCallersOnly]
    private static void OnTitleCheck(nint hwnd, uint msg, nuint id, uint time)
    {
        if (s_current is not { } w) return;
        try
        {
            w.CheckTitle();
        }
        catch (Exception)
        {
            w._counters.CallbackErrors++;
        }
    }

    private void CheckTitle()
    {
        if (_titles.Due(clock.NowMs()) is { } stable) Publish(stable);
        if (!_titles.Holding) StopTitleTimer();
    }

    /// <summary>Minuterie du thread de capture, sans fenêtre : livrée par sa boucle de messages.</summary>
    private void StartHostedRetry()
    {
        if (_hostedTimer != 0 || _hostedRetriesLeft <= 0) return;
        _hostedTimer = Timers.SetTimer(0, 0, HostedRetryMs, (nint)(delegate* unmanaged<nint, uint, nuint, uint, void>)&OnHostedRetry);
        if (_hostedTimer == 0) _counters.HookErrors++;
    }

    private void StopHostedRetry()
    {
        if (_hostedTimer != 0) _ = Timers.KillTimer(0, _hostedTimer);
        _hostedTimer = 0;
    }

    [UnmanagedCallersOnly]
    private static void OnHostedRetry(nint hwnd, uint msg, nuint id, uint time)
    {
        if (s_current is not { } w) return;
        try
        {
            if (--w._hostedRetriesLeft <= 0) w.StopHostedRetry();
            if (w._frameHost && w._hostedPid == 0) w.Observe(w._window);
        }
        catch (Exception)
        {
            w._counters.CallbackErrors++;
        }
    }

    /// <summary>
    /// Nom de l'exécutable et élévation. Accès refusé : fenêtre d'un niveau supérieur, donc
    /// administrateur. Nom illisible : chaîne vide, que le suivi traite comme une appli exclue.
    /// </summary>
    private void ReadProcess(uint pid)
    {
        _exe = "";
        nint process = Process32.OpenProcess(Process32.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (process == 0)
        {
            _counters.Unreadable++;
            _elevated = Marshal.GetLastPInvokeError() == ERROR_ACCESS_DENIED;
            return;
        }
        char* path = stackalloc char[PathMax];
        uint size = PathMax;
        if (Process32.QueryFullProcessImageName(process, 0, path, &size) != 0)
            _exe = Path.GetFileName(new string(path, 0, (int)size));
        _elevated = IsElevated(process);
        _ = Process32.CloseHandle(process);
    }

    private static bool IsElevated(nint process)
    {
        nint token;
        if (Process32.OpenProcessToken(process, Process32.TOKEN_QUERY, &token) == 0)
            return Marshal.GetLastPInvokeError() == ERROR_ACCESS_DENIED;
        uint elevation = 0, returned;
        bool ok = Process32.GetTokenInformation(token, Process32.TokenElevation, &elevation, sizeof(uint), &returned) != 0;
        _ = Process32.CloseHandle(token);
        return ok && elevation != 0;
    }

    private static string ReadTitle(nint hwnd)
    {
        char* text = stackalloc char[TitleMax];
        int n = WinEvents.GetWindowText(hwnd, text, TitleMax);
        return n > 0 ? new string(text, 0, n) : "";
    }

    private static void Unhook(ref nint hook)
    {
        if (hook != 0) _ = WinEvents.UnhookWinEvent(hook);
        hook = 0;
    }
}
