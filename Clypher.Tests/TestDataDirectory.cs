using System.IO;
using System.Runtime.CompilerServices;
using Clypher.Services;

namespace Clypher.Tests;

/// <summary>
/// Isole les journaux du host de test hors du vrai profil utilisateur, sans toucher au
/// code de production : ErrorLog écrit via AppPaths.EnsureLogsDirectory(), qui résout
/// CLYPHER_DATA_DIR à chaque accès (pas de cache). Sans ce fichier, chaque run de tests
/// dépose dans %AppData%\Clypher\logs les erreurs volontairement provoquées par les
/// fixtures (motif invalide, script à boucle infinie…) et noie le vrai signal de
/// l'onglet Erreurs.
/// ModuleInitializer s'exécute avant tout test, indépendamment de la version d'xUnit ;
/// ProcessExit supprime le dossier temporaire en fin de run. Ce fichier n'est pas du
/// code mort : le retirer rouvrirait la fuite.
/// </summary>
internal static class TestDataDirectory
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var path = Path.Combine(Path.GetTempPath(), $"clypher-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);

        // Portée process, inconditionnel : une éventuelle valeur héritée est écrasée,
        // l'isolation prime.
        Environment.SetEnvironmentVariable(AppPaths.DataDirEnvironmentVariable, path);

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch
            {
                // Un nettoyage qui échoue ne doit jamais faire rouge une suite verte.
            }
        };
    }
}
