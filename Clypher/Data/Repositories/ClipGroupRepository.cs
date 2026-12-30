using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class ClipGroupRepository : IClipGroupRepository
{
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public ClipGroupRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal ClipGroupRepository(SqliteConnection connection)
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

    public async Task<IEnumerable<ClipGroup>> GetAllAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, is_deletable, is_shared FROM clip_group ORDER BY name ASC
            """;

        var groups = new List<ClipGroup>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            groups.Add(MapRow(reader));
        }
        return groups;
    }

    public async Task<IReadOnlyDictionary<int, int>> GetEntryCountsByGroupAsync(CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT group_id, COUNT(*) FROM clipboard_entry
            WHERE group_id IS NOT NULL
            GROUP BY group_id
            """;

        var counts = new Dictionary<int, int>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            counts[reader.GetInt32(0)] = reader.GetInt32(1);
        }
        return counts;
    }

    public async Task<ClipGroup?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        return await GetByIdAsync(lease.Connection, id, ct);
    }

    public async Task AddAsync(ClipGroup group, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO clip_group (name, is_deletable, is_shared) VALUES (@name, @isDeletable, @isShared);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("@name", group.Name);
        command.Parameters.AddWithValue("@isDeletable", group.IsDeletable ? 1 : 0);
        command.Parameters.AddWithValue("@isShared", group.IsShared ? 1 : 0);

        var id = await command.ExecuteScalarAsync(ct);
        group.Id = Convert.ToInt32(id);
    }

    public async Task UpdateAsync(ClipGroup group, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE clip_group SET name = @name, is_deletable = @isDeletable, is_shared = @isShared WHERE id = @id";
        command.Parameters.AddWithValue("@name", group.Name);
        command.Parameters.AddWithValue("@isDeletable", group.IsDeletable ? 1 : 0);
        command.Parameters.AddWithValue("@isShared", group.IsShared ? 1 : 0);
        command.Parameters.AddWithValue("@id", group.Id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;

        var group = await GetByIdAsync(connection, id, ct);
        if (group is null) return;

        // Cast : BeginTransactionAsync est déclaré sur DbConnection et rend un
        // DbTransaction, alors que SqliteCommand.Transaction exige le type concret.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        using (var nullifyCommand = connection.CreateCommand())
        {
            nullifyCommand.Transaction = transaction;
            nullifyCommand.CommandText = "UPDATE clipboard_entry SET group_id = NULL WHERE group_id = @id";
            nullifyCommand.Parameters.AddWithValue("@id", id);
            await nullifyCommand.ExecuteNonQueryAsync(ct);
        }

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM clip_group WHERE id = @id";
            deleteCommand.Parameters.AddWithValue("@id", id);
            await deleteCommand.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private static async Task<ClipGroup?> GetByIdAsync(SqliteConnection connection, int id, CancellationToken ct)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, is_deletable, is_shared FROM clip_group WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);

        using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRow(reader) : null;
    }

    private static ClipGroup MapRow(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1),
        IsDeletable = reader.GetInt32(2) != 0,
        IsShared = reader.GetInt32(3) != 0,
    };
}
