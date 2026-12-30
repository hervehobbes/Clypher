using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class TagsViewModelTests
{
    [Fact]
    public void Constructor_BuildsEntryPreviewFromPreview()
    {
        // Arrange : entrée de liste — aperçu seul, texte intégral non chargé.
        var entry = new ClipboardEntry { Id = 7, Content = new string('x', 100) };
        entry.MarkContentNotLoaded();
        var service = new Mock<IClipboardService>();

        // Act
        var vm = new TagsViewModel(service.Object, entry);

        // Assert : l'aperçu du ViewModel vient de Preview, sans lever sur Content.
        Assert.Equal(new string('x', 80) + "…", vm.EntryPreview);
    }
}
