using Clypher.Models;

namespace Clypher.Services;

/// <summary>Plafond du dossier <c>logs\</c> : au-delà de <see cref="MaxFiles"/> journaux,
/// les plus anciens sont sélectionnés pour suppression (appliqué au démarrage et toutes
/// les 24 h, cf. <c>App</c>). Le tri se fait sur l'horodatage parsé, jamais sur le nom :
/// le nom commence par la catégorie, un tri alphabétique mélangerait les dates.</summary>
public static class ErrorLogRetention
{
    /// <summary>Plafond en nombre de fichiers de journal. Constante interne, pas de
    /// réglage dans les Paramètres : l'onglet Erreurs offre déjà « Tout supprimer ».</summary>
    internal const int MaxFiles = 200;

    /// <summary>Renvoie les entrées à supprimer : les plus anciennes au-delà du plafond.
    /// <paramref name="maxFiles"/> inférieur ou égal à 0 → ne rien supprimer.</summary>
    public static IReadOnlyList<ErrorLogEntry> SelectForDeletion(IReadOnlyList<ErrorLogEntry> entries, int maxFiles)
    {
        if (maxFiles <= 0 || entries.Count <= maxFiles)
        {
            return [];
        }

        return entries
            .OrderBy(entry => entry.Timestamp)
            .Take(entries.Count - maxFiles)
            .ToList();
    }
}
