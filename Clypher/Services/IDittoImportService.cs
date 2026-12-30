using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Importe les clips d'une base Ditto (SQLite) dans l'historique Clypher.
/// </summary>
public interface IDittoImportService
{
    /// <summary>
    /// Chemin par défaut de la base Ditto (%APPDATA%\Ditto\Ditto.db),
    /// ou null si le fichier n'existe pas.
    /// </summary>
    string? TrouverBaseParDefaut();

    /// <summary>
    /// Lit la base et insère les clips (insertion brute, sans déduplication
    /// ni trim : MaxHistorySize est délibérément ignoré à l'import).
    /// </summary>
    Task<DittoImportReport> ImporterAsync(string cheminBase, CancellationToken ct = default);
}
