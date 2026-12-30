using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class TagsManagementViewModelTests
{
    private readonly Mock<ITagRepository> _tagRepo = new();
    private readonly Mock<IClipboardService> _clipboardService = new();
    private readonly AppSettingsService _settingsService;
    private readonly TagsManagementViewModel _sut;

    public TagsManagementViewModelTests()
    {
        _tagRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<Tag>());
        _tagRepo.Setup(r => r.GetEntryCountsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, int>());
        _settingsService = new AppSettingsService(new AppSettings());
        _sut = new TagsManagementViewModel(_tagRepo.Object, _clipboardService.Object, _settingsService);
    }

    [Fact]
    public async Task TagsManagementViewModel_LoadAsync_PopulatesTagsWithEntryCounts()
    {
        // Arrange
        _tagRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }, new Tag { Id = 2, Name = "front" }]);
        _tagRepo.Setup(r => r.GetEntryCountsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, int> { [1] = 5 });

        // Act
        await _sut.LoadAsync();

        // Assert
        Assert.Equal(2, _sut.Tags.Count);
        Assert.Equal(5, _sut.Tags.First(t => t.Id == 1).EntryCount);
        Assert.Equal(0, _sut.Tags.First(t => t.Id == 2).EntryCount);
    }

    [Fact]
    public async Task TagsManagementViewModel_CanRenameTag_ForBlankSpacedOrUnchangedName_ShouldBeFalse()
    {
        // Arrange
        _tagRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }]);
        await _sut.LoadAsync();
        _sut.SelectedTag = _sut.Tags[0];

        // Identique au nom actuel (EditName vaut "prod" juste après la sélection)
        Assert.False(_sut.RenameTagCommand.CanExecute(null));

        // Vide
        _sut.EditName = "   ";
        Assert.False(_sut.RenameTagCommand.CanExecute(null));

        // Contient un espace
        _sut.EditName = "prod front";
        Assert.False(_sut.RenameTagCommand.CanExecute(null));

        // Nom valide et différent
        _sut.EditName = "production";
        Assert.True(_sut.RenameTagCommand.CanExecute(null));
    }

    [Fact]
    public void TagsManagementViewModel_DeleteTagCommand_WithoutSelection_DoesNotDelete()
    {
        // SelectedTag est null → la commande ne supprime rien (et n'ouvre pas de MessageBox).
        _sut.DeleteTagCommand.Execute(null);

        _tagRepo.Verify(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TagsManagementViewModel_ToggleShowEntries_PopulatesEntriesAndTogglesFlag()
    {
        // Arrange
        _tagRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }]);
        _clipboardService.Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 10, Content = "hello" }]);
        await _sut.LoadAsync();
        _sut.SelectedTag = _sut.Tags[0];

        // Act
        _sut.ToggleShowEntriesCommand.Execute(null);

        // Assert
        Assert.True(_sut.IsShowingEntries);
        Assert.Single(_sut.SelectedTagEntries);
        _clipboardService.Verify(s => s.GetByCriteriaAsync(
            It.Is<EntryCriteria>(c =>
                c.TagNames != null && c.TagNames.Count == 1 && c.TagNames[0] == "prod"
                && c.TagMatchMode == TagMatchMode.Or),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TagsManagementViewModel_ToggleShared_PersistsAndUpdatesItem()
    {
        // Arrange
        _tagRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }]);
        await _sut.LoadAsync();
        _sut.SelectedTag = _sut.Tags[0];

        // Act
        _sut.ToggleSharedCommand.Execute(null);

        // Assert : persisté, et l'élément reflète le nouvel état aussitôt.
        _tagRepo.Verify(r => r.SetSharedAsync(1, true, It.IsAny<CancellationToken>()), Times.Once);
        Assert.True(_sut.SelectedTag!.IsShared);
    }

    [Fact]
    public void TagsManagementViewModel_ToggleSharedCommand_WithoutSelection_CannotExecute()
    {
        Assert.False(_sut.ToggleSharedCommand.CanExecute(null));
    }
}
