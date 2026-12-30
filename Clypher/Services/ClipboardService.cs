using System.IO;
using Clypher.Models;
using FuzzySharp;
using Microsoft.Data.Sqlite;

namespace Clypher.Services;

public sealed class ClipboardService : IClipboardService
{
    private readonly IClipboardRepository _repository;
    private readonly ITagRepository _tagRepository;
    private readonly AppSettingsService _settingsService;
    private readonly SemaphoreSlim _addGate = new(1, 1);

    public ClipboardService(IClipboardRepository repository, ITagRepository tagRepository, AppSettingsService settingsService)
    {
        _repository = repository;
        _tagRepository = tagRepository;
        _settingsService = settingsService;
    }

    public async Task AddEntryAsync(ClipboardEntry entry, CancellationToken ct = default)
    {
        // OnClipboardUpdated (App.xaml.cs) est async void : deux écritures du
        // presse-papiers espacées de quelques centaines de ms peuvent se chevaucher
        // pendant l'encodage PNG et l'I/O SQLite, et le SELECT de dédup lirait
        // la base avant l'insert du premier. Tout le corps est sérialisé, y compris
        // le couple SELECT FindDuplicateIdAsync + UPDATE TouchCapturedAtAsync.
        await _addGate.WaitAsync(ct);
        try
        {
            var settings = _settingsService.Current;
            if (!IsAdmitted(entry, settings)) return;

            // Le HTML suit le texte sans jamais le faire rejeter : désactivé ou trop
            // long, l'entrée part en texte seul.
            if (!settings.CaptureHtml || entry.HtmlData?.Length > settings.MaxContentLength)
            {
                entry.HtmlData = null;
            }

            // Posé avant FindDuplicateIdAsync, qui ne cherche que dans le workspace de
            // l'entrée : tout ce workspace, pas seulement la dernière entrée (comportement
            // Ditto, CClip::FindDuplicate). Doublon trouvé → aucune insertion ni trim,
            // l'existant remonte en tête via captured_at, conserve son épinglage et son
            // groupe, et prend le HTML de la dernière copie (null compris), sauf si la
            // capture du HTML est désactivée : l'existant reste alors intact.
            entry.WorkspaceId = settings.ActiveWorkspaceId;
            var duplicateId = await _repository.FindDuplicateIdAsync(entry, ct);
            if (duplicateId is not null)
            {
                await _repository.TouchCapturedAtAsync(duplicateId.Value, ct);
                if (settings.CaptureHtml)
                {
                    await _repository.SetHtmlDataAsync(duplicateId.Value, entry.HtmlData, ct);
                }
                return;
            }

            if (entry.ContentType == ContentType.Image && entry.ImageData is { Length: > 0 } imageData)
            {
                entry.ThumbnailData = ThumbnailGenerator.TryGenerate(imageData);
            }

            await _repository.AddAsync(entry, ct);
            await _repository.TrimAsync(settings.MaxHistorySize, ct);
        }
        finally
        {
            _addGate.Release();
        }
    }

    /// <summary>Vrai si la copie entre en base : type de contenu capturé, application non
    /// exclue, contenu non vide, assez court et sans secret détecté.</summary>
    private static bool IsAdmitted(ClipboardEntry entry, AppSettings settings)
    {
        // Règle d'admission par type de contenu (cf. réglage « Types de contenus capturés »).
        // Ne duplique pas la logique d'encodage : la lecture anticipée dans App.xaml.cs
        // peut court-circuiter l'encodage PNG, mais c'est ici que vit la décision de référence.
        var allowed = entry.ContentType switch
        {
            ContentType.Text => settings.CaptureText,
            ContentType.Image => settings.CaptureImages,
            ContentType.Files => settings.CaptureFiles,
            _ => true
        };
        if (!allowed) return false;

        if (entry.SourceApp is not null)
        {
            var sourceApp = Path.GetFileNameWithoutExtension(entry.SourceApp);
            if (settings.ExcludedApps.Any(app => string.Equals(app, sourceApp, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(entry.Content)) return false;

        if (entry.Content.Length > settings.MaxContentLength) return false;

        // Filet par le contenu, après les filets par la source (formats d'exclusion,
        // applications exclues) : la copie n'entre pas en base, pas même comme doublon.
        if (settings.DetectSensitiveContent
            && entry.ContentType == ContentType.Text
            && SensitiveContentDetector.Detect(entry.Content) is not null)
        {
            return false;
        }

        return true;
    }

    public Task<IEnumerable<ClipboardEntry>> GetActiveEntriesForExportAsync(CancellationToken ct = default) =>
        _repository.GetActiveEntriesForExportAsync(ct);

    public async Task<SearchResultSet> SmartSearchAsync(
        string query, SearchMode mode = SearchMode.Auto, int? groupId = null,
        EntryCriteria? criteria = null, CancellationToken ct = default)
    {
        // Fusionner les paramètres explicites avec criteria
        var effectiveCriteria = criteria ?? new EntryCriteria();
        if (groupId.HasValue)
        {
            effectiveCriteria = effectiveCriteria with { GroupId = groupId.Value };
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            var all = (await _repository.GetEntriesAsync(effectiveCriteria, ct)).ToList();
            return new SearchResultSet(all, false, 0);
        }

        // Pour la recherche avec texte, utiliser SearchText dans criteria
        effectiveCriteria = effectiveCriteria with { SearchText = query };

        List<ClipboardEntry> exactResults = [];
        if (mode is SearchMode.Exact or SearchMode.Auto)
        {
            exactResults = await TryGetEntriesAsync(effectiveCriteria, ct);

            if (mode == SearchMode.Exact)
                return new SearchResultSet(exactResults, false, 0);
            if (exactResults.Count >= 3)
                return new SearchResultSet(exactResults, false, 0);

            // FTS5 drops punctuation and matches whole word prefixes only: "%S" or "-cd"
            // is found by the literal substring, across the whole history.
            var literalResults = await TryGetEntriesAsync(
                effectiveCriteria with { SearchText = null, ContainsText = query }, ct);
            exactResults = exactResults.UnionBy(literalResults, e => e.Id).ToList();
            if (exactResults.Count >= 3)
                return new SearchResultSet(exactResults, false, 0);
        }

        var fuzzyCriteria = effectiveCriteria with { SearchText = null };
        var fuzzy = await FuzzySearchAsync(query, fuzzyCriteria.GroupId, fuzzyCriteria.WorkspaceId, ct);
        // The fuzzy pass only scores the most recent entries: exact matches stay, first.
        return fuzzy with { Entries = exactResults.UnionBy(fuzzy.Entries, e => e.Id).ToList() };
    }

    private async Task<List<ClipboardEntry>> TryGetEntriesAsync(EntryCriteria criteria, CancellationToken ct)
    {
        try
        {
            return (await _repository.GetEntriesAsync(criteria, ct)).ToList();
        }
        catch (SqliteException ex)
        {
            // The query is not logged: the search box may hold a password.
            ErrorLog.Write("search", ex);
            return [];
        }
    }

    private async Task<SearchResultSet> FuzzySearchAsync(string query, int? groupId, int? workspaceId, CancellationToken ct)
    {
        const int MaxCandidates = 200;
        const int ScoreThreshold = 60;

        var candidates = (await _repository.GetRecentCandidatesAsync(MaxCandidates, groupId, workspaceId, ct)).ToList();

        var scored = candidates
            .Select(entry =>
            {
                var score = Math.Max(
                    Fuzz.PartialRatio(query, entry.Preview),
                    Fuzz.TokenSetRatio(query, entry.Preview));

                return (entry, score);
            })
            .Where(x => x.score >= ScoreThreshold)
            .OrderByDescending(x => x.score)
            .Select(x => x.entry)
            .ToList();

        return new SearchResultSet(scored, IsFuzzyResult: true, candidates.Count);
    }

    public Task SoftDeleteEntryAsync(int id, CancellationToken ct = default) =>
        _repository.SoftDeleteAsync(id, ct);

    public Task RestoreEntryAsync(int id, CancellationToken ct = default) =>
        _repository.RestoreAsync(id, ct);

    public Task HardDeleteEntryAsync(int id, CancellationToken ct = default) =>
        _repository.HardDeleteAsync(id, ct);

    public Task<int> PurgeDeletedAsync(int daysThreshold, CancellationToken ct = default) =>
        _repository.PurgeDeletedAsync(daysThreshold, ct);

    public Task<TrashContents> CountTrashAsync(CancellationToken ct = default) =>
        _repository.CountTrashAsync(ct);

    public Task<int> EmptyTrashAsync(CancellationToken ct = default) =>
        _repository.EmptyTrashAsync(ct);

    public Task VacuumAsync(CancellationToken ct = default) =>
        _repository.VacuumAsync(ct);

    public Task<long> GetDatabaseSizeAsync(CancellationToken ct = default) =>
        _repository.GetDatabaseSizeAsync(ct);

    public Task UpdateEntryContentAsync(int id, string content, CancellationToken ct = default) =>
        _repository.UpdateContentAsync(id, content, ct);

    public Task MarkPastedAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        _repository.MarkPastedAsync(ids, ct);

    public Task MoveToWorkspaceAsync(IReadOnlyCollection<int> ids, int workspaceId, CancellationToken ct = default) =>
        _repository.MoveToWorkspaceAsync(ids, workspaceId, ct);

    public async Task PinEntryAsync(int id, bool pinned, CancellationToken ct = default)
    {
        var entry = await _repository.GetByIdAsync(id, ct);
        if (entry is null) return;

        entry.IsPinned = pinned;
        await _repository.UpdateAsync(entry, ct);
    }

    public async Task AssignGroupAsync(int entryId, int? groupId, CancellationToken ct = default)
    {
        var entry = await _repository.GetByIdAsync(entryId, ct);
        if (entry is null) return;

        entry.GroupId = groupId;
        await _repository.UpdateAsync(entry, ct);
    }

    public Task<IEnumerable<ClipboardEntry>> GetByCriteriaAsync(EntryCriteria criteria, CancellationToken ct = default) =>
        _repository.GetEntriesAsync(criteria, ct);

    public Task<IEnumerable<Tag>> GetTagsAsync(int entryId, CancellationToken ct = default) =>
        _tagRepository.GetForEntryAsync(entryId, ct);

    public Task AddTagAsync(int entryId, string tagName, CancellationToken ct = default) =>
        _tagRepository.AddTagToEntryAsync(entryId, tagName, ct);

    public Task RemoveTagAsync(int entryId, int tagId, CancellationToken ct = default) =>
        _tagRepository.RemoveTagFromEntryAsync(entryId, tagId, ct);

    public Task<IEnumerable<string>> SuggestTagsAsync(string prefix, int maxResults, CancellationToken ct = default) =>
        _tagRepository.SuggestAsync(prefix, maxResults, ct);

    public async Task<string?> ResolveTagNameAsync(string query, CancellationToken ct = default)
    {
        var allTags = (await _tagRepository.GetAllAsync(ct)).ToList();

        var exact = allTags.FirstOrDefault(t => string.Equals(t.Name, query, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact.Name;

        const int ScoreThreshold = 70; // plus haut que le contenu (60) : noms courts, faux positifs plus probables

        var best = allTags
            .Select(t => (t.Name, Score: Fuzz.Ratio(query, t.Name)))
            .Where(x => x.Score >= ScoreThreshold)
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        return best.Name; // null si aucun match (tuple par défaut)
    }

    public Task<byte[]?> GetImageDataAsync(int id, CancellationToken ct = default) =>
    _repository.GetImageDataAsync(id, ct);

    public Task<string?> GetHtmlDataAsync(int id, CancellationToken ct = default) =>
    _repository.GetHtmlDataAsync(id, ct);

    public Task EnsureContentAsync(IReadOnlyCollection<ClipboardEntry> entries, CancellationToken ct = default) =>
        _repository.LoadContentAsync(entries, ct);

    public Task<IReadOnlyList<string>> GetSourceAppsAsync(int? workspaceId, CancellationToken ct = default) =>
        _repository.GetDistinctSourceAppsAsync(workspaceId, ct);
}
