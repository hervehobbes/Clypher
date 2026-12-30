using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class QuickSearchViewModelTests
{
    private static readonly string[] TagsWorkPersonal = ["work", "personal"];
    private static readonly string[] TagsPersonal = ["personal"];
    private readonly Mock<IClipboardService> _serviceMock = new();
    private readonly Mock<IConfirmationDialogService> _confirmationDialogServiceMock = new();
    private readonly Mock<IClipGroupRepository> _groupRepositoryMock = new();
    private readonly QuickSearchViewModel _sut;

    public QuickSearchViewModelTests()
    {
        _serviceMock
            .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([], false, 0));
        _confirmationDialogServiceMock
            .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(true);
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<ClipGroup>());
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<string>());

        // Settings en mémoire (constructeur interne « for testing only ») : les
        // setters de filtre persistent sinon dans le vrai settings.json et
        // polluent les instances des tests suivants.
        _sut = new QuickSearchViewModel(
            _serviceMock.Object,
            _confirmationDialogServiceMock.Object,
            _groupRepositoryMock.Object,
            new AppSettingsService(new AppSettings()),
            Mock.Of<INotificationService>());
    }

    [Fact]
    public async Task QuickSearchViewModel_SearchQuery_WhenEmpty_ShouldLoadRecentEntries()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Content = "one" },
            new() { Content = "two" },
            new() { Content = "three" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));

        // Act
        await _sut.LoadRecentAsync();

        // Assert
        Assert.Equal(3, _sut.Results.Count);
    }

    [Fact]
    public async Task QuickSearchViewModel_SearchQuery_WhenNonEmpty_ShouldCallSearchAsync()
    {
        // Act
        _sut.SearchQuery = "test";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => Equals(i.Arguments[0], "test")));

        // Assert
        _serviceMock.Verify(s => s.SmartSearchAsync("test", It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RefreshAvailableApps_PassesActiveWorkspace()
    {
        // Arrange
        var sut = new QuickSearchViewModel(
            _serviceMock.Object,
            _confirmationDialogServiceMock.Object,
            _groupRepositoryMock.Object,
            new AppSettingsService(new AppSettings { ActiveWorkspaceId = 7 }),
            Mock.Of<INotificationService>());

        // Act
        await sut.RefreshAvailableAppsAsync();

        // Assert
        _serviceMock.Verify(s => s.GetSourceAppsAsync(7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Search_PassesActiveWorkspaceInCriteria()
    {
        // Arrange
        var sut = new QuickSearchViewModel(
            _serviceMock.Object,
            _confirmationDialogServiceMock.Object,
            _groupRepositoryMock.Object,
            new AppSettingsService(new AppSettings { ActiveWorkspaceId = 7 }),
            Mock.Of<INotificationService>());

        // Act
        sut.SearchQuery = "test";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => Equals(i.Arguments[0], "test")));

        // Assert
        _serviceMock.Verify(
            s => s.SmartSearchAsync("test", It.IsAny<SearchMode>(), It.IsAny<int?>(),
                It.Is<EntryCriteria?>(c => c != null && c.WorkspaceId == 7),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(1);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task QuickSearchViewModel_PrepareForShowAsync_WhenQueryNonEmpty_ShouldResetQueryAndReloadOnce()
    {
        // Arrange
        _sut.SearchQuery = "abc";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SmartSearchAsync)));
        _serviceMock.Invocations.Clear();
        var notified = new List<string?>();
        _sut.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        // Act
        await _sut.PrepareForShowAsync();

        // Assert : recherche vidée (avec notification pour la fenêtre réutilisée),
        // un seul rechargement — aucun SearchAsync intermédiaire sur "abc".
        Assert.Equal(string.Empty, _sut.SearchQuery);
        Assert.Contains(nameof(QuickSearchViewModel.SearchQuery), notified);
        _serviceMock.Verify(
            s => s.SmartSearchAsync(string.Empty, SearchMode.Exact, It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _serviceMock.Verify(
            s => s.SmartSearchAsync("abc", It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_PrepareForShowAsync_WhenTransientFiltersSet_ShouldResetToSentinels()
    {
        // Arrange : filtres non persistés (groupe, application, vue corbeille)
        _sut.SelectedGroup = new ClipGroup { Id = 7, Name = "G" };
        _sut.SelectedApp = "Notepad";
        _sut.DeletionFilter = EntryDeletionFilter.Deleted;
        await WaitUntilAsync(() => _sut.SelectedGroup is { Id: 7 });

        // Act
        await _sut.PrepareForShowAsync();

        // Assert : mêmes sentinelles qu'un ViewModel neuf (Id 0 = « Tous »)
        Assert.Equal(0, _sut.SelectedGroup?.Id);
        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
        Assert.Equal(EntryDeletionFilter.Active, _sut.DeletionFilter);
    }

    [Fact]
    public async Task QuickSearchViewModel_PrepareForShowAsync_WhenSettingsChangedWhileHidden_ShouldReloadFilterSettings()
    {
        // Arrange : les réglages partagés changent pendant que la fenêtre est
        // masquée (écrits par la fenêtre Paramètres) — la réouverture les relit.
        var settings = new AppSettings();
        var settingsService = new AppSettingsService(settings);
        var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, Mock.Of<INotificationService>());
        settings.SortField = "Content";
        settings.SortDirection = "Asc";
        settings.ContentTypeFilter = "Image";

        // Act
        await sut.PrepareForShowAsync();

        // Assert
        Assert.Equal(EntrySortField.Content, sut.SortField);
        Assert.Equal(SortDirection.Asc, sut.SortDirection);
        Assert.Equal(ContentType.Image, sut.ContentTypeFilter);
    }

    [Fact]
    public void RefreshDisplaySettings_RelitAffichageCompactEtApercu()
    {
        // Arrange : réglages modifiés hors de la fenêtre (bascule depuis la palette
        // de commandes) — la liste les relit sans attendre le prochain affichage.
        var settings = new AppSettings();
        var settingsService = new AppSettingsService(settings);
        var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, Mock.Of<INotificationService>());
        settings.CompactEntryDisplay = true;
        settings.ImageHoverPreview = false;
        var notifiees = new List<string>();
        sut.PropertyChanged += (_, e) => notifiees.Add(e.PropertyName!);

        // Act
        sut.RefreshDisplaySettings();

        // Assert
        Assert.True(sut.IsCompactDisplay);
        Assert.False(sut.IsImageHoverPreviewEnabled);
        Assert.Contains(nameof(QuickSearchViewModel.IsCompactDisplay), notifiees);
        Assert.Contains(nameof(QuickSearchViewModel.IsImageHoverPreviewEnabled), notifiees);
    }

    [Fact]
    public async Task QuickSearchViewModel_PrepareForShowAsync_WhenTagSuggestionsOpen_ShouldClosePopup()
    {
        // Arrange
        _serviceMock
            .Setup(s => s.SuggestTagsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string> { "work" });
        _sut.SearchQuery = "/t wo";
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Act
        await _sut.PrepareForShowAsync();

        // Assert
        Assert.False(_sut.IsTagSuggestionsOpen);
        Assert.Empty(_sut.TagSuggestions);
    }

    [Fact]
    public async Task QuickSearchViewModel_PrepareForShowAsync_AfterSoftDelete_ShouldForgetUndoBatch()
    {
        // Arrange : une suppression douce mémorisée pour Ctrl+Z
        var entry = new ClipboardEntry { Id = 42, Content = "e" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeleteEntriesCommand.Execute(new[] { entry });
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SoftDeleteEntryAsync)));
        _serviceMock.Invocations.Clear();

        // Act : réouverture, puis Ctrl+Z
        await _sut.PrepareForShowAsync();
        _sut.UndoDeleteCommand.Execute(null);
        await Task.Delay(50);

        // Assert : le lot supprimé n'est plus en mémoire, rien n'est restauré
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReloadForWorkspace_ClearsUndoMemory()
    {
        // Arrange : une suppression douce mémorisée pour Ctrl+Z
        var entry = new ClipboardEntry { Id = 42, Content = "e" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeleteEntriesCommand.Execute(new[] { entry });
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SoftDeleteEntryAsync)));
        _serviceMock.Invocations.Clear();

        // Act : changement de workspace, puis Ctrl+Z
        await _sut.ReloadForWorkspaceAsync();
        _sut.UndoDeleteCommand.Execute(null);
        await Task.Delay(50);

        // Assert
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void QuickSearchViewModel_SelectEntry_ShouldRaiseEntrySelectedEvent()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "test" };
        ClipboardEntry? raised = null;
        _sut.EntrySelected += (_, e) => raised = e;

        // Act
        _sut.SelectEntry(entry);

        // Assert
        Assert.Equal(entry, raised);
    }

    [Fact]
    public async Task QuickSearchViewModel_SelectPageDown_ShouldClampToLastIndex()
    {
        // Arrange
        var entries = Enumerable.Range(1, 5).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.SelectPageDown();

        // Assert
        Assert.Equal(4, _sut.SelectedIndex);
    }

    [Fact]
    public async Task QuickSearchViewModel_SelectPageUp_ShouldClampToFirstIndex()
    {
        // Arrange
        var entries = Enumerable.Range(1, 5).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.SelectedIndex = 4;

        // Act
        _sut.SelectPageUp();

        // Assert
        Assert.Equal(0, _sut.SelectedIndex);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntryCommand_ShouldRemoveFromResultsAndCallService()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntryCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        Assert.Empty(_sut.Results);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntryCommand_OnPinnedEntry_ShouldAskForConfirmation()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test", IsPinned = true };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();
        _confirmationDialogServiceMock
            .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(false);

        // Act
        _sut.DeleteEntryCommand.Execute(null);

        // Assert
        _confirmationDialogServiceMock.Verify(
            s => s.Confirm(Strings.QuickSearch_Confirm_DeletePinned, Strings.Common_Confirm_Title_Delete),
            Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntryCommand_OnUnpinnedEntry_ShouldNotAskForConfirmation()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntryCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WithSinglePinnedEntry_ShouldAskForConfirmation()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test", IsPinned = true };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entry });
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        _confirmationDialogServiceMock.Verify(
            s => s.Confirm(Strings.QuickSearch_Confirm_DeletePinned, Strings.Common_Confirm_Title_Delete),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WithMultipleEntriesOnePinned_ShouldAskForConfirmation()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", IsPinned = true },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        _confirmationDialogServiceMock.Verify(
            s => s.Confirm(Strings.QuickSearch_Confirm_DeletePinned, Strings.Common_Confirm_Title_Delete),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_ShouldRemoveOnlySelectedEntriesFromResultsAndService()
    {
        // Arrange
        var entries = Enumerable.Range(1, 3).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        var toDelete = new List<ClipboardEntry> { entries[0], entries[2] };

        // Act
        _sut.DeleteEntriesCommand.Execute(toDelete);
        await WaitUntilAsync(() => _sut.Results.Count == 1);

        // Assert
        Assert.Single(_sut.Results);
        Assert.Equal(entries[1], _sut.Results[0]);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(3, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Never);
        _confirmationDialogServiceMock.Verify(
            s => s.Confirm(Strings.QuickSearch_Confirm_DeleteSelected, Strings.Common_Confirm_Title_Delete),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WithSingleEntry_ShouldNotAskForConfirmation()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entry });
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        Assert.Empty(_sut.Results);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WhenConfirmationDeclined_ShouldNotCallService()
    {
        // Arrange
        var entries = Enumerable.Range(1, 3).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _confirmationDialogServiceMock
            .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(false);

        // Act
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entries[0], entries[2] });

        // Assert
        Assert.Equal(3, _sut.Results.Count);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void QuickSearchViewModel_DeleteEntriesCommand_WhenNullOrEmpty_ShouldNotCallService()
    {
        // Act
        _sut.DeleteEntriesCommand.Execute(null);
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry>());

        // Assert
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_AssignGroupCommand_ShouldAssignGroupAndCallService()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.AssignGroupCommand.Execute(2);
        await WaitUntilAsync(() => entry.GroupId == 2);

        // Assert
        Assert.Equal(2, entry.GroupId);
        _serviceMock.Verify(s => s.AssignGroupAsync(1, 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_AssignGroupCommand_WhenServiceThrows_ShouldNotPropagateAndLeaveGroupUnchanged()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();
        _serviceMock
            .Setup(s => s.AssignGroupAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        _sut.AssignGroupCommand.Execute(2);
        await WaitUntilAsync(() => _sut.AssignGroupCommand.CanExecute(null));

        // Assert
        Assert.Null(entry.GroupId);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WhenServiceThrows_ShouldNotPropagate()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "test" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();
        _serviceMock
            .Setup(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        var exception = Record.Exception(() => _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entry }));
        await WaitUntilAsync(() => _sut.DeleteEntriesCommand.CanExecute(null));
        Assert.Null(exception);
    }

    [Fact]
    public async Task QuickSearchViewModel_PinCommand_OnMiddleEntry_ShouldMoveItBeforeUnpinnedEntries()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", CapturedAt = now },
            new() { Id = 2, Content = "e2", CapturedAt = now.AddMinutes(-1) },
            new() { Id = 3, Content = "e3", CapturedAt = now.AddMinutes(-2) },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.SelectedIndex = 1;

        // Act
        _sut.PinCommand.Execute(null);
        await WaitUntilAsync(() => entries[1].IsPinned);

        // Assert
        Assert.Equal(0, _sut.Results.IndexOf(entries[1]));
        Assert.Same(entries[1], _sut.SelectedEntry);
        _serviceMock.Verify(s => s.PinEntryAsync(2, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_PinCommand_OnPinnedEntry_ShouldMoveItBackAmongUnpinnedByCapturedAt()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", IsPinned = true, CapturedAt = now },
            new() { Id = 2, Content = "e2", CapturedAt = now.AddMinutes(-1) },
            new() { Id = 3, Content = "e3", CapturedAt = now.AddMinutes(-2) },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.SelectedIndex = 0;

        // Act
        _sut.PinCommand.Execute(null);
        await WaitUntilAsync(() => !entries[0].IsPinned);

        // Assert
        Assert.Equal(0, _sut.Results.IndexOf(entries[0]));
        Assert.Same(entries[0], _sut.SelectedEntry);
        _serviceMock.Verify(s => s.PinEntryAsync(1, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_TogglePinCommand_WithAllPinnedEntries_ShouldUnpinAll()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", IsPinned = true },
            new() { Id = 2, Content = "e2", IsPinned = true },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.TogglePinCommand.Execute(entries);
        await WaitUntilAsync(() => !entries[0].IsPinned && !entries[1].IsPinned);

        // Assert
        Assert.All(entries, e => Assert.False(e.IsPinned));
        _serviceMock.Verify(s => s.PinEntryAsync(1, false, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.PinEntryAsync(2, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_TogglePinCommand_WithMixedPinState_ShouldPinAll()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", IsPinned = true },
            new() { Id = 2, Content = "e2", IsPinned = false },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.TogglePinCommand.Execute(entries);
        await WaitUntilAsync(() => entries[0].IsPinned && entries[1].IsPinned);

        // Assert
        Assert.All(entries, e => Assert.True(e.IsPinned));
        _serviceMock.Verify(s => s.PinEntryAsync(2, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void QuickSearchViewModel_EditCommand_OnImageEntry_ShouldNotBeExecutable()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "img", ContentType = ContentType.Image };

        // Assert
        Assert.False(_sut.EditCommand.CanExecute(entry));
    }

    [Fact]
    public void QuickSearchViewModel_EditCommand_OnTextEntry_WithSingleSelection_ShouldBeExecutable()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "text", ContentType = ContentType.Text };
        _sut.SetSelection(new List<ClipboardEntry> { entry });

        // Assert
        Assert.True(_sut.EditCommand.CanExecute(entry));
    }

    [Fact]
    public void QuickSearchViewModel_EditCommand_OnTextEntry_WithMultiSelection_ShouldNotBeExecutable()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "text", ContentType = ContentType.Text };
        var entry2 = new ClipboardEntry { Id = 2, Content = "text2", ContentType = ContentType.Text };
        _sut.SetSelection(new List<ClipboardEntry> { entry, entry2 });

        // Assert
        Assert.False(_sut.EditCommand.CanExecute(entry));
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_DeletingMiddleEntries_ShouldSelectFollowingEntry()
    {
        // Arrange
        var entries = Enumerable.Range(1, 5).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act : suppression des entrées d'index 2 et 3
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entries[2], entries[3] });
        await WaitUntilAsync(() => _sut.Results.Count == 3);

        // Assert
        Assert.Equal(2, _sut.SelectedIndex);
        Assert.Same(entries[4], _sut.SelectedEntry);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_DeletingLastEntries_ShouldClampSelectionToNewEnd()
    {
        // Arrange
        var entries = Enumerable.Range(1, 5).Select(i => new ClipboardEntry { Id = i, Content = $"e{i}" }).ToList();
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act : suppression des deux dernières entrées
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { entries[3], entries[4] });
        await WaitUntilAsync(() => _sut.Results.Count == 3);

        // Assert
        Assert.Equal(2, _sut.SelectedIndex);
        Assert.Same(entries[2], _sut.SelectedEntry);
    }

    [Fact]
    public async Task QuickSearchViewModel_RefreshAvailableGroupsAsync_ShouldUpdateAvailableGroupsWithoutTouchingResultsOrSelection()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.SelectedIndex = 1;

        var renamedGroup = new ClipGroup { Id = 1, Name = "Renommé" };
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([renamedGroup]);

        // Act
        await _sut.RefreshAvailableGroupsAsync();

        // Assert
        Assert.Single(_sut.AvailableGroups);
        Assert.Equal("Renommé", _sut.AvailableGroups[0].Name);
        Assert.Equal(2, _sut.Results.Count);
        Assert.Equal(1, _sut.SelectedIndex);
        Assert.Same(entries[1], _sut.SelectedEntry);
        // Rafraîchir la liste des groupes ne doit JAMAIS relancer une recherche (rechargerait
        // Results avec de nouvelles instances et remettrait SelectedIndex à 0). La seule recherche
        // attendue est celle de LoadRecentAsync ci-dessus. Garde-fou contre la régression du
        // rechargement parasite déclenché après une suppression multiple (dialogue de confirmation
        // → réactivation fenêtre → RefreshAvailableGroups → Clear ComboBox → SelectedGroup=null).
        _serviceMock.Verify(
            s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_SelectedApp_WhenChanged_ShouldTriggerReload()
    {
        // Arrange
        _serviceMock.Invocations.Clear();

        // Act
        _sut.SelectedApp = "notepad.exe";
        await WaitUntilAsync(() => _serviceMock.Invocations.Any(i =>
            i.Method.Name == nameof(IClipboardService.SmartSearchAsync)));

        // Assert
        _serviceMock.Verify(
            s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_RefreshAvailableAppsAsync_ShouldPopulateFilterAppsWithoutParasiticReload()
    {
        // Arrange
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["chrome.exe", "notepad.exe"]);
        await _sut.LoadRecentAsync();
        _serviceMock.Invocations.Clear();

        // Act
        await _sut.RefreshAvailableAppsAsync();

        // Assert : « Toutes » en tête, puis les apps ; aucun rechargement parasite.
        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.FilterApps[0]);
        Assert.Equal(new[] { QuickSearchViewModel.AllAppsFilter, "chrome.exe", "notepad.exe" }, _sut.FilterApps);
        _serviceMock.Verify(
            s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_RefreshAvailableAppsAsync_ShouldKeepSelectionIfStillPresentElseFallBackToAll()
    {
        // Arrange : sélection courante = notepad.exe, présente au 1er refresh.
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["chrome.exe", "notepad.exe"]);
        await _sut.RefreshAvailableAppsAsync();
        _sut.SelectedApp = "notepad.exe";

        // Act 1 : notepad.exe existe toujours → sélection conservée.
        await _sut.RefreshAvailableAppsAsync();
        Assert.Equal("notepad.exe", _sut.SelectedApp);

        // Act 2 : notepad.exe disparaît → retombe sur « Toutes ».
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["chrome.exe"]);
        await _sut.RefreshAvailableAppsAsync();

        // Assert
        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
    }

    [Fact]
    public void QuickSearchViewModel_FilterApps_ShouldContainSentinelAtConstruction()
    {
        // La sentinelle « Toutes » est présente dès la construction (jamais de ComboBox vide).
        Assert.Single(_sut.FilterApps);
        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.FilterApps[0]);
        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
    }

    [Fact]
    public async Task QuickSearchViewModel_RefreshAvailableAppsAsync_ShouldKeepSentinelAndNeverNullifySelection()
    {
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["chrome.exe", "notepad.exe"]);

        await _sut.RefreshAvailableAppsAsync();

        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.FilterApps[0]);
        Assert.NotNull(_sut.SelectedApp);
        Assert.Contains(_sut.SelectedApp, _sut.FilterApps);
    }

    [Fact]
    public async Task QuickSearchViewModel_RefreshAvailableAppsAsync_TwiceShouldNotDuplicateApps()
    {
        _serviceMock
            .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["chrome.exe", "notepad.exe"]);

        await _sut.RefreshAvailableAppsAsync();
        await _sut.RefreshAvailableAppsAsync();

        Assert.Equal(new[] { QuickSearchViewModel.AllAppsFilter, "chrome.exe", "notepad.exe" }, _sut.FilterApps);
    }

    [Fact]
    public void QuickSearchViewModel_SelectedApp_SetToNull_ShouldFallBackToAll()
    {
        _sut.SelectedApp = null!;

        Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_SkipsEntriesInProtectedGroup()
    {
        // Arrange : un groupe protégé + une entrée qui lui appartient, plus une entrée normale.
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 5, Name = "Coffre", IsDeletable = false }]);
        var protectedEntry = new ClipboardEntry { Id = 1, Content = "secret", GroupId = 5 };
        var normalEntry = new ClipboardEntry { Id = 2, Content = "normal" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([protectedEntry, normalEntry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { protectedEntry, normalEntry });
        await WaitUntilAsync(() => _sut.Results.Count == 1);

        // Assert : l'entrée protégée est immunisée (ni soft, ni hard, ni message),
        // seule l'entrée normale est soft-deletée. Aucune confirmation, donc aucun dialogue.
        Assert.Single(_sut.Results);
        Assert.Same(protectedEntry, _sut.Results[0]);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Never);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _confirmationDialogServiceMock.Verify(
            s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_WhenAllProtected_ShouldDoNothing()
    {
        // Arrange : toute la sélection appartient au groupe protégé.
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 5, Name = "Coffre", IsDeletable = false }]);
        var protectedEntry = new ClipboardEntry { Id = 1, Content = "secret", GroupId = 5 };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([protectedEntry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { protectedEntry });

        // Assert : aucune suppression, aucun dialogue, la liste est intacte.
        Assert.Single(_sut.Results);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_ForceDeleteEntriesCommand_MultiSelection_SkipsConfirmation()
    {
        // Arrange : deux entrées actives.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.ForceDeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert : pas de confirmation, mais toujours un soft delete (Shift ne force pas le hard delete).
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_ForceDeleteEntriesCommand_SinglePinned_SkipsConfirmation()
    {
        // Arrange : une seule entrée épinglée (déclencherait normalement une confirmation).
        var entry = new ClipboardEntry { Id = 1, Content = "test", IsPinned = true };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([entry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.ForceDeleteEntriesCommand.Execute(new List<ClipboardEntry> { entry });
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert : pas de confirmation, soft delete effectué.
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_ForceDeleteEntriesCommand_StillRespectsProtectedGroup()
    {
        // Arrange : un groupe protégé + une entrée qui lui appartient, plus une entrée normale.
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 5, Name = "Coffre", IsDeletable = false }]);
        var protectedEntry = new ClipboardEntry { Id = 1, Content = "secret", GroupId = 5 };
        var normalEntry = new ClipboardEntry { Id = 2, Content = "normal" };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([protectedEntry, normalEntry], false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.ForceDeleteEntriesCommand.Execute(new List<ClipboardEntry> { protectedEntry, normalEntry });
        await WaitUntilAsync(() => _sut.Results.Count == 1);

        // Assert : l'entrée protégée reste immunisée même en suppression forcée.
        Assert.Same(protectedEntry, _sut.Results[0]);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Never);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_MultiSelection_StillAsksConfirmation()
    {
        // Régression : le chemin normal (non forcé) demande toujours confirmation en multi.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        _confirmationDialogServiceMock
            .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(false);
        await _sut.LoadRecentAsync();

        // Act : confirmation refusée → rien n'est supprimé.
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.DeleteEntriesCommand.CanExecute(null));

        // Assert
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #region Soft delete / corbeille

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_SoftDeletesActiveEntries()
    {
        // Arrange : deux entrées actives sélectionnées → soft delete (avec confirmation multi).
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert : soft delete des deux entrées (filttre Active par défaut → retirées de la vue).
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_UndoDeleteCommand_RestoresLastSoftDeletedBatch()
    {
        // Arrange : deux entrées actives supprimées (lot mémorisé pour Ctrl+Z).
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();

        // Act : suppression du lot entier, puis annulation (RefreshAsync le restitue).
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Results.Count == 2);

        // Assert : chaque entrée du lot a été restaurée exactement une fois.
        _serviceMock.Verify(s => s.RestoreEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_UndoDeleteCommand_IsNoOpWhenNothingDeleted()
    {
        // Arrange : aucune suppression préalable → mémoire d'annulation vide.
        await _sut.LoadRecentAsync();

        // Act
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.UndoDeleteCommand.CanExecute(null));

        // Assert : rien à restaurer.
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_UndoDeleteCommand_IsNoOpOnSecondInvocation()
    {
        // Arrange : une entrée active supprimée.
        var entries = new List<ClipboardEntry> { new() { Id = 1, Content = "e1" } };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Act : Ctrl+Z deux fois.
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.UndoDeleteCommand.CanExecute(null));
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.UndoDeleteCommand.CanExecute(null));

        // Assert : la mémoire est vidée au premier usage, le second ne restaure rien.
        _serviceMock.Verify(s => s.RestoreEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_UndoDeleteCommand_IgnoresHardDeletedEntries()
    {
        // Arrange : une entrée déjà supprimée, filtre « Tous » pour qu'elle reste visible
        // (suppression = hard delete).
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", DeletedAt = DateTime.Now.AddHours(-1) },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeletionFilter = EntryDeletionFilter.All;

        // Act : hard delete, puis Ctrl+Z.
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.UndoDeleteCommand.CanExecute(null));

        // Assert : un effacement définitif n'est pas annulable (les données n'existent plus).
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_HardDeleteDoesNotClearUndoMemory()
    {
        // Arrange : une entrée active (id 1) et une déjà supprimée (id 2), filtre « Tous ».
        var active = new ClipboardEntry { Id = 1, Content = "e1" };
        var deleted = new ClipboardEntry { Id = 2, Content = "e2", DeletedAt = DateTime.Now.AddHours(-1) };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(new List<ClipboardEntry> { active, deleted }, false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeletionFilter = EntryDeletionFilter.All;

        // Act : soft delete de l'active seule, puis hard delete de la déjà supprimée seule,
        // puis Ctrl+Z. En filtre « Tous », le soft delete laisse l'entrée visible (DeletedAt
        // posé) : c'est DeletedAt qui matérialise la première suppression, pas la taille
        // de la liste.
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { active });
        await WaitUntilAsync(() => active.DeletedAt is not null);
        _sut.DeleteEntriesCommand.Execute(new List<ClipboardEntry> { deleted });
        await WaitUntilAsync(() => _sut.Results.Count == 1);
        _sut.UndoDeleteCommand.Execute(null);
        await WaitUntilAsync(() => _sut.UndoDeleteCommand.CanExecute(null));

        // Assert : le hard delete n'a pas effacé la mémoire du lot douce — l'id 1 est
        // restauré, pas le 2 (effacé définitivement).
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(2, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_DeleteEntriesCommand_HardDeletesAlreadyDeletedEntries_WithoutConfirmation()
    {
        // Arrange : deux entrées déjà supprimées. Le filtre est sur « Tous » pour
        // qu'elles restent visibles (le soft delete les y laisserait).
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", DeletedAt = DateTime.Now.AddHours(-1) },
            new() { Id = 2, Content = "e2", DeletedAt = DateTime.Now.AddHours(-1) },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeletionFilter = EntryDeletionFilter.All;

        // Act
        _sut.DeleteEntriesCommand.Execute(entries);
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert : hard delete direct, SANS confirmation (les entrées sont déjà supprimées).
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.HardDeleteEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.SoftDeleteEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _confirmationDialogServiceMock.Verify(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_RestoreEntriesAsync_ClearsDeletedAtOnAllSelected()
    {
        // Arrange : sélection de deux entrées supprimées.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", DeletedAt = DateTime.Now },
            new() { Id = 2, Content = "e2", DeletedAt = DateTime.Now },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        await _sut.LoadRecentAsync();
        _sut.DeletionFilter = EntryDeletionFilter.All; // pour que les restaurées restent visibles

        // Act
        _sut.RestoreCommand.Execute(entries);
        await WaitUntilAsync(() => entries.All(e => e.DeletedAt is null));

        // Assert : deleted_at remis à NULL côté service ET côté UI.
        _serviceMock.Verify(s => s.RestoreEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(2, It.IsAny<CancellationToken>()), Times.Once);
        Assert.All(entries, e => Assert.Null(e.DeletedAt));
    }

    [Fact]
    public async Task QuickSearchViewModel_DeletionFilter_Change_TriggersReload()
    {
        // Arrange
        var deletedEntries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "deleted", DeletedAt = DateTime.Now },
        };
        // La recherche renvoie un résultat différent selon le filtre attendu.
        _serviceMock
            .SetupSequence(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([], false, 0))
            .ReturnsAsync(new SearchResultSet(deletedEntries, false, 0));

        await _sut.LoadRecentAsync();
        Assert.Empty(_sut.Results);

        // Act : passage au filtre « Supprimés » → rechargement.
        _sut.DeletionFilter = EntryDeletionFilter.Deleted;
        await WaitUntilAsync(() => _sut.Results.Count == 1);

        // Assert : le filtre est bien passé au critère, la liste rechargée.
        Assert.Single(_sut.Results);
        _serviceMock.Verify(
            s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(),
                It.Is<EntryCriteria?>(c => c != null && c.DeletionFilter == EntryDeletionFilter.Deleted),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void QuickSearchViewModel_DeletionFilter_DefaultIsActive()
    {
        // Le filtre n'est pas persisté : repart sur Active à chaque construction.
        Assert.Equal(EntryDeletionFilter.Active, _sut.DeletionFilter);
    }

    [Fact]
    public async Task QuickSearchViewModel_CanRestoreSelection_TrueWhenAllSelectedAreDeleted()
    {
        // Arrange : deux entrées supprimées, sélectionnées via SetSelection.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", DeletedAt = DateTime.Now },
            new() { Id = 2, Content = "e2", DeletedAt = DateTime.Now },
        };
        _sut.SetSelection(entries);

        // Assert : le menu « Restaurer » est activé.
        Assert.True(_sut.CanRestoreSelection);
    }

    [Fact]
    public async Task QuickSearchViewModel_CanRestoreSelection_FalseWhenAnyActive()
    {
        // Arrange : une supprimée, une active.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1", DeletedAt = DateTime.Now },
            new() { Id = 2, Content = "e2" },
        };
        _sut.SetSelection(entries);

        // Assert : pas seulement des supprimées → « Restaurer » désactivé.
        Assert.False(_sut.CanRestoreSelection);
    }

    #endregion

    #region Sélection effective (SetSelection / EffectiveSelection)

    [Fact]
    public void QuickSearchViewModel_EffectiveSelection_WithMultiSelection_ReturnsSelectedEntries()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
            new() { Id = 3, Content = "e3" },
        };
        _sut.SetSelection(entries);

        // Act / Assert : la sélection est renvoyée telle quelle.
        Assert.Equal(entries, _sut.EffectiveSelection);
    }

    [Fact]
    public void QuickSearchViewModel_EffectiveSelection_WithEmptySelectionAndCurrentEntry_ReturnsCurrentEntry()
    {
        // Arrange : la ListBox n'a rien de sélectionné mais une entrée reste courante.
        var entry = new ClipboardEntry { Id = 1, Content = "e1" };
        _sut.SelectedEntry = entry;

        // Act / Assert : repli sur l'entrée courante seule.
        var effective = _sut.EffectiveSelection;
        Assert.Single(effective);
        Assert.Same(entry, effective[0]);
    }

    [Fact]
    public void QuickSearchViewModel_EffectiveSelection_WithEmptySelectionAndNoCurrentEntry_ReturnsEmpty()
    {
        // Act / Assert : ni sélection ni entrée courante → vide.
        Assert.Empty(_sut.EffectiveSelection);
    }

    [Fact]
    public void QuickSearchViewModel_SetSelection_WhenSelectionChanges_RaisesPropertyChangedForBothSelections()
    {
        // Arrange
        var raised = new List<string?>();
        _sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // Act
        _sut.SetSelection(new List<ClipboardEntry> { new() { Id = 1, Content = "e1" } });

        // Assert : les deux exposées sont notifiées.
        Assert.Contains(nameof(QuickSearchViewModel.SelectedEntries), raised);
        Assert.Contains(nameof(QuickSearchViewModel.EffectiveSelection), raised);
    }

    [Fact]
    public void QuickSearchViewModel_SetWorkspaceIndicator_UpdatesBannerProperties()
    {
        var raised = new List<string>();
        _sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);

        _sut.SetWorkspaceIndicator(new WorkspaceIndicator("Tests", "#D13438", "Clypher — Tests"));

        Assert.Equal("Tests", _sut.WorkspaceBannerName);
        Assert.Equal("#D13438", _sut.WorkspaceBannerColor);
        Assert.Contains(nameof(QuickSearchViewModel.WorkspaceBannerName), raised);
        Assert.Contains(nameof(QuickSearchViewModel.WorkspaceBannerColor), raised);
    }

    [Fact]
    public void SetAvailableWorkspaces_ExposesListAndSeveralFlag()
    {
        Assert.Empty(_sut.AvailableWorkspaces);
        Assert.False(_sut.HasSeveralWorkspaces);
        var raised = new List<string>();
        _sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);
        var workspaces = new[] { new Workspace { Id = Workspace.DefaultId }, new Workspace { Id = 2, Name = "Tests" } };

        _sut.SetAvailableWorkspaces(workspaces);

        Assert.Same(workspaces, _sut.AvailableWorkspaces);
        Assert.True(_sut.HasSeveralWorkspaces);
        Assert.Contains(nameof(QuickSearchViewModel.AvailableWorkspaces), raised);
        Assert.Contains(nameof(QuickSearchViewModel.HasSeveralWorkspaces), raised);
    }

    [Fact]
    public void SetAvailableWorkspaces_DefaultOnly_NotSeveral()
    {
        // La borne qui rend Ctrl+W sans effet et retire la commande de la palette.
        _sut.SetAvailableWorkspaces([new Workspace { Id = Workspace.DefaultId }]);

        Assert.False(_sut.HasSeveralWorkspaces);
    }

    [Fact]
    public void MoveToWorkspace_MovesEffectiveSelectionThenRefreshes()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 11, Content = "a", ContentType = ContentType.Text },
            new() { Id = 12, Content = "b", ContentType = ContentType.Text },
        };
        _sut.SetSelection(entries);

        _sut.MoveToWorkspaceCommand.Execute(3);

        int[] idsAttendus = [11, 12];
        _serviceMock.Verify(
            s => s.MoveToWorkspaceAsync(
                It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(idsAttendus)),
                3,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _serviceMock.Verify(
            s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void MoveTargetWorkspaces_ExcludesActiveAndNamesDefaultFromResources()
    {
        var settings = new AppSettings { ActiveWorkspaceId = 2 };
        var sut = new QuickSearchViewModel(
            _serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object,
            new AppSettingsService(settings), Mock.Of<INotificationService>());
        sut.SetAvailableWorkspaces(
        [
            new Workspace { Id = Workspace.DefaultId },
            new Workspace { Id = 2, Name = "Tests" },
            new Workspace { Id = 3, Name = "Autre" },
        ]);

        var cibles = sut.MoveTargetWorkspaces;

        Assert.Equal([1, 3], cibles.Select(c => c.Id));
        Assert.Equal(Strings.ResourceManager.GetString("Common_Workspace_Default", Strings.Culture), cibles[0].DisplayName);
        Assert.Equal("Autre", cibles[^1].DisplayName);
    }

    [Fact]
    public async Task MoveTargetWorkspaces_AfterWorkspaceSwitch_ExcludesNewActive()
    {
        var settings = new AppSettings { ActiveWorkspaceId = 2 };
        var sut = new QuickSearchViewModel(
            _serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object,
            new AppSettingsService(settings), Mock.Of<INotificationService>());
        sut.SetAvailableWorkspaces(
        [
            new Workspace { Id = Workspace.DefaultId },
            new Workspace { Id = 2, Name = "Tests" },
            new Workspace { Id = 3, Name = "Autre" },
        ]);

        settings.ActiveWorkspaceId = 3;
        await sut.ReloadForWorkspaceAsync();

        Assert.Equal([1, 2], sut.MoveTargetWorkspaces.Select(c => c.Id));
    }

    [Fact]
    public void QuickSearchViewModel_SetSelection_WithEquivalentSelection_DoesNotRaisePropertyChanged()
    {
        // Arrange : première poussée pour établir la sélection.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _sut.SetSelection(entries);

        var raised = new List<string?>();
        _sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // Act : nouvelle liste, mêmes références dans le même ordre (cas flèche Haut/Bas
        // qui re-pousse la sélection inchangée) → aucune notification.
        _sut.SetSelection(new List<ClipboardEntry> { entries[0], entries[1] });

        // Assert
        Assert.Empty(raised);
    }

    [Fact]
    public void QuickSearchViewModel_SelectedEntry_WhenChanged_RaisesPropertyChangedForEffectiveSelection()
    {
        // Arrange
        var raised = new List<string?>();
        _sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var entry = new ClipboardEntry { Id = 1, Content = "e1" };

        // Act : naviguer aux flèches change l'entrée courante sans toucher SelectedEntries.
        _sut.SelectedEntry = entry;

        // Assert : la sélection effective (repli) doit se réévaluer côté binding.
        Assert.Contains(nameof(QuickSearchViewModel.EffectiveSelection), raised);
    }

    [Fact]
    public void QuickSearchViewModel_CanRestoreSelection_TrueWhenCurrentEntryDeletedAndSelectionEmpty()
    {
        // Arrange : état « après suppression » — la ListBox a perdu sa sélection mais
        // l'entrée courante (supprimée) reste surlignée.
        var entry = new ClipboardEntry { Id = 1, Content = "e1", DeletedAt = DateTime.Now };
        _sut.SelectedEntry = entry;

        // Act / Assert : le repli sur l'entrée courante active « Restaurer ».
        Assert.True(_sut.CanRestoreSelection);
    }

    [Fact]
    public void QuickSearchViewModel_CanEdit_FalseWithMultiSelection_TrueWithSingleTextEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "text", ContentType = ContentType.Text };
        var entry2 = new ClipboardEntry { Id = 2, Content = "text2", ContentType = ContentType.Text };

        // Act / Assert : multi-sélection → « Modifier » désactivé.
        _sut.SetSelection(new List<ClipboardEntry> { entry, entry2 });
        Assert.False(_sut.EditCommand.CanExecute(entry));

        // Sélection simple sur une entrée texte → activé.
        _sut.SetSelection(new List<ClipboardEntry> { entry });
        Assert.True(_sut.EditCommand.CanExecute(entry));
    }

    #endregion

    #region Tag autosuggestion (Ctrl+Espace)

    /// <summary>Renvoie les tags dont le nom commence par le préfixe demandé (mime SuggestTagsAsync).</summary>
    private void SetupTagSuggestions(params string[] tags) =>
        _serviceMock
            .Setup(s => s.SuggestTagsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string prefix, int _, CancellationToken _) =>
                tags.Where(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public async Task QuickSearchViewModel_TypingAfterTagCommand_WithoutRequest_ShouldNotOpenSuggestions()
    {
        // Arrange
        SetupTagSuggestions("work", "personal");

        // Act : on tape en mode « /t » mais sans jamais demander l'ouverture (Ctrl+Espace).
        _sut.SearchQuery = "/t wo";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => Equals(i.Arguments[0], "/t wo")));

        // Assert : la popup reste fermée et SuggestTagsAsync n'est jamais appelé.
        Assert.False(_sut.IsTagSuggestionsOpen);
        Assert.Empty(_sut.TagSuggestions);
        _serviceMock.Verify(
            s => s.SuggestTagsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_RequestTagSuggestions_InTagMode_ShouldOpenAndPopulate()
    {
        // Arrange
        SetupTagSuggestions("work", "personal");
        _sut.SearchQuery = "/t ";

        // Act
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Assert
        Assert.True(_sut.IsTagSuggestionsOpen);
        Assert.Equal(TagsWorkPersonal, _sut.TagSuggestions);
    }

    [Fact]
    public async Task QuickSearchViewModel_RequestTagSuggestions_OutsideTagMode_ShouldStayClosed()
    {
        // Arrange
        SetupTagSuggestions("work", "personal");
        _sut.SearchQuery = "hello";

        // Act
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => Equals(i.Arguments[0], "hello")));

        // Assert
        Assert.False(_sut.IsTagSuggestionsOpen);
        Assert.Empty(_sut.TagSuggestions);
    }

    [Fact]
    public async Task QuickSearchViewModel_ChangingQuery_WhenSuggestionsOpen_ShouldRefreshLive()
    {
        // Arrange : popup déjà ouverte via Ctrl+Espace.
        SetupTagSuggestions("work", "personal");
        _sut.SearchQuery = "/t ";
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Act : on continue à taper — la popup ouverte se rafraîchit en live.
        _sut.SearchQuery = "/t per";
        await WaitUntilAsync(() =>
            _sut.TagSuggestions.Count == 1 && _sut.TagSuggestions[0] == "personal");

        // Assert
        Assert.Equal(TagsPersonal, _sut.TagSuggestions);
    }

    [Fact]
    public async Task QuickSearchViewModel_AcceptSuggestion_ShouldCloseSuggestions()
    {
        // Arrange : popup ouverte.
        SetupTagSuggestions("work", "personal");
        _sut.SearchQuery = "/t ";
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Act
        _sut.AcceptSuggestion("work");

        // Assert
        Assert.False(_sut.IsTagSuggestionsOpen);
        Assert.Empty(_sut.TagSuggestions);
    }

    #endregion

    #region Tag filter (live, sans espace final)

    [Fact]
    public async Task QuickSearchViewModel_TagFilter_WithoutTrailingSpace_ShouldFilterLive()
    {
        // Arrange : le tag « front » se résout, même sans espace final.
        _serviceMock
            .Setup(s => s.ResolveTagNameAsync("front", It.IsAny<CancellationToken>()))
            .ReturnsAsync("front");
        EntryCriteria? captured = null;
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .Callback((EntryCriteria c, CancellationToken _) => captured = c)
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act : token en cours de frappe, pas encore « complété » par un espace.
        _sut.SearchQuery = "/t front";
        await WaitUntilAsync(() => captured is not null);

        // Assert : « front » compte déjà dans le filtre appliqué à SQLite.
        Assert.NotNull(captured);
        Assert.NotNull(captured.TagNames);
        Assert.Contains("front", captured.TagNames);
    }

    [Fact]
    public async Task QuickSearchViewModel_TagFilter_WithUnresolvedPrefix_ShouldApplyNoFilter()
    {
        // Arrange : « fro » ne résout aucun tag (résolution floue sous le seuil).
        _serviceMock
            .Setup(s => s.ResolveTagNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        EntryCriteria? captured = null;
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .Callback((EntryCriteria c, CancellationToken _) => captured = c)
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act
        _sut.SearchQuery = "/t fro";
        await WaitUntilAsync(() => captured is not null);

        // Assert : aucun tag résolu → filtre vide, comportement inchangé.
        Assert.NotNull(captured);
        Assert.NotNull(captured.TagNames);
        Assert.Empty(captured.TagNames);
    }

    #endregion

    #region Group command (/g)

    [Fact]
    public async Task QuickSearchViewModel_GroupCommand_ShouldSearchTextWithinResolvedGroup()
    {
        // Arrange
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 3, Name = "Travail" }]);
        await _sut.RefreshAvailableGroupsAsync();

        // Act
        _sut.SearchQuery = "/g travail facture";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SmartSearchAsync)
                && Equals(i.Arguments[0], "facture")));

        // Assert : le texte est cherché comme une saisie ordinaire, dans le groupe résolu.
        _serviceMock.Verify(
            s => s.SmartSearchAsync("facture", It.IsAny<SearchMode>(), 3, It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_GroupCommand_UnknownGroup_ShouldShowEmptyList()
    {
        // Arrange : SmartSearchAsync rend deux entrées pour toute requête.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "e1" },
            new() { Id = 2, Content = "e2" },
        };
        _serviceMock
            .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet(entries, false, 0));
        _sut.SearchQuery = "a";
        await WaitUntilAsync(() => _sut.Results.Count == 2);

        // Act : groupe introuvable → liste vide, sans recherche du texte tapé.
        _sut.SearchQuery = "/g zzz";
        await WaitUntilAsync(() => _sut.Results.Count == 0);

        // Assert
        _serviceMock.Verify(
            s => s.SmartSearchAsync("zzz", It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _serviceMock.Verify(
            s => s.SmartSearchAsync("/g zzz", It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_GroupCommand_PrefixAlone_ShouldNotFilterByGroup()
    {
        // Act : « /g » seul → liste ordinaire, sans filtre de groupe ajouté.
        _sut.SearchQuery = "/g ";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SmartSearchAsync)
                && Equals(i.Arguments[0], string.Empty)));

        // Assert
        _serviceMock.Verify(
            s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), (int?)null, It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task QuickSearchViewModel_RequestSuggestions_InGroupMode_ShouldListMatchingGroups()
    {
        // Arrange
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClipGroup { Id = 1, Name = "Perso" },
                new ClipGroup { Id = 2, Name = "Projets" },
                new ClipGroup { Id = 3, Name = "Travail" },
            ]);
        await _sut.RefreshAvailableGroupsAsync();
        _sut.SearchQuery = "/g p";

        // Act
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Assert : les groupes viennent de FilterGroups, sans I/O de tags.
        string[] groupesAttendus = ["Perso", "Projets"];
        Assert.Equal(groupesAttendus, _sut.TagSuggestions);
        _serviceMock.Verify(
            s => s.SuggestTagsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_AcceptSuggestion_InGroupMode_ShouldCompleteGroupName()
    {
        // Arrange : groupe à espaces, popup ouverte par Ctrl+Espace.
        _groupRepositoryMock
            .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 5, Name = "Mots de passe" }]);
        await _sut.RefreshAvailableGroupsAsync();
        _sut.SearchQuery = "/g mo";
        _sut.RequestTagSuggestions();
        await WaitUntilAsync(() => _sut.IsTagSuggestionsOpen);

        // Act
        _sut.AcceptSuggestion("Mots de passe");

        // Assert : saisie réécrite en « /g <nom> » (espace final), popup fermée.
        Assert.Equal("/g Mots de passe ", _sut.SearchQuery);
        Assert.False(_sut.IsTagSuggestionsOpen);
    }

    #endregion

    #region Regex command (/r)

    [Fact]
    public async Task QuickSearchViewModel_RegexCommand_ShouldQueryByCriteriaWithPattern()
    {
        // Arrange
        EntryCriteria? captured = null;
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .Callback((EntryCriteria c, CancellationToken _) => captured = c)
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act
        _sut.SearchQuery = @"/r fact\d+";
        await WaitUntilAsync(() => captured is not null);

        // Assert : le motif part tel que tapé, sans passer par FTS ni par le flou.
        Assert.NotNull(captured);
        Assert.Equal(@"fact\d+", captured.RegexPattern);
        Assert.Null(captured.SearchText);
        _serviceMock.Verify(
            s => s.SmartSearchAsync(@"/r fact\d+", It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_RegexCommand_InvalidPattern_ShouldShowEmptyListWithoutQuery()
    {
        // Arrange : SmartSearchAsync rendrait une entrée pour toute saisie ordinaire.
        _serviceMock
            .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([new ClipboardEntry { Id = 1, Content = "e1" }], false, 0));

        // Act
        _sut.SearchQuery = "/r [a-";
        await WaitUntilAsync(() => _sut.IsRegexInvalid);

        // Assert : motif invalide → aucune requête, liste vide.
        Assert.True(_sut.IsRegexInvalid);
        Assert.Empty(_sut.Results);
        _serviceMock.Verify(
            s => s.GetByCriteriaAsync(It.Is<EntryCriteria>(c => c.RegexPattern != null), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task QuickSearchViewModel_RegexCommand_LeavingMode_ShouldClearInvalidFlag()
    {
        // Arrange : SmartSearchAsync rend une entrée pour toute saisie ordinaire.
        _serviceMock
            .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SearchResultSet([new ClipboardEntry { Id = 1, Content = "e1" }], false, 0));

        // Act : motif invalide, puis retour à une recherche ordinaire.
        _sut.SearchQuery = "/r [a-";
        await WaitUntilAsync(() => _sut.IsRegexInvalid);
        _sut.SearchQuery = "a";
        await WaitUntilAsync(() => _sut.Results.Count == 1);

        // Assert
        Assert.False(_sut.IsRegexInvalid);
    }

    [Fact]
    public async Task QuickSearchViewModel_RegexCommand_PrefixAlone_ShouldNotFilter()
    {
        // Arrange
        EntryCriteria? captured = null;
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .Callback((EntryCriteria c, CancellationToken _) => captured = c)
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act : « /r » suivi d'un espace seul → liste ordinaire, sans filtre regex.
        _sut.SearchQuery = "/r ";
        await WaitUntilAsync(() => captured is not null);

        // Assert
        Assert.NotNull(captured);
        Assert.Null(captured.RegexPattern);
    }

    #endregion

    #region Tag search result flag (2e ligne : tags vs app/heure)

    [Fact]
    public async Task QuickSearchViewModel_TagSearch_ShouldSetIsTagSearchResultTrue()
    {
        // Arrange : « front » se résout, la recherche par tags renvoie des résultats.
        _serviceMock
            .Setup(s => s.ResolveTagNameAsync("front", It.IsAny<CancellationToken>()))
            .ReturnsAsync("front");
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act
        _sut.SearchQuery = "/t front";
        await WaitUntilAsync(() => _sut.IsTagSearchResult);

        // Assert
        Assert.True(_sut.IsTagSearchResult);
    }

    [Fact]
    public async Task QuickSearchViewModel_NormalSearch_ShouldSetIsTagSearchResultFalse()
    {
        // Act
        _sut.SearchQuery = "texte normal";
        await WaitUntilAsync(() =>
            _serviceMock.Invocations.Any(i => Equals(i.Arguments[0], "texte normal")));

        // Assert
        Assert.False(_sut.IsTagSearchResult);
    }

    [Fact]
    public async Task QuickSearchViewModel_TagSearchThenNormal_ShouldResetIsTagSearchResultToFalse()
    {
        // Arrange
        _serviceMock
            .Setup(s => s.ResolveTagNameAsync("front", It.IsAny<CancellationToken>()))
            .ReturnsAsync("front");
        _serviceMock
            .Setup(s => s.GetByCriteriaAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ClipboardEntry>());

        // Act : on passe en mode « /t » puis on revient à une recherche normale.
        _sut.SearchQuery = "/t front";
        await WaitUntilAsync(() => _sut.IsTagSearchResult);
        Assert.True(_sut.IsTagSearchResult);

        _sut.SearchQuery = "normal";
        await WaitUntilAsync(() => !_sut.IsTagSearchResult);

        // Assert
        Assert.False(_sut.IsTagSearchResult);
    }

    #endregion

    #region Filter and Sort Tests

    public class FilterAndSortTests
    {
        private readonly Mock<IClipboardService> _serviceMock = new();
        private readonly Mock<IConfirmationDialogService> _confirmationDialogServiceMock = new();
        private readonly Mock<IClipGroupRepository> _groupRepositoryMock = new();
        private readonly Mock<INotificationService> _notificationServiceMock = new();
        private readonly AppSettings _testSettings;
        private readonly QuickSearchViewModel _sut;

        public FilterAndSortTests()
        {
            _testSettings = new AppSettings
            {
                SortField = "Date",
                SortDirection = "Desc",
                ContentTypeFilter = null
            };

            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SearchResultSet([], false, 0));
            _confirmationDialogServiceMock
                .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(true);
            _groupRepositoryMock
                .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Enumerable.Empty<ClipGroup>());
            _serviceMock
                .Setup(s => s.GetSourceAppsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<string>());

            var settingsService = new AppSettingsService(_testSettings);
            _sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, _notificationServiceMock.Object);
        }

        [Fact]
        public void QuickSearchViewModel_SortField_WhenChanged_ShouldTriggerRefreshAndUpdateSettings()
        {
            // Arrange
            var refreshCalled = false;
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback(() => refreshCalled = true)
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act
            _sut.SortField = EntrySortField.Content;

            // Assert
            Assert.True(refreshCalled);
            Assert.Equal(EntrySortField.Content, _sut.SortField);
            Assert.Equal("Content", _testSettings.SortField);
        }

        [Fact]
        public void QuickSearchViewModel_SortDirection_WhenChanged_ShouldTriggerRefreshAndUpdateSettings()
        {
            // Arrange
            var refreshCalled = false;
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback(() => refreshCalled = true)
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act
            _sut.SortDirection = SortDirection.Asc;

            // Assert
            Assert.True(refreshCalled);
            Assert.Equal(SortDirection.Asc, _sut.SortDirection);
            Assert.Equal("Asc", _testSettings.SortDirection);
        }

        [Fact]
        public void QuickSearchViewModel_ContentTypeFilter_WhenChanged_ShouldTriggerRefreshAndUpdateSettings()
        {
            // Arrange
            var refreshCalled = false;
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback(() => refreshCalled = true)
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act
            _sut.ContentTypeFilter = ContentType.Image;

            // Assert
            Assert.True(refreshCalled);
            Assert.Equal(ContentType.Image, _sut.ContentTypeFilter);
            Assert.Equal("Image", _testSettings.ContentTypeFilter);
        }

        [Fact]
        public async Task QuickSearchViewModel_LoadRecentAsync_ShouldPassFilterCriteriaToService()
        {
            // Arrange
            _sut.SortField = EntrySortField.SourceApp;
            _sut.SortDirection = SortDirection.Asc;
            _sut.ContentTypeFilter = ContentType.Text;

            EntryCriteria? passedCriteria = null;
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback<string, SearchMode, int?, EntryCriteria?, CancellationToken>((_, _, _, criteria, _) => passedCriteria = criteria)
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act
            await _sut.LoadRecentAsync();

            // Assert
            Assert.NotNull(passedCriteria);
            Assert.Equal(EntrySortField.SourceApp, passedCriteria.SortField);
            Assert.Equal(SortDirection.Asc, passedCriteria.SortDirection);
            Assert.Equal(ContentType.Text, passedCriteria.ContentType);
        }

        [Fact]
        public void QuickSearchViewModel_WithExistingSettings_ShouldLoadSettingsOnInitialization()
        {
            // Arrange
            _testSettings.SortField = "Content";
            _testSettings.SortDirection = "Asc";
            _testSettings.ContentTypeFilter = "Image";

            var settingsService = new AppSettingsService(_testSettings);
            var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, _notificationServiceMock.Object);

            // Assert
            Assert.Equal(EntrySortField.Content, sut.SortField);
            Assert.Equal(SortDirection.Asc, sut.SortDirection);
            Assert.Equal(ContentType.Image, sut.ContentTypeFilter);
        }

        [Fact]
        public void QuickSearchViewModel_WithInvalidSortFieldSetting_ShouldFallbackToDefault()
        {
            // Arrange
            _testSettings.SortField = "InvalidField";

            var settingsService = new AppSettingsService(_testSettings);
            var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, _notificationServiceMock.Object);

            // Assert
            Assert.Equal(EntrySortField.Date, sut.SortField); // Default fallback
        }

        [Fact]
        public void QuickSearchViewModel_WithInvalidSortDirectionSetting_ShouldFallbackToDefault()
        {
            // Arrange
            _testSettings.SortDirection = "InvalidDirection";

            var settingsService = new AppSettingsService(_testSettings);
            var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, _notificationServiceMock.Object);

            // Assert
            Assert.Equal(SortDirection.Desc, sut.SortDirection); // Default fallback
        }

        [Fact]
        public void QuickSearchViewModel_WithUnknownContentTypeFilterSetting_ShouldFallbackToNoFilter()
        {
            // Arrange : « Html » était une valeur de ContentType dans d'anciens réglages.
            _testSettings.ContentTypeFilter = "Html";

            var settingsService = new AppSettingsService(_testSettings);
            var sut = new QuickSearchViewModel(_serviceMock.Object, _confirmationDialogServiceMock.Object, _groupRepositoryMock.Object, settingsService, _notificationServiceMock.Object);

            // Assert
            Assert.Null(sut.ContentTypeFilter);
        }

        [Fact]
        public async Task QuickSearchViewModel_WithGroupIdInFilter_ShouldPassCriteriaWithGroupId()
        {
            // Arrange
            var testGroup = new ClipGroup { Id = 5, Name = "Test Group" };
            _groupRepositoryMock
                .Setup(g => g.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync([testGroup]); // Include the group in available groups
            await _sut.RefreshAvailableGroupsAsync(); // Load groups first

            _sut.SelectedGroup = testGroup; // Select the group

            EntryCriteria? passedCriteria = null;
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback<string, SearchMode, int?, EntryCriteria?, CancellationToken>((_, _, _, criteria, _) =>
                {
                    passedCriteria = criteria;
                })
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act - Use RefreshAsync instead of LoadRecentAsync to avoid group refresh
            await _sut.RefreshAsync();

            // Assert
            Assert.NotNull(passedCriteria);
            Assert.Equal(5, passedCriteria.GroupId);
        }

        [Fact]
        public async Task QuickSearchViewModel_SortFieldChange_WithActiveSearch_ShouldRefreshWithSameQuery()
        {
            // Arrange
            _sut.SearchQuery = "test";
            await WaitUntilAsync(() => _serviceMock.Invocations.Count > 0);
            _serviceMock.Invocations.Clear();

            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act
            _sut.SortField = EntrySortField.Content;
            await Task.Delay(100); // Wait for async refresh

            // Assert - SmartSearchAsync should be called again with "test" query
            Assert.Contains(_serviceMock.Invocations, i =>
                i.Arguments.Count >= 1 && i.Arguments[0]?.ToString() == "test");
        }

        [Fact]
        public void QuickSearchViewModel_ResetFiltersCommand_ShouldRestoreDefaultsAndClearSummary()
        {
            // Arrange
            _sut.SortField = EntrySortField.Content;
            _sut.SortDirection = SortDirection.Asc;
            _sut.ContentTypeFilter = ContentType.Image;

            // Act
            _sut.ResetFiltersCommand.Execute(null);

            // Assert
            Assert.Equal(EntrySortField.Date, _sut.SortField);
            Assert.Equal(SortDirection.Desc, _sut.SortDirection);
            Assert.Null(_sut.ContentTypeFilter);
            Assert.Equal(0, _sut.SelectedGroup?.Id ?? 0);
        }

        [Fact]
        public void QuickSearchViewModel_ResetFiltersCommand_ShouldNotTouchSearchQuery()
        {
            // Arrange
            _sut.SearchQuery = "recherche en cours";
            _sut.SortField = EntrySortField.Content;

            // Act
            _sut.ResetFiltersCommand.Execute(null);

            // Assert
            Assert.Equal("recherche en cours", _sut.SearchQuery);
        }

        [Fact]
        public void QuickSearchViewModel_ResetFiltersCommand_ShouldResetSelectedAppToAll()
        {
            // Arrange
            _sut.SelectedApp = "notepad.exe";

            // Act
            _sut.ResetFiltersCommand.Execute(null);

            // Assert
            Assert.Equal(QuickSearchViewModel.AllAppsFilter, _sut.SelectedApp);
        }

        [Fact]
        public void QuickSearchViewModel_ResetFiltersCommand_ShouldRestoreDeletionFilterToActive()
        {
            // Arrange
            _sut.DeletionFilter = EntryDeletionFilter.Deleted;

            // Act
            _sut.ResetFiltersCommand.Execute(null);

            // Assert
            Assert.Equal(EntryDeletionFilter.Active, _sut.DeletionFilter);
        }

        [Fact]
        public async Task EmptyTrash_WhenConfirmed_EmptiesCompactsAndReloads()
        {
            // Arrange : ordre attendu — recompte, taille avant, vidage, compaction, taille
            // après, rechargement de la liste, recompte final.
            var calls = new List<string>();
            var counts = new Queue<TrashContents>([new(3, 0), new(0, 0)]);
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("count"))
                .ReturnsAsync(() => counts.Dequeue());
            _serviceMock
                .Setup(s => s.GetDatabaseSizeAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("size"))
                .ReturnsAsync(1_048_576);
            _serviceMock
                .Setup(s => s.EmptyTrashAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("empty"))
                .ReturnsAsync(3);
            _serviceMock
                .Setup(s => s.VacuumAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("vacuum"))
                .Returns(Task.CompletedTask);
            _serviceMock
                .Setup(s => s.SmartSearchAsync(It.IsAny<string>(), It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("search"))
                .ReturnsAsync(new SearchResultSet([], false, 0));

            // Act : Confirm rend true (défaut du constructeur de test).
            _sut.EmptyTrashCommand.Execute(null);
            await WaitUntilAsync(() => calls.Count >= 7);

            // Assert
            Assert.Equal(["count", "size", "empty", "vacuum", "size", "search", "count"], calls);
            Assert.False(_sut.HasTrash);
        }

        [Fact]
        public async Task EmptyTrash_WhenDeclined_DoesNotEmpty()
        {
            // Arrange
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(2, 1));
            _confirmationDialogServiceMock
                .Setup(s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(false);

            // Act
            _sut.EmptyTrashCommand.Execute(null);
            await Task.Delay(50);

            // Assert
            _serviceMock.Verify(s => s.EmptyTrashAsync(It.IsAny<CancellationToken>()), Times.Never);
            _serviceMock.Verify(s => s.VacuumAsync(It.IsAny<CancellationToken>()), Times.Never);
            _notificationServiceMock.Verify(n => n.ShowInfo(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _notificationServiceMock.Verify(n => n.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task EmptyTrash_WhenDone_NotifiesSizesBeforeAndAfter()
        {
            // Arrange : 3 Mo avant, 1 Mo après.
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(2, 0));
            var sizes = new Queue<long>([3_145_728, 1_048_576]);
            _serviceMock
                .Setup(s => s.GetDatabaseSizeAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => sizes.Dequeue());

            // Act
            _sut.EmptyTrashCommand.Execute(null);
            await WaitUntilAsync(() => _notificationServiceMock.Invocations.Count > 0);

            // Assert : un seul message, portant les deux tailles formatées ; ni son libellé
            // ni son titre ne sont assertés (règle 9).
            _notificationServiceMock.Verify(n => n.ShowInfo(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _notificationServiceMock.Verify(n => n.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            var message = (string)_notificationServiceMock.Invocations.Single().Arguments[1];
            Assert.Contains(FileSizeFormatter.Format(3_145_728), message);
            Assert.Contains(FileSizeFormatter.Format(1_048_576), message);
        }

        [Fact]
        public async Task EmptyTrash_WhenEmptyFails_NotifiesErrorAndSkipsVacuum()
        {
            // Arrange
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(2, 0));
            _serviceMock
                .Setup(s => s.GetDatabaseSizeAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1_048_576);
            _serviceMock
                .Setup(s => s.EmptyTrashAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("locked"));

            // Act
            _sut.EmptyTrashCommand.Execute(null);
            await WaitUntilAsync(() => _notificationServiceMock.Invocations.Count > 0);

            // Assert : erreur notifiée, compaction sautée.
            _notificationServiceMock.Verify(n => n.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _notificationServiceMock.Verify(n => n.ShowInfo(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _serviceMock.Verify(s => s.VacuumAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task EmptyTrash_WhenVacuumFails_NotifiesError()
        {
            // Arrange : vidage réussi, compaction en échec.
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(2, 0));
            _serviceMock
                .Setup(s => s.GetDatabaseSizeAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1_048_576);
            _serviceMock
                .Setup(s => s.VacuumAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("locked"));

            // Act
            _sut.EmptyTrashCommand.Execute(null);
            await WaitUntilAsync(() => _notificationServiceMock.Invocations.Count > 0);

            // Assert
            _serviceMock.Verify(s => s.EmptyTrashAsync(It.IsAny<CancellationToken>()), Times.Once);
            _notificationServiceMock.Verify(n => n.ShowError(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _notificationServiceMock.Verify(n => n.ShowInfo(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task EmptyTrash_ClearsUndoMemory()
        {
            // Arrange : une entrée chargée puis supprimée en douceur (mémoire Ctrl+Z)...
            var entry = new ClipboardEntry { Id = 42, Content = "e" };
            _serviceMock
                .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SearchResultSet([entry], false, 0));
            await _sut.LoadRecentAsync();
            _sut.DeleteEntriesCommand.Execute(new[] { entry });
            await WaitUntilAsync(() =>
                _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.SoftDeleteEntryAsync)));
            _serviceMock.Invocations.Clear();

            // Act : ... puis corbeille vidée, puis Ctrl+Z.
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(1, 0));
            _sut.EmptyTrashCommand.Execute(null);
            await WaitUntilAsync(() =>
                _serviceMock.Invocations.Any(i => i.Method.Name == nameof(IClipboardService.EmptyTrashAsync)));
            _sut.UndoDeleteCommand.Execute(null);
            await Task.Delay(50);

            // Assert : le lot supprimé n'est plus en mémoire, rien n'est restauré.
            _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task HasTrash_IsRecountedAfterDeletion()
        {
            // Arrange : corbeille vide à l'ouverture.
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(0, 0));
            var entry = new ClipboardEntry { Id = 42, Content = "e" };
            _serviceMock
                .Setup(s => s.SmartSearchAsync(string.Empty, It.IsAny<SearchMode>(), It.IsAny<int?>(), It.IsAny<EntryCriteria?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SearchResultSet([entry], false, 0));
            await _sut.LoadRecentAsync();
            Assert.False(_sut.HasTrash);

            // Act : la suppression recompte — le mock rend désormais un contenu.
            _serviceMock
                .Setup(s => s.CountTrashAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new TrashContents(1, 0));
            _sut.DeleteEntriesCommand.Execute(new[] { entry });
            await WaitUntilAsync(() => _sut.HasTrash);

            // Assert
            Assert.True(_sut.HasTrash);
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(1);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(5);
            }
        }
    }

    #endregion
}
