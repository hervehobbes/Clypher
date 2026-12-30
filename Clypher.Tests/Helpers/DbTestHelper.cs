using Clypher.Data;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Helpers;

public static class DbTestHelper
{
    public static SqliteConnection CreateInMemoryDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        // Aligner l'environnement de test sur la production (DbConnectionFactory) :
        // sans ce PRAGMA, les ON DELETE CASCADE (entry_tag) ne s'appliquent pas.
        using (var fkPragma = connection.CreateCommand())
        {
            fkPragma.CommandText = "PRAGMA foreign_keys = ON;";
            fkPragma.ExecuteNonQuery();
        }

        SqliteFunctions.Register(connection);

        MigrationRunner.RunMigrations(connection);
        return connection;
    }
}
