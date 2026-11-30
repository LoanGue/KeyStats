namespace KeyStats.Core.Stats;

/// <summary>
/// Condition SQL sur une période et les filtres de l'en-tête, avec ses valeurs dans l'ordre des paramètres. Elle vaut
/// pour <c>session</c> comme pour les tables par jour, qui portent les mêmes colonnes <c>day</c>, <c>app_id</c>,
/// <c>kind</c> et <c>device_id</c> ; celle de <c>key_minute</c> borne <c>ts_min</c> au lieu de <c>day</c>. Une condition
/// ajoutée derrière y met ses constantes en clair, ou ses propres paramètres après ces valeurs.
/// </summary>
public readonly record struct DayScope(string Sql, object?[] Values)
{
    /// <summary>Un filtre d'appli, de nature ou de clavier s'ajoute à la période.</summary>
    public bool Filtered { get; init; }

    /// <summary>Toute la période, sans filtre.</summary>
    public static DayScope Of(DayRange range) => new("day >= $from AND day <= $to", [range.FromDay, range.ToDay]);
}
