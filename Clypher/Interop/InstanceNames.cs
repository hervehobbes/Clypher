using System.Security.Cryptography;
using System.Text;

namespace Clypher.Interop;

/// <summary>
/// Dérive le nom du mutex mono-instance et de la fenêtre message-only à partir
/// de CLYPHER_DATA_DIR quand elle est définie, pour qu'une instance de test
/// (données isolées dans un dossier temporaire) ne collisionne jamais avec une
/// vraie instance tournant sur la même machine. Sans CLYPHER_DATA_DIR, noms
/// inchangés — comportement de production identique à avant.
/// </summary>
public static class InstanceNames
{
    public static string MutexName => Build("Clypher_SingleInstance_8F2E1A");

    public static string ListenerWindow => Build("ClypherClipboardListener");

    private static string Build(string baseName)
    {
        var dataDir = Environment.GetEnvironmentVariable("CLYPHER_DATA_DIR");
        if (string.IsNullOrEmpty(dataDir)) return baseName;

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataDir)))[..8];
        return $"{baseName}_{hash}";
    }
}
