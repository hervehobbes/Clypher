using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class TagRepository : ITagRepository
{
    private const string EntryIdParameter = "@entryId";
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public TagRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal TagRepository(SqliteConnection connection)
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

    public async Task<IEnumerable<Tag>> GetAllAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT id, name, is_shared FROM tag ORDER BY name";

        var result = new List<Tag>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(MapRow(reader));
        }
        return result;
    }

    public async Task<IEnumerable<Tag>> GetForEntryAsync(int entryId, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = """
            SELECT t.id, t.name, t.is_shared
            FROM entry_tag et
            JOIN tag t ON t.id = et.tag_id
            WHERE et.entry_id = @entryId
            ORDER BY t.name
            """;
        command.Parameters.AddWithValue(EntryIdParameter, entryId);

        var result = new List<Tag>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(MapRow(reader));
        }
        return result;
    }

    public async Task<IEnumerable<string>> SuggestAsync(string prefix, int maxResults, CancellationToken ct = default)
    {
        prefix = prefix.Trim();

        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        if (prefix.Length == 0)
        {
            // Préfixe vide : les tags les plus utilisés (plus utile qu'un tri alphabétique brut).
            command.CommandText = """
                SELECT t.name
                FROM tag t
                JOIN entry_tag et ON et.tag_id = t.id
                GROUP BY t.id
                ORDER BY COUNT(*) DESC, t.name
                LIMIT @max
                """;
        }
        else
        {
            command.CommandText = """
                SELECT name FROM tag
                WHERE name LIKE @prefix || '%'
                ORDER BY name
                LIMIT @max
                """;
            command.Parameters.AddWithValue("@prefix", prefix);
        }
        command.Parameters.AddWithValue("@max", maxResults);

        var result = new List<string>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(reader.GetString(0));
        }
        return result;
    }

    public async Task<Tag> GetOrCreateAsync(string name, CancellationToken ct = default)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Contains(' '))
        {
            throw new ArgumentException("A tag name cannot be empty or contain a space.", nameof(name));
        }

        using var lease = Lease();
        var connection = lease.Connection;

        using (var select = connection.CreateCommand())
        {
            // La collation NOCASE de la colonne rend cette comparaison insensible à la casse.
            select.CommandText = "SELECT id, name, is_shared FROM tag WHERE name = @name";
            select.Parameters.AddWithValue("@name", name);
            using var reader = await select.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                return MapRow(reader);
            }
        }

        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO tag (name) VALUES (@name);
                SELECT last_insert_rowid();
                """;
            insert.Parameters.AddWithValue("@name", name);
            var id = await insert.ExecuteScalarAsync(ct);
            return new Tag { Id = Convert.ToInt32(id), Name = name };
        }
    }

    public async Task AddTagToEntryAsync(int entryId, string tagName, CancellationToken ct = default)
    {
        var tag = await GetOrCreateAsync(tagName, ct);

        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "INSERT OR IGNORE INTO entry_tag (entry_id, tag_id) VALUES (@entryId, @tagId)";
        command.Parameters.AddWithValue(EntryIdParameter, entryId);
        command.Parameters.AddWithValue("@tagId", tag.Id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task RemoveTagFromEntryAsync(int entryId, int tagId, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "DELETE FROM entry_tag WHERE entry_id = @entryId AND tag_id = @tagId";
        command.Parameters.AddWithValue(EntryIdParameter, entryId);
        command.Parameters.AddWithValue("@tagId", tagId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task RemoveAllTagsFromEntryAsync(int entryId, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "DELETE FROM entry_tag WHERE entry_id = @entryId";
        command.Parameters.AddWithValue(EntryIdParameter, entryId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyDictionary<int, int>> GetEntryCountsAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT tag_id, COUNT(*) FROM entry_tag GROUP BY tag_id";

        var counts = new Dictionary<int, int>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            counts[reader.GetInt32(0)] = reader.GetInt32(1);
        }
        return counts;
    }

    public async Task RenameAsync(int tagId, string newName, CancellationToken ct = default)
    {
        newName = newName.Trim();
        if (newName.Length == 0 || newName.Contains(' '))
        {
            throw new ArgumentException("A tag name cannot be empty or contain a space.", nameof(newName));
        }

        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        // La contrainte UNIQUE COLLATE NOCASE lève une SqliteException si le nom est déjà pris (attrapée côté ViewModel).
        command.CommandText = "UPDATE tag SET name = @name WHERE id = @id";
        command.Parameters.AddWithValue("@name", newName);
        command.Parameters.AddWithValue("@id", tagId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task SetSharedAsync(int tagId, bool isShared, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "UPDATE tag SET is_shared = @isShared WHERE id = @id";
        command.Parameters.AddWithValue("@isShared", isShared ? 1 : 0);
        command.Parameters.AddWithValue("@id", tagId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteAsync(int tagId, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        // ON DELETE CASCADE sur entry_tag.tag_id retire les associations ; clipboard_entry n'est pas touchée.
        command.CommandText = "DELETE FROM tag WHERE id = @id";
        command.Parameters.AddWithValue("@id", tagId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static Tag MapRow(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1),
        IsShared = reader.GetInt32(2) != 0,
    };
}
