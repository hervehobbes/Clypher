using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class WorkspaceRepository : IWorkspaceRepository
{
    private const string Columns = "id, name, color, deleted_at";

    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public WorkspaceRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal WorkspaceRepository(SqliteConnection connection)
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

    public Task<IReadOnlyList<Workspace>> GetActiveAsync(CancellationToken ct = default) =>
        QueryAsync($"SELECT {Columns} FROM workspace WHERE deleted_at IS NULL ORDER BY (id = 1) DESC, name COLLATE NOCASE", ct);

    public Task<IReadOnlyList<Workspace>> GetDeletedAsync(CancellationToken ct = default) =>
        QueryAsync($"SELECT {Columns} FROM workspace WHERE deleted_at IS NOT NULL ORDER BY deleted_at DESC, id DESC", ct);

    public async Task<Workspace?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM workspace WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);

        using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRow(reader) : null;
    }

    public async Task AddAsync(Workspace workspace, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workspace (name, color) VALUES (@name, @color);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("@name", (object?)workspace.Name ?? DBNull.Value);
        command.Parameters.AddWithValue("@color", (object?)workspace.Color ?? DBNull.Value);

        var id = await command.ExecuteScalarAsync(ct);
        workspace.Id = Convert.ToInt32(id);
    }

    public async Task UpdateAsync(Workspace workspace, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "UPDATE workspace SET name = @name, color = @color WHERE id = @id AND id <> 1";
        command.Parameters.AddWithValue("@name", (object?)workspace.Name ?? DBNull.Value);
        command.Parameters.AddWithValue("@color", (object?)workspace.Color ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", workspace.Id);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> CountActiveEntriesAsync(int id, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM clipboard_entry WHERE workspace_id = @id AND deleted_at IS NULL";
        command.Parameters.AddWithValue("@id", id);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    public async Task SoftDeleteAsync(int id, CancellationToken ct = default)
    {
        if (id == Workspace.DefaultId) return;

        using var lease = Lease();
        var connection = lease.Connection;

        // Cast : BeginTransactionAsync rend un DbTransaction, alors que
        // SqliteCommand.Transaction exige le type concret.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        var state = await ReadDeletedAtAsync(connection, transaction, id, ct);
        if (state is not { IsDeleted: false }) return;

        // Une seule valeur T pour le workspace et ses entrées : c'est elle qui,
        // à la restauration, distingue les entrées tombées avec lui des autres.
        string timestamp;
        using (var nowCommand = connection.CreateCommand())
        {
            nowCommand.Transaction = transaction;
            nowCommand.CommandText = "SELECT datetime('now', 'localtime')";
            timestamp = (string)(await nowCommand.ExecuteScalarAsync(ct))!;
        }

        // Les entrées protégées et partagées (ARCHITECTURE.md, « Scope ») survivent au
        // workspace : elles passent dans le défaut sans être marquées supprimées.
#pragma warning disable S2077 // Seuls des fragments SQL constants et des noms de paramètres sont interpolés
        await ExecuteAsync(connection, transaction, $"""
            UPDATE clipboard_entry SET workspace_id = 1
            WHERE workspace_id = @id
              AND (group_id IN (SELECT id FROM clip_group WHERE is_deletable = 0)
                   OR {EntrySharing.IsShared("clipboard_entry")})
            """, id, null, ct);
#pragma warning restore S2077
        await ExecuteAsync(connection, transaction,
            "UPDATE clipboard_entry SET deleted_at = @t WHERE workspace_id = @id AND deleted_at IS NULL", id, timestamp, ct);
        await ExecuteAsync(connection, transaction,
            "UPDATE workspace SET deleted_at = @t WHERE id = @id", id, timestamp, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task RestoreAsync(int id, CancellationToken ct = default)
    {
        if (id == Workspace.DefaultId) return;

        using var lease = Lease();
        var connection = lease.Connection;
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        var state = await ReadDeletedAtAsync(connection, transaction, id, ct);
        if (state is not { IsDeleted: true }) return;

        await ExecuteAsync(connection, transaction,
            "UPDATE clipboard_entry SET deleted_at = NULL WHERE workspace_id = @id AND deleted_at = @t", id, state.Value.DeletedAt, ct);
        await ExecuteAsync(connection, transaction,
            "UPDATE workspace SET deleted_at = NULL WHERE id = @id", id, null, ct);

        await transaction.CommitAsync(ct);
    }

    // Lit deleted_at en texte brut : la comparaison avec clipboard_entry.deleted_at se fait octet pour octet.
    private static async Task<(bool IsDeleted, string? DeletedAt)?> ReadDeletedAtAsync(
        SqliteConnection connection, SqliteTransaction transaction, int id, CancellationToken ct)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT deleted_at FROM workspace WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);

        using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return reader.IsDBNull(0) ? (false, null) : (true, reader.GetString(0));
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection, SqliteTransaction transaction, string sql, int id, string? timestamp, CancellationToken ct)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
#pragma warning disable CA2100 // sql ne vient que de littéraux et de fragments constants des appelants (Columns, EntrySharing)
        command.CommandText = sql;
#pragma warning restore CA2100
        command.Parameters.AddWithValue("@id", id);
        if (timestamp is not null) command.Parameters.AddWithValue("@t", timestamp);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<IReadOnlyList<Workspace>> QueryAsync(string sql, CancellationToken ct)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
#pragma warning disable CA2100 // sql ne vient que de littéraux et de fragments constants des appelants (Columns)
        command.CommandText = sql;
#pragma warning restore CA2100

        var result = new List<Workspace>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(MapRow(reader));
        }
        return result;
    }

    private static Workspace MapRow(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.IsDBNull(1) ? null : reader.GetString(1),
        Color = reader.IsDBNull(2) ? null : reader.GetString(2),
        DeletedAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
    };
}
