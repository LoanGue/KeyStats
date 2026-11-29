using KeyStats.Core.Input;

namespace KeyStats.Agent.Capture;

/// <summary>
/// État de Verr Maj et Verr Num suivi depuis les frappes Raw Input. Le thread de capture ne reçoit
/// aucun <c>WM_KEYDOWN</c> : son état de clavier synchronisé (<c>GetKeyState</c>) ne bouge pas après
/// le démarrage. Il sert seulement de point de départ, puis chaque appui (hors répétition) bascule
/// le verrou, frappe injectée comprise, puisqu'elle bascule aussi celui du système. Thread de capture seulement.
/// </summary>
internal struct LockTracker(LockKeys initial)
{
    public const ushort VK_CAPITAL = 0x14, VK_NUMLOCK = 0x90;

    private LockKeys _held;

    public LockKeys Current { get; private set; } = initial;

    public void Observe(ushort virtualKey, bool keyUp)
    {
        LockKeys key = virtualKey switch
        {
            VK_CAPITAL => LockKeys.CapsLock,
            VK_NUMLOCK => LockKeys.NumLock,
            _ => LockKeys.None,
        };
        if (key == LockKeys.None) return;
        if (keyUp)
            _held &= ~key;
        else if ((_held & key) == 0)
        {
            _held |= key;
            Current ^= key;
        }
    }
}
