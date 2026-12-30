using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

public class FuzzySearchTests
{
    private readonly Mock<IClipboardRepository> _repoMock = new();
    private readonly Mock<ITagRepository> _tagRepoMock = new();

    private ClipboardService CreateSut() =>
        new(_repoMock.Object, _tagRepoMock.Object, new AppSettingsService(new AppSettings()));

    private void SetupCandidates(params ClipboardEntry[] candidates)
    {
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(candidates);
    }

    [Fact]
    public async Task FuzzySearch_WithTypo_ShouldFindEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "configuration réseau" };
        SetupCandidates(entry);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("config reseau", SearchMode.Auto);

        // Assert
        Assert.Contains(entry, result.Entries);
    }

    [Fact]
    public async Task FuzzySearch_WithReversedWords_ShouldFindEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "azure devops pipeline" };
        SetupCandidates(entry);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("pipeline azure", SearchMode.Auto);

        // Assert
        Assert.Contains(entry, result.Entries);
    }

    [Fact]
    public async Task FuzzySearch_WithCompletelyUnrelatedQuery_ShouldReturnEmpty()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "bonjour monde" };
        SetupCandidates(entry);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("xyzqwerty123", SearchMode.Auto);

        // Assert
        Assert.Empty(result.Entries);
    }

    [Fact]
    public async Task FuzzySearch_WithShortExactMatch_ShouldScoreHighly()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "password: hunter2" };
        SetupCandidates(entry);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("password", SearchMode.Auto);

        // Assert
        Assert.Contains(entry, result.Entries);
    }
}
