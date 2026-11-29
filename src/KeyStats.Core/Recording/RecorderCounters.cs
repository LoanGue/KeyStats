namespace KeyStats.Core.Recording;

/// <summary>Compteurs de diagnostic de l'enregistreur : aucun contenu, seulement des nombres.</summary>
/// <param name="Batches">Lots écrits avec des données ; un lot qui ne porte que le pouls n'est pas compté.</param>
/// <param name="StatsDropped">Abandons des statistiques en attente, base en faute ou refus trop long.</param>
public readonly record struct RecorderCounters(long Batches, long WriteErrors, long RawDropped, long PausedEvents,
    long StatsDropped)
{
    /// <summary>Cumul : ceux d'un enregistrement remplacé après une réouverture de la base, plus ceux du suivant.</summary>
    public static RecorderCounters operator +(RecorderCounters a, RecorderCounters b) =>
        new(a.Batches + b.Batches, a.WriteErrors + b.WriteErrors, a.RawDropped + b.RawDropped,
            a.PausedEvents + b.PausedEvents, a.StatsDropped + b.StatsDropped);
}
