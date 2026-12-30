using System.Collections.Specialized;
using System.ComponentModel;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class GroupsViewModelTests
{
    private readonly Mock<IClipGroupRepository> _repo = new();
    private readonly Mock<IConfirmationDialogService> _dialog = new();
    private readonly GroupsViewModel _sut;

    public GroupsViewModelTests()
    {
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<ClipGroup>());
        _repo.Setup(r => r.GetEntryCountsByGroupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, int>());
        _dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        _dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        _sut = new GroupsViewModel(_repo.Object, _dialog.Object);
    }

    [Fact]
    public void GroupsViewModel_SaveButtonLabel_WithoutSelection_ShouldBeAjouter()
    {
        Assert.Equal(Strings.Groups_Btn_Save_Add, _sut.SaveButtonLabel);
    }

    [Fact]
    public void GroupsViewModel_SelectingProtectedGroup_ShouldFillFormCheckedAndSwitchToModifier()
    {
        // Act : groupe dont les entrées sont protégées (IsDeletable = false).
        _sut.SelectedGroup = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "Travail", IsDeletable = false });

        // Assert
        Assert.Equal("Travail", _sut.EditName);
        Assert.True(_sut.EditIsProtected);
        Assert.Equal(Strings.Groups_Btn_Save_Edit, _sut.SaveButtonLabel);
    }

    [Fact]
    public void GroupsViewModel_SelectingUnprotectedGroup_ShouldLeaveProtectUnchecked()
    {
        // Act : groupe dont les entrées sont supprimables (IsDeletable = true).
        _sut.SelectedGroup = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "Travail", IsDeletable = true });

        // Assert
        Assert.False(_sut.EditIsProtected);
    }

    [Fact]
    public void GroupsViewModel_SelectingSharedGroup_ShouldCheckShared()
    {
        // Act : groupe marqué partagé entre les workspaces.
        _sut.SelectedGroup = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "Travail", IsShared = true });

        // Assert
        Assert.True(_sut.EditIsShared);
    }

    [Fact]
    public void GroupsViewModel_NewGroup_ShouldClearFormAndResetToAjouter()
    {
        // Arrange
        _sut.SelectedGroup = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "Travail", IsDeletable = false });

        // Act
        _sut.NewGroupCommand.Execute(null);

        // Assert
        Assert.Null(_sut.SelectedGroup);
        Assert.Equal(string.Empty, _sut.EditName);
        Assert.False(_sut.EditIsProtected);
        Assert.Equal(Strings.Groups_Btn_Save_Add, _sut.SaveButtonLabel);
    }

    [Fact]
    public void GroupsViewModel_NewGroup_ShouldUncheckShared()
    {
        // Arrange
        _sut.SelectedGroup = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "Travail", IsShared = true });
        Assert.True(_sut.EditIsShared);

        // Act
        _sut.NewGroupCommand.Execute(null);

        // Assert : la case repart décochée pour un nouveau groupe.
        Assert.False(_sut.EditIsShared);
    }

    [Fact]
    public async Task GroupsViewModel_SaveExistingGroup_ShouldPassSharedFlag()
    {
        // Arrange
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 1, Name = "Travail" }]);
        await _sut.LoadAsync();
        _sut.SelectedGroup = _sut.Groups[0];
        _sut.EditIsShared = true;

        // Act
        _sut.SaveGroupCommand.Execute(null);

        // Assert : le drapeau partagé passe bien à UpdateAsync.
        _repo.Verify(r => r.UpdateAsync(
            It.Is<ClipGroup>(g => g.Id == 1 && g.IsShared),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void GroupsViewModel_CanSave_WithBlankName_ShouldBeFalse()
    {
        _sut.EditName = "   ";

        Assert.False(_sut.SaveGroupCommand.CanExecute(null));
    }

    [Fact]
    public async Task GroupsViewModel_CanSave_WithDuplicateName_ShouldBeFalse()
    {
        // Arrange
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 1, Name = "Travail" }]);
        await _sut.LoadAsync();

        // Act
        _sut.EditName = "travail";

        // Assert
        Assert.False(_sut.SaveGroupCommand.CanExecute(null));
    }

    [Fact]
    public async Task GroupsViewModel_CanDelete_WithAnySelection_ShouldBeTrue()
    {
        // Arrange : même un groupe « protégé » (IsDeletable = false) reste supprimable —
        // le flag protège les entrées, pas le groupe.
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 1, Name = "Protégé", IsDeletable = false }]);
        await _sut.LoadAsync();

        // Act
        _sut.SelectedGroup = _sut.Groups[0];

        // Assert
        Assert.True(_sut.DeleteGroupCommand.CanExecute(null));
    }

    [Fact]
    public async Task GroupsViewModel_LoadAsync_ShouldPopulateEntryCount()
    {
        // Arrange
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 1, Name = "A" }, new ClipGroup { Id = 2, Name = "B" }]);
        _repo.Setup(r => r.GetEntryCountsByGroupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, int> { [1] = 3 });

        // Act
        await _sut.LoadAsync();

        // Assert
        Assert.Equal(3, _sut.Groups.First(g => g.Id == 1).EntryCount);
        Assert.Equal(0, _sut.Groups.First(g => g.Id == 2).EntryCount);
    }

    // --- Garde d'abandon du formulaire ---

    [Fact]
    public void SelectingAnotherGroup_WithUnsavedForm_WhenDeclined_KeepsSelectionAndForm()
    {
        // Arrange
        var g1 = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "G1" });
        var g2 = new ClipGroupViewModel(new ClipGroup { Id = 2, Name = "G2" });
        _sut.Groups.Add(g1);
        _sut.Groups.Add(g2);
        _dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        _sut.SelectedGroup = g1;
        _sut.EditName = "Modifié";
        var selectedNotifications = 0;
        _sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(GroupsViewModel.SelectedGroup)) selectedNotifications++; };

        // Act : la ListBox pousse le groupe 2.
        _sut.SelectedGroup = g2;

        // Assert : refus — sélection et formulaire inchangés.
        Assert.Same(g1, _sut.SelectedGroup);
        Assert.Equal("Modifié", _sut.EditName);
        Assert.True(selectedNotifications >= 1);
    }

    [Fact]
    public void SelectingAnotherGroup_WithCleanForm_DoesNotAsk()
    {
        // Arrange
        var g1 = new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "G1" });
        var g2 = new ClipGroupViewModel(new ClipGroup { Id = 2, Name = "G2" });
        _sut.Groups.Add(g1);
        _sut.Groups.Add(g2);
        _sut.SelectedGroup = g1;

        // Act
        _sut.SelectedGroup = g2;

        // Assert : formulaire propre, aucune question.
        _dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.Same(g2, _sut.SelectedGroup);
    }

    [Fact]
    public void SaveGroup_WhileListIsReloaded_DoesNotAsk()
    {
        // Arrange : le dépôt rend le groupe modifié au rechargement ; la ListBox
        // repousse une sélection nulle quand Groups.Clear() vide la liste.
        _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 1, Name = "Renommé" }]);
        _sut.Groups.Add(new ClipGroupViewModel(new ClipGroup { Id = 1, Name = "G1" }));
        _sut.SelectedGroup = _sut.Groups[0];
        _sut.EditName = "Renommé";
        _sut.Groups.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
                _sut.SelectedGroup = null;
        };

        // Act
        _sut.SaveGroupCommand.Execute(null);

        // Assert : opération interne — aucune question, le groupe modifié est
        // rechargé et resélectionné.
        _dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.NotNull(_sut.SelectedGroup);
        Assert.Equal("Renommé", _sut.SelectedGroup!.Name);
    }
}
