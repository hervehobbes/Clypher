using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class EditEntryViewModelTests
{
    private readonly Mock<IClipboardService> _serviceMock = new();

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(1);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task SaveAsync_RestoresEntry_WhenRestoreCheckedAndWasDeleted()
    {
        // Arrange : entrée déjà supprimée à l'édition, case « Réactiver » cochée.
        var entry = new ClipboardEntry { Id = 1, Content = "texte", DeletedAt = DateTime.Now };
        var sut = new EditEntryViewModel(_serviceMock.Object, entry)
        {
            Restore = true
        };

        // Act (AsyncRelayCommand.Execute est async void : on attend l'effet via le mock).
        sut.SaveCommand.Execute(null);
        await WaitUntilAsync(() => sut.SaveCommand.CanExecute(null));

        // Assert : contenu mis à jour ET entrée restaurée.
        _serviceMock.Verify(s => s.UpdateEntryContentAsync(1, "texte", It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_DoesNotRestore_WhenRestoreUnchecked()
    {
        // Arrange : entrée supprimée, mais case non cochée.
        var entry = new ClipboardEntry { Id = 1, Content = "texte", DeletedAt = DateTime.Now };
        var sut = new EditEntryViewModel(_serviceMock.Object, entry)
        {
            Restore = false
        };

        // Act
        sut.SaveCommand.Execute(null);
        await WaitUntilAsync(() => sut.SaveCommand.CanExecute(null));

        // Assert : contenu mis à jour, mais l'entrée reste supprimée.
        _serviceMock.Verify(s => s.UpdateEntryContentAsync(1, "texte", It.IsAny<CancellationToken>()), Times.Once);
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_DoesNotRestore_WhenEntryWasActive()
    {
        // Arrange : entrée active — la case « Réactiver » n'est même pas visible,
        // Restore=true ne doit rien déclencher (garde-fou).
        var entry = new ClipboardEntry { Id = 1, Content = "texte" };
        var sut = new EditEntryViewModel(_serviceMock.Object, entry)
        {
            Restore = true
        };

        // Act
        sut.SaveCommand.Execute(null);
        await WaitUntilAsync(() => sut.SaveCommand.CanExecute(null));

        // Assert : restore ignoré car l'entrée n'était pas supprimée.
        _serviceMock.Verify(s => s.RestoreEntryAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void IsDeletedEntry_IsFalse_ForActiveEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "texte" };

        // Act
        var sut = new EditEntryViewModel(_serviceMock.Object, entry);

        // Assert
        Assert.False(sut.IsDeletedEntry);
    }

    [Fact]
    public void IsDeletedEntry_IsTrue_ForDeletedEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "texte", DeletedAt = DateTime.Now };

        // Act
        var sut = new EditEntryViewModel(_serviceMock.Object, entry);

        // Assert
        Assert.True(sut.IsDeletedEntry);
    }
}
