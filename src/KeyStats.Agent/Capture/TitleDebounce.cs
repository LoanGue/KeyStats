using KeyStats.Core.Analysis;
using KeyStats.Core.Focus;

namespace KeyStats.Agent.Capture;

/// <summary>
/// Retient les changements de titre seul (même fenêtre, mêmes drapeaux) jusqu'à ce que le titre tienne
/// <see cref="StableMs"/> : une fenêtre qui réécrit son titre en continu (compteur, minuterie) ne
/// laisse qu'un changement par titre stable, au lieu d'une ligne <c>focus</c> par réécriture. Tout autre
/// changement passe aussitôt et écarte le titre en attente, devenu caduc. Thread de capture seulement.
/// </summary>
internal sealed class TitleDebounce
{
    public const long StableMs = 2000;

    private FocusChange? _held;
    private long _dueMs;
    private FocusState _flags;
    private string? _published;
    private bool _has;

    public bool Holding => _held is not null;

    /// <summary>Le changement à publier tout de suite, ou nul s'il est retenu.</summary>
    public FocusChange? Offer(FocusChange change, long nowMs)
    {
        bool titleOnly = _has && IsTitleOnly(change, _flags);
        _has = true;
        _flags = change.Flags & ~FocusState.NewWindow;
        if (titleOnly)
        {
            _held = change;
            _dueMs = nowMs + StableMs;
            return null;
        }
        _held = null;
        _published = change.Title;
        return change;
    }

    /// <summary>
    /// Le titre retenu s'il a tenu assez longtemps, daté de maintenant pour rester à sa place parmi les frappes.
    /// Revenu au dernier titre publié, il est écarté : rien n'a changé.
    /// </summary>
    public FocusChange? Due(long nowMs)
    {
        if (_held is not { } held || nowMs < _dueMs) return null;
        _held = null;
        if (held.Title == _published) return null;
        _published = held.Title;
        return new FocusChange { Ms = nowMs, Exe = held.Exe, Title = held.Title, Flags = held.Flags, Product = held.Product };
    }

    /// <summary>Même fenêtre et mêmes drapeaux : une exclusion, une élévation ou tout autre drapeau passe toujours aussitôt.</summary>
    public static bool IsTitleOnly(FocusChange change, FocusState previous) =>
        (change.Flags & FocusState.NewWindow) == 0 && change.Flags == previous;
}
