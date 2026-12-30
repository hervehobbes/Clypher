using Clypher.Models;

namespace Clypher.Services;

public interface IScriptRepository
{
    /// <summary>
    /// Synchrone : lue une seule fois au démarrage (~37 lignes), avant qu'un état
    /// d'initialisation asynchrone existe dans App. Les écritures restent async.
    /// </summary>
    IReadOnlyList<ClypherScript> GetAll();

    /// <summary>Remplace tout le jeu de scripts (DELETE puis INSERT), dans une transaction.</summary>
    Task ReplaceAllAsync(IEnumerable<ClypherScript> items, CancellationToken ct = default);

    Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default);
}
