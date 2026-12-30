using Clypher.Data.Repositories;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Clypher.ViewModels;
using Microsoft.Data.Sqlite;
using Moq;

namespace Clypher.Tests.ViewModels;

public class WorkspacesViewModelTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly WorkspaceRepository _repository;
    private readonly ClipboardRepository _clipboardRepository;
    private readonly WorkspaceService _workspaceService;
    private readonly Mock<IConfirmationDialogService> _confirmation = new();
    private readonly WorkspacesViewModel _sut;

    public WorkspacesViewModelTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _repository = new WorkspaceRepository(_connection);
        _clipboardRepository = new ClipboardRepository(_connection);
        _workspaceService = new WorkspaceService(_repository, new AppSettingsService(new AppSettings()));
        _confirmation.Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        _sut = new WorkspacesViewModel(_repository, _workspaceService, _confirmation.Object);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<Workspace> AddWorkspaceAsync(string name)
    {
        var workspace = new Workspace { Name = name, Color = "#0063B1" };
        await _repository.AddAsync(workspace);
        return workspace;
    }

    private async Task AddEntryAsync(int workspaceId)
    {
        await _clipboardRepository.AddAsync(new ClipboardEntry
        {
            Content = "contenu",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            WorkspaceId = workspaceId,
        });
    }

    private WorkspacesViewModel.WorkspaceItem SelectNonDefault()
    {
        var item = _sut.Workspaces.First(w => !w.IsDefault);
        _sut.SelectedWorkspace = item;
        return item;
    }

    // AsyncRelayCommand.Execute est async void : on attend l'effet sur l'état observable.
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Load_ListsDefaultFirst()
    {
        // Arrange : insertion dans l'ordre inverse de l'affichage attendu (défaut, puis noms).
        await AddWorkspaceAsync("Zébu");
        await AddWorkspaceAsync("Alpha");

        await _sut.LoadAsync();

        Assert.Equal(3, _sut.Workspaces.Count);
        Assert.True(_sut.Workspaces[0].IsDefault);
        Assert.Equal(
            WorkspaceService.DisplayName(new Workspace { Id = Workspace.DefaultId }, Strings.Culture),
            _sut.Workspaces[0].DisplayName);
        Assert.Null(_sut.Workspaces[0].Color);
        Assert.Equal("Alpha", _sut.Workspaces[1].DisplayName);
        Assert.Equal("Zébu", _sut.Workspaces[2].DisplayName);
    }

    [Fact]
    public async Task Load_SeparatesDeleted()
    {
        // Arrange
        var work = await AddWorkspaceAsync("Work");
        await AddWorkspaceAsync("Play");
        await _repository.SoftDeleteAsync(work.Id);

        await _sut.LoadAsync();

        Assert.Equal(2, _sut.Workspaces.Count);
        Assert.True(_sut.Workspaces[0].IsDefault);
        Assert.Contains(_sut.Workspaces, w => w.DisplayName == "Play");
        Assert.DoesNotContain(_sut.Workspaces, w => w.DisplayName == "Work");
        var deleted = Assert.Single(_sut.DeletedWorkspaces);
        Assert.Equal("Work", deleted.DisplayName);
        Assert.Equal(work.Id, deleted.Id);
    }

    [Fact]
    public async Task Save_New_KeepsChosenColor()
    {
        _sut.EditName = "Campagne";
        _sut.EditColor = "#D13438";

        _sut.SaveWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Workspaces.Any(w => w.DisplayName == "Campagne"));

        var stored = await _repository.GetByIdAsync(_sut.Workspaces.Single(w => w.DisplayName == "Campagne").Id);
        Assert.NotNull(stored);
        Assert.Equal("Campagne", stored!.Name);
        Assert.Equal("#D13438", stored.Color);
    }

    [Fact]
    public async Task Save_New_WithoutColor_PicksFromPalette()
    {
        _sut.EditName = "Campagne";
        Assert.Null(_sut.EditColor);

        _sut.SaveWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Workspaces.Any(w => w.DisplayName == "Campagne"));

        var stored = await _repository.GetByIdAsync(_sut.Workspaces.Single(w => w.DisplayName == "Campagne").Id);
        Assert.NotNull(stored);
        Assert.Contains(stored!.Color, WorkspaceColors.Palette);
    }

    [Fact]
    public async Task Save_Existing_RenamesAndRecolors()
    {
        // Arrange
        var work = await AddWorkspaceAsync("Work");
        await _sut.LoadAsync();
        _sut.SelectedWorkspace = _sut.Workspaces.Single(w => w.Id == work.Id);
        _sut.EditName = "Campagne";
        _sut.EditColor = "#D13438";

        _sut.SaveWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => _sut.SelectedWorkspace?.DisplayName == "Campagne");

        var stored = await _repository.GetByIdAsync(work.Id);
        Assert.Equal("Campagne", stored!.Name);
        Assert.Equal("#D13438", stored.Color);
        // La sélection est réappliquée sur le workspace enregistré.
        Assert.Equal(work.Id, _sut.SelectedWorkspace!.Id);
    }

    [Fact]
    public void CanSave_RejectsBlankName()
    {
        _sut.EditName = "   ";

        Assert.False(_sut.SaveWorkspaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanSave_RejectsDuplicateIgnoringCase()
    {
        await AddWorkspaceAsync("Travail");
        await _sut.LoadAsync();

        _sut.EditName = "TRAVAIL";

        Assert.False(_sut.SaveWorkspaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanSave_RejectsNameOfDeletedWorkspace()
    {
        // Arrange : le nom reste réservé tant que le workspace est en corbeille.
        var work = await AddWorkspaceAsync("Work");
        await _repository.SoftDeleteAsync(work.Id);
        await _sut.LoadAsync();

        _sut.EditName = "work";

        Assert.False(_sut.SaveWorkspaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanSave_RejectsDefaultDisplayName()
    {
        // Arrange : le nom affiché du défaut (« Général » / « General ») est interdit aussi.
        await _sut.LoadAsync();
        _sut.EditName = WorkspaceService.DisplayName(new Workspace { Id = Workspace.DefaultId }, Strings.Culture);

        Assert.False(_sut.SaveWorkspaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanSave_FalseWhenDefaultSelected()
    {
        await _sut.LoadAsync();
        _sut.SelectedWorkspace = _sut.Workspaces[0];
        // Un nom libre : sinon le refus viendrait de la garde « nom du défaut », pas de la sélection.
        _sut.EditName = "Libre";

        Assert.False(_sut.SaveWorkspaceCommand.CanExecute(null));
    }

    [Fact]
    public async Task CanDelete_FalseForDefault()
    {
        await _sut.LoadAsync();
        _sut.SelectedWorkspace = _sut.Workspaces[0];

        Assert.False(_sut.DeleteWorkspaceCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(0, "Workspaces_Confirm_Delete_Empty")]
    [InlineData(1, "Workspaces_Confirm_Delete_One")]
    [InlineData(3, "Workspaces_Confirm_Delete_Many")]
    public async Task Delete_ConfirmMessageDependsOnCount(int entryCount, string cle)
    {
        // Arrange
        var work = await AddWorkspaceAsync("Work");
        for (var i = 0; i < entryCount; i++)
        {
            await AddEntryAsync(work.Id);
        }
        await _sut.LoadAsync();
        SelectNonDefault();
        string? message = null;
        _confirmation
            .Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Callback<string, string>((m, _) => message = m)
            .Returns(false);

        _sut.DeleteWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => message is not null);

        var expected = string.Format(
            AppCulture.Formatting,
            Strings.ResourceManager.GetString(cle, Strings.Culture)!,
            "Work",
            entryCount);
        Assert.Equal(expected, message);
    }

    [Fact]
    public async Task Delete_Cancelled_KeepsWorkspace()
    {
        // Arrange : Confirm rend false (réglage par défaut du mock).
        var work = await AddWorkspaceAsync("Work");
        await _sut.LoadAsync();
        SelectNonDefault();
        var confirmations = 0;
        _confirmation
            .Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => confirmations++)
            .Returns(false);

        _sut.DeleteWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => confirmations == 1);
        await WaitUntilAsync(() => _sut.DeleteWorkspaceCommand.CanExecute(null));

        Assert.Null((await _repository.GetByIdAsync(work.Id))!.DeletedAt);
        Assert.Contains(_sut.Workspaces, w => w.Id == work.Id);
        Assert.Empty(_sut.DeletedWorkspaces);
    }

    [Fact]
    public async Task Delete_Confirmed_MovesToDeletedList()
    {
        // Arrange
        var work = await AddWorkspaceAsync("Work");
        await AddEntryAsync(work.Id);
        await _sut.LoadAsync();
        SelectNonDefault();
        _confirmation.Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        _sut.DeleteWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => _sut.DeletedWorkspaces.Any(w => w.Id == work.Id));

        Assert.NotNull((await _repository.GetByIdAsync(work.Id))!.DeletedAt);
        Assert.DoesNotContain(_sut.Workspaces, w => w.Id == work.Id);
        // La suppression ramène le formulaire en mode création.
        Assert.Null(_sut.SelectedWorkspace);
    }

    [Fact]
    public async Task Restore_MovesBackToActiveList()
    {
        // Arrange
        var work = await AddWorkspaceAsync("Work");
        await _repository.SoftDeleteAsync(work.Id);
        await _sut.LoadAsync();
        _sut.SelectedDeletedWorkspace = _sut.DeletedWorkspaces.Single(w => w.Id == work.Id);

        _sut.RestoreWorkspaceCommand.Execute(null);
        await WaitUntilAsync(() => _sut.Workspaces.Any(w => w.Id == work.Id));

        Assert.Null((await _repository.GetByIdAsync(work.Id))!.DeletedAt);
        Assert.Empty(_sut.DeletedWorkspaces);
    }
}
