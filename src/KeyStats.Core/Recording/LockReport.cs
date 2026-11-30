using KeyStats.Core.Input;

namespace KeyStats.Core.Recording;

/// <summary>
/// Report des verrous dans le brut. Verr. Maj ou Verr. Num changés dans une fenêtre exclue ou un champ de mot
/// de passe n'y ont rien laissé : le recalcul relit leur état à la sortie, ou à la prochaine fenêtre enregistrée
/// si la ligne de focus a échoué ou si une pause est en cours.
/// </summary>
internal sealed class LockReport
{
    // Dernière fenêtre exclue ou champ de mot de passe, d'après ses drapeaux (pas avant la première fenêtre).
    private bool _inCountersOnlyWindow;
    // Verrous à l'entrée de cette fenêtre : seul un changement pendant son passage est reporté dans le brut.
    private LockKeys _atEntry;
    // Changement de verrous pas encore écrit dans le brut : reporté jusqu'à une fenêtre qui l'accepte.
    private bool _owed;

    /// <summary>Changement de fenêtre : retient l'état à l'entrée d'une fenêtre exclue, et un changement à sa sortie.</summary>
    public void Enter(bool countersOnly, LockKeys locks)
    {
        if (_inCountersOnlyWindow && !countersOnly && locks != _atEntry) _owed = true;
        if (!_inCountersOnlyWindow && countersOnly) _atEntry = locks;
        _inCountersOnlyWindow = countersOnly;
    }

    /// <summary>Vrai si un report est dû et que la fenêtre l'accepte ; il est alors considéré comme écrit.</summary>
    public bool TakeOwed(bool accepted)
    {
        if (!_owed || !accepted) return false;
        _owed = false;
        return true;
    }

    /// <summary>Base rouverte : un report dû, ou un changement dans la fenêtre exclue en cours, passe à celui-ci.</summary>
    public void CarryFrom(LockReport previous, LockKeys locks)
    {
        ArgumentNullException.ThrowIfNull(previous);
        _owed = previous._owed || (previous._inCountersOnlyWindow && locks != previous._atEntry);
    }
}
