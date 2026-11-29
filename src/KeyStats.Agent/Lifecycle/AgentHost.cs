using System.Globalization;
using KeyStats.Agent.Capture;
using KeyStats.Agent.Diagnostics;
using KeyStats.Agent.Interop;
using KeyStats.Agent.Overlay;
using KeyStats.Agent.Recording;
using KeyStats.Agent.Tray;
using KeyStats.Core.Analysis;
using KeyStats.Core.Control;
using KeyStats.Core.Focus;
using KeyStats.Core.Input;
using KeyStats.Core.Recording;
using KeyStats.Core.Settings;
using KeyStats.Core.Storage;

namespace KeyStats.Agent.Lifecycle;

/// <summary>
/// L'agent complet : capture, analyse et écriture, plus le cycle de vie de la session Windows.
/// Les événements de session arrivent sur le thread principal et deviennent des commandes datées
/// sur l'échelle des frappes, appliquées à leur place par le thread d'analyse.
/// </summary>
internal sealed class AgentHost : ISessionEvents, IDisposable
{
    // Windows laisse environ 5 s après WM_ENDSESSION : la capture n'a qu'à quitter sa boucle,
    // l'analyse garde le plus long pour écrire le dernier lot.
    private static readonly TimeSpan CaptureStopTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3.5);
    // Windows laisse environ 2 s avant la veille : l'écriture du lot doit tenir dedans.
    private static readonly TimeSpan SuspendWait = TimeSpan.FromSeconds(1.5);
    // Une commande du tube doit répondre en moins de 1,5 s (ControlBridge).
    private static readonly TimeSpan FlushWait = TimeSpan.FromSeconds(1);

    private readonly AutoResetEvent _signal = new(false);
    private readonly RawInputCapture _capture;
    // Remplacée par le thread d'analyse quand la base est en faute ; lue par Shutdown une fois ce thread arrêté.
    private AgentStorage _storage;
    private readonly LocalDayClock _dayClock;
    private readonly AnalysisSettings _analysis;
    private readonly RecorderCommands _commands = new();
    private readonly PauseSources _pauses;
    private readonly AnalysisLoop _loop;
    private readonly TrayController _tray;
    private readonly BackupScheduler _backup;
    private readonly LiveMeter _live;
    private readonly LiveOverlay _overlay;
    private readonly string _dbPath;
    private ControlBridge? _control;
    private TimeZoneInfo _zone = TimeZoneInfo.Local;
    private bool _shutDown;

    private AgentHost(string dbPath)
    {
        _dbPath = dbPath;
        // Un fichier refusé donne les valeurs par défaut : l'agent démarre quand même.
        var settings = AgentSettings.Load(dbPath, "start").Settings;
        var ring = new EventRing(4096);
        var focus = new FocusChannel();
        _capture = new RawInputCapture(ring, _signal, focus, settings.Exclusions());
        _storage = AgentStorage.Open(dbPath);
        _live = new LiveMeter(settings.Analysis);
        _dayClock = new LocalDayClock(_zone);
        _analysis = settings.Analysis;
        var recorder = new Recorder(_storage.Db, _storage.Archive, _dayClock, _capture.Clock.PeekMs(), _analysis, _live);
        // Le temps où l'agent était arrêté devient une pause Stopped ; une écriture refusée repart au lot suivant.
        recorder.RecordStart(_capture.Clock.PeekMs());
        _overlay = new LiveOverlay(_live, Now, settings.LiveCounter);
        _live.Shown = _overlay.PostShown;
        _pauses = new PauseSources(_commands);
        _tray = new TrayController(_pauses, Now, () => _zone, t => Apply(t), ms => _overlay.ShowNote(LiveDisplay.Snooze(ms)),
            () => _overlay.Enabled, OnTrayCommand);
        _loop = new AnalysisLoop(new RingPump(ring, focus, recorder, _commands, ReopenRecorder), _capture.Clock, _signal);
        _backup = new BackupScheduler(dbPath, settings.BackupFolder, () => Volatile.Read(ref _zone), DiagnosticLog.PathFor(dbPath));
    }

    /// <summary>Tourne jusqu'à la fin de la session Windows.</summary>
    public static int Run(string dbPath)
    {
        using var host = new AgentHost(dbPath);
        host._loop.Start();
        host._capture.Start();
        host._backup.Start();
        new SessionWindow(host).Run();
        return host.Shutdown() ? 0 : 1;
    }

    // Les commandes sont datées avant le recalage demandé, que la capture traite ensuite : le compteur
    // avance pendant la veille, l'écart reste celui de la dérive de l'horloge système.
    public void OnLock()
    {
        if (!_shutDown) Apply(_pauses.SetLocked(true, Now()));
    }

    public void OnUnlock()
    {
        if (!_shutDown) Apply(_pauses.SetLocked(false, Now()));
    }

    public void OnSuspend()
    {
        if (_shutDown) return;
        Apply(_pauses.SetSuspended(true, Now()));
        _ = WaitApplied(_commands.Posted, SuspendWait);
    }

    public void OnResume()
    {
        if (_shutDown) return;
        // Même encore verrouillé, l'horloge système a pu bouger pendant la veille : recalage dans tous les cas.
        if (!Apply(_pauses.SetSuspended(false, Now()))) _capture.RequestResync();
    }

    public void OnTimeChange()
    {
        if (_shutDown) return;
        TimeZoneInfo.ClearCachedData();
        var zone = TimeZoneInfo.Local;
        // Une simple correction d'heure (synchronisation réseau) ne coupe pas la session en cours.
        if (LocalDayClock.IsZoneChange(_zone, zone))
        {
            Volatile.Write(ref _zone, zone);
            Post(new RecorderCommand(Now(), CommandKind.SetZone, Zone: zone));
        }
        _capture.RequestResync();
    }

    public void OnEndSession() => Shutdown();

    public void OnCreated(nint hwnd, bool lockEvents)
    {
        _tray.Attach(hwnd);
        // Lancé dans une session déjà verrouillée (redémarrage après un plantage, lancement par le bureau
        // à distance) : en pause jusqu'au déverrouillage. Lu après l'inscription aux notifications, pour
        // qu'un déverrouillage entre les deux ne soit pas manqué. Sans ces notifications, la pause ne se
        // lèverait jamais : l'agent enregistre alors comme avant.
        if (Session.StartsPaused(lockEvents, lockEvents ? Session.IsLocked() : null)) OnLock();
        _control = ControlBridge.Start(hwnd, _dbPath);
        // En dernier : un compteur impossible à créer ne prive l'agent ni de l'icône ni du tube.
        _overlay.Create();
    }

    public void OnDestroyed()
    {
        _overlay.Dispose();
        _tray.Dispose();
    }

    public void OnIconMessage(nint wParam, nint lParam)
    {
        if (!_shutDown) _tray.OnIconMessage(wParam, lParam);
    }

    public void OnTimer(nuint id)
    {
        if (!_shutDown && TrayController.IsTick(id)) _tray.OnTick();
    }

    public void OnTaskbarCreated() => _tray.OnTaskbarCreated();

    public void OnDisplayChange()
    {
        if (!_shutDown) _tray.OnScaleChange();
    }

    public AgentReply OnControl(AgentCommand command)
    {
        if (_shutDown) return AgentReply.Failed;
        var action = ControlRouting.TrayAction(command);
        if (action != TrayCommand.None) return _tray.Execute(action) ? AgentReply.Ok : AgentReply.Failed;
        bool done;
        switch (command)
        {
            case AgentCommand.Flush:
                // Un autre échec pendant l'attente compte aussi : la réponse reste prudente.
                long failed = _commands.Failed;
                Post(new RecorderCommand(Now(), CommandKind.Flush));
                done = WaitApplied(_commands.Posted, FlushWait) && _commands.Failed == failed;
                break;
            case AgentCommand.Reload: done = Reload(); break;
            default: return AgentReply.Unknown;
        }
        return done ? AgentReply.Ok : AgentReply.Failed;
    }

    public void Dispose() => Shutdown();

    private long Now() => _capture.Clock.PeekMs();

    /// <summary>
    /// Thread d'analyse, base en faute : compteur en direct, fuseau et seuils repris. La réouverture est
    /// notée dans le journal avec les pertes cumulées jusque-là, rien que des nombres.
    /// </summary>
    private Recorder ReopenRecorder(long nowMs)
    {
        var lost = _loop.RecorderCounters;
        _storage = AgentStorage.Reopen(_storage, _dbPath);
        var next = new Recorder(_storage.Db, _storage.Archive, _dayClock, nowMs, _analysis, _live);
        DiagnosticLog.Append(DiagnosticLog.PathFor(_dbPath), "db-reopened", string.Create(CultureInfo.InvariantCulture,
            $"write_errors={lost.WriteErrors} raw_dropped={lost.RawDropped} stats_dropped={lost.StatsDropped}"));
        return next;
    }

    /// <summary>Statistiques et compteur, depuis le menu de l'icône. Le compteur change tout de suite, même si le fichier refuse le choix.</summary>
    private void OnTrayCommand(TrayCommand command)
    {
        if (command == TrayCommand.OpenStats)
        {
            _ = DashboardLauncher.Open(DashboardLauncher.ExePath, _dbPath, DiagnosticLog.PathFor(_dbPath));
            return;
        }
        bool on = !_overlay.Enabled;
        _overlay.SetEnabled(on);
        _ = CounterSetting.Store(_dbPath, on);
    }

    /// <summary>
    /// Exclusions, dossier du miroir et compteur en direct appliqués tout de suite ; les seuils d'analyse, tenus par les
    /// analyseurs en cours, au prochain démarrage. Un fichier refusé, ou des exclusions que le thread
    /// de capture ne peut pas recevoir, laissent les réglages en place.
    /// </summary>
    private bool Reload()
    {
        var load = AgentSettings.Load(_dbPath, "reload");
        if (load.Status == SettingsStatus.Invalid) return false;
        if (!_capture.SetExclusions(load.Settings.Exclusions())) return false;
        _backup.SetFolder(load.Settings.BackupFolder);
        _overlay.Apply(load.Settings.LiveCounter);
        return true;
    }

    /// <summary>
    /// Un message arrivé pendant l'arrêt (le thread principal peut en recevoir pendant les attentes)
    /// est ignoré : la boucle d'analyse ne le lirait plus.
    /// </summary>
    /// <returns>Vrai si un recalage a été demandé.</returns>
    private bool Apply(PauseTransition transition)
    {
        if (_shutDown || transition == PauseTransition.None) return false;
        _signal.Set();
        _tray.Refresh();
        // Plus rien n'est compté pendant la pause : le compteur disparaît tout de suite.
        if (transition == PauseTransition.Paused)
        {
            _live.Reset();
            _overlay.Hide();
        }
        // La confirmation d'une pause qui vient de finir disparaît avec elle.
        else if (transition == PauseTransition.Resumed) _overlay.Hide();
        if (transition != PauseTransition.Resumed) return false;
        // Un relâchement a pu se perdre pendant la pause : l'état des touches repart de zéro.
        _capture.RequestResync();
        return true;
    }

    private void Post(in RecorderCommand command)
    {
        _commands.Post(command);
        _signal.Set();
    }

    /// <summary>
    /// Jusqu'à ce que la pompe ait appliqué la commande <paramref name="posted"/> (lot écrit, clé oubliée),
    /// après son léger retard, en réveillant le thread d'analyse.
    /// </summary>
    /// <returns>Vrai si la commande a été appliquée dans le délai.</returns>
    private bool WaitApplied(long posted, TimeSpan timeout)
    {
        long deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (_commands.Applied < posted && Environment.TickCount64 < deadline)
        {
            _signal.Set();
            Thread.Sleep(20);
        }
        return _commands.Applied >= posted;
    }

    /// <summary>
    /// Capture arrêtée, puis tout écrit. Sans arrêt confirmé de l'analyse, la base reste ouverte ;
    /// sans arrêt confirmé de la capture, le signal aussi, ses rappels pouvant encore le lever.
    /// </summary>
    private bool Shutdown()
    {
        if (_shutDown) return _loop.Closed;
        _shutDown = true;
        // D'abord le tube, sans attente (ControlBridge.Dispose ferme sans attendre) : plus aucune
        // commande ne doit arriver pendant l'arrêt, et le budget de fin de session (5 s) reste aux
        // 1 s de la capture et aux 3,5 s de l'analyse.
        _control?.Dispose();
        _backup.Dispose();
        bool captureStopped = _capture.Stop(CaptureStopTimeout);
        bool stopped = _loop.Stop(StopTimeout);
        if (stopped) _storage.Dispose();
        if (captureStopped)
        {
            _capture.Dispose();
            _signal.Dispose();
        }
        return stopped && _loop.Closed;
    }
}
