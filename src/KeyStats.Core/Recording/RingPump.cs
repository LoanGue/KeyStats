using KeyStats.Core.Focus;
using KeyStats.Core.Input;

namespace KeyStats.Core.Recording;

/// <summary>Compteurs de la pompe, sans contenu.</summary>
/// <param name="Reopens">Réouvertures réussies de la base en faute ; une réouverture ratée compte dans <paramref name="Errors"/>.</param>
public readonly record struct PumpCounters(long Events, long Errors, long UnknownMarkers, long Reopens = 0);

/// <summary>
/// Côté consommateur de l'<see cref="EventRing"/>, sur le thread d'analyse : remplace chaque marqueur
/// de fenêtre par le changement publié, passe le reste au <see cref="Recorder"/> et le fait avancer.
/// Les <see cref="RecorderCommands"/> sont appliquées entre les frappes, dans l'ordre du temps.
/// Une exception est comptée pour l'événement ou la commande fautifs seuls ; les suivants passent.
/// Base en faute (<see cref="Recorder.IsFaulted"/>) : <paramref name="reopen"/> rouvre la base et
/// donne un enregistrement neuf, qui reprend la fenêtre, la pause et l'état des verrous en cours.
/// </summary>
/// <param name="reopen">Ferme la base en faute, la rouvre et y crée un enregistrement ; nul pour ne jamais rouvrir.</param>
/// <param name="devices">Remplace le numéro d'appareil de la capture par la ligne <c>device</c> ; nul pour le garder tel quel.</param>
public sealed class RingPump(EventRing ring, FocusChannel focus, Recorder recorder, RecorderCommands? commands = null,
    Func<long, Recorder>? reopen = null, DeviceRegistry? devices = null)
{
    public const int BatchSize = 256;
    /// <summary>Après une réouverture ratée, la suivante attend au moins ce délai.</summary>
    public const long ReopenIntervalMs = Recorder.FlushIntervalMs;
    // L'heure donnée au Tick a un léger retard, pour qu'une frappe encore en route ne paraisse pas en avance.
    // Un thread de capture suspendu plus longtemps entre l'horodatage et l'écriture reste possible : rare.
    public const int TickLagMs = 250;

    private readonly InputEvent[] _batch = new InputEvent[BatchSize];
    private long _lastMs = long.MinValue, _events, _errors, _unknownMarkers;
    private long _lastReopenMs = long.MinValue, _reopens;
    // Compteurs des enregistrements remplacés, pour qu'une réouverture ne les efface pas.
    private RecorderCounters _retired;
    // Dernière fenêtre passée à l'enregistrement, reprise par celui d'une base rouverte.
    private FocusChange? _lastFocus;

    /// <summary>Enregistrement en cours, remplacé après une réouverture de la base.</summary>
    public Recorder Recorder => recorder;

    /// <summary>Lu par un autre thread une fois la pompe arrêtée.</summary>
    public PumpCounters Counters =>
        new(Volatile.Read(ref _events), Volatile.Read(ref _errors), Volatile.Read(ref _unknownMarkers), Volatile.Read(ref _reopens));

    /// <summary>Compteurs de tous les enregistrements depuis le démarrage, lus une fois la pompe arrêtée.</summary>
    public RecorderCounters RecorderCounters => _retired + recorder.Counters;

    public void Drain()
    {
        for (int n; (n = ring.Read(_batch)) > 0;)
        {
            var batch = _batch.AsSpan(0, n);
            foreach (ref readonly var e in batch)
            {
                ApplyCommands(e.Ms);
                Dispatch(e);
            }
            _lastMs = Math.Max(_lastMs, batch[^1].Ms);
            Volatile.Write(ref _events, _events + n);
            // Le brut en clair ne reste pas dans le lot (la file, elle, le garde jusqu'à ce que la place resserve).
            batch.Clear();
        }
    }

    /// <param name="clockMs">Heure de l'horloge des événements (<see cref="EventClock.PeekMs"/>).</param>
    public void Tick(long clockMs)
    {
        // Une commande plus récente attend : une frappe encore en route pourrait la précéder.
        ApplyCommands(clockMs - TickLagMs);
        long now = Now(clockMs);
        recorder.Tick(now);
        if (reopen is not null && recorder.IsFaulted) Reopen(reopen, now);
    }

    /// <summary>Arrêt : toutes les commandes en attente passent, puis tout est écrit.</summary>
    public bool Close(long clockMs)
    {
        ApplyCommands(long.MaxValue);
        return recorder.Close(Now(clockMs));
    }

    private void Reopen(Func<long, Recorder> open, long nowMs)
    {
        if (_lastReopenMs != long.MinValue && nowMs - _lastReopenMs < ReopenIntervalMs && nowMs >= _lastReopenMs) return;
        _lastReopenMs = nowMs;
        Recorder next;
        try
        {
            next = open(nowMs);
        }
        catch (Exception)
        {
            // Base encore introuvable ou verrouillée, ou autre erreur : comptée comme pour un événement
            // fautif, sans faire tomber le thread d'analyse. Réessai au plus tôt dans ReopenIntervalMs.
            Volatile.Write(ref _errors, _errors + 1);
            return;
        }
        var previous = recorder;
        _retired += previous.Counters;
        recorder = next;
        // Fichier peut-être remplacé (restauration) : les appareils sont relus dans la base rouverte.
        devices?.Reset();
        next.TakeLocksFrom(previous, nowMs);
        Volatile.Write(ref _reopens, _reopens + 1);
        // Le temps depuis le dernier pouls réussi devient une pause Stopped : ses statistiques sont perdues.
        next.RecordStart(nowMs);
        if (previous.ExternalPause is var pause && pause != 0) next.BeginPause(pause, nowMs);
        if (_lastFocus is { } f) next.OnFocus(new FocusChange { Ms = nowMs, Exe = f.Exe, Title = f.Title, Flags = f.Flags, Product = f.Product });
    }

    private void ApplyCommands(long untilMs)
    {
        if (commands is null) return;
        while (commands.TryTake(untilMs, out var c))
        {
            _lastMs = Math.Max(_lastMs, c.Ms);
            bool ok = false;
            try
            {
                ok = Apply(c, _lastMs);
            }
            catch (Exception)
            {
                Volatile.Write(ref _errors, _errors + 1);
            }
            finally
            {
                commands.MarkApplied(ok);
            }
        }
    }

    /// <returns>Faux si l'écriture demandée par un <c>Flush</c> n'a pas abouti.</returns>
    private bool Apply(in RecorderCommand c, long ms)
    {
        switch (c.Kind)
        {
            case CommandKind.Pause: recorder.BeginPause(c.Reason, ms); break;
            case CommandKind.Resume: recorder.EndPause(ms); break;
            case CommandKind.DropEpoch: recorder.DropEpoch(ms); break;
            case CommandKind.SetZone: recorder.SetZone(c.Zone!, ms); break;
            case CommandKind.Flush: return recorder.Flush(ms);
        }
        return true;
    }

    /// <summary>Jamais avant le dernier événement vu, pour que le temps ne recule pas dans le Recorder.</summary>
    private long Now(long clockMs)
    {
        _lastMs = Math.Max(_lastMs, clockMs - TickLagMs);
        return _lastMs;
    }

    private void Dispatch(in InputEvent e)
    {
        try
        {
            if (e.Kind != EventKind.Focus)
                recorder.OnEvent(devices is null || e.Device == 0 ? e : devices.Persist(e));
            else if (focus.Take(e) is { } change)
            {
                _lastFocus = change;
                recorder.OnFocus(change);
            }
            else
                Volatile.Write(ref _unknownMarkers, _unknownMarkers + 1);
        }
        catch (Exception)
        {
            // Le message pourrait citer une valeur : seul le nombre d'erreurs est gardé.
            Volatile.Write(ref _errors, _errors + 1);
        }
    }
}
