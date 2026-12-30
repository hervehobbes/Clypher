using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Exporte l'historique actif de Clypher vers un fichier .dto relisible par
/// « Import Clips » de Ditto (SQLite nu, non chiffré).
/// </summary>
public interface IDittoExportService
{
    /// <summary>Écrit le fichier .dto et retourne le bilan de l'export.</summary>
    Task<DittoExportReport> ExportAsync(string filePath, CancellationToken ct = default);
}
