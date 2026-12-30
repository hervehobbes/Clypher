using System.IO;
using System.Text.Json;
using Clypher.Models;

namespace Clypher.Services;

public sealed class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    // Null forbids any write for the rest of the session: a file that could not be read may still be valid.
    private string? _path;
    private AppSettings _current;

    public AppSettings Current => _current;

    /// <summary>True when the settings file could not be read and the defaults are in use.</summary>
    public bool WereReset { get; private set; }

    public string SettingsFolderPath { get; } = string.Empty;

    public AppSettingsService() : this(AppPaths.DataDirectory)
    {
    }

    internal AppSettingsService(string settingsFolderPath)
    {
        SettingsFolderPath = settingsFolderPath;
        _path = Path.Combine(SettingsFolderPath, "settings.json");
        _current = Load();
    }

    // For testing only
    internal AppSettingsService(AppSettings settings)
    {
        _current = settings;
    }

    private AppSettings Load()
    {
        var path = _path;
        if (path is null || !File.Exists(path))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is not null)
            {
                return settings;
            }

            // A JSON null is a damaged file too, set aside like a syntax error; the synthesized
            // exception keeps a trace in the Errors tab.
            return FallBackToDefaults(path, new InvalidDataException("The settings file holds JSON null."), setCorruptFileAside: true);
        }
        catch (JsonException ex)
        {
            return FallBackToDefaults(path, ex, setCorruptFileAside: true);
        }
        catch (Exception ex)
        {
            return FallBackToDefaults(path, ex, setCorruptFileAside: false);
        }
    }

    private AppSettings FallBackToDefaults(string path, Exception error, bool setCorruptFileAside)
    {
        ErrorLog.Write("settings-load", error);
        WereReset = true;

        if (!setCorruptFileAside)
        {
            _path = null;
        }
        else
        {
            try
            {
                File.Move(path, Path.Combine(SettingsFolderPath, $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
            }
            catch (Exception backupError)
            {
                ErrorLog.Write("settings-backup", backupError);
                _path = null;
            }
        }

        return new AppSettings();
    }

    public void Save()
    {
        if (_path is null) return;

        var directory = Path.GetDirectoryName(_path);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _path + ".tmp";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(_current, JsonOptions);
        using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, _path, overwrite: true);
    }

    public void Reload() => _current = Load();
}
