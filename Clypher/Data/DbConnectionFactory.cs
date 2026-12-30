using System.IO;
using System.Security.Cryptography;
using Clypher.Services;
using Microsoft.Data.Sqlite;

namespace Clypher.Data;

public sealed class DbConnectionFactory
{
    private readonly string _dbPath;
    private readonly string _keyPath;

    public DbConnectionFactory()
    {
        var appData = AppPaths.EnsureDataDirectory();
        _dbPath = Path.Combine(appData, "clypher.db");
        _keyPath = Path.Combine(appData, ".clypher.key");
    }

    /// <summary>Chemin du fichier de base (clypher.db), résolu au démarrage via
    /// AppPaths. Source unique pour toute mesure de taille du fichier.</summary>
    public string DatabasePath => _dbPath;

    public SqliteConnection CreateOpenConnection()
    {
        var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();

        var keyHex = GetOrCreateKeyHex();
        using var pragma = connection.CreateCommand();
#pragma warning disable S2077, CA2100 // PRAGMA n'accepte pas de paramètre ; keyHex est de l'hexadécimal produit par GetOrCreateKeyHex
        pragma.CommandText = $"PRAGMA key = \"x'{keyHex}'\";";
#pragma warning restore S2077, CA2100
        pragma.ExecuteNonQuery();

        // Nécessaire pour que les ON DELETE CASCADE (entry_tag) soient appliqués :
        // SQLite désactive l'application des clés étrangères par défaut, connexion par connexion.
        using var fkPragma = connection.CreateCommand();
        fkPragma.CommandText = "PRAGMA foreign_keys = ON;";
        fkPragma.ExecuteNonQuery();

        SqliteFunctions.Register(connection);

        return connection;
    }

    private string GetOrCreateKeyHex()
    {
        byte[] keyBytes;
        if (File.Exists(_keyPath))
        {
            var protectedBytes = File.ReadAllBytes(_keyPath);
            keyBytes = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        }
        else
        {
            keyBytes = RandomNumberGenerator.GetBytes(32);
            var protectedBytes = ProtectedData.Protect(keyBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_keyPath, protectedBytes);
        }

        return Convert.ToHexString(keyBytes);
    }
}
