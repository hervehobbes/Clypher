using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class TransformRuleRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TransformRuleRepository _sut;

    public TransformRuleRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new TransformRuleRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private static TransformRule MakeRule(string name = "Rule", int order = 0, DateTime? lastUsedAt = null) => new()
    {
        Name = name,
        Pattern = @"\d+",
        Replacement = "N",
        IsRegex = true,
        IgnoreCase = false,
        Multiline = true,
        Singleline = true,
        IsEnabled = true,
        ExecutionMode = ExecutionMode.Systematique,
        Order = order,
        LastUsedAt = lastUsedAt,
    };

    [Fact]
    public async Task TransformRuleRepository_ReplaceAllAsync_ShouldRoundTripAllProperties()
    {
        // Arrange
        var rule = MakeRule();

        // Act
        await _sut.ReplaceAllAsync([rule]);
        var result = _sut.GetAll();

        // Assert
        var loaded = Assert.Single(result);
        Assert.Equal(rule.Id, loaded.Id);
        Assert.Equal(rule.Name, loaded.Name);
        Assert.Equal(rule.Pattern, loaded.Pattern);
        Assert.Equal(rule.Replacement, loaded.Replacement);
        Assert.Equal(rule.IsRegex, loaded.IsRegex);
        Assert.Equal(rule.IgnoreCase, loaded.IgnoreCase);
        Assert.Equal(rule.Multiline, loaded.Multiline);
        Assert.Equal(rule.Singleline, loaded.Singleline);
        Assert.Equal(rule.IsEnabled, loaded.IsEnabled);
        Assert.Equal(rule.ExecutionMode, loaded.ExecutionMode);
        Assert.Equal(rule.Order, loaded.Order);
        Assert.Null(loaded.LastUsedAt);
    }

    [Fact]
    public async Task TransformRuleRepository_ReplaceAllAsync_ShouldRoundTripLastUsedAtWhenSet()
    {
        // Arrange
        var usedAt = new DateTime(2026, 1, 5, 10, 30, 0);
        var rule = MakeRule(lastUsedAt: usedAt);

        // Act
        await _sut.ReplaceAllAsync([rule]);
        var loaded = Assert.Single(_sut.GetAll());

        // Assert
        Assert.Equal(usedAt, loaded.LastUsedAt);
    }

    [Fact]
    public async Task TransformRuleRepository_GetAll_ShouldReturnRulesSortedByOrderIndex()
    {
        // Arrange
        await _sut.ReplaceAllAsync([
            MakeRule("Second", order: 1),
            MakeRule("First", order: 0),
        ]);

        // Act
        var result = _sut.GetAll();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("First", result[0].Name);
        Assert.Equal("Second", result[1].Name);
    }

    [Fact]
    public async Task TransformRuleRepository_ReplaceAllAsync_ShouldReplaceRatherThanAppend()
    {
        // Arrange
        await _sut.ReplaceAllAsync([MakeRule("Old")]);

        // Act
        await _sut.ReplaceAllAsync([MakeRule("New")]);
        var result = _sut.GetAll();

        // Assert
        var loaded = Assert.Single(result);
        Assert.Equal("New", loaded.Name);
    }

    [Fact]
    public async Task TransformRuleRepository_ReplaceAllAsync_WithEmptyCollection_ShouldEmptyTable()
    {
        // Arrange
        await _sut.ReplaceAllAsync([MakeRule()]);

        // Act
        await _sut.ReplaceAllAsync([]);

        // Assert
        Assert.Empty(_sut.GetAll());
    }

    [Fact]
    public async Task TransformRuleRepository_TouchLastUsedAsync_ShouldOnlyTouchProvidedIds()
    {
        // Arrange
        var touched = MakeRule("Touched");
        var untouched = MakeRule("Untouched");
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
