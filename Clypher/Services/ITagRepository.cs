using Clypher.Models;

namespace Clypher.Services;

public interface ITagRepository
{
    Task<IEnumerable<Tag>> GetAllAsync(CancellationToken ct = default);

    Task<IEnumerable<Tag>> GetForEntryAsync(int entryId, CancellationToken ct = default);

    /// <summary>Autosuggestion : préfixe, insensible à la casse, triée par nom.</summary>
    Task<IEnumerable<string>> SuggestAsync(string prefix, int maxResults, CancellationToken ct = default);

    /// <summary>Récupère le tag existant (comparaison insensible à la casse) ou le crée.</summary>
    Task<Tag> GetOrCreateAsync(string name, CancellationToken ct = default);

    Task AddTagToEntryAsync(int entryId, string tagName, CancellationToken ct = default);

    Task RemoveTagFromEntryAsync(int entryId, int tagId, CancellationToken ct = default);

    Task RemoveAllTagsFromEntryAsync(int entryId, CancellationToken ct = default);

    /// <summary>Nombre d'entrées associées à chaque tag (tagId → count ; absent = 0).</summary>
    Task<IReadOnlyDictionary<int, int>> GetEntryCountsAsync(CancellationToken ct = default);

    /// <summary>Renomme un tag. Lève <see cref="Microsoft.Data.Sqlite.SqliteException"/> si le
    /// nom est déjà pris (contrainte UNIQUE COLLATE NOCASE).</summary>
    Task RenameAsync(int tagId, string newName, CancellationToken ct = default);

    /// <summary>Marque le tag comme partagé entre les workspaces, ou le cloisonne.</summary>
    Task SetSharedAsync(int tagId, bool isShared, CancellationToken ct = default);

    /// <summary>Supprime le tag et ses associations (cascade sur entry_tag). Les entrées ne sont jamais supprimées.</summary>
    Task DeleteAsync(int tagId, CancellationToken ct = default);
}
