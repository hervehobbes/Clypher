using Clypher.Data;
using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

internal static class EntrySortFieldMapper
{
    public static string ToColumnName(EntrySortField field) => field switch
    {
        EntrySortField.Date => "captured_at",
        EntrySortField.Content => "preview",
        EntrySortField.SourceApp => "source_app",
        EntrySortField.ContentType => "content_type",
        EntrySortField.PasteCount => "paste_count",
        EntrySortField.LastPastedAt => "last_pasted_at",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };
}

public sealed class ClipboardRepository : IClipboardRepository
{
    private const string GroupIdParameter = "@groupId";
    private const string WorkspaceIdParameter = "@workspaceId";
    private const string ContentParameter = "@content";
    private const string EntryTable = "clipboard_entry";
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public ClipboardRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal ClipboardRepository(SqliteConnection connection)
    {
        _testConnection = connection;
    }

    private ConnectionLease Lease() =>
        _testConnection is not null
            ? new ConnectionLease(_testConnection, ownsConnection: false)
            : new ConnectionLease(_factory!.CreateOpenConnection(), ownsConnection: true);

    private readonly struct ConnectionLease(SqliteConnection connection, bool ownsConnection) : IDisposable
    {
        public SqliteConnection Connection => connection;

        public void Dispose()
        {
            if (ownsConnection) connection.Dispose();
        }
    }

    public async Task<IEnumerable<ClipboardEntry>> GetEntriesAsync(EntryCriteria criteria, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();

        var whereClauses = BuildEntryFilters(criteria, command);
        var orderBy = BuildEntryOrderBy(criteria);
        var fromClause = string.IsNullOrWhiteSpace(criteria.SearchText)
            ? "FROM clipboard_entry e"
            : "FROM clipboard_entry e JOIN clipboard_fts f ON f.rowid = e.id";

#pragma warning disable S2077, CA2100 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        command.CommandText = $"""
            SELECT e.id, e.preview, e.content_type, e.source_app, e.captured_at, e.is_pinned, e.group_id, e.thumbnail_data, e.deleted_at, e.paste_count, e.last_pasted_at, typeof(e.html_data) = 'text'
            {fromClause}
            {(whereClauses.Count > 0 ? $"WHERE {string.Join(" AND ", whereClauses)}" : "")}
            ORDER BY {orderBy}
            LIMIT 500
            """;
#pragma warning restore S2077, CA2100

        var entries = new List<ClipboardEntry>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            entries.Add(MapListRow(reader));
        }
        await LoadTagsAsync(connection, entries, ct);
        return entries;
    }

    /// <summary>Conditions WHERE de <see cref="GetEntriesAsync"/>, chacune posée avec son
    /// paramètre lié sur <paramref name="command"/>.</summary>
    private static List<string> BuildEntryFilters(EntryCriteria criteria, SqliteCommand command)
    {
        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(criteria.SearchText))
        {
            clauses.Add("clipboard_fts MATCH @searchText");
            command.Parameters.AddWithValue("@searchText", FtsQuery.FromUserText(criteria.SearchText));
        }

        if (!string.IsNullOrEmpty(criteria.ContainsText))
        {
            // instr, not LIKE: % and _ typed by the user stay literal.
            clauses.Add("e.content_type <> 'Image' AND instr(lower(e.content), lower(@containsText)) > 0");
            command.Parameters.AddWithValue("@containsText", criteria.ContainsText);
        }

        if (!string.IsNullOrEmpty(criteria.RegexPattern))
        {
            clauses.Add("e.content_type <> 'Image' AND e.content REGEXP @regexPattern");
            command.Parameters.AddWithValue("@regexPattern", criteria.RegexPattern);
        }

        if (criteria.GroupId.HasValue)
        {
            clauses.Add("e.group_id = @groupId");
            command.Parameters.AddWithValue(GroupIdParameter, criteria.GroupId.Value);
        }

        if (criteria.WorkspaceId.HasValue)
        {
            clauses.Add(EntrySharing.VisibleInWorkspace("e"));
            command.Parameters.AddWithValue(WorkspaceIdParameter, criteria.WorkspaceId.Value);
        }

        if (criteria.ContentType.HasValue)
        {
            clauses.Add("e.content_type = @contentType");
            command.Parameters.AddWithValue("@contentType", criteria.ContentType.Value.ToString());
        }

        if (!string.IsNullOrWhiteSpace(criteria.SourceApp))
        {
            clauses.Add("e.source_app = @sourceApp");
            command.Parameters.AddWithValue("@sourceApp", criteria.SourceApp);
        }

        if (criteria.CapturedFrom.HasValue)
        {
            clauses.Add("e.captured_at >= @capturedFrom");
            command.Parameters.AddWithValue("@capturedFrom", criteria.CapturedFrom.Value);
        }

        if (criteria.CapturedToExclusive.HasValue)
        {
            clauses.Add("e.captured_at < @capturedToExclusive");
            command.Parameters.AddWithValue("@capturedToExclusive", criteria.CapturedToExclusive.Value);
        }

        switch (criteria.DeletionFilter)
        {
            case EntryDeletionFilter.Active:
                clauses.Add("e.deleted_at IS NULL");
                break;
            case EntryDeletionFilter.Deleted:
                clauses.Add("e.deleted_at IS NOT NULL");
                break;
                // All : aucun filtre
        }

        if (criteria.TagNames is { Count: > 0 } tagNames)
        {
            clauses.Add(BuildTagFilter(tagNames, criteria.TagMatchMode, command));
        }

        return clauses;
    }

    /// <summary>Filtre par tags : ET (l'entrée porte tous les tags) ou OU (au moins un).
    /// Pose les paramètres <c>@tag0</c>…<c>@tagN</c> sur <paramref name="command"/>.</summary>
    private static string BuildTagFilter(IReadOnlyList<string> tagNames, TagMatchMode mode, SqliteCommand command)
    {
        var tagParams = tagNames.Select((_, i) => $"@tag{i}").ToList();
        for (var i = 0; i < tagNames.Count; i++)
        {
            command.Parameters.AddWithValue(tagParams[i], tagNames[i]);
        }

        return mode == TagMatchMode.And
            ? $"""
               e.id IN (
                   SELECT et.entry_id FROM entry_tag et
                   JOIN tag t ON t.id = et.tag_id
                   WHERE t.name IN ({string.Join(",", tagParams)})
                   GROUP BY et.entry_id
                   HAVING COUNT(DISTINCT t.id) = {tagNames.Count}
               )
               """
            : $"""
               e.id IN (
                   SELECT DISTINCT et.entry_id FROM entry_tag et
                   JOIN tag t ON t.id = et.tag_id
                   WHERE t.name IN ({string.Join(",", tagParams)})
               )
               """;
    }

    /// <summary>Clause ORDER BY de <see cref="GetEntriesAsync"/> : épinglés d'abord, puis le
    /// champ de tri demandé, dont la colonne vient de la liste blanche
    /// <see cref="EntrySortFieldMapper"/>.</summary>
    private static string BuildEntryOrderBy(EntryCriteria criteria)
    {
        var sortColumn = EntrySortFieldMapper.ToColumnName(criteria.SortField);
        var sortDirection = criteria.SortDirection == SortDirection.Asc ? "ASC" : "DESC";

        var orderBy = criteria.SortField switch
        {
            // Champs nullable (source_app, content pour les images) : les NULL vont en bas.
            EntrySortField.SourceApp or EntrySortField.Content
                => $"e.{sortColumn} IS NULL, e.{sortColumn} {sortDirection}",

            // Départage en dur sur la date de capture : sans lui, l'ordre du bloc d'entrées
            // jamais collées (paste_count = 0) serait indéfini.
            EntrySortField.PasteCount
                => $"e.{sortColumn} {sortDirection}, e.captured_at DESC",

            // COALESCE plutôt que « NULL en bas » : une entrée jamais collée vaut sa date de
            // capture. Sans ça, le tri serait inutilisable tant que l'historique n'a pas été
            // collé.
            EntrySortField.LastPastedAt
                => $"COALESCE(e.{sortColumn}, e.captured_at) {sortDirection}, e.captured_at DESC",

            _ => $"e.{sortColumn} {sortDirection}"
        };

        return $"e.is_pinned DESC, {orderBy}";
    }

    public async Task<IEnumerable<ClipboardEntry>> GetRecentCandidatesAsync(
        int count, int? groupId = null, int? workspaceId = null, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        var condition = BuildGroupCondition(groupId, command);
        var workspaceCondition = BuildWorkspaceCondition(workspaceId, command);
#pragma warning disable S2077, CA2100 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        command.CommandText = $"""
            SELECT id, preview, content_type, source_app, captured_at, is_pinned, group_id, thumbnail_data, deleted_at, paste_count, last_pasted_at, typeof(html_data) = 'text'
            FROM clipboard_entry
            WHERE content_type = 'Text'
              AND deleted_at IS NULL
            {(condition is not null ? $"AND {condition}" : "")}
            {(workspaceCondition is not null ? $"AND {workspaceCondition}" : "")}
            ORDER BY captured_at DESC, id DESC
            LIMIT @count
            """;
#pragma warning restore S2077, CA2100
        command.Parameters.AddWithValue("@count", count);

        var entries = new List<ClipboardEntry>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            entries.Add(MapListRow(reader));
        }
        return entries;
    }

    /// <summary>Toutes les entrées actives sans plafond, du plus récent au plus ancien
    /// (épinglage ignoré : ordre purement chronologique), pour l'export — jamais pour
    /// la liste, qui reste sur GetEntriesAsync et son LIMIT 500.</summary>
    public async Task<IEnumerable<ClipboardEntry>> GetActiveEntriesForExportAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = """
            SELECT id, content, content_type, source_app, captured_at, is_pinned, group_id, thumbnail_data, deleted_at, paste_count, last_pasted_at, workspace_id
            FROM clipboard_entry
            WHERE deleted_at IS NULL
            ORDER BY captured_at DESC, id DESC
            """;

        var entries = new List<ClipboardEntry>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            entries.Add(MapRowWithoutImageData(reader));
        }
        await LoadAllTagsAsync(lease.Connection, entries, ct);
        return entries;
    }

    private static string? BuildGroupCondition(int? groupId, SqliteCommand command)
    {
        if (groupId is null)
        {
            return null;
        }

        command.Parameters.AddWithValue(GroupIdParameter, groupId.Value);
        return "group_id = @groupId";
    }

    private static string? BuildWorkspaceCondition(int? workspaceId, SqliteCommand command)
    {
        if (workspaceId is null)
        {
            return null;
        }

        command.Parameters.AddWithValue(WorkspaceIdParameter, workspaceId.Value);
        return EntrySharing.VisibleInWorkspace(EntryTable);
    }

    public async Task<ClipboardEntry?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, content, content_type, source_app, captured_at, is_pinned, group_id, thumbnail_data, image_data, deleted_at, paste_count, last_pasted_at
            FROM clipboard_entry WHERE id = @id
            """;
        command.Parameters.AddWithValue("@id", id);

        using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        var entry = MapRow(reader);
        await reader.CloseAsync();
        await LoadTagsAsync(connection, [entry], ct);
        return entry;
    }

    public async Task AddAsync(ClipboardEntry entry, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO clipboard_entry (content, preview, content_type, source_app, captured_at, is_pinned, group_id, workspace_id, thumbnail_data, image_data, html_data)
            VALUES (@content, @preview, @contentType, @sourceApp, @capturedAt, @isPinned, @groupId, @workspaceId, @thumbnailData, @imageData, @htmlData);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue(ContentParameter, entry.Content);
        command.Parameters.AddWithValue("@preview", EntryPreview.From(entry.Content));
        command.Parameters.AddWithValue("@contentType", entry.ContentType.ToString());
        command.Parameters.AddWithValue("@sourceApp", entry.SourceApp ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@capturedAt", entry.CapturedAt);
        command.Parameters.AddWithValue("@isPinned", entry.IsPinned);
        command.Parameters.AddWithValue(GroupIdParameter, entry.GroupId ?? (object)DBNull.Value);
        command.Parameters.AddWithValue(WorkspaceIdParameter, entry.WorkspaceId);
        command.Parameters.AddWithValue("@thumbnailData", entry.ThumbnailData ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@imageData", entry.ImageData ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@htmlData", entry.HtmlData ?? (object)DBNull.Value);

        var id = await command.ExecuteScalarAsync(ct);
        entry.Id = Convert.ToInt32(id);
    }

    public async Task SoftDeleteAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        // 'localtime' est impératif : toutes les colonnes de dates de clipboard_entry
        // (captured_at écrit via DateTime.Now, last_pasted_at) sont en heure locale.
        // Un datetime('now') nu (UTC) introduirait un décalage de fuseau — ici,
        // dans TrimAsync et dans la comparaison de seuil de PurgeDeletedAsync.
        command.CommandText = """
            UPDATE clipboard_entry
            SET deleted_at = datetime('now', 'localtime')
            WHERE id = @id
              AND (group_id IS NULL OR group_id IN (
                  SELECT id FROM clip_group WHERE is_deletable = 1
              ))
            """;
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task RestoreAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE clipboard_entry SET deleted_at = NULL WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task HardDeleteAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM clipboard_entry
            WHERE id = @id
              AND (group_id IS NULL OR group_id IN (
                  SELECT id FROM clip_group WHERE is_deletable = 1
              ))
            """;
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> PurgeDeletedAsync(int daysThreshold, CancellationToken ct = default)
    {
        if (daysThreshold <= 0) return 0;

        return await DeleteTrashAsync($"-{daysThreshold} days", ct);
    }

    // threshold null = pas de condition d'âge (vidage manuel). Le modificateur de
    // datetime() reste lié, jamais concaténé ; NULL court-circuite la comparaison.
    private async Task<int> DeleteTrashAsync(string? threshold, CancellationToken ct)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM clipboard_entry
            WHERE deleted_at IS NOT NULL
              AND (@threshold IS NULL OR deleted_at < datetime('now', 'localtime', @threshold))
              AND (group_id IS NULL OR group_id IN (
                  SELECT id FROM clip_group WHERE is_deletable = 1
              ))
            """;
        command.Parameters.AddWithValue("@threshold", (object?)threshold ?? DBNull.Value);
        var purged = await command.ExecuteNonQueryAsync(ct);

        // Un workspace en corbeille ne part qu'une fois vidé : une entrée protégée ou
        // supprimée plus récemment que le seuil le retient, sans quoi la clé étrangère
        // workspace_id lèverait.
        using var workspaceCommand = connection.CreateCommand();
        workspaceCommand.CommandText = """
            DELETE FROM workspace
            WHERE id <> 1
              AND deleted_at IS NOT NULL
              AND (@threshold IS NULL OR deleted_at < datetime('now', 'localtime', @threshold))
              AND NOT EXISTS (SELECT 1 FROM clipboard_entry WHERE workspace_id = workspace.id)
            """;
        workspaceCommand.Parameters.AddWithValue("@threshold", (object?)threshold ?? DBNull.Value);
        await workspaceCommand.ExecuteNonQueryAsync(ct);

        return purged;
    }

    public Task<int> EmptyTrashAsync(CancellationToken ct = default) => DeleteTrashAsync(null, ct);

    public async Task<TrashContents> CountTrashAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM clipboard_entry
                 WHERE deleted_at IS NOT NULL
                   AND (group_id IS NULL OR group_id IN (SELECT id FROM clip_group WHERE is_deletable = 1))),
                (SELECT COUNT(*) FROM workspace
                 WHERE id <> 1
                   AND deleted_at IS NOT NULL
                   AND NOT EXISTS (
                       SELECT 1 FROM clipboard_entry e
                       WHERE e.workspace_id = workspace.id
                         AND (e.deleted_at IS NULL
                              OR e.group_id IN (SELECT id FROM clip_group WHERE is_deletable = 0))))
            """;
        using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new TrashContents(reader.GetInt32(0), reader.GetInt32(1));
    }

    public async Task UpdateAsync(ClipboardEntry entry, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE clipboard_entry
            SET content = @content, preview = @preview, is_pinned = @isPinned, group_id = @groupId
            WHERE id = @id
            """;
        command.Parameters.AddWithValue(ContentParameter, entry.Content);
        command.Parameters.AddWithValue("@preview", EntryPreview.From(entry.Content));
        command.Parameters.AddWithValue("@isPinned", entry.IsPinned);
        command.Parameters.AddWithValue(GroupIdParameter, entry.GroupId ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@id", entry.Id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateContentAsync(int id, string content, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE clipboard_entry SET content = @content, preview = @preview, html_data = NULL WHERE id = @id";
        command.Parameters.AddWithValue(ContentParameter, content);
        command.Parameters.AddWithValue("@preview", EntryPreview.From(content));
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task MarkPastedAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        var distinctIds = ids.Distinct().ToList();
        if (distinctIds.Count == 0) return;

        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        // Le nombre de paramètres est en dur dans le SQL (issu du Count de la liste),
        // les valeurs restent paramétrées — même patron que @tag0…@tagN dans
        // GetEntriesAsync. Aucune concaténation de valeur.
        var paramNames = distinctIds.Select((_, i) => $"@id{i}").ToList();
        // 'localtime' est impératif : captured_at est écrit en heure locale (DateTime.Now
        // depuis App.xaml.cs) et le tri « Dernier usage » compare les deux colonnes via
        // COALESCE. Un datetime('now') nu (UTC) fausserait le tri de la valeur du fuseau.
#pragma warning disable S2077, CA2100 // Seuls des noms de paramètres @idN sont interpolés ; les valeurs restent paramétrées
        command.CommandText = $"""
            UPDATE clipboard_entry
            SET paste_count = paste_count + 1,
                last_pasted_at = datetime('now', 'localtime')
            WHERE id IN ({string.Join(",", paramNames)})
            """;
#pragma warning restore S2077, CA2100
        for (var i = 0; i < distinctIds.Count; i++)
        {
            command.Parameters.AddWithValue(paramNames[i], distinctIds[i]);
        }
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task MoveToWorkspaceAsync(IReadOnlyCollection<int> ids, int workspaceId, CancellationToken ct = default)
    {
        var distinctIds = ids.Distinct().ToList();
        if (distinctIds.Count == 0) return;

        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        // Même patron de paramètres que MarkPastedAsync : seuls des noms @idN sont
        // interpolés, les valeurs restent paramétrées.
        var paramNames = distinctIds.Select((_, i) => $"@id{i}").ToList();
#pragma warning disable S2077, CA2100 // Seuls des noms de paramètres @idN sont interpolés ; les valeurs restent paramétrées
        command.CommandText = $"UPDATE clipboard_entry SET workspace_id = @workspaceId WHERE id IN ({string.Join(",", paramNames)})";
#pragma warning restore S2077, CA2100
        command.Parameters.AddWithValue("@workspaceId", workspaceId);
        for (var i = 0; i < distinctIds.Count; i++)
        {
            command.Parameters.AddWithValue(paramNames[i], distinctIds[i]);
        }
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<int?> FindDuplicateIdAsync(ClipboardEntry entry, CancellationToken ct = default)
    {
        // Une ImageData null ou vide n'est jamais un doublon : une capture en cours
        // d'encodage peut arriver sans données, il faut insérer, pas re-timer.
        if (entry.ContentType == ContentType.Image && entry.ImageData is not { Length: > 0 })
        {
            return null;
        }

        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();

        // Recherche dans l'historique actif du workspace de l'entrée (comportement Ditto,
        // CClip::FindDuplicate) : pas de filtre is_pinned ni group_id, un doublon épinglé
        // ou groupé est valide. Un doublon d'un autre workspace ne compte que s'il est
        // visible ici (partagé, ARCHITECTURE.md, « Scope ») : sinon, le re-timer laisserait
        // la capture invisible dans le workspace actif.
        // Comparaison binaire : la collation par défaut de SQLite est BINARY (la colonne
        // content ne déclare pas COLLATE NOCASE), « AAA » et « aaa » ne se rejoignent pas.
        // Pour les images, length() d'abord : évite de comparer octet à octet des BLOB
        // de tailles différentes.
#pragma warning disable S2077, CA2100 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        command.CommandText = entry.ContentType == ContentType.Image
            ? $"""
              SELECT id FROM clipboard_entry
              WHERE deleted_at IS NULL
                AND {EntrySharing.VisibleInWorkspace(EntryTable)}
                AND content_type = @contentType
                AND length(image_data) = @imageLength
                AND image_data = @imageData
              ORDER BY captured_at DESC, id DESC
              LIMIT 1
              """
            : $"""
              SELECT id FROM clipboard_entry
              WHERE deleted_at IS NULL
                AND {EntrySharing.VisibleInWorkspace(EntryTable)}
                AND content_type = @contentType
                AND content = @content
              ORDER BY captured_at DESC, id DESC
              LIMIT 1
              """;
#pragma warning restore S2077, CA2100

        command.Parameters.AddWithValue(WorkspaceIdParameter, entry.WorkspaceId);
        command.Parameters.AddWithValue("@contentType", entry.ContentType.ToString());
        if (entry.ContentType == ContentType.Image)
        {
            command.Parameters.AddWithValue("@imageLength", entry.ImageData!.Length);
            command.Parameters.AddWithValue("@imageData", entry.ImageData);
        }
        else
        {
            command.Parameters.AddWithValue(ContentParameter, entry.Content);
        }

        var result = await command.ExecuteScalarAsync(ct);
        return result is null ? null : Convert.ToInt32(result);
    }

    public async Task TouchCapturedAtAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        // DateTime.Now (heure locale) : même référentiel que captured_at écrit par
        // AddAsync — un datetime('now') nu (UTC) ferait reculer l'entrée touchée
        // de la valeur du fuseau dans tous les tris par date.
        command.CommandText = "UPDATE clipboard_entry SET captured_at = @capturedAt WHERE id = @id";
        command.Parameters.AddWithValue("@capturedAt", DateTime.Now);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task SetHtmlDataAsync(int id, string? htmlData, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "UPDATE clipboard_entry SET html_data = @htmlData WHERE id = @id";
        command.Parameters.AddWithValue("@htmlData", htmlData ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task TrimAsync(int maxSize, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        // Soft delete des plus anciennes entrées actives non épinglées, non
        // protégées et non partagées au-delà de la limite. Les supprimées, les
        // protégées et les partagées ne pèsent pas sur MaxHistorySize. Seul le
        // workspace par défaut est rogné (ARCHITECTURE.md, « Trimming and purging »).
        // Dans la sous-requête, clipboard_entry désigne la table la plus proche
        // (celle de la sous-requête) : c'est voulu.
#pragma warning disable S2077, CA2100 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        command.CommandText = $"""
            UPDATE clipboard_entry
            SET deleted_at = datetime('now', 'localtime')
            WHERE deleted_at IS NULL
              AND workspace_id = 1
              AND is_pinned = 0
              AND NOT {EntrySharing.IsShared(EntryTable)}
              AND (group_id IS NULL OR group_id IN (
                  SELECT id FROM clip_group WHERE is_deletable = 1
              ))
              AND id NOT IN (
                  SELECT id FROM clipboard_entry
                  WHERE deleted_at IS NULL
                    AND workspace_id = 1
                    AND is_pinned = 0
                    AND NOT {EntrySharing.IsShared(EntryTable)}
                    AND (group_id IS NULL OR group_id IN (
                        SELECT id FROM clip_group WHERE is_deletable = 1
                    ))
                  ORDER BY captured_at DESC, id DESC
                  LIMIT @maxSize
              )
            """;
#pragma warning restore S2077, CA2100
        command.Parameters.AddWithValue("@maxSize", maxSize);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<byte[]?> GetImageDataAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT image_data FROM clipboard_entry WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        return await command.ExecuteScalarAsync(ct) as byte[];
    }

    public async Task<string?> GetHtmlDataAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT html_data FROM clipboard_entry WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        return await command.ExecuteScalarAsync(ct) as string;
    }

    public async Task LoadContentAsync(IReadOnlyCollection<ClipboardEntry> entries, CancellationToken ct = default)
    {
        var toLoad = entries.Where(e => !e.IsContentLoaded).ToList();
        if (toLoad.Count == 0) return;

        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        var paramNames = toLoad.Select((_, i) => $"@id{i}").ToList();
#pragma warning disable S2077, CA2100 // Seuls des noms de paramètres @idN sont interpolés ; les valeurs restent paramétrées
        command.CommandText = $"SELECT id, content FROM clipboard_entry WHERE id IN ({string.Join(",", paramNames)})";
#pragma warning restore S2077, CA2100
        for (var i = 0; i < toLoad.Count; i++)
        {
            command.Parameters.AddWithValue(paramNames[i], toLoad[i].Id);
        }

        var byId = toLoad.ToLookup(e => e.Id);
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var content = reader.GetString(1);
            foreach (var entry in byId[reader.GetInt32(0)]) entry.Content = content;
        }
    }

    public async Task<IReadOnlyList<string>> GetDistinctSourceAppsAsync(int? workspaceId = null, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        var workspaceCondition = BuildWorkspaceCondition(workspaceId, command);
#pragma warning disable S2077, CA2100 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        command.CommandText = $"""
            SELECT DISTINCT source_app
            FROM clipboard_entry
            WHERE source_app IS NOT NULL AND source_app <> ''
            {(workspaceCondition is not null ? $"AND {workspaceCondition}" : "")}
            ORDER BY source_app COLLATE NOCASE ASC
            """;
#pragma warning restore S2077, CA2100

        var apps = new List<string>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            apps.Add(reader.GetString(0));
        }
        return apps;
    }

    public async Task VacuumAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "VACUUM";
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<long> GetDatabaseSizeAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT page_count * page_size FROM pragma_page_count(), pragma_page_size()";
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task LoadTagsAsync(SqliteConnection connection, List<ClipboardEntry> entries, CancellationToken ct)
    {
        if (entries.Count == 0) return;

        using var command = connection.CreateCommand();
        var paramNames = entries.Select((_, i) => $"@id{i}").ToList();
#pragma warning disable S2077, CA2100 // Seuls des noms de paramètres @idN sont interpolés ; les valeurs restent paramétrées
        command.CommandText = $"""
            SELECT et.entry_id, t.id, t.name
            FROM entry_tag et
            JOIN tag t ON t.id = et.tag_id
            WHERE et.entry_id IN ({string.Join(",", paramNames)})
            ORDER BY t.name
            """;
#pragma warning restore S2077, CA2100
        for (var i = 0; i < entries.Count; i++)
        {
            command.Parameters.AddWithValue(paramNames[i], entries[i].Id);
        }

        var entriesById = entries.ToDictionary(e => e.Id);
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var entryId = reader.GetInt32(0);
            entriesById[entryId].Tags.Add(new Tag
            {
                Id = reader.GetInt32(1),
                Name = reader.GetString(2),
            });
        }
    }

    // Export complet : LoadTagsAsync crée un paramètre par entrée, au-delà de la limite
    // de SQLite sur un gros historique ; une jointure sur toute la table suffit.
    private static async Task LoadAllTagsAsync(SqliteConnection connection, List<ClipboardEntry> entries, CancellationToken ct)
    {
        if (entries.Count == 0) return;

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT et.entry_id, t.id, t.name
            FROM entry_tag et
            JOIN tag t ON t.id = et.tag_id
            ORDER BY t.name
            """;

        var entriesById = entries.ToDictionary(e => e.Id);
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (!entriesById.TryGetValue(reader.GetInt32(0), out var entry)) continue;
            entry.Tags.Add(new Tag
            {
                Id = reader.GetInt32(1),
                Name = reader.GetString(2),
            });
        }
    }

    private static ClipboardEntry MapRow(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Content = reader.GetString(1),
        ContentType = Enum.Parse<ContentType>(reader.GetString(2), ignoreCase: true),
        SourceApp = reader.IsDBNull(3) ? null : reader.GetString(3),
        CapturedAt = reader.GetDateTime(4),
        IsPinned = reader.GetInt32(5) != 0,
        GroupId = reader.IsDBNull(6) ? null : reader.GetInt32(6),
        ThumbnailData = reader.IsDBNull(7) ? null : (byte[])reader.GetValue(7),
        ImageData = reader.IsDBNull(8) ? null : (byte[])reader.GetValue(8),
        DeletedAt = reader.IsDBNull(9) ? null : reader.GetDateTime(9),
        PasteCount = reader.GetInt32(10),
        LastPastedAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
    };


    /// <summary>
    /// Mapping sans image_data (pour GetActiveEntriesForExportAsync).
    /// ImageData est null, ThumbnailData est en position 7, deleted_at en 8,
    /// paste_count en 9, last_pasted_at en 10, workspace_id en 11.
    /// </summary>
    private static ClipboardEntry MapRowWithoutImageData(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Content = reader.GetString(1),
        ContentType = Enum.Parse<ContentType>(reader.GetString(2), ignoreCase: true),
        SourceApp = reader.IsDBNull(3) ? null : reader.GetString(3),
        CapturedAt = reader.GetDateTime(4),
        IsPinned = reader.GetInt32(5) != 0,
        GroupId = reader.IsDBNull(6) ? null : reader.GetInt32(6),
        ThumbnailData = reader.IsDBNull(7) ? null : (byte[])reader.GetValue(7),
        ImageData = null, // Pas chargé dans cette requête
        DeletedAt = reader.IsDBNull(8) ? null : reader.GetDateTime(8),
        PasteCount = reader.GetInt32(9),
        LastPastedAt = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
        WorkspaceId = reader.GetInt32(11),
    };

    // Lignes de liste (GetEntriesAsync, GetRecentCandidatesAsync) : preview à la place
    // de content, ni content ni image_data lus — la liste ne traverse pas le texte
    // intégral (migration 0014). html_data n'est pas lu non plus : typeof() répond
    // sans charger la valeur.
    private static ClipboardEntry MapListRow(SqliteDataReader reader)
    {
        var entry = new ClipboardEntry
        {
            Id = reader.GetInt32(0),
            Preview = reader.GetString(1),
            ContentType = Enum.Parse<ContentType>(reader.GetString(2), ignoreCase: true),
            SourceApp = reader.IsDBNull(3) ? null : reader.GetString(3),
            CapturedAt = reader.GetDateTime(4),
            IsPinned = reader.GetInt32(5) != 0,
            GroupId = reader.IsDBNull(6) ? null : reader.GetInt32(6),
            ThumbnailData = reader.IsDBNull(7) ? null : (byte[])reader.GetValue(7),
            DeletedAt = reader.IsDBNull(8) ? null : reader.GetDateTime(8),
            PasteCount = reader.GetInt32(9),
            LastPastedAt = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
            HasHtml = reader.GetInt32(11) != 0,
        };
        entry.MarkContentNotLoaded();
        return entry;
    }
}
