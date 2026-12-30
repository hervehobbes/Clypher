using Clypher.Models;

namespace Clypher.Services;

public interface IClipboardRepository
{
    /// <summary>
    /// Méthode centralisée de récupération des entrées avec filtrage et tri côté SQLite.
    /// </summary>
    Task<IEnumerable<ClipboardEntry>> GetEntriesAsync(EntryCriteria criteria, CancellationToken ct = default);

    Task<ClipboardEntry?> GetByIdAsync(int id, CancellationToken ct = default);
    Task AddAsync(ClipboardEntry entry, CancellationToken ct = default);
    Task UpdateAsync(ClipboardEntry entry, CancellationToken ct = default);

    /// <summary>Remplace le texte de l'entrée et efface son fragment HTML, qui ne lui
    /// correspondrait plus.</summary>
    Task UpdateContentAsync(int id, string content, CancellationToken ct = default);

    /// <summary>Incrémente paste_count et positionne last_pasted_at à datetime('now', 'localtime')
    /// pour les entrées listées, en une seule requête. Les ids en double ne comptent
    /// qu'une fois ; les ids inconnus sont ignorés ; liste vide = no-op sans requête.
    /// Ne filtre PAS les groupes protégés (la protection porte sur la suppression).</summary>
    Task MarkPastedAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default);

    /// <summary>Déplace les entrées listées vers le workspace donné, en une seule
    /// requête : tags, groupe, épinglage et dates inchangés, aucune fusion ni
    /// déduplication avec un doublon éventuel dans la cible. Les ids en double ne
    /// comptent qu'une fois ; les ids inconnus sont ignorés ; liste vide = no-op
    /// sans requête.</summary>
    Task MoveToWorkspaceAsync(IReadOnlyCollection<int> ids, int workspaceId, CancellationToken ct = default);

    /// <summary>
    /// Cherche, dans le workspace de l'entrée (entry.WorkspaceId), une entrée non
    /// supprimée (deleted_at IS NULL) au contenu identique : texte et fichiers →
    /// égalité binaire sur content (collation BINARY, la casse discrimine) ; image →
    /// length(image_data) puis égalité du BLOB. Aucun filtre is_pinned ni group_id :
    /// une entrée épinglée ou groupée est un doublon valide (comportement Ditto). Une
    /// ImageData null ou vide n'est jamais un doublon. Retourne l'id le plus récent,
    /// ou null.
    /// </summary>
    Task<int?> FindDuplicateIdAsync(ClipboardEntry entry, CancellationToken ct = default);

    /// <summary>
    /// UPDATE clipboard_entry SET captured_at = @capturedAt WHERE id = @id,
    /// avec @capturedAt = DateTime.Now (heure locale, cohérent avec AddAsync) :
    /// unique levier d'ordre pour faire remonter un doublon existant en tête,
    /// sans colonne clip_order.
    /// </summary>
    Task TouchCapturedAtAsync(int id, CancellationToken ct = default);

    /// <summary>Remplace le fragment HTML de l'entrée (null l'efface). Appelé sur un
    /// doublon : l'entrée existante prend le HTML de la dernière copie.</summary>
    Task SetHtmlDataAsync(int id, string? htmlData, CancellationToken ct = default);

    /// <summary>Passe en corbeille les entrées actives les plus anciennes du workspace
    /// par défaut au-delà de maxSize ; épinglées et groupes protégés exclus. Les
    /// autres workspaces ne sont ni comptés ni rognés.</summary>
    Task TrimAsync(int maxSize, CancellationToken ct = default);

    /// <summary>Passe deleted_at à datetime('now', 'localtime') pour l'entrée id, sauf si elle
    /// appartient à un groupe protégé (aucune action dans ce cas).</summary>
    Task SoftDeleteAsync(int id, CancellationToken ct = default);

    /// <summary>Passe deleted_at à NULL pour l'entrée id.</summary>
    Task RestoreAsync(int id, CancellationToken ct = default);

    /// <summary>Supprime définitivement (DELETE réel) l'entrée id, sauf si elle
    /// appartient à un groupe protégé.</summary>
    Task HardDeleteAsync(int id, CancellationToken ct = default);

    /// <summary>Supprime définitivement toutes les entrées supprimées depuis plus
    /// de daysThreshold jours, tous workspaces confondus. Exclut les entrées des groupes
    /// protégés. Supprime aussi les workspaces en corbeille depuis plus de daysThreshold
    /// jours qui n'ont plus aucune entrée. daysThreshold ≤ 0 = ne rien faire.
    /// Retourne le nombre d'entrées purgées.</summary>
    Task<int> PurgeDeletedAsync(int daysThreshold, CancellationToken ct = default);

    /// <summary>Ce que <see cref="EmptyTrashAsync"/> supprimerait maintenant.</summary>
    Task<TrashContents> CountTrashAsync(CancellationToken ct = default);

    /// <summary>Vide la corbeille, sans seuil d'âge : même périmètre que
    /// <see cref="PurgeDeletedAsync"/> (tous workspaces, groupes protégés exclus,
    /// workspaces en corbeille supprimés une fois vides). Retourne le nombre
    /// d'entrées supprimées.</summary>
    Task<int> EmptyTrashAsync(CancellationToken ct = default);

    /// <summary>
    /// Retourne les N entrées texte les plus récentes, pour servir de candidats
    /// à la recherche floue. Ne charge pas les métadonnées (performance).
    /// workspaceId null = tous les workspaces.
    /// </summary>
    Task<IEnumerable<ClipboardEntry>> GetRecentCandidatesAsync(
        int count, int? groupId = null, int? workspaceId = null, CancellationToken ct = default);

    /// <summary>
    /// Toutes les entrées actives (corbeille exclue), du plus récent au plus
    /// ancien, SANS le LIMIT 500 de GetEntriesAsync — pour l'export, qui ne doit
    /// pas tronquer en silence. Charge les tags, pas image_data.
    /// </summary>
    Task<IEnumerable<ClipboardEntry>> GetActiveEntriesForExportAsync(CancellationToken ct = default);

    Task<byte[]?> GetImageDataAsync(int id, CancellationToken ct = default);

    /// <summary>Fragment HTML de l'entrée, ou null (pas de HTML, ou id inconnu).</summary>
    Task<string?> GetHtmlDataAsync(int id, CancellationToken ct = default);

    /// <summary>Charge en une requête le texte intégral des entrées qui ne l'ont pas
    /// (entrées lues pour une liste) ; les autres ne sont pas touchées.</summary>
    Task LoadContentAsync(IReadOnlyCollection<ClipboardEntry> entries, CancellationToken ct = default);

    /// <summary>
    /// Liste distincte et triée alphabétiquement des applications sources présentes en base.
    /// Porte sur TOUTES les entrées, y compris les entrées supprimées logiquement
    /// (choix assumé : liste stable, indépendante du filtre État).
    /// Les entrées sans source_app (NULL ou chaîne vide) sont ignorées.
    /// workspaceId null = tous les workspaces.
    /// </summary>
    Task<IReadOnlyList<string>> GetDistinctSourceAppsAsync(int? workspaceId = null, CancellationToken ct = default);

    /// <summary>Exécute VACUUM : reconstruit le fichier de la base pour rendre
    /// au disque l'espace des pages libres. Échoue si une écriture concurrente
    /// détient un verrou sur la base.</summary>
    Task VacuumAsync(CancellationToken ct = default);

    /// <summary>Logical size of the database in bytes (page_count × page_size).</summary>
    Task<long> GetDatabaseSizeAsync(CancellationToken ct = default);
}
