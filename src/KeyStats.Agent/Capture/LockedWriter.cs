using KeyStats.Core.Input;

namespace KeyStats.Agent.Capture;

/// <summary>
/// <see cref="RingWriter"/> dont la remise à zéro porte les verrous suivis par un <see cref="LockTracker"/>.
/// Une frappe est écrite avant d'être observée : la remise écrite juste devant elle porte l'état d'avant,
/// et c'est l'analyse qui bascule le verrou en lisant la frappe. Thread de capture seulement.
/// </summary>
internal sealed class LockedWriter
{
    private readonly RingWriter _writer;
    private LockTracker _locks;

    public LockedWriter(EventRing ring) => _writer = new RingWriter(ring, () => _locks.Current);

    public LockKeys Locks => _locks.Current;

    public void Seed(LockKeys locks) => _locks = new LockTracker(locks);

    public void MarkLost() => _writer.MarkLost();

    /// <summary>Écrit l'événement, puis observe la touche (0 hors clavier). Faux si l'événement est perdu.</summary>
    public bool Write(in InputEvent e, ushort virtualKey = 0, bool keyUp = false)
    {
        bool written = _writer.Write(e);
        Skip(virtualKey, keyUp);
        return written;
    }

    /// <summary>Touche vue mais pas écrite (injectée, ignorée ou perdue) : le verrou du système a basculé quand même.</summary>
    public void Skip(ushort virtualKey, bool keyUp)
    {
        if (virtualKey != 0) _locks.Observe(virtualKey, keyUp);
    }
}
