using KeyStats.Core.Input;

namespace KeyStats.Core.Analysis;

/// <summary>
/// État des touches pour l'analyseur : touches enfoncées et depuis quand, touches de caractère tenues, touches
/// tenues d'un autre mode (compteurs seuls ou non) et verrous. Tampons préalloués, aucune allocation par événement.
/// </summary>
internal sealed class KeyState
{
    private readonly bool[] _down = new bool[KeyCode.Count];
    private readonly long[] _downMs = new long[KeyCode.Count];
    private readonly bool[] _textDown = new bool[KeyCode.Count];
    // Touches tenues au passage en mode compteurs seuls (ou à sa sortie) : leurs répétitions et leur
    // relâchement appartiennent à l'autre mode et sont ignorés.
    private readonly bool[] _stale = new bool[KeyCode.Count];

    /// <summary>Touches enfoncées, indexées par code : ce que lisent la traduction et le classement des majuscules.</summary>
    public ReadOnlySpan<bool> Down => _down;

    public int DownCount { get; private set; }

    /// <summary>Touches de caractère encore tenues.</summary>
    public int TextDownCount { get; private set; }

    /// <summary>Dernière touche de caractère enfoncée.</summary>
    public ushort LastTextKey { get; private set; }

    /// <summary>Relâchement de la dernière touche de caractère, <see cref="long.MinValue"/> s'il ne compte pas.</summary>
    public long LastTextUpMs { get; private set; } = long.MinValue;

    public bool CapsLock { get; private set; }

    public bool NumLock { get; private set; }

    public bool IsDown(ushort k) => _down[k];

    public bool IsStale(ushort k) => _stale[k];

    public bool IsTextDown(ushort k) => _textDown[k];

    public long DownMs(ushort k) => _downMs[k];

    /// <summary>
    /// Appui sur <paramref name="k"/> ; vrai si c'est une répétition automatique. Les verrous basculent à l'appui,
    /// même dans une appli exclue : leur état vaut pour toutes les fenêtres.
    /// </summary>
    public bool Press(ushort k, long ms)
    {
        if (_down[k]) return true;
        _down[k] = true;
        _downMs[k] = ms;
        DownCount++;
        if (k == KeyCode.CapsLock) CapsLock = !CapsLock;
        else if (k == KeyCode.NumLock) NumLock = !NumLock;
        return false;
    }

    /// <summary>La touche enfoncée produit du texte : elle compte dans les chevauchements jusqu'à son relâchement.</summary>
    public void MarkText(ushort k)
    {
        if (!_textDown[k])
        {
            _textDown[k] = true;
            TextDownCount++;
        }
        LastTextKey = k;
    }

    /// <summary>
    /// Relâchement de <paramref name="k"/> ; faux si elle n'était pas enfoncée. <paramref name="stale"/> : la touche
    /// était tenue depuis l'autre mode. Un relâchement forcé (perdu) ne date pas la fin de la dernière touche de texte.
    /// </summary>
    public bool Release(ushort k, long ms, bool forced, out bool stale)
    {
        stale = false;
        if (!_down[k]) return false;
        _down[k] = false;
        DownCount--;
        if (_textDown[k])
        {
            _textDown[k] = false;
            TextDownCount--;
            if (!forced) LastTextUpMs = ms;
        }
        stale = _stale[k];
        _stale[k] = false;
        return true;
    }

    /// <summary>
    /// Bascule de mode : les touches tenues restent enfoncées (Maj garde son effet), mais leurs répétitions et leur
    /// relâchement ne comptent plus.
    /// </summary>
    public void IsolateHeld()
    {
        for (int k = 0; k < _down.Length; k++)
            if (_down[k]) _stale[k] = true;
        LastTextUpMs = long.MinValue;
    }

    public LockKeys Locks => (CapsLock ? LockKeys.CapsLock : LockKeys.None) | (NumLock ? LockKeys.NumLock : LockKeys.None);

    /// <summary>Verrous relus, sans toucher aux touches tenues.</summary>
    public void SetLocks(LockKeys locks)
    {
        CapsLock = (locks & LockKeys.CapsLock) != 0;
        NumLock = (locks & LockKeys.NumLock) != 0;
    }

    /// <summary>Réinitialisation (verrouillage, veille, débordement) : plus rien n'est tenu, verrous relus.</summary>
    public void Clear(LockKeys locks)
    {
        Array.Clear(_down);
        Array.Clear(_stale);
        Array.Clear(_textDown);
        DownCount = TextDownCount = 0;
        LastTextUpMs = long.MinValue;
        SetLocks(locks);
    }
}
