using KeyStats.Agent.Diagnostics;
using KeyStats.Core.Storage;

namespace KeyStats.Agent.Recording;

/// <summary>
/// Sauvegarde nocturne : vérifie toutes les 10 minutes si elle est due (<see cref="BackupPlan"/>),
/// et met alors à jour le miroir sur un thread du pool, avec ses propres connexions. La capture et
/// l'analyse continuent pendant ce temps (WAL). Un échec est réessayé une heure plus tard ; la panne est notée
/// dans <c>agent.log</c> (type d'exception au premier échec, nombre d'échecs au retour) et le dernier échec dans la
/// base (<see cref="BackupFailure"/>), pour la page Réglages. Après
/// <see cref="FailuresBeforeReset"/> échecs de suite, un miroir que SQLite déclare endommagé est mis de côté
/// (<see cref="DamagedMirror"/>) et la vérification suivante en refait un complet.
/// </summary>
internal sealed class BackupScheduler : IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(10);
    internal const int FailuresBeforeReset = 3;

    private readonly string _source;
    private readonly Func<TimeZoneInfo> _zone;
    private readonly Timer _timer;
    private readonly Outage _outage;
    private readonly string? _logPath;
    private Target _target;
    private int _running;
    // L'état de la sauvegarde n'a pas pu être écrit dans la base : noté une fois jusqu'à la prochaine écriture réussie.
    private bool _stateRefused;
    private volatile bool _disposed;

    /// <param name="folder">Dossier du miroir ; <c>null</c> pour <c>backup\</c> à côté de la base.</param>
    /// <param name="logPath">Journal de diagnostic ; <c>null</c> pour n'en tenir aucun.</param>
    public BackupScheduler(string sourcePath, string? folder, Func<TimeZoneInfo> zone, string? logPath)
    {
        _outage = new Outage(logPath, "backup-failed", "backup-ok");
        _logPath = logPath;
        _source = sourcePath;
        _zone = zone;
        _target = new Target(BackupMirror.PathFor(sourcePath, folder));
        _timer = new Timer(static o => ((BackupScheduler)o!).Check(), this, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start() => _timer.Change(FirstCheck, Period);

    /// <summary>
    /// Un autre dossier repart de sa propre date de dernière copie : un miroir neuf est fait à la
    /// prochaine vérification. Une copie en cours finit dans l'ancien dossier.
    /// </summary>
    public void SetFolder(string? folder)
    {
        string mirror = BackupMirror.PathFor(_source, folder);
        if (!string.Equals(mirror, Volatile.Read(ref _target).Mirror, StringComparison.OrdinalIgnoreCase))
            Volatile.Write(ref _target, new Target(mirror));
    }

    /// <summary>
    /// Une vérification déjà en file ne lance plus rien. Une sauvegarde en cours n'est pas attendue : à
    /// la fin de la session, elle est interrompue avec le processus et la transaction du miroir est
    /// annulée, le miroir précédent reste intact.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }

    internal void Check() => Check(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Environment.TickCount64);

    /// <param name="now">Heure murale, ms UTC.</param>
    /// <param name="tick">Horloge monotone, ms.</param>
    internal void Check(long now, long tick)
    {
        if (_disposed || Interlocked.Exchange(ref _running, 1) != 0) return;
        var target = Volatile.Read(ref _target);
        try
        {
            // La date d'un fichier pas encore reconnu comme miroir n'est pas la nôtre : un miroir d'une autre
            // installation, tenu à jour ailleurs, repousserait sans fin la vérification et son refus.
            target.Plan ??= new BackupPlan(IsOurs(target, now) ? BackupMirror.LastRunMs(target.Mirror) : null);
            if (_disposed || !target.Plan.ShouldRun(now, tick, _zone())) return;
            if (!IsOurs(target, now))
            {
                target.Plan.Failed(tick);
                Publish(new BackupFailure(now, BackupFailure.Foreign));
                return;
            }
            BackupMirror.Run(_source, target.Mirror, now);
            target.Plan.Succeeded(now);
            target.Failures = 0;
            _outage.Succeeded();
            Publish(null);
        }
        catch (Exception e)
        {
            _outage.Failed(e.GetType().Name);
            Publish(new BackupFailure(now, BackupFailure.CodeOf(e)));
            // Le message pourrait citer un chemin : seul le type est gardé. L'heure d'attente part de l'échec,
            // pas du début d'une copie qui a pu durer.
            (target.Plan ??= new BackupPlan(null)).Failed(tick);
            if (++target.Failures >= FailuresBeforeReset) SetAsideIfDamaged(target, now);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    /// <summary>
    /// Note le dernier échec dans la base, ou l'efface après une réussite. Une base qui refuse l'écriture ne
    /// change rien à la sauvegarde : seul le type de l'exception est noté dans le journal, au premier refus.
    /// </summary>
    private void Publish(BackupFailure? failure)
    {
        // Une base disparue n'est pas recréée vide : la sauvegarde suivante en écraserait le miroir.
        if (!File.Exists(_source)) return;
        try
        {
            using var db = KeyStatsDb.Open(_source);
            BackupFailure.Write(db, failure);
            _stateRefused = false;
        }
        catch (Exception e)
        {
            if (!_stateRefused) DiagnosticLog.Append(_logPath, "backup-state-failed", e.GetType().Name);
            _stateRefused = true;
        }
    }

    /// <summary>
    /// Avant la première copie dans un dossier : une autre base du même nom (dossier réglé à la main dans
    /// <c>settings.json</c>) n'est jamais écrite. Le refus est noté une fois par dossier et revu à chaque essai, une
    /// heure plus tard, et chaque essai refusé réécrit l'heure du dernier échec. Un fichier que SQLite déclare endommagé ne peut pas prouver son origine : il est renommé
    /// sans être ouvert en écriture (<see cref="DamagedMirror"/>), puis un miroir neuf est fait. Une source illisible
    /// lève une exception, comptée comme un échec ordinaire et non comme un refus.
    /// </summary>
    private bool IsOurs(Target target, long now)
    {
        if (target.Verified) return true;
        if (BackupMirror.IsMirrorOf(_source, target.Mirror, acceptKeyless: true)) return target.Verified = true;
        // Un fichier étranger sain le reste : quick_check, qui lit tout le fichier, n'est plus relancé. Un fichier
        // illisible (verrouillé par un antivirus, un client de synchronisation) est revu à l'essai suivant.
        if (!target.Sound)
        {
            var health = DamagedMirror.Inspect(target.Mirror);
            if (health is MirrorHealth.Damaged)
            {
                DamagedMirror.SetAside(target.Mirror, now);
                DiagnosticLog.Append(_logPath, "backup-reset", "damaged");
                return target.Verified = true;
            }
            target.Sound = health is MirrorHealth.Sound;
        }
        if (!target.Refused) DiagnosticLog.Append(_logPath, "backup-refused", "foreign");
        target.Refused = true;
        return false;
    }

    /// <summary>
    /// Un miroir endommagé échouerait à chaque essai : il est écarté, et son calendrier repart de zéro pour
    /// qu'un miroir neuf soit fait à la vérification suivante. Un échec d'une autre cause (dossier absent,
    /// source illisible) laisse le miroir en place et le compte repart pour les trois essais suivants.
    /// </summary>
    private void SetAsideIfDamaged(Target target, long now)
    {
        target.Failures = 0;
        try
        {
            if (!DamagedMirror.IsDamaged(target.Mirror)) return;
            DamagedMirror.SetAside(target.Mirror, now);
            target.Plan = new BackupPlan(null);
            DiagnosticLog.Append(_logPath, "backup-reset", "damaged");
        }
        catch (Exception e)
        {
            DiagnosticLog.Append(_logPath, "backup-reset-failed", e.GetType().Name);
        }
    }

    /// <summary>Un miroir et son calendrier, lus seulement par la vérification en cours (garde <c>_running</c>).</summary>
    private sealed class Target(string mirror)
    {
        public string Mirror { get; } = mirror;
        public BackupPlan? Plan { get; set; }
        public int Failures { get; set; }
        public bool Verified { get; set; }
        public bool Refused { get; set; }
        public bool Sound { get; set; }
    }
}
