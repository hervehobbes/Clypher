using System.IO;

namespace Clypher.Services;

internal static class ErrorLog
{
    public static void Write(string category, Exception ex, string? context = null)
    {
        try
        {
            var folder = AppPaths.EnsureLogsDirectory();
            var fileName = ErrorLogNaming.BuildFileName(
                category, DateTime.Now, name => File.Exists(Path.Combine(folder, name)));
            var path = Path.Combine(folder, fileName);
            var text = context is null ? ex.ToString() : $"Context: {context}{Environment.NewLine}{ex}";
            File.WriteAllText(path, text);
        }
        catch
        {
            // Le journal d'erreur ne doit jamais lui-même planter l'appli.
        }
    }

    public static void WriteDiagnostic(string category, string message)
    {
        try
        {
            var folder = AppPaths.EnsureLogsDirectory();
            var path = Path.Combine(folder, $"{category}.log");
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Le journal de diagnostic ne doit jamais lui-même planter l'appli.
        }
    }
}
