using System.Text.Json;
using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Jint;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class ScriptSeedTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ScriptRepository _sut;

    private static readonly JsonSerializerOptions CaseInsensitiveOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ScriptSeedTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new ScriptRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ScriptSeed_GetAll_ShouldReturnTwentySixScriptsSortedByOrderIndex()
    {
        var result = _sut.GetAll();

        Assert.Equal(26, result.Count);
        Assert.Equal(Enumerable.Range(0, 26), result.Select(s => s.Order));
    }

    [Fact]
    public void ScriptSeed_ShouldMatchSourceJsonCodeById()
    {
        var source = LoadSourceScripts();
        var seeded = _sut.GetAll();

        Assert.Equal(source.Count, seeded.Count);
        foreach (var expected in source)
        {
            var actual = seeded.Single(s => s.Id == expected.Id);
            Assert.Equal(expected.Code, actual.Code);
        }
    }

    [Fact]
    public void ScriptSeed_LastUsedAt_ShouldAlwaysBeNull()
    {
        Assert.All(_sut.GetAll(), s => Assert.Null(s.LastUsedAt));
    }

    [Fact]
    public void ScriptSeed_Code_ShouldAllBeValidJavaScript()
    {
        foreach (var script in _sut.GetAll())
        {
            var exception = Record.Exception(() => Engine.PrepareScript(script.Code));
            Assert.Null(exception);
        }
    }

    private static List<ClypherScript> LoadSourceScripts()
    {
        var path = Path.Combine(RepoRoot.Find(), "Clypher.Tests", "Fixtures", "scripts.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<ClypherScript>>(json, CaseInsensitiveOptions)!;
    }
}
