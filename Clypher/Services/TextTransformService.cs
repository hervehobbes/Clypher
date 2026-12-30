using System.Diagnostics;
using System.Text.RegularExpressions;
using Clypher.Models;

namespace Clypher.Services;

public sealed class TextTransformService : ITextTransformService
{
    /// <summary>Garde-fou anti-backtracking catastrophique : un motif comme « (a+)+$ »
    /// sur un contenu long gèlerait le thread UI sans borne. Pendant des limites du
    /// bac à sable Jint côté scripts. Interne : l'éditeur de règles valide les motifs
    /// avec exactement le même plafond que l'exécution au collage.</summary>
    internal static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    private readonly ITransformRuleRepository? _repository;
    private List<TransformRule> _rules;

    public IReadOnlyList<TransformRule> Rules => _rules.AsReadOnly();

    public TextTransformService(ITransformRuleRepository repository)
    {
        _repository = repository;
        _rules = repository.GetAll().ToList();
    }

    // For testing only
    internal TextTransformService(List<TransformRule> rules)
    {
        _rules = rules;
    }

    /// <summary>Chemin du collage : applique les règles actives en mode Systématique
    /// (IsEnabled seul ne suffit pas). Une règle au motif invalide est sautée :
    /// journalée (ErrorLog) et rapportée dans <paramref name="failures"/> s'il est
    /// fourni — elle n'interrompt jamais les suivantes.</summary>
    public string Apply(string input, ICollection<TransformFailure>? failures = null) =>
        ApplyRules(input, _rules.Where(r => r.IsEnabled && r.ExecutionMode == ExecutionMode.Systematique), failures);

    /// <summary>Chemin de l'aperçu de l'éditeur de règles : applique les règles fournies
    /// IsEnabled, quel que soit leur mode d'exécution — une règle « À la demande » en cours
    /// d'édition doit s'y voir. Ce n'est pas une simulation du collage (voir Apply), et les
    /// règles persistées du service ne sont pas touchées. Une règle au motif invalide est
    /// sautée : journalée et rapportée dans <paramref name="failures"/> s'il est fourni.</summary>
    public string Preview(string input, IEnumerable<TransformRule> rules, ICollection<TransformFailure>? failures = null) =>
        ApplyRules(input, rules.Where(r => r.IsEnabled), failures);

    private static string ApplyRules(string input, IEnumerable<TransformRule> activeRules, ICollection<TransformFailure>? failures)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var current = input;
        foreach (var rule in activeRules.Where(r => !string.IsNullOrEmpty(r.Pattern)).OrderBy(r => r.Order))
        {
            var options = RegexOptions.CultureInvariant;
            if (rule.IgnoreCase) options |= RegexOptions.IgnoreCase;
            if (rule.Multiline) options |= RegexOptions.Multiline;
            if (rule.Singleline) options |= RegexOptions.Singleline;

            var pattern = rule.IsRegex ? rule.Pattern : Regex.Escape(rule.Pattern);

            try
            {
                current = Regex.Replace(current, pattern, rule.Replacement, options, RegexTimeout);
            }
            catch (RegexMatchTimeoutException ex)
            {
                Debug.WriteLine($"Clypher: transform rule \"{rule.Name}\" skipped (timed out): {ex.Message}");
                ErrorLog.Write("transform", ex, $"Rule \"{rule.Name}\" skipped (timed out)");
                failures?.Add(new TransformFailure(TransformKind.Rule, rule.Name, TransformFailureReason.Timeout));
            }
            catch (ArgumentException ex)
            {
                Debug.WriteLine($"Clypher: transform rule \"{rule.Name}\" skipped (invalid regex): {ex.Message}");
                ErrorLog.Write("transform", ex, $"Rule \"{rule.Name}\" skipped (invalid pattern)");
                failures?.Add(new TransformFailure(TransformKind.Rule, rule.Name, TransformFailureReason.InvalidPattern));
            }
        }

        return current;
    }

    public void AddRule(TransformRule rule) => _rules.Add(rule);

    public void UpdateRule(TransformRule rule)
    {
        var index = _rules.FindIndex(r => r.Id == rule.Id);
        if (index >= 0) _rules[index] = rule;
    }

    public void DeleteRule(Guid id) => _rules.RemoveAll(r => r.Id == id);

    public void ReorderRules(IEnumerable<TransformRule> orderedRules)
    {
        var rules = orderedRules.ToList();
        for (var i = 0; i < rules.Count; i++)
        {
            rules[i].Order = i;
        }

        _rules = rules;
    }

    /// <summary>Relit les règles en base et remplace l'état en mémoire. Appelée après un
    /// import JSON, qui écrit dans la table sans passer par ce service : sans ce rechargement,
    /// le prochain SaveAsync réécrirait la liste périmée par-dessus l'import.</summary>
    public void Reload()
    {
        if (_repository is null) return;
        _rules = _repository.GetAll().ToList();
    }

    public Task SaveAsync(CancellationToken ct = default) =>
        _repository?.ReplaceAllAsync(_rules, ct) ?? Task.CompletedTask;

    public Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default) =>
        _repository?.TouchLastUsedAsync(ids, usedAt, ct) ?? Task.CompletedTask;
}
