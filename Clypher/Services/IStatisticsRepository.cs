using Clypher.Models;

namespace Clypher.Services;

public interface IStatisticsRepository
{
    /// <summary>Nombre d'entrées copiées par mois (<c>AAAA-MM</c>), du plus récent au plus ancien.
    /// Inclut les entrées soft-deleted (aucun filtre sur <c>deleted_at</c>).
    /// workspaceId null = tous les workspaces.</summary>
    Task<IReadOnlyList<StatBucket>> GetCountByMonthAsync(int? workspaceId = null, CancellationToken ct = default);

    /// <summary>Nombre d'entrées copiées par type de contenu, trié par nombre décroissant.
    /// Inclut les entrées soft-deleted (aucun filtre sur <c>deleted_at</c>).
    /// workspaceId null = tous les workspaces.</summary>
    Task<IReadOnlyList<StatBucket>> GetCountByTypeAsync(int? workspaceId = null, CancellationToken ct = default);

    /// <summary>Nombre d'entrées copiées par application source, trié par nombre décroissant.
    /// Les entrées sans application (<c>source_app</c> nul/vide) sont agrégées sous un
    /// libellé vide, que l'appelant traduit. Inclut les entrées soft-deleted (aucun filtre
    /// sur <c>deleted_at</c>).
    /// workspaceId null = tous les workspaces.</summary>
    Task<IReadOnlyList<StatBucket>> GetCountByAppAsync(int? workspaceId = null, CancellationToken ct = default);
}
