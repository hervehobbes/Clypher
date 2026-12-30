using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class TransformRuleRepository : ITransformRuleRepository
{
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public TransformRuleRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal TransformRuleRepository(SqliteConnection connection)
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

    public IReadOnlyList<TransformRule> GetAll()
    {
        using var lease = Lease();
        var connection = lease.Connection;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline,
                   is_enabled, execution_mode, order_index, last_used_at
            FROM transform_rule ORDER BY order_index ASC
            """;

        var rules = new List<TransformRule>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rules.Add(MapRow(reader));
        }
        return rules;
    }

    public async Task ReplaceAllAsync(IEnumerable<TransformRule> items, CancellationToken ct = default)
    {
        using var lease = Lease();
        var connection = lease.Connection;

        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM transform_rule";
            await deleteCommand.ExecuteNonQueryAsync(ct);
        }

        foreach (var item in items)
        {
            using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO transform_rule
                    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline,
                     is_enabled, execution_mode, order_index, last_used_at)
                VALUES
                    (@id, @name, @pattern, @replacement, @isRegex, @ignoreCase, @multiline, @singleline,
                     @isEnabled, @executionMode, @orderIndex, @lastUsedAt)
                """;
            insertCommand.Parameters.AddWithValue("@id", item.Id.ToString());
            insertCommand.Parameters.AddWithValue("@name", item.Name);
            insertCommand.Parameters.AddWithValue("@pattern", item.Pattern);
            insertCommand.Parameters.AddWithValue("@replacement", item.Replacement);
            insertCommand.Parameters.AddWithValue("@isRegex", item.IsRegex ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@ignoreCase", item.IgnoreCase ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@multiline", item.Multiline ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@singleline", item.Singleline ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@isEnabled", item.IsEnabled ? 1 : 0);
            insertCommand.Parameters.AddWithValue("@executionMode", item.ExecutionMode.ToString());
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
        command.CommandText = $"UPDATE transform_rule SET last_used_at = @usedAt WHERE id IN ({string.Join(", ", parameterNames)})";
#pragma warning restore S2077, CA2100
        await command.ExecuteNonQueryAsync(ct);
    }

    private static TransformRule MapRow(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        Name = reader.GetString(1),
        Pattern = reader.GetString(2),
        Replacement = reader.GetString(3),
        IsRegex = reader.GetInt32(4) != 0,
        IgnoreCase = reader.GetInt32(5) != 0,
        Multiline = reader.GetInt32(6) != 0,
        Singleline = reader.GetInt32(7) != 0,
        IsEnabled = reader.GetInt32(8) != 0,
        ExecutionMode = Enum.Parse<ExecutionMode>(reader.GetString(9), ignoreCase: true),
        Order = reader.GetInt32(10),
        LastUsedAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
    };
}
