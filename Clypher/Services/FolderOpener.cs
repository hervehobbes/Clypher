using System.Diagnostics;
using System.IO;

namespace Clypher.Services;

/// <summary>Ouverture d'un dossier dans l'Explorateur Windows. Chemin complet de
/// l'exécutable (un « explorer.exe » non qualifié serait résolu par ShellExecuteEx
/// en incluant le répertoire courant) et argument passé par ArgumentList, qui quote
/// les chemins contenant des espaces.</summary>
internal static class FolderOpener
{
    public static void Open(string folderPath)
    {
        var explorerPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var startInfo = new ProcessStartInfo(explorerPath) { UseShellExecute = true };
        startInfo.ArgumentList.Add(folderPath);
        Process.Start(startInfo);
    }
}
