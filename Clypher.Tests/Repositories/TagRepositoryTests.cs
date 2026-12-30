using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class TagRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TagRepository _sut;
    private readonly ClipboardRepository _entryRepository;

    public TagRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new TagRepository(_connection);
        _entryRepository = new ClipboardRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<int> AddEntryAsync(string content = "entry")
    {
        var entry = new ClipboardEntry { Content = content, ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _entryRepository.AddAsync(entry);
        return entry.Id;
    }

    [Fact]
    public async Task TagRepository_GetOrCreateAsync_IsIdempotentAndCaseInsensitive()
    {
        // Act
        var first = await _sut.GetOrCreateAsync("Prod");
        var second = await _sut.GetOrCreateAsync("prod");

        // Assert
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("Prod", second.Name); // le nom canonique (première casse) est conservé
    }

    [Fact]
    public async Task TagRepository_GetOrCreateAsync_WithSpace_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetOrCreateAsync("prod front"));
    }

    [Fact]
    public async Task TagRepository_GetOrCreateAsync_WithEmpty_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.GetOrCreateAsync("   "));
    }

    [Fact]
    public async Task TagRepository_GetOrCreateAsync_NewTag_IsNotShared()
    {
        // Act : un tag fraîchement créé est cloisonné par défaut.
        var tag = await _sut.GetOrCreateAsync("prod");

        // Assert
        Assert.False(tag.IsShared);
    }

    [Fact]
    public async Task TagRepository_SetSharedAsync_PersistsFlag()
    {
        // Arrange
        var tag = await _sut.GetOrCreateAsync("prod");

        // Act : partagé, relu par GetAllAsync, puis remis à faux.
        await _sut.SetSharedAsync(tag.Id, true);
        Assert.True((await _sut.GetAllAsync()).Single(t => t.Id == tag.Id).IsShared);

        await _sut.SetSharedAsync(tag.Id, false);
        Assert.False((await _sut.GetAllAsync()).Single(t => t.Id == tag.Id).IsShared);
    }

    [Fact]
    public async Task TagRepository_GetForEntryAsync_ReadsSharedFlag()
    {
        // Arrange : tag partagé posé sur une entrée.
        var entryId = await AddEntryAsync();
        await _sut.AddTagToEntryAsync(entryId, "prod");
        var tag = await _sut.GetOrCreateAsync("prod");
        await _sut.SetSharedAsync(tag.Id, true);

        // Act
        var tags = await _sut.GetForEntryAsync(entryId);

        // Assert
        Assert.True(tags.Single(t => t.Id == tag.Id).IsShared);
    }

    [Fact]
    public async Task TagRepository_AddTagToEntryAsync_CalledTwice_DoesNotDuplicate()
    {
        // Arrange
        var entryId = await AddEntryAsync();

        // Act
        await _sut.AddTagToEntryAsync(entryId, "prod");
        await _sut.AddTagToEntryAsync(entryId, "prod");

        // Assert
        var tags = (await _sut.GetForEntryAsync(entryId)).ToList();
        Assert.Single(tags);
        Assert.Equal("prod", tags[0].Name);
    }

    [Fact]
    public async Task TagRepository_SuggestAsync_WithPrefix_ReturnsMatchesSorted()
    {
        // Arrange
        await _sut.GetOrCreateAsync("production");
        await _sut.GetOrCreateAsync("prod");
        await _sut.GetOrCreateAsync("front");

        // Act
        var result = (await _sut.SuggestAsync("pro", 8)).ToList();

        // Assert
        Assert.Equal(["prod", "production"], result);
    }

    [Fact]
    public async Task TagRepository_RemoveTagFromEntryAsync_RemovesAssociationButKeepsTag()
    {
        // Arrange
        var entryId = await AddEntryAsync();
        var tag = await _sut.GetOrCreateAsync("prod");
        await _sut.AddTagToEntryAsync(entryId, "prod");

        // Act
        await _sut.RemoveTagFromEntryAsync(entryId, tag.Id);

        // Assert
        Assert.Empty(await _sut.GetForEntryAsync(entryId));
        Assert.Contains(await _sut.GetAllAsync(), t => t.Id == tag.Id); // le tag reste réutilisable
    }

    [Fact]
    public async Task TagRepository_RenameAsync_ChangesName()
    {
        // Arrange
        var tag = await _sut.GetOrCreateAsync("prod");

        // Act
        await _sut.RenameAsync(tag.Id, "production");

        // Assert
        var all = (await _sut.GetAllAsync()).ToList();
        Assert.Contains(all, t => t.Id == tag.Id && t.Name == "production");
        Assert.DoesNotContain(all, t => t.Name == "prod");
    }

    [Fact]
    public async Task TagRepository_RenameAsync_ToExistingName_ThrowsSqliteException()
    {
        // Arrange
        await _sut.GetOrCreateAsync("prod");
        var other = await _sut.GetOrCreateAsync("front");

        // Act / Assert : "PROD" entre en collision avec "prod" (contrainte UNIQUE COLLATE NOCASE).
        await Assert.ThrowsAsync<SqliteException>(() => _sut.RenameAsync(other.Id, "PROD"));
    }

    [Fact]
    public async Task TagRepository_DeleteAsync_RemovesTagAndAssociations()
    {
        // Arrange
        var entryId = await AddEntryAsync();
        var tag = await _sut.GetOrCreateAsync("prod");
        await _sut.AddTagToEntryAsync(entryId, "prod");

        // Act
        await _sut.DeleteAsync(tag.Id);

        // Assert
        Assert.DoesNotContain(await _sut.GetAllAsync(), t => t.Id == tag.Id);
        Assert.Empty(await _sut.GetForEntryAsync(entryId)); // cascade ON DELETE sur entry_tag
    }

    [Fact]
    public async Task TagRepository_GetEntryCountsAsync_ReturnsCountPerTag()
    {
        // Arrange : "shared" sur 3 entrées, "solo" sur 1.
        var e1 = await AddEntryAsync("a");
        var e2 = await AddEntryAsync("b");
        var e3 = await AddEntryAsync("c");
        await _sut.AddTagToEntryAsync(e1, "shared");
        await _sut.AddTagToEntryAsync(e2, "shared");
        await _sut.AddTagToEntryAsync(e3, "shared");
        await _sut.AddTagToEntryAsync(e1, "solo");

        var all = (await _sut.GetAllAsync()).ToList();
        var shared = all.First(t => t.Name == "shared");
        var solo = all.First(t => t.Name == "solo");

        // Act
        var counts = await _sut.GetEntryCountsAsync();

        // Assert
        Assert.Equal(3, counts[shared.Id]);
        Assert.Equal(1, counts[solo.Id]);
    }
}
