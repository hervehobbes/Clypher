namespace Clypher.Models;

/// <summary>Période de capture filtrée. La valeur neutre est <see cref="All"/>.</summary>
public enum EntryPeriodFilter
{
    /// <summary>Aucun filtre de période.</summary>
    All,
    /// <summary>Entrées capturées aujourd'hui (jour civil local).</summary>
    Today,
    /// <summary>Aujourd'hui et les six jours civils précédents.</summary>
    Last7Days,
    /// <summary>Plage de dates choisie par l'utilisateur (bornes dans le ViewModel).</summary>
    Custom,
}
