using System.IO;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace Clypher.Data;

public static class MigrationRunner
{
    private const string ResourcePrefix = "Clypher.Data.Migrations.";

    private const string ForeignKeysOffMarker = "-- clypher:foreign-keys-off";

    public static void RunMigrations(SqliteConnection connection) => RunMigrations(connection, int.MaxValue);

    internal static void RunMigrations(SqliteConnection connection, int maxVersion)
    {
        EnsureSchemaVersionTable(connection);

        foreach (var migration in GetPendingMigrations(connection))
        {
            if (migration.version > maxVersion) break;

            // PRAGMA foreign_keys est sans effet dans une transaction : il se coupe avant.
            var foreignKeysOff = migration.sql.StartsWith(ForeignKeysOffMarker, StringComparison.Ordinal);
            var restoreForeignKeys = foreignKeysOff && ExecuteScalarLong(connection, "PRAGMA foreign_keys;") == 1;
            if (foreignKeysOff) ExecuteNonQuery(connection, "PRAGMA foreign_keys = OFF;");

            try
            {
                using var transaction = connection.BeginTransaction();
                try
                {
                    using var command = connection.CreateCommand();
                    command.Transaction = transaction;
#pragma warning disable CA2100 // migration.sql vient des scripts .sql embarqués dans l'assembly, jamais d'une entrée externe
                    command.CommandText = migration.sql;
#pragma warning restore CA2100
                    command.ExecuteNonQuery();

                    if (foreignKeysOff) EnsureNoForeignKeyViolation(connection, transaction);

                    transaction.Commit();
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    Console.Error.WriteLine($"Migration {migration.version}_{migration.name} failed: {ex.Message}");
                    throw;
                }
            }
            finally
            {
                if (restoreForeignKeys) ExecuteNonQuery(connection, "PRAGMA foreign_keys = ON;");
            }
        }
    }

    private static void EnsureSchemaVersionTable(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_version (
                version     INTEGER PRIMARY KEY,
                name        TEXT    NOT NULL,
                applied_at  TEXT    NOT NULL DEFAULT (datetime('now'))
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void EnsureNoForeignKeyViolation(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA foreign_key_check;";
        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            throw new InvalidOperationException(
                $"Foreign key violation after migration: table {reader.GetString(0)}, row {reader.GetValue(1)}.");
        }
    }

    private static void ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // sql est un littéral PRAGMA des appelants de ce fichier
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }

    private static long ExecuteScalarLong(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // sql est un littéral PRAGMA des appelants de ce fichier
        command.CommandText = sql;
#pragma warning restore CA2100
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static IEnumerable<(int version, string name, string sql)> GetPendingMigrations(SqliteConnection connection)
    {
        var appliedVersions = new HashSet<int>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT version FROM schema_version;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                appliedVersions.Add(reader.GetInt32(0));
            }
        }

        var assembly = Assembly.GetExecutingAssembly();
        var migrations = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Select(resourceName =>
            {
                var fileName = resourceName[ResourcePrefix.Length..];
                var version = int.Parse(fileName[..fileName.IndexOf('_')]);
                var name = fileName[(fileName.IndexOf('_') + 1)..^".sql".Length];
                return (version, name, resourceName);
            })
            .OrderBy(m => m.version);

        foreach (var (version, name, resourceName) in migrations)
        {
            if (appliedVersions.Contains(version)) continue;

            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Resource not found: {resourceName}");
            using var reader = new StreamReader(stream);
            yield return (version, name, reader.ReadToEnd());
        }
    }
}
