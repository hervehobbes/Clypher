using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class ErrorsViewModelTests
{
    private readonly Mock<IErrorLogReader> _readerMock = new();
    private readonly Mock<IConfirmationDialogService> _confirmationDialogMock = new();
    private readonly Mock<IClipboardTextWriter> _clipboardTextWriterMock = new();

    private ErrorsViewModel CreateSut()
        => new(_readerMock.Object, _confirmationDialogMock.Object, _clipboardTextWriterMock.Object);

    // Horodatages décroissants : l'entrée 1 est la plus récente, comme ListAsync les trie.
    private static ErrorLogEntry MakeEntry(int i) => new(
        "test",
        new DateTime(2026, 10, 10, 15, 0, 0).AddMinutes(-i),
        $"Contexte {i}",
        $@"C:\logs\journal-{i}.log",
        $"journal-{i}.log");

    private void SetupList(params ErrorLogEntry[] entries)
    {
        _readerMock
            .Setup(r => r.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(entries);
        _readerMock
            .Setup(r => r.ReadTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.Empty);
    }

    [Fact]
    public async Task DeleteSelected_DeletesOnlySelectedFile_WithoutConfirmation()
    {
        // Arrange : trois journaux, le premier (le plus récent) sélectionné.
        var first = MakeEntry(1);
        SetupList(first, MakeEntry(2), MakeEntry(3));
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[0];

        // Act
        sut.DeleteSelectedCommand.Execute(null);

        // Assert : l'entrée seule est transmise au lecteur, jamais de confirmation.
        _readerMock.Verify(
            r => r.DeleteAllAsync(
                It.Is<IEnumerable<ErrorLogEntry>>(entries => entries.Single() == first),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _confirmationDialogMock.Verify(
            s => s.Confirm(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task DeleteSelected_MiddleEntry_SelectsNextAndKeepsOthers()
    {
        // Arrange : trois journaux, celui du milieu sélectionné.
        var first = MakeEntry(1);
        var second = MakeEntry(2);
        var third = MakeEntry(3);
        SetupList(first, second, third);
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[1];

        // Act
        sut.DeleteSelectedCommand.Execute(null);

        // Assert : les deux autres restent, dans l'ordre, et la sélection passe
        // à l'ancienne troisième.
        Assert.Equal(new[] { first, third }, sut.Entries.ToList());
        Assert.Equal(third, sut.SelectedEntry);
    }

    [Fact]
    public async Task DeleteSelected_LastEntry_SelectsNewLast()
    {
        // Arrange : trois journaux, la dernière (la plus ancienne) sélectionnée.
        var first = MakeEntry(1);
        var second = MakeEntry(2);
        var third = MakeEntry(3);
        SetupList(first, second, third);
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[2];

        // Act
        sut.DeleteSelectedCommand.Execute(null);

        // Assert : la nouvelle dernière entrée est sélectionnée.
        Assert.Equal(new[] { first, second }, sut.Entries.ToList());
        Assert.Equal(second, sut.SelectedEntry);
    }

    [Fact]
    public async Task DeleteSelected_OnlyEntry_ClearsSelection()
    {
        // Arrange : un seul journal, sélectionné par le chargement.
        var only = MakeEntry(1);
        SetupList(only);
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[0];

        // Act
        sut.DeleteSelectedCommand.Execute(null);

        // Assert : liste vide, sélection nulle.
        Assert.Empty(sut.Entries);
        Assert.Null(sut.SelectedEntry);
    }

    [Fact]
    public async Task DeleteSelected_NoSelection_DoesNothing()
    {
        // Arrange : trois journaux, sélection annulée.
        var first = MakeEntry(1);
        var second = MakeEntry(2);
        var third = MakeEntry(3);
        SetupList(first, second, third);
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = null;

        // Act
        sut.DeleteSelectedCommand.Execute(null);

        // Assert : rien n'a été supprimé, la liste est inchangée.
        _readerMock.Verify(
            r => r.DeleteAllAsync(It.IsAny<IEnumerable<ErrorLogEntry>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(new[] { first, second, third }, sut.Entries.ToList());
    }

    [Fact]
    public async Task CopySelected_PutsSelectedContentOnClipboard()
    {
        // Arrange : deux journaux, le second sélectionné et son contenu chargé.
        SetupList(MakeEntry(1), MakeEntry(2));
        _readerMock
            .Setup(r => r.ReadTextAsync(@"C:\logs\journal-2.log", It.IsAny<CancellationToken>()))
            .ReturnsAsync("System.Exception: deux");
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[1];

        // Act
        sut.CopySelectedCommand.Execute(null);

        // Assert : le contenu affiché part sur le presse-papiers, une seule fois.
        _clipboardTextWriterMock.Verify(w => w.SetText("System.Exception: deux"), Times.Once);
        _clipboardTextWriterMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CopySelected_NoSelection_DoesNothing()
    {
        // Arrange : trois journaux, sélection annulée.
        SetupList(MakeEntry(1), MakeEntry(2), MakeEntry(3));
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = null;

        // Act
        sut.CopySelectedCommand.Execute(null);

        // Assert
        _clipboardTextWriterMock.Verify(w => w.SetText(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CopySelected_EmptyContent_DoesNothing()
    {
        // Arrange : un journal au contenu vide, sélectionné.
        SetupList(MakeEntry(1));
        var sut = CreateSut();
        await sut.LoadAsync();
        sut.SelectedEntry = sut.Entries[0];

        // Act
        sut.CopySelectedCommand.Execute(null);

        // Assert
        _clipboardTextWriterMock.Verify(w => w.SetText(It.IsAny<string>()), Times.Never);
    }
}
