using System.IO;

namespace Clypher.Services;

/// <summary>
/// Source de vérité unique pour la résolution du dossier de données de l'application.
/// Respecte la variable d'environnement CLYPHER_DATA_DIR (posée par l'argument CLI
/// --data-dir) et retombe sinon sur %AppData%\Clypher.
/// </summary>
public static class AppPaths
{
    /// <summary>Nom de la variable d'environnement d'isolation (posée par --data-dir).</summary>
    public const string DataDirEnvironmentVariable = "CLYPHER_DATA_DIR";

    /// <summary>Nom du dossier applicatif sous %AppData% quand aucune isolation n'est demandée.</summary>
    public const string DefaultFolderName = "Clypher";

    /// <summary>Nom du sous-dossier de journalisation.</summary>
    public const string LogsFolderName = "logs";

    /// <summary>
    /// Fonction pure : résout le dossier de données à partir d'une éventuelle surcharge
    /// et du chemin %AppData% roaming. Testable sans toucher aux variables d'environnement.
    /// </summary>
    public static string ResolveDataDirectory(string? overrideDirectory, string roamingAppDataPath)
    {
        // IsNullOrEmpty (et non IsNullOrWhiteSpace) : sémantique de référence de
        // DbConnectionFactory et InstanceNames, en production — à ne pas changer.
        if (!string.IsNullOrEmpty(overrideDirectory))
        {
            return overrideDirectory;
        }

        return Path.Combine(roamingAppDataPath, DefaultFolderName);
    }

    /// <summary>Dossier de données courant. Lit la variable d'environnement à chaque appel.</summary>
    public static string DataDirectory => ResolveDataDirectory(
        Environment.GetEnvironmentVariable(DataDirEnvironmentVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>Sous-dossier de journalisation, dérivé du dossier de données.</summary>
    public static string LogsDirectory => Path.Combine(DataDirectory, LogsFolderName);

    /// <summary>Crée le dossier de données si nécessaire et renvoie son chemin.</summary>
    public static string EnsureDataDirectory()
    {
        var path = DataDirectory;
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Crée le sous-dossier de journalisation si nécessaire et renvoie son chemin.</summary>
    public static string EnsureLogsDirectory()
    {
        var path = LogsDirectory;
        Directory.CreateDirectory(path);
        return path;
    }
}
