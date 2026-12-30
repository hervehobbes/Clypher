using System.Text.Json;
using System.Text.RegularExpressions;
using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class TransformRuleSeedTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TransformRuleRepository _sut;

    private static readonly JsonSerializerOptions CaseInsensitiveOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public TransformRuleSeedTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new TransformRuleRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void TransformRuleSeed_GetAll_ShouldReturnElevenRulesSortedByOrderIndex()
    {
        var result = _sut.GetAll();

        Assert.Equal(11, result.Count);
        Assert.Equal(Enumerable.Range(0, 11), result.Select(r => r.Order));
    }

    [Fact]
    public void TransformRuleSeed_ShouldMatchSourceJsonContentById()
    {
        var source = LoadSourceRules();
        var seeded = _sut.GetAll();

        Assert.Equal(source.Count, seeded.Count);
        foreach (var expected in source)
        {
            var actual = seeded.Single(r => r.Id == expected.Id);
            Assert.Equal(expected.Pattern, actual.Pattern);
            Assert.Equal(expected.Replacement, actual.Replacement);
            Assert.Equal(expected.IsRegex, actual.IsRegex);
            Assert.Equal(expected.IgnoreCase, actual.IgnoreCase);
            Assert.Equal(expected.Multiline, actual.Multiline);
            Assert.Equal(expected.Singleline, actual.Singleline);
        }
    }

    [Fact]
    public void TransformRuleSeed_LastUsedAt_ShouldAlwaysBeNull()
    {
        Assert.All(_sut.GetAll(), r => Assert.Null(r.LastUsedAt));
    }

    [Fact]
    public void TransformRuleSeed_RegexPatterns_ShouldAllCompile()
    {
        foreach (var rule in _sut.GetAll().Where(r => r.IsRegex))
        {
            var exception = Record.Exception(() => new Regex(rule.Pattern));
            Assert.Null(exception);
        }
    }

    private static List<TransformRule> LoadSourceRules()
    {
        var path = Path.Combine(RepoRoot.Find(), "Clypher.Tests", "Fixtures", "transforms.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<TransformRule>>(json, CaseInsensitiveOptions)!;
    }
}
