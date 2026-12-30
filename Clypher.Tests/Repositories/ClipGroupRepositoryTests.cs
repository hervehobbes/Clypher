using Clypher.Data.Repositories;
using Clypher.Models;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class ClipGroupRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ClipGroupRepository _sut;

    public ClipGroupRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new ClipGroupRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ClipGroupRepository_GetAllAsync_ShouldReturnGroupsSortedByName()
    {
        // Arrange
        await _sut.AddAsync(new ClipGroup { Name = "Zebra" });
        await _sut.AddAsync(new ClipGroup { Name = "Alpha" });

        // Act
        var result = (await _sut.GetAllAsync()).ToList();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("Alpha", result[0].Name);
        Assert.Equal("Zebra", result[1].Name);
    }

    [Fact]
    public async Task ClipGroupRepository_AddAsync_WithValidName_ShouldPersistDeletableGroup()
    {
        // Arrange
        var group = new ClipGroup { Name = "Travail" };

        // Act
        await _sut.AddAsync(group);
        var result = await _sut.GetByIdAsync(group.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Travail", result.Name);
        Assert.True(result.IsDeletable);
    }

    [Fact]
    public async Task ClipGroupRepository_AddAsync_WithNonDeletableFlag_ShouldPersistFlag()
    {
        // Arrange
        var group = new ClipGroup { Name = "Protégé", IsDeletable = false };

        // Act
        await _sut.AddAsync(group);
        var result = await _sut.GetByIdAsync(group.Id);

        // Assert
        Assert.NotNull(result);
        Assert.False(result.IsDeletable);
    }

    [Fact]
    public async Task ClipGroupRepository_AddAsync_WithSharedFlag_ShouldPersistFlag()
    {
        // Arrange : un groupe partagé et un non partagé.
        var shared = new ClipGroup { Name = "Partagé", IsShared = true };
        var cloisonne = new ClipGroup { Name = "Cloisonné" };

        // Act
        await _sut.AddAsync(shared);
        await _sut.AddAsync(cloisonne);
        var result = (await _sut.GetAllAsync()).ToDictionary(g => g.Name);

        // Assert
        Assert.True(result["Partagé"].IsShared);
        Assert.False(result["Cloisonné"].IsShared);
    }

    [Fact]
    public async Task ClipGroupRepository_DeleteAsync_WithNonDeletableGroup_ShouldStillDeleteAndDetachEntries()
    {
        // Arrange : le flag protège les entrées, pas le groupe lui-même.
        var group = new ClipGroup { Name = "Protégé", IsDeletable = false };
        await _sut.AddAsync(group);

        var entryRepository = new ClipboardRepository(_connection);
        var entry = new ClipboardEntry
        {
            Content = "test",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            GroupId = group.Id,
        };
        await entryRepository.AddAsync(entry);

        // Act
        await _sut.DeleteAsync(group.Id);

        // Assert : groupe supprimé, entrée conservée mais détachée.
        Assert.Null(await _sut.GetByIdAsync(group.Id));
        var detached = await entryRepository.GetByIdAsync(entry.Id);
        Assert.NotNull(detached);
        Assert.Null(detached.GroupId);
    }

    [Fact]
    public async Task ClipGroupRepository_DeleteAsync_WithDeletableGroup_ShouldNullifyEntriesGroupId()
    {
        // Arrange
        var group = new ClipGroup { Name = "Travail" };
        await _sut.AddAsync(group);

        var entryRepository = new ClipboardRepository(_connection);
        var entry = new ClipboardEntry
        {
            Content = "test",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            GroupId = group.Id,
        };
        await entryRepository.AddAsync(entry);

        // Act
        await _sut.DeleteAsync(group.Id);
        var result = await entryRepository.GetByIdAsync(entry.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Null(result.GroupId);
    }

    [Fact]
    public async Task ClipGroupRepository_GetEntryCountsByGroupAsync_ShouldCountEntriesPerGroup()
    {
        // Arrange
        var withTwo = new ClipGroup { Name = "Deux" };
        var withOne = new ClipGroup { Name = "Un" };
        var empty = new ClipGroup { Name = "Vide" };
        await _sut.AddAsync(withTwo);
        await _sut.AddAsync(withOne);
        await _sut.AddAsync(empty);

        var entryRepository = new ClipboardRepository(_connection);
        await entryRepository.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = withTwo.Id });
        await entryRepository.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = withTwo.Id });
        await entryRepository.AddAsync(new ClipboardEntry { Content = "c", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = withOne.Id });
        await entryRepository.AddAsync(new ClipboardEntry { Content = "d", ContentType = ContentType.Text, CapturedAt = DateTime.Now });

        // Act
        var counts = await _sut.GetEntryCountsByGroupAsync();

        // Assert
        Assert.Equal(2, counts[withTwo.Id]);
        Assert.Equal(1, counts[withOne.Id]);
        Assert.False(counts.ContainsKey(empty.Id));
    }

    [Fact]
    public async Task ClipGroupRepository_UpdateAsync_ShouldRenameAndUpdateDeletableFlag()
    {
        // Arrange
        var group = new ClipGroup { Name = "Avant", IsDeletable = true };
        await _sut.AddAsync(group);

        // Act
        await _sut.UpdateAsync(new ClipGroup { Id = group.Id, Name = "Après", IsDeletable = false });
        var result = await _sut.GetByIdAsync(group.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Après", result.Name);
        Assert.False(result.IsDeletable);
    }

    [Fact]
    public async Task ClipGroupRepository_UpdateAsync_ShouldUpdateSharedFlag()
    {
        // Arrange
        var group = new ClipGroup { Name = "Avant" };
        await _sut.AddAsync(group);

        // Act + Assert : aller-retour faux → vrai → faux.
        await _sut.UpdateAsync(new ClipGroup { Id = group.Id, Name = group.Name, IsShared = true });
        Assert.True((await _sut.GetByIdAsync(group.Id))!.IsShared);

        await _sut.UpdateAsync(new ClipGroup { Id = group.Id, Name = group.Name, IsShared = false });
        Assert.False((await _sut.GetByIdAsync(group.Id))!.IsShared);
    }
}
