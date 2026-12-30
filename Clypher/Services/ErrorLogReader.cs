using System.IO;
using Clypher.Models;

namespace Clypher.Services;

/// <summary>Lecture des journaux d'erreur/crash écrits par <see cref="ErrorLog"/> depuis
/// <see cref="AppPaths.LogsDirectory"/>, pour l'onglet Erreurs des paramètres.</summary>
public sealed class ErrorLogReader : IErrorLogReader
{
    private const int ContextReadBufferBytes = 1024;
    private const string ContextPrefix = "Context: ";

    public Task<IReadOnlyList<ErrorLogEntry>> ListAsync(CancellationToken ct = default)
    {
        var folder = AppPaths.LogsDirectory;
        if (!Directory.Exists(folder))
        {
            return Task.FromResult<IReadOnlyList<ErrorLogEntry>>([]);
        }

        var entries = new List<ErrorLogEntry>();
        foreach (var filePath in Directory.EnumerateFiles(folder))
        {
            var fileName = Path.GetFileName(filePath);
            if (!ErrorLogEntry.TryFromFileName(fileName, out var entry) || entry is null)
            {
                continue;
            }

            entries.Add(entry with { FilePath = filePath, Context = ReadContext(filePath) });
        }

        entries.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
        return Task.FromResult<IReadOnlyList<ErrorLogEntry>>(entries);
    }

    public async Task<string> ReadTextAsync(string filePath, CancellationToken ct = default)
        => await File.ReadAllTextAsync(filePath, ct);

    public Task DeleteAllAsync(IEnumerable<ErrorLogEntry> entries, CancellationToken ct = default)
    {
        foreach (var entry in entries)
        {
            File.Delete(entry.FilePath);
        }
        return Task.CompletedTask;
    }

    public DateTime? GetLatestTimestamp()
    {
        var folder = AppPaths.LogsDirectory;
        if (!Directory.Exists(folder))
        {
            return null;
        }

        DateTime? latest = null;
        foreach (var filePath in Directory.EnumerateFiles(folder))
        {
            if (!ErrorLogEntry.TryFromFileName(Path.GetFileName(filePath), out var entry) || entry is null)
            {
                continue;
            }

            if (latest is null || entry.Timestamp > latest)
            {
                latest = entry.Timestamp;
            }
        }
        return latest;
    }

    private static string? ReadContext(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buffer = new byte[ContextReadBufferBytes];
            var read = stream.Read(buffer, 0, buffer.Length);
            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            var firstLine = text.Split('\n', 2)[0].TrimEnd('\r');
            return firstLine.StartsWith(ContextPrefix, StringComparison.Ordinal)
                ? firstLine[ContextPrefix.Length..]
                : null;
        }
        catch
        {
            return null;
        }
    }
}
