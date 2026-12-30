using System.IO;
using System.Text.Json;
using Clypher.Models;

namespace Clypher.Services;

public sealed class ImportExportService : IImportExportService
{
    private readonly IClipboardRepository _clipboardRepository;
    private readonly IClipGroupRepository _groupRepository;
    private readonly ITagRepository _tagRepository;
    private readonly ITransformRuleRepository _transformRuleRepository;
    private readonly IScriptRepository _scriptRepository;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly Random _random;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public ImportExportService(
        IClipboardRepository clipboardRepository,
        IClipGroupRepository groupRepository,
        ITagRepository tagRepository,
        ITransformRuleRepository transformRuleRepository,
        IScriptRepository scriptRepository,
        IWorkspaceRepository workspaceRepository,
        Random? random = null)
    {
        _clipboardRepository = clipboardRepository;
        _groupRepository = groupRepository;
        _tagRepository = tagRepository;
        _transformRuleRepository = transformRuleRepository;
        _scriptRepository = scriptRepository;
        _workspaceRepository = workspaceRepository;
        _random = random ?? Random.Shared;
    }

    public async Task ExportAsync(
        string filePath,
        IEnumerable<ClipboardEntry> entries,
        IEnumerable<ClipGroup> groups,
        CancellationToken ct = default)
    {
        var groupNames = groups.ToDictionary(g => g.Id, g => g.Name);
        var activeWorkspaces = await _workspaceRepository.GetActiveAsync(ct);
        // Le défaut n'a pas de nom en base : il ne peut pas figurer dans cette table,
        // et ses entrées exporteront workspaceName null — le marqueur i18n du format,
        // qui fait qu'un fichier exporté en français se réimporte en anglais.
        var workspaceNames = activeWorkspaces
            .Where(w => w.Name is not null)
            .ToDictionary(w => w.Id, w => w.Name!);

        var exportEntries = new List<ExportEntry>();
        foreach (var entry in entries.Where(e => e.DeletedAt is null))
        {
            byte[]? imageData = null;
            if (entry.ContentType == ContentType.Image)
            {
                // GetActiveEntriesForExportAsync ne charge pas image_data :
                // les octets doivent être relus par id. Le ?? évite l'aller-retour SQLite quand
                // l'appelant a déjà les octets en main.
                imageData = entry.ImageData
                    ?? await _clipboardRepository.GetImageDataAsync(entry.Id, ct);
            }

            // Même raison que l'image : GetActiveEntriesForExportAsync ne charge pas html_data.
            string? htmlData = null;
            if (entry.ContentType == ContentType.Text)
            {
                htmlData = entry.HtmlData
                    ?? await _clipboardRepository.GetHtmlDataAsync(entry.Id, ct);
            }

            exportEntries.Add(new ExportEntry
            {
                Content = entry.Content,
                ContentType = entry.ContentType.ToString(),
                SourceApp = entry.SourceApp,
                CapturedAt = entry.CapturedAt,
                IsPinned = entry.IsPinned,
                GroupName = entry.GroupId.HasValue && groupNames.TryGetValue(entry.GroupId.Value, out var name)
                    ? name
                    : null,
                WorkspaceName = entry.WorkspaceId != Workspace.DefaultId && workspaceNames.TryGetValue(entry.WorkspaceId, out var workspaceName)
                    ? workspaceName
                    : null,
                Tags = entry.Tags.Select(t => t.Name).ToList(),
                ImageData = imageData,
                HtmlData = htmlData,
            });
        }

        var tags = await _tagRepository.GetAllAsync(ct);

        var exportFile = new ExportFile
        {
            // Tous les groupes (y compris vides) avec leurs drapeaux de protection et de
            // partage, afin qu'un export/réimport les préserve, groupes vides compris.
            Groups = groups.Select(g => new ExportGroup
            {
                Name = g.Name,
                IsDeletable = g.IsDeletable,
                IsShared = g.IsShared,
            }).ToList(),
            // Seuls les actifs hors défaut : le défaut n'a pas de nom exportable,
            // une entrée sans workspaceName y retourne à l'import.
            Workspaces = activeWorkspaces
                .Where(w => !w.IsDefault)
                .Select(w => new ExportWorkspace
                {
                    Name = w.Name ?? string.Empty,
                    Color = w.Color,
                }).ToList(),
            // Tous les tags, même sans entrée, avec leur partage : les noms portés par les
            // entrées ne disent pas qu'un tag est partagé.
            Tags = tags.Select(t => new ExportTag { Name = t.Name, IsShared = t.IsShared }).ToList(),
            Entries = exportEntries,
            TransformRules = _transformRuleRepository.GetAll().Select(r => new ExportRule
            {
                Id = r.Id,
                Name = r.Name,
                Pattern = r.Pattern,
                Replacement = r.Replacement,
                IsRegex = r.IsRegex,
                IgnoreCase = r.IgnoreCase,
                Multiline = r.Multiline,
                Singleline = r.Singleline,
                IsEnabled = r.IsEnabled,
                ExecutionMode = r.ExecutionMode,
                Order = r.Order,
            }).ToList(),
            Scripts = _scriptRepository.GetAll().Select(s => new ExportScript
            {
                Id = s.Id,
                Name = s.Name,
                Code = s.Code,
                ExecutionMode = s.ExecutionMode,
                IsEnabled = s.IsEnabled,
                Order = s.Order,
            }).ToList(),
        };

        await using var stream = File.Create(filePath);
        await JsonSerializer.SerializeAsync(stream, exportFile, JsonOptions, ct);
    }

    public async Task<ImportResult> ImportAsync(
        string filePath,
        bool enableAutomaticTransformations = false,
        CancellationToken ct = default)
    {
        var file = await ReadExportFileAsync(filePath, ct);

        var groupsByName = (await _groupRepository.GetAllAsync(ct))
            .ToDictionary(g => g.Name, g => g.Id, StringComparer.OrdinalIgnoreCase);

        // Table nom → id, casse ignorée, actifs et supprimés compris : le nom d'un
        // workspace en corbeille est réservé. Le booléen dit s'il faut le restaurer
        // avant usage ; il repasse à faux dès la restauration, pour ne la faire qu'une fois.
        var workspacesByName = new Dictionary<string, (int Id, bool Deleted)>(StringComparer.OrdinalIgnoreCase);
        foreach (var workspace in (await _workspaceRepository.GetActiveAsync(ct)).Where(w => w.Name is not null))
        {
            workspacesByName[workspace.Name!] = (workspace.Id, Deleted: false);
        }
        foreach (var workspace in (await _workspaceRepository.GetDeletedAsync(ct)).Where(w => w.Name is not null))
        {
            workspacesByName[workspace.Name!] = (workspace.Id, Deleted: true);
        }

        await ImportGroupsAsync(file.Groups, groupsByName, ct);
        await ImportTagSectionAsync(file.Tags, ct);
        await ImportWorkspacesAsync(file, workspacesByName, ct);

        // Lu après les restaurations : un workspace restauré récupère les entrées
        // supprimées avec lui, qui doivent compter comme existantes. La dédup est par
        // workspace : le même (contenu, date) peut exister dans plusieurs workspaces.
        var existing = (await _clipboardRepository.GetActiveEntriesForExportAsync(ct))
            .Select(e => (e.WorkspaceId, e.Content, e.CapturedAt))
            .ToHashSet();

        var imported = 0;
        var skipped = 0;
        var failed = 0;

        foreach (var exportEntry in file.Entries)
        {
            try
            {
                if (string.IsNullOrEmpty(exportEntry.Content))
                {
                    throw new InvalidOperationException("Missing content.");
                }

                var workspaceId = await ResolveWorkspaceIdAsync(exportEntry.WorkspaceName, null, workspacesByName, ct);

                if (existing.Contains((workspaceId, exportEntry.Content, exportEntry.CapturedAt)))
                {
                    skipped++;
                    continue;
                }

                var groupId = await ResolveGroupIdAsync(exportEntry.GroupName, groupsByName, ct);
                var entry = ToClipboardEntry(exportEntry, groupId);
                entry.WorkspaceId = workspaceId;
                await _clipboardRepository.AddAsync(entry, ct);
                await ImportTagsAsync(entry.Id, exportEntry.Tags, ct);

                existing.Add((workspaceId, entry.Content, entry.CapturedAt));
                imported++;
            }
            catch
            {
                failed++;
            }
        }

        var importedRules = await ImportTransformRulesAsync(file.TransformRules, enableAutomaticTransformations, ct);
        var importedScripts = await ImportScriptsAsync(file.Scripts, enableAutomaticTransformations, ct);

        return new ImportResult(imported, skipped, failed, importedRules, importedScripts);
    }

    /// <summary>Counts the enabled automatic rules and scripts that importing the file
    /// would add: an <c>Id</c> already known locally counts for nothing, an empty one
    /// counts. Reads the file, writes nothing.</summary>
    public async Task<int> CountNewAutomaticTransformationsAsync(string filePath, CancellationToken ct = default)
    {
        var file = await ReadExportFileAsync(filePath, ct);

        var knownRuleIds = _transformRuleRepository.GetAll().Select(r => r.Id).ToHashSet();
        var knownScriptIds = _scriptRepository.GetAll().Select(s => s.Id).ToHashSet();

        var rules = file.TransformRules.Count(r => IsAutomatic(r.IsEnabled, r.ExecutionMode)
            && (r.Id == Guid.Empty || !knownRuleIds.Contains(r.Id)));
        var scripts = file.Scripts.Count(s => IsAutomatic(s.IsEnabled, s.ExecutionMode)
            && (s.Id == Guid.Empty || !knownScriptIds.Contains(s.Id)));
        return rules + scripts;
    }

    /// <summary>Lit et désérialise le fichier d'export. Lève
    /// <see cref="InvalidOperationException"/> si le format n'est pas reconnu : JSON
    /// invalide, fichier vide ou version différente de 1.</summary>
    private static async Task<ExportFile> ReadExportFileAsync(string filePath, CancellationToken ct)
    {
        ExportFile? file;
        try
        {
            await using var stream = File.OpenRead(filePath);
            file = await JsonSerializer.DeserializeAsync<ExportFile>(stream, JsonOptions, ct);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Unsupported file format.");
        }

        if (file is null || file.Version != 1)
        {
            throw new InvalidOperationException("Unsupported file format.");
        }

        return file;
    }

    /// <summary>Crée les groupes de la section « groups » absents de la base, y compris
    /// vides, avec leurs flags <c>is_deletable</c> et <c>is_shared</c>, et les ajoute à
    /// <paramref name="groupsByName"/>.</summary>
    /// <remarks>Un groupe existant n'est jamais modifié : l'import ne change silencieusement
    /// ni la protection ni le partage. Les fichiers v1 anciens n'ont pas de section « groups » :
    /// la liste est vide, et les groupes sont créés à la volée via <c>GroupName</c>.</remarks>
    private async Task ImportGroupsAsync(List<ExportGroup> groups, Dictionary<string, int> groupsByName, CancellationToken ct)
    {
        foreach (var exportGroup in groups)
        {
            if (string.IsNullOrEmpty(exportGroup.Name)) continue;
            if (groupsByName.ContainsKey(exportGroup.Name)) continue;

            var newGroup = new ClipGroup
            {
                Name = exportGroup.Name,
                IsDeletable = exportGroup.IsDeletable,
                IsShared = exportGroup.IsShared,
            };
            await _groupRepository.AddAsync(newGroup, ct);
            groupsByName[newGroup.Name] = newGroup.Id;
        }
    }

    /// <summary>Identifiant du groupe nommé <paramref name="groupName"/>, créé s'il
    /// n'existe pas encore ; <c>null</c> si l'entrée n'a pas de groupe.</summary>
    private async Task<int?> ResolveGroupIdAsync(string? groupName, Dictionary<string, int> groupsByName, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(groupName)) return null;
        if (groupsByName.TryGetValue(groupName, out var existingId)) return existingId;

        var newGroup = new ClipGroup { Name = groupName };
        await _groupRepository.AddAsync(newGroup, ct);
        groupsByName[newGroup.Name] = newGroup.Id;
        return newGroup.Id;
    }

    /// <summary>Résout tous les workspaces nommés par le fichier, ceux de la section
    /// « workspaces » puis ceux des entrées : chacun est restauré s'il est en corbeille,
    /// ou créé avec la couleur du fichier (ou tirée de la palette) s'il est inconnu.
    /// La section seule suffit ainsi à faire revenir un workspace sans entrée.</summary>
    /// <remarks>Un workspace existant — actif ou en corbeille — n'est jamais modifié :
    /// la couleur locale prime. Les fichiers v1 anciens n'ont pas de section
    /// « workspaces » : seuls les noms portés par les entrées sont résolus.</remarks>
    private async Task ImportWorkspacesAsync(
        ExportFile file,
        Dictionary<string, (int Id, bool Deleted)> workspacesByName,
        CancellationToken ct)
    {
        foreach (var exportWorkspace in file.Workspaces)
        {
            if (string.IsNullOrEmpty(exportWorkspace.Name)) continue;
            await ResolveWorkspaceIdAsync(exportWorkspace.Name, exportWorkspace.Color, workspacesByName, ct);
        }
        foreach (var exportEntry in file.Entries)
        {
            await ResolveWorkspaceIdAsync(exportEntry.WorkspaceName, null, workspacesByName, ct);
        }
    }

    /// <summary>Identifiant du workspace nommé <paramref name="workspaceName"/> :
    /// restauré s'il est en corbeille (une seule fois, puis marqué actif dans la
    /// table), créé avec <paramref name="fileColor"/> s'il est inconnu ; le workspace
    /// par défaut si le nom est absent — fichiers exportés avant les workspaces.</summary>
    private async Task<int> ResolveWorkspaceIdAsync(
        string? workspaceName,
        string? fileColor,
        Dictionary<string, (int Id, bool Deleted)> workspacesByName,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(workspaceName)) return Workspace.DefaultId;

        if (workspacesByName.TryGetValue(workspaceName, out var known))
        {
            if (known.Deleted)
            {
                await _workspaceRepository.RestoreAsync(known.Id, ct);
                workspacesByName[workspaceName] = (known.Id, Deleted: false);
            }
            return known.Id;
        }

        var id = await CreateWorkspaceAsync(workspaceName, fileColor, ct);
        workspacesByName[workspaceName] = (id, Deleted: false);
        return id;
    }

    /// <summary>Insère le workspace avec la couleur donnée, ou une couleur tirée de
    /// la palette si elle manque, et rend son id.</summary>
    private async Task<int> CreateWorkspaceAsync(string name, string? color, CancellationToken ct)
    {
        var workspace = new Workspace
        {
            Name = name,
            Color = color ?? WorkspaceColors.PickRandom(_random),
        };
        await _workspaceRepository.AddAsync(workspace, ct);
        return workspace.Id;
    }

    /// <summary>Entrée à insérer, construite depuis sa forme exportée. Lève une exception
    /// si le type de contenu est inconnu.</summary>
    private static ClipboardEntry ToClipboardEntry(ExportEntry exportEntry, int? groupId)
    {
        var entry = new ClipboardEntry
        {
            Content = exportEntry.Content,
            ContentType = Enum.Parse<ContentType>(exportEntry.ContentType, ignoreCase: true),
            SourceApp = exportEntry.SourceApp,
            CapturedAt = exportEntry.CapturedAt,
            IsPinned = exportEntry.IsPinned,
            GroupId = groupId,
            HtmlData = exportEntry.HtmlData,
        };

        if (exportEntry.ImageData is { Length: > 0 } imageData)
        {
            entry.ImageData = imageData;
            // Même chaîne que la capture et que l'import Ditto. Une image corrompue rend
            // null et donne une entrée sans vignette, pas une entrée en erreur.
            entry.ThumbnailData = ThumbnailGenerator.TryGenerate(imageData);
        }

        return entry;
    }

    /// <summary>Attache les tags exportés à l'entrée <paramref name="entryId"/>.</summary>
    private async Task ImportTagsAsync(int entryId, List<string> tagNames, CancellationToken ct)
    {
        // Un nom de tag invalide (vide ou avec espace) est ignoré silencieusement
        // plutôt que de faire échouer l'import de l'entrée entière.
        foreach (var tagName in tagNames)
        {
            var trimmed = tagName?.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.Contains(' ')) continue;
            await _tagRepository.AddTagToEntryAsync(entryId, trimmed, ct);
        }
    }

    /// <summary>Crée les tags de la section « tags » absents de la base, y compris sans
    /// entrée, avec leur drapeau de partage.</summary>
    /// <remarks>Un tag existant n'est jamais modifié : l'import ne change pas
    /// silencieusement son partage. Les fichiers antérieurs n'ont pas de section « tags » :
    /// la liste est vide, et les tags sont créés à la volée par les entrées.</remarks>
    private async Task ImportTagSectionAsync(List<ExportTag> tags, CancellationToken ct)
    {
        if (tags.Count == 0) return;

        var existing = (await _tagRepository.GetAllAsync(ct))
            .Select(t => t.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var exportTag in tags)
        {
            var name = exportTag.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Contains(' ') || !existing.Add(name)) continue;

            var tag = await _tagRepository.GetOrCreateAsync(name, ct);
            if (exportTag.IsShared)
            {
                await _tagRepository.SetSharedAsync(tag.Id, true, ct);
            }
        }
    }

    /// <summary>Ajoute les règles dont l'Id est inconnu ; une règle déjà présente est
    /// laissée intacte (Id = clé de déduplication, l'existant n'est jamais écrasé).
    /// An automatic rule arrives disabled unless <paramref name="enableAutomatic"/> is true.
    /// Rend le nombre de règles réellement ajoutées.</summary>
    private async Task<int> ImportTransformRulesAsync(
        List<ExportRule> rules,
        bool enableAutomatic,
        CancellationToken ct)
    {
        if (rules.Count == 0) return 0;

        var existing = _transformRuleRepository.GetAll().ToList();
        var knownIds = existing.Select(r => r.Id).ToHashSet();

        var added = new List<TransformRule>();
        foreach (var exportRule in rules)
        {
            // Id absent d'un fichier retouché à la main : lui en donner un plutôt que
            // de laisser plusieurs règles se déduire du même Guid.Empty.
            var id = exportRule.Id == Guid.Empty ? Guid.NewGuid() : exportRule.Id;
            if (!knownIds.Add(id)) continue;

            added.Add(new TransformRule
            {
                Id = id,
                Name = exportRule.Name,
                Pattern = exportRule.Pattern,
                Replacement = exportRule.Replacement,
                IsRegex = exportRule.IsRegex,
                IgnoreCase = exportRule.IgnoreCase,
                Multiline = exportRule.Multiline,
                Singleline = exportRule.Singleline,
                IsEnabled = exportRule.IsEnabled
                    && (enableAutomatic || !IsAutomatic(exportRule.IsEnabled, exportRule.ExecutionMode)),
                ExecutionMode = exportRule.ExecutionMode,
                Order = exportRule.Order,
            });
        }

        if (added.Count == 0) return 0;

        await _transformRuleRepository.ReplaceAllAsync(existing.Concat(added), ct);
        return added.Count;
    }

    /// <summary>Ajoute les scripts dont l'Id est inconnu ; un script déjà présent est
    /// laissé intact (Id = clé de déduplication, l'existant n'est jamais écrasé).
    /// An automatic script arrives disabled unless <paramref name="enableAutomatic"/> is true.
    /// Rend le nombre de scripts réellement ajoutés.</summary>
    private async Task<int> ImportScriptsAsync(
        List<ExportScript> scripts,
        bool enableAutomatic,
        CancellationToken ct)
    {
        if (scripts.Count == 0) return 0;

        var existing = _scriptRepository.GetAll().ToList();
        var knownIds = existing.Select(s => s.Id).ToHashSet();

        var added = new List<ClypherScript>();
        foreach (var exportScript in scripts)
        {
            // Id absent d'un fichier retouché à la main : lui en donner un plutôt que
            // de laisser plusieurs scripts se déduire du même Guid.Empty.
            var id = exportScript.Id == Guid.Empty ? Guid.NewGuid() : exportScript.Id;
            if (!knownIds.Add(id)) continue;

            added.Add(new ClypherScript
            {
                Id = id,
                Name = exportScript.Name,
                Code = exportScript.Code,
                ExecutionMode = exportScript.ExecutionMode,
                IsEnabled = exportScript.IsEnabled
                    && (enableAutomatic || !IsAutomatic(exportScript.IsEnabled, exportScript.ExecutionMode)),
                Order = exportScript.Order,
            });
        }

        if (added.Count == 0) return 0;

        await _scriptRepository.ReplaceAllAsync(existing.Concat(added), ct);
        return added.Count;
    }

    /// <summary>An enabled transformation that is not explicitly on demand applies to
    /// every paste without intervention. The JSON converter accepts an integer outside
    /// the enumeration, so any unknown mode counts as automatic.</summary>
    private static bool IsAutomatic(bool isEnabled, ExecutionMode mode) =>
        isEnabled && mode != ExecutionMode.ALaDemande;
}
