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
    // État des verrous pas encore écrit dans le brut (un changement, ou la reprise après une réouverture) : reporté jusqu'à une fenêtre qui l'accepte.
    private bool _owed;
    // Sortie d'une fenêtre exclue en cours : le report n'est dû qu'une fois la ligne de la nouvelle fenêtre écrite.
    private bool _leaving;

    /// <summary>Changement de fenêtre, avant l'écriture de sa ligne : retient l'état à l'entrée d'une fenêtre exclue.</summary>
    public void Enter(bool countersOnly, LockKeys locks)
    {
        _leaving = _inCountersOnlyWindow && !countersOnly;
        if (!_inCountersOnlyWindow && countersOnly) _atEntry = locks;
        _inCountersOnlyWindow = countersOnly;
    }

    /// <summary>
    /// Après l'écriture de la ligne : vrai si un report est dû et que la fenêtre l'accepte ; il est alors
    /// considéré comme écrit. Une sortie de fenêtre exclue n'en crée un que si les verrous ont changé.
    /// Chaque appel suit un <see cref="Enter"/> : celui-ci remet à jour la sortie en cours, même après une exception.
    /// </summary>
    public bool TakeOwed(bool accepted, LockKeys locks)
    {
        if (_leaving && locks != _atEntry) _owed = true;
        _leaving = false;
        if (!_owed || !accepted) return false;
        _owed = false;
        return true;
    }

    /// <summary>Base rouverte : l'état des verrous est toujours reporté, un lot perdu avec la faute a pu en emporter un changement.</summary>
    public void OweAfterReopen() => _owed = true;
}
