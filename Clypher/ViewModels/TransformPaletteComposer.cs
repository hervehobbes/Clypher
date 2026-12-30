using System.Globalization;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.ViewModels;

/// <summary>Logique pure de la palette de transformations (Ctrl+Entrée) :
/// gestion des rangs de cochage (l'ordre de cochage est l'ordre d'exécution)
/// et composition des contenus du collage (systématiques puis cochées).</summary>
internal static class TransformPaletteComposer
{
    /// <summary>Bascule la coche de l'item d'indice donné et maintient les rangs
    /// denses à partir de 1 : cochage → rang = (nombre de cochés) + 1 ;
    /// décochage → les items de rang supérieur sont décrémentés (décocher
    /// renumérote le reste). Ne touche pas à l'état coché des autres items.</summary>
    public static void Toggle(IReadOnlyList<TransformPaletteItem> items, int index)
    {
        var item = items[index];
        if (item.IsChecked)
        {
            var removedRank = item.Rank;
            item.IsChecked = false;
            item.Rank = 0;
            foreach (var other in items)
            {
                if (other.IsChecked && other.Rank > removedRank) other.Rank--;
            }
        }
        else
        {
            item.Rank = items.Count(i => i.IsChecked) + 1;
            item.IsChecked = true;
        }
    }

    /// <summary>Items cochés, dans l'ordre de rang (= ordre de cochage).</summary>
    public static IReadOnlyList<TransformPaletteItem> CheckedInRankOrder(
        IReadOnlyList<TransformPaletteItem> items) =>
        items.Where(i => i.IsChecked).OrderBy(i => i.Rank).ToList();

    /// <summary>Tri par récence d'une section de la palette :
    /// transformations utilisées d'abord (la plus récente en tête), jamais
    /// utilisées ensuite dans l'ordre de déclaration (<see cref="TransformPaletteItem.Order"/>) ;
    /// égalité de date départagée par ce même ordre. Pur : nouvelle liste,
    /// l'entrée n'est pas modifiée. Le rang de cochage n'y paraît pas — l'ordre
    /// d'exécution reste l'ordre de cochage.</summary>
    public static IReadOnlyList<TransformPaletteItem> SortByRecency(
        IReadOnlyList<TransformPaletteItem> items) =>
        items.OrderByDescending(i => i.LastUsedAt.HasValue)
             .ThenByDescending(i => i.LastUsedAt)
             .ThenBy(i => i.Order)
             .ToList();

    /// <summary>Items dont un mot du nom commence par <paramref name="query"/>, casse et
    /// accents ignorés, dans l'ordre reçu ; une frappe vide garde tout. Pur : les items
    /// ne sont pas modifiés, l'état de coche n'intervient pas.</summary>
    public static IReadOnlyList<TransformPaletteItem> FilterByName(
        IReadOnlyList<TransformPaletteItem> items, string query, CultureInfo culture) =>
        items.Where(i => LabelMatcher.MatchesAllWords(query, culture, i.Name, i.Name)).ToList();

    /// <summary>Libellés « N. Nom » de la confirmation, numérotés
    /// dans l'ordre reçu — l'appelant passe <see cref="CheckedInRankOrder"/> :
    /// le récapitulatif affiche l'ordre réel d'exécution.</summary>
    public static IReadOnlyList<string> BuildRecapLines(IReadOnlyList<TransformPaletteItem> transforms) =>
        transforms.Select((t, i) => $"{i + 1}. {t.Name}").ToList();

    /// <summary>Décompte « Sur N entrée(s) sélectionnée(s). », accordé au singulier
    /// comme au pluriel (0 et tout N > 1 → pluriel). Toujours affiché, même pour
    /// une seule entrée.</summary>
    public static string BuildEntryCountText(int entryCount) =>
        entryCount == 1
            ? string.Format(AppCulture.Formatting, Strings.QuickSearch_Palette_Status_OneEntry, entryCount)
            : string.Format(AppCulture.Formatting, Strings.QuickSearch_Palette_Status_ManyEntries, entryCount);

    /// <summary>Texte soumis à l'aperçu : au-delà de
    /// <paramref name="maxChars"/> caractères, les premiers suivis de « … ».
    /// La troncature a lieu AVANT transformation : le coût d'un aperçu recalculé
    /// à chaque cochage reste borné, au prix d'un aperçu qui peut différer du
    /// collage réel pour une transformation dépendant de la fin du texte.</summary>
    public static string TruncateForPreview(string? content, int maxChars)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;
        return content.Length <= maxChars ? content : content[..maxChars] + "…";
    }

    /// <summary>Note de l'aperçu quand la sélection dépasse une entrée : l'aperçu
    /// ne montre que la première. Une seule entrée (ou aucune) → pas de note.</summary>
    public static string BuildPreviewNote(int entryCount) =>
        entryCount <= 1
            ? string.Empty
            : string.Format(AppCulture.Formatting, Strings.QuickSearch_Palette_Status_PreviewFirst, entryCount);

    /// <summary>
    /// Contenus à coller pour les entrées reçues (sélection de collage multiple) :
    /// chaque entrée texte passe <paramref name="applySystematic"/> (règles puis
    /// scripts Systématique — exactement le chemin d'Alt+Entrée) PUIS chaque
    /// transformation cochée, dans l'ordre de rang, via
    /// <paramref name="applyManual"/> qui reçoit le texte courant (une
    /// transformation voit le résultat des précédentes). Les entrées fichiers
    /// sont reprises telles quelles ; les autres types (images) sont ignorés.
    /// Aucune transformation cochée → contenu identique au collage multiple
    /// simple. Les délégués font l'application réelle (règles, scripts) ;
    /// cette méthode n'orchestre que l'ordre et le filtrage par type.
    /// </summary>
    public static async Task<IReadOnlyList<string?>> ComposeContentsAsync(
        IReadOnlyList<ClipboardEntry> entries,
        IReadOnlyList<TransformPaletteItem> manualTransforms,
        Func<ClipboardEntry, string, Task<string>> applySystematic,
        Func<ClipboardEntry, string, TransformPaletteItem, Task<string>> applyManual)
    {
        var contents = new List<string?>(entries.Count);
        foreach (var entry in entries)
        {
            switch (entry.ContentType)
            {
                case ContentType.Text:
                    var current = await applySystematic(entry, entry.Content);
                    foreach (var transform in manualTransforms)
                    {
                        current = await applyManual(entry, current, transform);
                    }
                    contents.Add(current);
                    break;

                case ContentType.Files:
                    contents.Add(entry.Content);
                    break;

                    // Image (et tout autre type) : ignorée — GetMultiPasteEntries les
                    // exclut déjà ; ce filtre de sécurité garde le contrat vrai ici.
            }
        }
        return contents;
    }
}
