using Clypher.Models;

namespace Clypher.Services;

public interface ITextTransformService
{
    /// <summary>Chemin du collage : applique les règles actives en mode Systématique
    /// (IsEnabled seul ne suffit pas). Une règle au motif invalide est sautée :
    /// journalée (ErrorLog) et rapportée dans <paramref name="failures"/> s'il est
    /// fourni — elle n'interrompt jamais les suivantes.</summary>
    string Apply(string input, ICollection<TransformFailure>? failures = null);

    /// <summary>Chemin de l'aperçu de l'éditeur de règles : applique les règles fournies
    /// IsEnabled, quel que soit leur mode d'exécution — une règle « À la demande » en cours
    /// d'édition doit s'y voir. Ce n'est pas une simulation du collage (voir Apply), et les
    /// règles persistées du service ne sont pas touchées. Une règle au motif invalide est
    /// sautée : journalée et rapportée dans <paramref name="failures"/> s'il est fourni.</summary>
    string Preview(string input, IEnumerable<TransformRule> rules, ICollection<TransformFailure>? failures = null);

    IReadOnlyList<TransformRule> Rules { get; }

    void AddRule(TransformRule rule);
    void UpdateRule(TransformRule rule);
    void DeleteRule(Guid id);
    void ReorderRules(IEnumerable<TransformRule> orderedRules);
    /// <summary>Relit les règles en base et remplace l'état en mémoire (après un import
    /// JSON, qui écrit dans la table sans passer par ce service).</summary>
    void Reload();
    Task SaveAsync(CancellationToken ct = default);
    Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default);
}
