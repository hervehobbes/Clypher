using Clypher.Models;

namespace Clypher.Helpers;

/// <summary>Traduit un <see cref="EntryPeriodFilter"/> en bornes de dates sur
/// <c>captured_at</c>. La borne haute est EXCLUSIVE : elle vaut le lendemain à minuit,
/// ce qui inclut toute la journée sans dépendre de la précision stockée.</summary>
public static class PeriodRange
{
    /// <summary>Bornes du filtre, relatives au jour donné. (null, null) = aucun filtre.
    /// <paramref name="today"/> doit être une date locale (captured_at est écrit en
    /// heure locale) et se prend en paramètre pour rester testable.
    /// <paramref name="customFrom"/> / <paramref name="customTo"/> ne servent qu'au
    /// filtre <see cref="EntryPeriodFilter.Custom"/>.</summary>
    public static (DateTime? From, DateTime? ToExclusive) Resolve(
        EntryPeriodFilter filter, DateTime today,
        DateTime? customFrom = null, DateTime? customTo = null) =>
        filter switch
        {
            EntryPeriodFilter.Today => (today.Date, today.Date.AddDays(1)),
            EntryPeriodFilter.Last7Days => (today.Date.AddDays(-6), today.Date.AddDays(1)),
            // Fin incluse : la borne haute est le lendemain à minuit, comme les presets.
            EntryPeriodFilter.Custom => (customFrom?.Date, customTo?.Date.AddDays(1)),
            _ => (null, null),
        };

    /// <summary>Vrai si la plage personnalisée est utilisable : deux dates posées et
    /// début au plus tard le jour de fin (même jour admis).</summary>
    public static bool IsValidCustomRange(DateTime? from, DateTime? to) =>
        from is { } f && to is { } t && f.Date <= t.Date;
}
