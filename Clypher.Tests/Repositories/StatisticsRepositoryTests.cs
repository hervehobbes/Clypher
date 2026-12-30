using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class StatisticsRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly StatisticsRepository _sut;

    public StatisticsRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new StatisticsRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Insère une entrée avec contrôle total sur les colonnes qui pilotent les
    /// agrégations (date, type, application source, suppression). On passe par du SQL brut
    /// car l'API du repo ne permet pas de poser un captured_at arbitraire ni un source_app
    /// vide, et les statistiques portent justement sur ces axes.</summary>
    private async Task SeedAsync(string contentType, string? sourceApp, string isoTimestamp, bool deleted = false)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO clipboard_entry (content, content_type, source_app, captured_at, deleted_at)
            VALUES (@content, @contentType, @sourceApp, @capturedAt, @deletedAt)
            """;
        cmd.Parameters.AddWithValue("@content", $"x-{Guid.NewGuid():N}");
        cmd.Parameters.AddWithValue("@contentType", contentType);
        cmd.Parameters.AddWithValue("@sourceApp", (object?)sourceApp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@capturedAt", isoTimestamp);
        cmd.Parameters.AddWithValue("@deletedAt", deleted ? isoTimestamp : (object?)DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task GetCountByMonthAsync_EmptyDatabase_ReturnsEmpty()
    {
        var result = await _sut.GetCountByMonthAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetCountByTypeAsync_EmptyDatabase_ReturnsEmpty()
    {
        var result = await _sut.GetCountByTypeAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetCountByAppAsync_EmptyDatabase_ReturnsEmpty()
    {
        var result = await _sut.GetCountByAppAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetCountByMonthAsync_GroupsByYearMonth_SortedRecentFirst()
    {
        // Arrange : 2 en juillet 2026, 1 en juin 2026, 1 en janvier 2025.
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00");
        await SeedAsync("text", "chrome", "2026-07-20 11:30:00");
        await SeedAsync("text", "firefox", "2026-06-01 08:00:00");
        await SeedAsync("text", "firefox", "2025-01-10 12:00:00");

        // Act
        var result = (await _sut.GetCountByMonthAsync()).ToList();

        // Assert : regroupé AAAA-MM, trié du plus récent au plus ancien.
        Assert.Equal(["2026-07", "2026-06", "2025-01"], result.Select(b => b.Label).ToArray());
        Assert.Equal(2, result[0].Count);
        Assert.Equal(1, result[1].Count);
        Assert.Equal(1, result[2].Count);
    }

    [Fact]
    public async Task GetCountByTypeAsync_GroupsByContentType_SortedByCountDesc()
    {
        // Arrange : 3 texte, 2 image.
        await SeedAsync("Text", "chrome", "2026-07-15 10:00:00");
        await SeedAsync("Text", "chrome", "2026-07-15 10:01:00");
        await SeedAsync("Text", "chrome", "2026-07-15 10:02:00");
        await SeedAsync("Image", "chrome", "2026-07-15 10:03:00");
        await SeedAsync("Image", "chrome", "2026-07-15 10:04:00");

        // Act
        var result = (await _sut.GetCountByTypeAsync()).ToList();

        // Assert : Text (3) avant Image (2) par ordre décroissant.
        Assert.Equal([("Text", 3), ("Image", 2)], result.Select(b => (b.Label, b.Count)).ToArray());
    }

    [Fact]
    public async Task GetCountByAppAsync_GroupsByApp_SortedByCountDesc()
    {
        // Arrange : 3 chrome, 2 firefox, 1 vscode.
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00");
        await SeedAsync("text", "chrome", "2026-07-15 10:01:00");
        await SeedAsync("text", "chrome", "2026-07-15 10:02:00");
        await SeedAsync("text", "firefox", "2026-07-15 10:03:00");
        await SeedAsync("text", "firefox", "2026-07-15 10:04:00");
        await SeedAsync("text", "vscode", "2026-07-15 10:05:00");

        // Act
        var result = (await _sut.GetCountByAppAsync()).ToList();

        // Assert
        Assert.Equal([("chrome", 3), ("firefox", 2), ("vscode", 1)], result.Select(b => (b.Label, b.Count)).ToArray());
    }

    [Fact]
    public async Task GetCountByAppAsync_NullOrEmptySourceApp_AggregatedAsUnknown()
    {
        // Arrange : NULL et chaîne vide doivent finir dans le même seau, de libellé vide.
        // Plus une application connue pour contraste.
        await SeedAsync("text", null, "2026-07-15 10:00:00");
        await SeedAsync("text", "", "2026-07-15 10:01:00");
        await SeedAsync("text", "chrome", "2026-07-15 10:02:00");

        // Act
        var result = (await _sut.GetCountByAppAsync()).ToList();

        // Assert : seau vide = 2 (NULL + vide), chrome = 1.
        var unknown = result.Single(b => b.Label == "");
        Assert.Equal(2, unknown.Count);
        Assert.Equal(1, result.Single(b => b.Label == "chrome").Count);
    }

    [Fact]
    public async Task GetCountByMonthAsync_IncludesSoftDeletedEntries()
    {
        // Arrange : 1 active + 2 soft-deleted, toutes en juillet 2026.
        // Exigence clef : aucun filtre sur deleted_at → les 3 doivent être comptées.
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00", deleted: false);
        await SeedAsync("text", "chrome", "2026-07-15 10:01:00", deleted: true);
        await SeedAsync("text", "chrome", "2026-07-15 10:02:00", deleted: true);

        // Act
        var result = (await _sut.GetCountByMonthAsync()).ToList();

        // Assert : le total du mois inclut les soft-deleted.
        Assert.Single(result);
        Assert.Equal("2026-07", result[0].Label);
        Assert.Equal(3, result[0].Count);
    }

    [Fact]
    public async Task GetCountByTypeAsync_IncludesSoftDeletedEntries()
    {
        // Arrange
        await SeedAsync("Text", "chrome", "2026-07-15 10:00:00", deleted: false);
        await SeedAsync("Image", "chrome", "2026-07-15 10:01:00", deleted: true);

        // Act
        var result = (await _sut.GetCountByTypeAsync()).ToList();

        // Assert : chaque type = 1, soft-deleted compris.
        Assert.Equal(1, result.Single(b => b.Label == "Text").Count);
        Assert.Equal(1, result.Single(b => b.Label == "Image").Count);
    }

    // --- Workspaces : périmètre ---

    private async Task<int> CreateWorkspaceAsync()
    {
        var workspace = new Workspace { Name = "Tests" };
        await new WorkspaceRepository(_connection).AddAsync(workspace);
        return workspace.Id;
    }

    private async Task MoveLastEntryToAsync(int workspaceId)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "UPDATE clipboard_entry SET workspace_id = @workspaceId WHERE id = (SELECT MAX(id) FROM clipboard_entry)";
        cmd.Parameters.AddWithValue("@workspaceId", workspaceId);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task GetCountByMonthAsync_FiltersByWorkspace()
    {
        // Arrange : une entrée en juillet déplacée dans « Tests », une en juin
        // restée dans le défaut.
        var workspaceId = await CreateWorkspaceAsync();
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00");
        await MoveLastEntryToAsync(workspaceId);
        await SeedAsync("text", "chrome", "2026-06-01 08:00:00");

        // Act
        var filtered = (await _sut.GetCountByMonthAsync(workspaceId)).ToList();
        var all = (await _sut.GetCountByMonthAsync()).ToList();

        // Assert : filtré = le seul mois du workspace ; null compte les deux.
        var month = Assert.Single(filtered);
        Assert.Equal("2026-07", month.Label);
        Assert.Equal(1, month.Count);
        Assert.Equal(2, all.Sum(b => b.Count));
    }

    [Fact]
    public async Task GetCountByTypeAsync_FiltersByWorkspace()
    {
        // Arrange : une Image déplacée dans « Tests », un Text dans le défaut.
        var workspaceId = await CreateWorkspaceAsync();
        await SeedAsync("Image", "chrome", "2026-07-15 10:00:00");
        await MoveLastEntryToAsync(workspaceId);
        await SeedAsync("Text", "chrome", "2026-07-15 10:01:00");

        // Act
        var filtered = (await _sut.GetCountByTypeAsync(workspaceId)).ToList();
        var all = (await _sut.GetCountByTypeAsync()).ToList();

        // Assert : filtré = le seul type du workspace ; null compte les deux.
        var type = Assert.Single(filtered);
        Assert.Equal("Image", type.Label);
        Assert.Equal(1, type.Count);
        Assert.Equal(2, all.Sum(b => b.Count));
    }

    [Fact]
    public async Task GetCountByAppAsync_FiltersByWorkspace()
    {
        // Arrange : une entrée chrome déplacée dans « Tests », une firefox dans le défaut.
        var workspaceId = await CreateWorkspaceAsync();
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00");
        await MoveLastEntryToAsync(workspaceId);
        await SeedAsync("text", "firefox", "2026-07-15 10:01:00");

        // Act
        var filtered = (await _sut.GetCountByAppAsync(workspaceId)).ToList();
        var all = (await _sut.GetCountByAppAsync()).ToList();

        // Assert : filtré = la seule application du workspace ; null compte les deux.
        var app = Assert.Single(filtered);
        Assert.Equal("chrome", app.Label);
        Assert.Equal(1, app.Count);
        Assert.Equal(2, all.Sum(b => b.Count));
    }

    [Fact]
    public async Task GetCountByAppAsync_IncludesSoftDeletedEntries()
    {
        // Arrange
        await SeedAsync("text", "chrome", "2026-07-15 10:00:00", deleted: false);
        await SeedAsync("text", "chrome", "2026-07-15 10:01:00", deleted: true);
        await SeedAsync("text", "firefox", "2026-07-15 10:02:00", deleted: true);

        // Act
        var result = (await _sut.GetCountByAppAsync()).ToList();

        // Assert
        Assert.Equal(2, result.Single(b => b.Label == "chrome").Count); // active + soft-deleted
        Assert.Equal(1, result.Single(b => b.Label == "firefox").Count); // soft-deleted
    }
}
