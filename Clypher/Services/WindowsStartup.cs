using Microsoft.Win32;

namespace Clypher.Services;

/// <summary>Inscription de Clypher au démarrage de Windows : valeur <c>Clypher</c> dans
/// la clé Run de l'utilisateur courant, comme Ditto. Aucune élévation requise, et le
/// registre reste l'unique source de vérité (rien dans settings.json).</summary>
public sealed class WindowsStartup : IWindowsStartup
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Clypher";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) is not null;
    }

    public void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                key.SetValue(ValueName, BuildCommandLine(Environment.ProcessPath!,
                    App.ParseDataDirArg(Environment.GetCommandLineArgs())));
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            // Une stratégie de groupe peut verrouiller la clé Run : cocher une case
            // ne doit jamais faire tomber l'application.
            ErrorLog.Write("WindowsStartup", ex);
        }
    }

    /// <summary>Construit la ligne de commande à inscrire dans la clé Run : le chemin de
    /// l'exécutable entre guillemets, suivi de --data-dir quand l'instance courante en
    /// utilise un (sans quoi l'instance relancée au démarrage ouvrirait une autre base).</summary>
    public static string BuildCommandLine(string exePath, string? dataDir)
        => string.IsNullOrWhiteSpace(dataDir)
            ? $"\"{exePath}\""
            : $"\"{exePath}\" --data-dir \"{dataDir}\"";
}
