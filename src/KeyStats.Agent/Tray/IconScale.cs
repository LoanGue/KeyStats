namespace KeyStats.Agent.Tray;

/// <summary>
/// Taille de l'icône suivie entre deux mesures : elle n'est redessinée que si la mesure change,
/// puisque <c>WM_SETTINGCHANGE</c> arrive souvent pour d'autres réglages.
/// </summary>
internal sealed class IconScale(Func<int> measure)
{
    /// <summary>0 avant la première mesure.</summary>
    public int Size { get; private set; }

    /// <returns>Vrai si la taille vient de changer (toujours à la première mesure).</returns>
    public bool Update()
    {
        int size = measure();
        if (size == Size) return false;
        Size = size;
        return true;
    }
}
