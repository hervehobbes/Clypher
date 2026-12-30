using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data.Repositories;

public sealed class StatisticsRepository : IStatisticsRepository
{
    private readonly DbConnectionFactory? _factory;
    private readonly SqliteConnection? _testConnection;

    public StatisticsRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // For testing only
    internal StatisticsRepository(SqliteConnection connection)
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

    public async Task<IReadOnlyList<StatBucket>> GetCountByMonthAsync(int? workspaceId = null, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        var where = workspaceId is null ? "" : "WHERE workspace_id = @workspaceId";
        if (workspaceId is not null) command.Parameters.AddWithValue("@workspaceId", workspaceId.Value);
        // Aucun filtre sur deleted_at : on compte toutes les entrées présentes en base
        // (actives et soft-deleted). Les entrées hard-deleted/purgées ne sont plus en base.
#pragma warning disable S2077 // Seul un fragment SQL constant est interpolé
        command.CommandText = $"""
            SELECT strftime('%Y-%m', captured_at) AS label, COUNT(*) AS cnt
            FROM clipboard_entry
            {where}
            GROUP BY label
            ORDER BY label DESC
            """;
#pragma warning restore S2077

        var result = new List<StatBucket>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            // Un mois sans entrée capturée n'apparaît pas ; captured_at est NOT NULL en base,
            // mais strftime peut renvoyer NULL sur un format inattendu → on ignore cette ligne.
            if (reader.IsDBNull(0)) continue;
            result.Add(new StatBucket(reader.GetString(0), reader.GetInt32(1)));
        }
        return result;
    }

    public async Task<IReadOnlyList<StatBucket>> GetCountByTypeAsync(int? workspaceId = null, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        var where = workspaceId is null ? "" : "WHERE workspace_id = @workspaceId";
        if (workspaceId is not null) command.Parameters.AddWithValue("@workspaceId", workspaceId.Value);
#pragma warning disable S2077 // Seul un fragment SQL constant est interpolé
        command.CommandText = $"""
            SELECT content_type AS label, COUNT(*) AS cnt
            FROM clipboard_entry
            {where}
            GROUP BY content_type
            ORDER BY cnt DESC, label ASC
            """;
#pragma warning restore S2077

        var result = new List<StatBucket>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new StatBucket(reader.GetString(0), reader.GetInt32(1)));
        }
        return result;
    }

    public async Task<IReadOnlyList<StatBucket>> GetCountByAppAsync(int? workspaceId = null, CancellationToken ct = default)
    {
        using var lease = Lease();
        using var command = lease.Connection.CreateCommand();
        var where = workspaceId is null ? "" : "WHERE workspace_id = @workspaceId";
        if (workspaceId is not null) command.Parameters.AddWithValue("@workspaceId", workspaceId.Value);
        // NULL et chaîne vide finissent dans le même seau, de libellé vide : le ViewModel
        // le traduit. L'agrégation se fait en base, jamais en mémoire.
#pragma warning disable S2077 // Seul un fragment SQL constant est interpolé
        command.CommandText = $"""
            SELECT COALESCE(NULLIF(source_app, ''), '') AS label, COUNT(*) AS cnt
            FROM clipboard_entry
            {where}
            GROUP BY label
            ORDER BY cnt DESC, label ASC
            """;
#pragma warning restore S2077

        var result = new List<StatBucket>();
        using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new StatBucket(reader.GetString(0), reader.GetInt32(1)));
        }
        return result;
    }
}
