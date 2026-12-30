using System.Text.Json;
using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class AppSettingsServiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"clypher-settings-{Guid.NewGuid():N}");

    public AppSettingsServiceTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string SettingsPath => Path.Combine(_folder, "settings.json");

    private static void AssertDefaults(AppSettingsService sut) =>
        Assert.Equal(JsonSerializer.Serialize(new AppSettings()), JsonSerializer.Serialize(sut.Current));

    [Fact]
    public void Load_MissingFile_UsesDefaultsWithoutReset()
    {
        var sut = new AppSettingsService(_folder);

        Assert.False(sut.WereReset);
        AssertDefaults(sut);
    }

    [Fact]
    public void Load_CorruptFile_IsSetAsideAndFlagsReset()
    {
        var original = "{abc"u8.ToArray();
        File.WriteAllBytes(SettingsPath, original);

        var sut = new AppSettingsService(_folder);

        Assert.True(sut.WereReset);
        AssertDefaults(sut);
        Assert.False(File.Exists(SettingsPath));
        var setAside = Assert.Single(Directory.GetFiles(_folder, "settings.corrupt-*.json"));
        Assert.Equal(original, File.ReadAllBytes(setAside));
    }

    [Fact]
    public void Load_EmptyFile_FlagsReset()
    {
        File.WriteAllText(SettingsPath, string.Empty);

        var sut = new AppSettingsService(_folder);

        Assert.True(sut.WereReset);
        AssertDefaults(sut);
    }

    [Fact]
    public void Load_JsonNull_FlagsReset()
    {
        File.WriteAllText(SettingsPath, "null");

        var sut = new AppSettingsService(_folder);

        Assert.True(sut.WereReset);
        AssertDefaults(sut);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Load_LockedFile_NeverOverwritesIt()
    {
        var original = JsonSerializer.SerializeToUtf8Bytes(new AppSettings { ExcludedApps = ["KeePass"] });
        File.WriteAllBytes(SettingsPath, original);

        AppSettingsService sut;
        using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            sut = new AppSettingsService(_folder);
            sut.Save();
        }

        Assert.True(sut.WereReset);
        Assert.Equal(original, File.ReadAllBytes(SettingsPath));
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsExcludedApps()
    {
        var sut = new AppSettingsService(_folder);
        sut.Current.ExcludedApps = ["KeePass", "1Password"];

        sut.Save();
        var reloaded = new AppSettingsService(_folder);

        Assert.False(reloaded.WereReset);
        Assert.Equal(["KeePass", "1Password"], reloaded.Current.ExcludedApps);
    }

    [Fact]
    public void Save_LeavesNoTemporaryFile()
    {
        var sut = new AppSettingsService(_folder);

        sut.Save();

        Assert.Equal([SettingsPath], Directory.GetFiles(_folder));
    }
}
