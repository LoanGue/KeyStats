namespace KeyStats.Core.Recording;

/// <summary>Compteurs de diagnostic de l'enregistreur : aucun contenu, seulement des nombres.</summary>
/// <param name="Batches">Lots écrits avec des données ; un lot qui ne porte que le pouls n'est pas compté.</param>
/// <param name="StatsDropped">Abandons des statistiques en attente, base en faute ou refus trop long.</param>
public readonly record struct RecorderCounters(long Batches, long WriteErrors, long RawDropped, long PausedEvents,
    long StatsDropped);
