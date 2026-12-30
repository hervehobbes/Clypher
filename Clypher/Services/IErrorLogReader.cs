using Clypher.Models;

namespace Clypher.Services;

public interface IErrorLogReader
{
    /// <summary>Liste les fichiers de journal d'erreur/crash, tri décroissant par horodatage.
    /// Dossier absent → liste vide, jamais d'exception.</summary>
    Task<IReadOnlyList<ErrorLogEntry>> ListAsync(CancellationToken ct = default);

    /// <summary>Lit le contenu brut d'un fichier de journal.</summary>
    Task<string> ReadTextAsync(string filePath, CancellationToken ct = default);

    /// <summary>Supprime les fichiers correspondant aux entrées données.</summary>
    Task DeleteAllAsync(IEnumerable<ErrorLogEntry> entries, CancellationToken ct = default);

    /// <summary>Horodatage le plus récent parmi les fichiers de journal (noms de fichiers
    /// seuls, aucune lecture de contenu) ; <c>null</c> si aucun fichier.</summary>
    DateTime? GetLatestTimestamp();
}
