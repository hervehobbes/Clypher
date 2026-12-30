using System.Diagnostics;
using Clypher.Models;
using Jint;
using Jint.Native;

namespace Clypher.Services;

public sealed class ScriptingService : IScriptingService
{
    private readonly IScriptRepository? _repository;
    private List<ClypherScript> _scripts;

    public IReadOnlyList<ClypherScript> Scripts => _scripts.AsReadOnly();

    public ScriptingService(IScriptRepository repository)
    {
        _repository = repository;
        _scripts = repository.GetAll().ToList();
    }

    // Constructeur interne pour les tests
    internal ScriptingService(List<ClypherScript> scripts)
    {
        _scripts = scripts;
    }

    /// <summary>Exécute le code de script fourni sur le contenu donné (panneau de test
    /// de l'éditeur) — aucune notion de moment d'exécution, aucun nom de script :
    /// une erreur est journalée (ErrorLog) mais rien n'est rapporté.</summary>
    public Task<string> ExecuteAsync(string script, string content, CancellationToken ct = default) =>
        ExecuteScriptAsync(script, content, entry: null, ct);

    /// <summary>Applique les scripts actifs Systématique dans l'ordre. Un script qui
    /// lève est sauté : journalé (ErrorLog) et rapporté dans
    /// <paramref name="failures"/> s'il est fourni — il n'interrompt jamais les
    /// suivants et le contenu repart inchangé de l'étape fautive.</summary>
    public async Task<string> ApplySystematicAsync(ClipboardEntry entry, ICollection<TransformFailure>? failures = null, CancellationToken ct = default)
    {
        var activeScripts = _scripts
            .Where(s => s.IsEnabled && s.ExecutionMode == ExecutionMode.Systematique)
            .OrderBy(s => s.Order);

        var current = entry.Content;
        foreach (var script in activeScripts)
        {
            current = await ExecuteScriptAsync(script.Code, current, entry, ct, script.Name, failures);
        }

        return current;
    }

    /// <summary>Chemin de la palette « À la demande » (Ctrl+Entrée) : exécute le
    /// script fourni sur le contenu courant de l'entrée, avec le même contexte
    /// d'entrée que le chemin systématique (entry exposé au script). Ne filtre
    /// rien : la palette ne liste que des scripts actifs « À la demande ». Un
    /// script qui lève laisse le contenu inchangé : journalé (ErrorLog) et
    /// rapporté dans <paramref name="failures"/> s'il est fourni.</summary>
#pragma warning disable S2325, CA1822 // Méthode du service injecté, appelée sur l'instance
    public Task<string> ApplyOnDemandAsync(ClypherScript script, ClipboardEntry entry, ICollection<TransformFailure>? failures = null, CancellationToken ct = default)
        => ExecuteScriptAsync(script.Code, entry.Content, entry, ct, script.Name, failures);
#pragma warning restore S2325, CA1822

    public void AddScript(ClypherScript script) => _scripts.Add(script);

    public void UpdateScript(ClypherScript script)
    {
        var index = _scripts.FindIndex(s => s.Id == script.Id);
        if (index >= 0) _scripts[index] = script;
    }

    public void DeleteScript(Guid id) => _scripts.RemoveAll(s => s.Id == id);

    public void ReorderScripts(IEnumerable<ClypherScript> orderedScripts)
    {
        var scripts = orderedScripts.ToList();
        for (var i = 0; i < scripts.Count; i++)
        {
            scripts[i].Order = i;
        }

        _scripts = scripts;
    }

    private static Task<string> ExecuteScriptAsync(
        string code,
        string content,
        ClipboardEntry? entry,
        CancellationToken ct,
        string? scriptName = null,
        ICollection<TransformFailure>? failures = null)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            var engine = new Engine(options =>
            {
                options.LimitMemory(4 * 1024 * 1024);
                options.TimeoutInterval(TimeSpan.FromSeconds(5));
                options.MaxStatements(50_000);
                options.Strict();
            });

            engine.SetValue("input", content);
            engine.SetValue("entry", entry is null ? JsValue.Null : new
            {
                sourceApp = entry.SourceApp ?? string.Empty,
                contentType = entry.ContentType.ToString().ToLowerInvariant(),
                capturedAt = entry.CapturedAt.ToString("o"),
                isPinned = entry.IsPinned,
            });
            engine.SetValue("console", new { log = (Action<object?>)(msg => Debug.WriteLine($"[Clypher Script] {msg}")) });

            var wrappedCode = $"(function() {{ {code} }})()";
            var result = engine.Evaluate(wrappedCode);

            return Task.FromResult(result.IsString() ? result.AsString() : content);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Clypher Script] Runtime error: {ex.Message}");
            ErrorLog.Write("script", ex, scriptName is null
                ? "Unnamed script skipped (runtime error)"
                : $"Script \"{scriptName}\" skipped (runtime error)");
            // Sans nom (panneau de test), rien à rapporter : l'appelant n'a pas
            // de ligne de palette à afficher pour du code brut.
            if (scriptName is not null)
            {
                failures?.Add(new TransformFailure(TransformKind.Script, scriptName, TransformFailureReason.ScriptError));
            }
            return Task.FromResult(content);
        }
    }

    /// <summary>Relit les scripts en base et remplace l'état en mémoire. Appelée après un
    /// import JSON, qui écrit dans la table sans passer par ce service : sans ce rechargement,
    /// le prochain SaveAsync réécrirait la liste périmée par-dessus l'import.</summary>
    public void Reload()
    {
        if (_repository is null) return;
        _scripts = _repository.GetAll().ToList();
    }

    public Task SaveAsync(CancellationToken ct = default) =>
        _repository?.ReplaceAllAsync(_scripts, ct) ?? Task.CompletedTask;

    public Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default) =>
        _repository?.TouchLastUsedAsync(ids, usedAt, ct) ?? Task.CompletedTask;
}
