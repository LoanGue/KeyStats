namespace KeyStats.Core.Tests;

/// <summary>
/// Tests qui dépendent de fenêtres de reprise (verrous de fichier) ou de lectures de tube : ils tournent
/// seuls, après les collections parallèles, pour que la charge du reste de la suite ne fasse pas
/// expirer leurs délais.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingSensitive
{
    public const string Name = "Timing";
}
