using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class ScriptRepository : IScriptRepository
{
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public ScriptRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal ScriptRepository(SqliteConnection connection)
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

    public IReadOnlyList<ClypherScript> GetAll()
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, code, execution_mode, is_enabled, order_index, last_used_at
            FROM script ORDER BY order_index ASC
            """;

        var scripts = new List<ClypherScript>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            scripts.Add(MapRow(reader));
        }
        return scripts;
    }

    public async Task ReplaceAllAsync(IEnumerable<ClypherScript> items, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;

        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM script";
            await deleteCommand.ExecuteNonQueryAsync(ct);
        }

        foreach (var item in items)
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO script (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
                VALUES (@id, @name, @code, @executionMode, @isEnabled, @orderIndex, @lastUsedAt)
                """;
            insertCommand.Parameters.AddWithValue("@id", item.Id.ToString());
            insertCommand.Parameters.AddWithValue("@name", item.Name);
            insertCommand.Parameters.AddWithValue("@code", item.Code);
            insertCommand.Parameters.AddWithValue("@executionMode", item.ExecutionMode.ToString());
            insertCommand.Parameters.AddWithValue("@isEnabled", item.IsEnabled ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@orderIndex", item.Order);
            insertCommand.Parameters.AddWithValue("@lastUsedAt", (object?)item.LastUsedAt ?? DBNull.Value);
            await insertCommand.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task TouchLastUsedAsync(IEnumerable<Guid> ids, DateTime usedAt, CancellationToken ct = default)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return;

        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();

        var parameterNames = new string[idList.Count];
        for (var i = 0; i < idList.Count; i++)
        {
            var parameterName = $"@id{i}";
            parameterNames[i] = parameterName;
            command.Parameters.AddWithValue(parameterName, idList[i].ToString());
        }
        command.Parameters.AddWithValue("@usedAt", usedAt);
#pragma warning disable S2077, CA2100 // Seuls des noms de paramètres @idN sont interpolés ; les valeurs restent paramétrées
        command.CommandText = $"UPDATE script SET last_used_at = @usedAt WHERE id IN ({string.Join(", ", parameterNames)})";
#pragma warning restore S2077, CA2100
        await command.ExecuteNonQueryAsync(ct);
    }

    private static ClypherScript MapRow(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        Name = reader.GetString(1),
        Code = reader.GetString(2),
        ExecutionMode = Enum.Parse<ExecutionMode>(reader.GetString(3), ignoreCase: true),
        IsEnabled = reader.GetInt32(4) != 0,
        Order = reader.GetInt32(5),
        LastUsedAt = reader.IsDBNull(6) ? null : reader.GetDateTime(6),
    };
}
