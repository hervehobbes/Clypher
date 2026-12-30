using Clypher.Models;

namespace Clypher.Services;

public interface IClipGroupRepository
{
    Task<IEnumerable<ClipGroup>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Nombre d'entrées du presse-papiers par groupe (group_id → count).
    /// Seuls les groupes ayant au moins une entrée apparaissent dans le dictionnaire.
    /// </summary>
    Task<IReadOnlyDictionary<int, int>> GetEntryCountsByGroupAsync(CancellationToken ct = default);

    Task<ClipGroup?> GetByIdAsync(int id, CancellationToken ct = default);
    Task AddAsync(ClipGroup group, CancellationToken ct = default);
    Task UpdateAsync(ClipGroup group, CancellationToken ct = default);

    /// <summary>
    /// Supprime un groupe (toujours autorisé : le flag is_deletable protège les
    /// entrées du groupe, pas le groupe lui-même). Les entrées assignées à ce
    /// groupe voient leur group_id mis à NULL (elles ne sont jamais supprimées).
    /// </summary>
    Task DeleteAsync(int id, CancellationToken ct = default);
}
