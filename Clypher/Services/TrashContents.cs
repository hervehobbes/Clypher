using System.Globalization;
using Clypher.Helpers;
using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Ce que vider la corbeille supprimerait, tous workspaces confondus.</summary>
/// <param name="Entries">Entrées supprimées hors groupes protégés.</param>
/// <param name="Workspaces">Workspaces en corbeille qu'aucune entrée ne retiendrait plus.</param>
public readonly record struct TrashContents(int Entries, int Workspaces)
{
    /// <summary>Vrai si vider la corbeille ne supprimerait rien.</summary>
    public bool IsEmpty => Entries == 0 && Workspaces == 0;

    /// <summary>Le contenu en toutes lettres (« 12 éléments et 1 workspace »), parties
    /// nulles omises. Chaîne vide si <paramref name="contents"/> est vide.</summary>
    public static string Describe(TrashContents contents, CultureInfo? culture)
    {
        var entries = Part(contents.Entries,
            nameof(Strings.Common_Trash_Entries_One), nameof(Strings.Common_Trash_Entries_Many), culture);
        var workspaces = Part(contents.Workspaces,
            nameof(Strings.Common_Trash_Workspaces_One), nameof(Strings.Common_Trash_Workspaces_Many), culture);

        return (entries, workspaces) switch
        {
            ({ } e, { } w) => Format(nameof(Strings.Common_Trash_Both), culture, e, w),
            ({ } e, null) => e,
            (null, { } w) => w,
            _ => string.Empty,
        };
    }

    private static string? Part(int count, string oneKey, string manyKey, CultureInfo? culture) => count switch
    {
        0 => null,
        1 => Format(oneKey, culture, count),
        _ => Format(manyKey, culture, count),
    };

    private static string Format(string key, CultureInfo? culture, params object[] args) =>
        string.Format(AppCulture.Formatting, Strings.ResourceManager.GetString(key, culture)!, args);
}
