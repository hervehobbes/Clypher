using System.Globalization;
using System.Windows.Data;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Converters;

public sealed class TagsToTooltipConverter : IValueConverter
{
    /// <summary>Nombre de tags listés en clair dans le tooltip avant bascule sur « … et N de
    /// plus » : au-delà, un tooltip d'une entrée très taguée déborderait de l'écran.</summary>
    public const int MaxTagsShown = 10;

    /// <summary>Met en forme les tags d'une entrée pour le tooltip de l'icône 🏷️ : un tag par
    /// ligne, plafonné à <see cref="MaxTagsShown"/>, suivi du nombre de tags restants. Rend
    /// une chaîne vide quand l'entrée n'a aucun tag (l'icône est alors masquée).</summary>
    public static string Format(IReadOnlyList<Tag>? tags, CultureInfo culture)
    {
        if (tags is null || tags.Count == 0)
            return string.Empty;

        var lines = tags.Take(MaxTagsShown).Select(t => t.Name).ToList();
        if (tags.Count > MaxTagsShown)
            lines.Add(string.Format(culture, Strings.QuickSearch_Tooltip_MoreTags, tags.Count - MaxTagsShown));
        return string.Join("\n", lines);
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Format(value as List<Tag>, culture);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
