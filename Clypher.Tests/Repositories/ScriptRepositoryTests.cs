using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class ScriptRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ScriptRepository _sut;

    public ScriptRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new ScriptRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private static ClypherScript MakeScript(string name = "Script", int order = 0, DateTime? lastUsedAt = null) => new()
    {
        Name = name,
        Code = "return input.toUpperCase();",
        ExecutionMode = ExecutionMode.ALaDemande,
        IsEnabled = true,
        Order = order,
        LastUsedAt = lastUsedAt,
    };

    [Fact]
    public async Task ScriptRepository_ReplaceAllAsync_ShouldRoundTripAllProperties()
    {
        // Arrange
        var script = MakeScript();

        // Act
        await _sut.ReplaceAllAsync([script]);
        var result = _sut.GetAll();

        // Assert
        var loaded = Assert.Single(result);
        Assert.Equal(script.Id, loaded.Id);
        Assert.Equal(script.Name, loaded.Name);
        Assert.Equal(script.Code, loaded.Code);
        Assert.Equal(script.ExecutionMode, loaded.ExecutionMode);
        Assert.Equal(script.IsEnabled, loaded.IsEnabled);
        Assert.Equal(script.Order, loaded.Order);
        Assert.Null(loaded.LastUsedAt);
    }

    [Fact]
    public async Task ScriptRepository_ReplaceAllAsync_ShouldRoundTripLastUsedAtWhenSet()
    {
        // Arrange
        var usedAt = new DateTime(2026, 1, 5, 10, 30, 0);
        var script = MakeScript(lastUsedAt: usedAt);

        // Act
        await _sut.ReplaceAllAsync([script]);
        var loaded = Assert.Single(_sut.GetAll());

        // Assert
        Assert.Equal(usedAt, loaded.LastUsedAt);
    }

    [Fact]
    public async Task ScriptRepository_GetAll_ShouldReturnScriptsSortedByOrderIndex()
    {
        // Arrange
        await _sut.ReplaceAllAsync([
            MakeScript("Second", order: 1),
            MakeScript("First", order: 0),
        ]);

        // Act
        var result = _sut.GetAll();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("First", result[0].Name);
        Assert.Equal("Second", result[1].Name);
    }

    [Fact]
    public async Task ScriptRepository_ReplaceAllAsync_ShouldReplaceRatherThanAppend()
    {
        // Arrange
        await _sut.ReplaceAllAsync([MakeScript("Old")]);

        // Act
        await _sut.ReplaceAllAsync([MakeScript("New")]);
        var result = _sut.GetAll();

        // Assert
        var loaded = Assert.Single(result);
        Assert.Equal("New", loaded.Name);
    }

    [Fact]
    public async Task ScriptRepository_ReplaceAllAsync_WithEmptyCollection_ShouldEmptyTable()
    {
        // Arrange
        await _sut.ReplaceAllAsync([MakeScript()]);

        // Act
        await _sut.ReplaceAllAsync([]);

        // Assert
        Assert.Empty(_sut.GetAll());
    }

    [Fact]
    public async Task ScriptRepository_TouchLastUsedAsync_ShouldOnlyTouchProvidedIds()
    {
        // Arrange
        var touched = MakeScript("Touched");
        var untouched = MakeScript("Untouched");
        await _sut.ReplaceAllAsync([touched, untouched]);
        var usedAt = new DateTime(2026, 2, 1, 8, 0, 0);

        // Act
        await _sut.TouchLastUsedAsync([touched.Id], usedAt);
        var result = _sut.GetAll();

        // Assert
        Assert.Equal(usedAt, result.Single(r => r.Id == touched.Id).LastUsedAt);
        Assert.Null(result.Single(r => r.Id == untouched.Id).LastUsedAt);
    }
}
