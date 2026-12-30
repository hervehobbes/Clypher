using Clypher.Models;

namespace Clypher.Services;

public interface IImportExportService
{
    /// <summary>
    /// Exporte les entrées fournies, les groupes, ainsi que toutes les règles de
    /// transformation et tous les scripts lus en base, dans un fichier JSON.
    /// </summary>
    Task ExportAsync(
        string filePath,
        IEnumerable<ClipboardEntry> entries,
        IEnumerable<ClipGroup> groups,
        CancellationToken ct = default);

    /// <summary>
    /// Importe les entrées depuis un fichier JSON.
    /// Retourne le résumé : importées / ignorées / en erreur.
    /// An enabled rule or script that is not on demand is imported disabled, unless
    /// <paramref name="enableAutomaticTransformations"/> is true.
    /// </summary>
    Task<ImportResult> ImportAsync(
        string filePath,
        bool enableAutomaticTransformations = false,
        CancellationToken ct = default);

    /// <summary>Counts the enabled automatic rules and scripts that importing the file would add.</summary>
    Task<int> CountNewAutomaticTransformationsAsync(string filePath, CancellationToken ct = default);
}
