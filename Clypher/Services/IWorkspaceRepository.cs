using Clypher.Models;

namespace Clypher.Services;

public interface IWorkspaceRepository
{
    /// <summary>Les workspaces non supprimés : le défaut d'abord, puis par nom (insensible à la casse).</summary>
    Task<IReadOnlyList<Workspace>> GetActiveAsync(CancellationToken ct = default);

    /// <summary>Les workspaces supprimés, du plus récent au plus ancien.</summary>
    Task<IReadOnlyList<Workspace>> GetDeletedAsync(CancellationToken ct = default);

    /// <summary>Le workspace d'id donné, quel que soit son état, ou null s'il n'existe pas.</summary>
    Task<Workspace?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Insère le workspace et renseigne son <c>Id</c>. Un nom déjà pris (casse ignorée, supprimés compris) lève une <c>SqliteException</c>.</summary>
    Task AddAsync(Workspace workspace, CancellationToken ct = default);

    /// <summary>Modifie le nom et la couleur. Sans effet sur le défaut.</summary>
    Task UpdateAsync(Workspace workspace, CancellationToken ct = default);

    /// <summary>Nombre d'entrées non supprimées du workspace.</summary>
    Task<int> CountActiveEntriesAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Met le workspace à la corbeille avec ses entrées actives (même horodatage). Les entrées des
    /// groupes protégés passent dans le défaut. Sans effet sur le défaut, un id inconnu ou un workspace déjà supprimé.
    /// </summary>
    Task SoftDeleteAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Restaure le workspace et les seules entrées mises à la corbeille avec lui. Sans effet sur le défaut,
    /// un id inconnu ou un workspace non supprimé.
    /// </summary>
    Task RestoreAsync(int id, CancellationToken ct = default);
}
