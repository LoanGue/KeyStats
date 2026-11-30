using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KeyStats.Agent.Interop;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;

namespace KeyStats.Agent.Capture;

/// <summary>Compteurs de la capture, lus après <see cref="RawInputCapture.Stop"/>.</summary>
internal struct CaptureCounters
{
    public long KeyboardMessages, MouseMessages, Injected, Ignored, ReadErrors, CallbackErrors, Written, Lost, Devices;
}

/// <summary>
/// Thread de capture : une fenêtre de messages reçoit le clavier et la souris par Raw Input en mode
/// écoute (<c>RIDEV_INPUTSINK</c>), hors du trajet des touches. Chaque message devient un ou plusieurs
/// <see cref="InputEvent"/> poussés dans la file, sans allocation. Une seule capture par processus.
/// Limite : les frappes destinées à une fenêtre lancée en administrateur ne sont pas reçues.
/// </summary>
internal sealed unsafe class RawInputCapture : IDisposable
{
    private const string ClassName = "KeyStats.RawInput";
    private const int BufferSize = 64; // en-tête 24 o + RAWMOUSE 24 o ou RAWKEYBOARD 16 o
    private const int ERROR_GEN_FAILURE = 31; // repli si Windows ne donne pas de code
    private static RawInputCapture? s_current;

    // Messages privés de la fenêtre de capture seule : la fenêtre de session a les siens (TrayIcon,
    // ControlBridge), les mêmes valeurs n'y entrent pas en conflit.
    // Recalage demandé par un autre thread (réveil, déverrouillage, changement d'heure).
    private const uint WM_APP_RESYNC = 0x8000 + 1;
    // Nouvelle liste d'exclusions, déposée dans _pendingExclusions.
    private const uint WM_APP_EXCLUSIONS = 0x8000 + 2;
    private const nuint ResyncTimer = 1;
    // L'horloge système dérive par rapport au compteur, ou est corrigée par la synchronisation réseau.
    private const uint ResyncPeriodMs = 10 * 60 * 1000;

    private readonly EventRing _ring;
    private readonly LockedWriter _writer;
    private readonly EventWaitHandle _signal;
    private readonly EventClock _clock = new();
    private readonly Dictionary<nint, ushort> _devices = new(8);
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private readonly ForegroundWatcher? _watcher;
    private readonly FocusChannel? _focus;
    private readonly DeviceRegistry? _registry;
    private CaptureCounters _counters;
    private nint _hwnd;
    private ExclusionList? _pendingExclusions;
    private int _startError;

    /// <param name="signal">Levé après chaque écriture, pour réveiller le consommateur.</param>
    /// <param name="focus">Reçoit les changements de fenêtre active ; nul pour ne pas les suivre.</param>
    /// <param name="devices">Reçoit l'identité de chaque appareil à sa première frappe ; nul pour ne pas la lire.</param>
    public RawInputCapture(EventRing ring, EventWaitHandle signal, FocusChannel? focus = null, ExclusionList? exclusions = null,
        DeviceRegistry? devices = null)
    {
        _registry = devices;
        _ring = ring;
        _writer = new LockedWriter(ring);
        _signal = signal;
        _focus = focus;
        if (focus is not null) _watcher = new ForegroundWatcher(focus, exclusions ?? ExclusionList.Default, ring, _clock, signal);
        _thread = new Thread(Run) { Name = "KeyStats capture", IsBackground = true, Priority = ThreadPriority.AboveNormal };
    }

    /// <summary>Horloge des événements : <see cref="EventClock.PeekMs"/> se lit depuis le thread d'analyse.</summary>
    public EventClock Clock => _clock;

    public CaptureCounters Counters => _counters;
    public FocusCounters FocusCounters => _watcher?.Counters ?? default;

    public void Start()
    {
        if ((_thread.ThreadState & System.Threading.ThreadState.Unstarted) == 0 || Interlocked.CompareExchange(ref s_current, this, null) is not null)
            throw new InvalidOperationException("Une capture tourne déjà, ou cette instance a déjà servi.");
        _thread.Start();
        _ready.Wait();
        if (_startError == 0) return;
        _thread.Join();
        s_current = null;
        throw new Win32Exception(_startError);
    }

    /// <summary>
    /// Depuis n'importe quel thread : l'horloge est recalée et l'état des touches remis à zéro avant
    /// la frappe suivante. Un relâchement a pu être perdu pendant le verrouillage ou la veille.
    /// </summary>
    public void RequestResync()
    {
        if (s_current == this) _ = User32.PostMessage(_hwnd, WM_APP_RESYNC, 0, 0);
    }

    /// <summary>
    /// Nouvelle liste d'exclusions, appliquée ensuite par le thread de capture : les frappes déjà en file
    /// gardent l'état précédent.
    /// </summary>
    /// <returns>Faux si la capture ne tourne pas ou si le message n'a pas pu être déposé.</returns>
    public bool SetExclusions(ExclusionList exclusions)
    {
        Volatile.Write(ref _pendingExclusions, exclusions);
        return s_current == this && User32.PostMessage(_hwnd, WM_APP_EXCLUSIONS, 0, 0) != 0;
    }

    /// <summary>Vrai si le thread de capture est arrêté (ou n'a jamais tourné).</summary>
    public bool Stop(TimeSpan timeout)
    {
        if (s_current != this) return true;
        // Sans arrêt confirmé, la capture reste déclarée active : un nouveau Start est refusé au lieu
        // de doubler l'inscription. Le thread, d'arrière-plan, meurt au pire avec le processus.
        if (User32.PostMessage(_hwnd, User32.WM_CLOSE, 0, 0) == 0 || !_thread.Join(timeout)) return false;
        s_current = null;
        return true;
    }

    public void Dispose()
    {
        if (Stop(TimeSpan.FromSeconds(5))) _ready.Dispose();
    }

    private void Run()
    {
        Kernel32.OptOutOfEcoQos();
        nint instance = Kernel32.GetModuleHandle(null);
        fixed (char* cls = ClassName)
        {
            if (!Open(cls, instance))
            {
                _startError = Marshal.GetLastPInvokeError() is not 0 and var code ? code : ERROR_GEN_FAILURE;
                if (_hwnd != 0) _ = User32.DestroyWindow(_hwnd);
                _ = User32.UnregisterClass(cls, instance);
                _ready.Set();
                return;
            }
            _writer.Seed(ReadLocks());
            _ready.Set();
            // Sans minuterie, l'heure reste juste jusqu'au prochain recalage demandé : l'échec est ignoré.
            _ = Timers.SetTimer(_hwnd, ResyncTimer, ResyncPeriodMs, 0);
            _watcher?.Start();
            MSG msg;
            while (User32.GetMessage(&msg, 0, 0, 0) > 0) User32.DispatchMessage(&msg);
            _watcher?.Dispose();
            _ = Register(User32.RIDEV_REMOVE, 0);
            _ = User32.UnregisterClass(cls, instance);
        }
    }

    private bool Open(char* cls, nint instance)
    {
        Debug.Assert(sizeof(RAWINPUTHEADER) == 24 && sizeof(RAWKEYBOARD) == 16 && sizeof(RAWMOUSE) == 24);
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = &WndProc,
            hInstance = instance,
            lpszClassName = cls,
        };
        if (User32.RegisterClassEx(&wc) == 0 && Marshal.GetLastPInvokeError() != User32.ERROR_CLASS_ALREADY_EXISTS)
            return false;
        _hwnd = User32.CreateWindowEx(0, cls, null, 0, 0, 0, 0, 0, User32.HWND_MESSAGE, 0, instance, 0);
        return _hwnd != 0 && Register(User32.RIDEV_INPUTSINK, _hwnd);
    }

    /// <summary>Clavier (page 1, usage 6) et souris (page 1, usage 2).</summary>
    private static bool Register(uint flags, nint target)
    {
        var devices = stackalloc RAWINPUTDEVICE[2];
        devices[0] = new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 6, dwFlags = flags, hwndTarget = target };
        devices[1] = new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = flags, hwndTarget = target };
        return User32.RegisterRawInputDevices(devices, 2, (uint)sizeof(RAWINPUTDEVICE)) != 0;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == User32.WM_INPUT && s_current is { } capture)
        {
            // Une exception qui sortirait d'ici arrêterait le processus.
            try
            {
                capture.OnInput(lParam);
            }
            catch (Exception)
            {
                capture._counters.CallbackErrors++;
            }
        }
        else if ((msg == WM_APP_RESYNC || (msg == Timers.WM_TIMER && wParam == (nint)ResyncTimer)) && s_current is { } c)
        {
            c._clock.Resync();
            if (msg == WM_APP_RESYNC) c._writer.MarkLost();
            return 0;
        }
        else if (msg == WM_APP_EXCLUSIONS && s_current is { } x)
        {
            try
            {
                if (Interlocked.Exchange(ref x._pendingExclusions, null) is { } list) x._watcher?.SetExclusions(list);
            }
            catch (Exception)
            {
                x._counters.CallbackErrors++;
            }
            return 0;
        }
        else if (msg == User32.WM_DESTROY)
        {
            _ = Timers.KillTimer(hwnd, ResyncTimer);
            User32.PostQuitMessage(0);
            return 0;
        }
        // WM_INPUT passe aussi par DefWindowProc, qui libère le message.
        return User32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void OnInput(nint handle)
    {
        byte* buf = stackalloc byte[BufferSize];
        uint size = BufferSize;
        uint got = User32.GetRawInputData(handle, User32.RID_INPUT, buf, &size, (uint)sizeof(RAWINPUTHEADER));
        var header = (RAWINPUTHEADER*)buf;
        byte* body = buf + sizeof(RAWINPUTHEADER);
        if (got == uint.MaxValue || got < sizeof(RAWINPUTHEADER)) _counters.ReadErrors++;
        else if (header->dwType == User32.RIM_TYPEKEYBOARD && got >= sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD))
            OnKeyboard(header->hDevice, (RAWKEYBOARD*)body);
        else if (header->dwType == User32.RIM_TYPEMOUSE && got >= sizeof(RAWINPUTHEADER) + sizeof(RAWMOUSE))
            OnMouse(header->hDevice, (RAWMOUSE*)body);
    }

    private void OnKeyboard(nint device, RAWKEYBOARD* kb)
    {
        _counters.KeyboardMessages++;
        bool keyUp = (kb->Flags & RawInputDecoder.KeyBreak) != 0;
        if (!RawInputDecoder.Keyboard(kb->MakeCode, kb->Flags, kb->VKey, device != 0, out var kind, out var key))
        {
            if (device == 0) _counters.Injected++;
            else _counters.Ignored++;
            _writer.Skip(kb->VKey, keyUp);
            return;
        }
        Push(new InputEvent(_clock.NowMs(), kind, key, DeviceId(device, DeviceIdentity.Keyboard)), kb->VKey, keyUp);
    }

    private void OnMouse(nint device, RAWMOUSE* mouse)
    {
        _counters.MouseMessages++;
        if (mouse->usButtonFlags == 0) return; // mouvement seul : le cas le plus fréquent
        Span<InputEvent> events = stackalloc InputEvent[RawInputDecoder.MaxMouseEvents];
        // Pavé tactile de précision : pas d'appareil. Les clics comptent quand même (appareil 0).
        int n = RawInputDecoder.MouseButtons(mouse->usButtonFlags, _clock.NowMs(), device == 0 ? (ushort)0 : DeviceId(device, DeviceIdentity.Mouse), events);
        for (int i = 0; i < n; i++) Push(events[i]);
    }

    private void Push(in InputEvent e, ushort virtualKey = 0, bool keyUp = false)
    {
        // Un changement de fenêtre resté sans marqueur passe avant, sinon la frappe serait rangée sous
        // la fenêtre précédente. S'il n'a toujours pas de place, la frappe est perdue avec lui
        // et l'état des touches sera remis à zéro. Toute frappe perdue est comptée dans Lost.
        if (_focus is { HasPending: true } focus && !focus.RepublishPending(_ring))
        {
            _writer.MarkLost();
            _writer.Skip(virtualKey, keyUp);
            _counters.Lost++;
        }
        else if (_writer.Write(e, virtualKey, keyUp))
            _counters.Written++;
        else
            _counters.Lost++;
        _signal.Set();
    }

    /// <summary>Verr Maj et Verr Num au démarrage de la capture, point de départ du <see cref="LockTracker"/>.</summary>
    private static LockKeys ReadLocks()
    {
        var locks = LockKeys.None;
        if ((User32.GetKeyState(LockTracker.VK_CAPITAL) & 1) != 0) locks |= LockKeys.CapsLock;
        if ((User32.GetKeyState(LockTracker.VK_NUMLOCK) & 1) != 0) locks |= LockKeys.NumLock;
        return locks;
    }

    /// <summary>
    /// Petit numéro par appareil pour cette exécution, de 1 à 65535, attribué à la première frappe. Son identité est
    /// publiée avant que l'événement parte, pour que l'analyse le range sous la bonne ligne <c>device</c>.
    /// </summary>
    private ushort DeviceId(nint handle, int kind)
    {
        if (_devices.TryGetValue(handle, out ushort id)) return id;
        if (_devices.Count >= ushort.MaxValue) return ushort.MaxValue;
        id = (ushort)(_devices.Count + 1);
        _devices.Add(handle, id);
        _counters.Devices = _devices.Count;
        if (_registry is not null && DeviceIdentity.Read(handle, kind) is { } info) _registry.Publish(id, info);
        return id;
    }
}
