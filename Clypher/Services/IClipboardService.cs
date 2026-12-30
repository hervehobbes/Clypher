using Clypher.Models;

namespace Clypher.Services;

public interface IClipboardService
{
    Task AddEntryAsync(ClipboardEntry entry, CancellationToken ct = default);

    /// <summary>Toutes les entrées actives, sans plafond, texte intégral et tags chargés :
    /// pour l'export.</summary>
    Task<IEnumerable<ClipboardEntry>> GetActiveEntriesForExportAsync(CancellationToken ct = default);

    /// <summary>
    /// Recherche intelligente : FTS5 d'abord, passe fuzzy en fallback si besoin.
    /// </summary>
    Task<SearchResultSet> SmartSearchAsync(
        string query, SearchMode mode = SearchMode.Auto, int? groupId = null,
        EntryCriteria? criteria = null, CancellationToken ct = default);

    Task SoftDeleteEntryAsync(int id, CancellationToken ct = default);
    Task RestoreEntryAsync(int id, CancellationToken ct = default);
    Task HardDeleteEntryAsync(int id, CancellationToken ct = default);
    Task<int> PurgeDeletedAsync(int daysThreshold, CancellationToken ct = default);

    /// <summary>Ce que <see cref="EmptyTrashAsync"/> supprimerait maintenant.</summary>
    Task<TrashContents> CountTrashAsync(CancellationToken ct = default);

    /// <summary>Vide toute la corbeille (cf. IClipboardRepository.EmptyTrashAsync).
    /// Retourne le nombre d'entrées supprimées.</summary>
    Task<int> EmptyTrashAsync(CancellationToken ct = default);

    /// <summary>Compacte la base (VACUUM).</summary>
    Task VacuumAsync(CancellationToken ct = default);

    /// <summary>Logical size of the database in bytes.</summary>
    Task<long> GetDatabaseSizeAsync(CancellationToken ct = default);
    Task UpdateEntryContentAsync(int id, string content, CancellationToken ct = default);

    /// <summary>Incrémente les compteurs d'usage (paste_count, last_pasted_at) des
    /// entrées listées — appelé au moment du collage, jamais à la capture.</summary>
    Task MarkPastedAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default);

    /// <summary>Déplace les entrées listées vers le workspace donné : tags, groupe,
    /// épinglage et dates inchangés, sans fusion avec un doublon éventuel dans la
    /// cible.</summary>
    Task MoveToWorkspaceAsync(IReadOnlyCollection<int> ids, int workspaceId, CancellationToken ct = default);
    Task PinEntryAsync(int id, bool pinned, CancellationToken ct = default);
    Task AssignGroupAsync(int entryId, int? groupId, CancellationToken ct = default);

    /// <summary>Récupère les entrées selon des critères (wrapper fin vers le repo). Utilisé par la recherche par tags.</summary>
    Task<IEnumerable<ClipboardEntry>> GetByCriteriaAsync(EntryCriteria criteria, CancellationToken ct = default);

    Task<IEnumerable<Tag>> GetTagsAsync(int entryId, CancellationToken ct = default);
    Task AddTagAsync(int entryId, string tagName, CancellationToken ct = default);
    Task RemoveTagAsync(int entryId, int tagId, CancellationToken ct = default);

    /// <summary>Autosuggestion de tags par préfixe (insensible à la casse).</summary>
    Task<IEnumerable<string>> SuggestTagsAsync(string prefix, int maxResults, CancellationToken ct = default);

    /// <summary>Résout un tag saisi vers un nom existant : correspondance exacte d'abord,
    /// puis correction floue (FuzzySharp). Retourne null si aucun tag suffisamment proche.</summary>
    Task<string?> ResolveTagNameAsync(string query, CancellationToken ct = default);

    Task<byte[]?> GetImageDataAsync(int id, CancellationToken ct = default);

    /// <summary>Fragment HTML de l'entrée, ou null (pas de HTML, ou id inconnu).</summary>
    Task<string?> GetHtmlDataAsync(int id, CancellationToken ct = default);

    /// <summary>Charge le texte intégral des entrées de liste, à appeler avant tout
    /// usage de Content (coller, éditer, transformer, exporter).</summary>
    Task EnsureContentAsync(IReadOnlyCollection<ClipboardEntry> entries, CancellationToken ct = default);

    /// <summary>Applications sources distinctes, triées, pour alimenter le filtre par application.
    /// workspaceId null = tous les workspaces.</summary>
    Task<IReadOnlyList<string>> GetSourceAppsAsync(int? workspaceId, CancellationToken ct = default);
}
