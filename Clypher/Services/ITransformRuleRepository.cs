using Clypher.Models;

namespace Clypher.Services;

public interface ITransformRuleRepository
{
    /// <summary>
    /// Synchrone : lue une seule fois au démarrage (~37 lignes), avant qu'un état
    /// d'initialisation asynchrone existe dans App. Les écritures restent async.
    /// </summary>
    IReadOnlyList<TransformRule> GetAll();

    /// <summary>Remplace tout le jeu de règles (DELETE puis INSERT), dans une transaction.</summary>
    Task ReplaceAllAsync(IEnumerable<TransformRule> items, CancellationToken ct = default);

    Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default);
}
