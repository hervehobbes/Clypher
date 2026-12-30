using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;
using Moq;

namespace Clypher.Tests.Services;

public class ClipboardServiceTests
{
    private readonly Mock<IClipboardRepository> _repoMock = new();
    private readonly Mock<ITagRepository> _tagRepoMock = new();
    private readonly AppSettings _settings = new();

    private ClipboardService CreateSut() =>
        new(_repoMock.Object, _tagRepoMock.Object, new AppSettingsService(_settings));

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithExcludedApp_ShouldNotCallRepository()
    {
        // Arrange
        _settings.ExcludedApps.Add("notepad");
        var entry = new ClipboardEntry { Content = "hello", SourceApp = "Notepad" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithEmptyContent_ShouldNotCallRepository()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "   " };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithDuplicateInHistory_ShouldTouchInsteadOfInsert()
    {
        // Arrange : un doublon existe quelque part dans l'historique (pas forcément
        // en dernière position — c'est FindDuplicateIdAsync qui le cherche, façon Ditto).
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert : l'existant est re-timé une fois ; ni insert, ni trim.
        _repoMock.Verify(r => r.TouchCapturedAtAsync(42, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
        _repoMock.Verify(r => r.TrimAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddEntryAsync_WithDuplicate_ShouldGiveExistingEntryTheLatestHtml()
    {
        // Arrange : doublon texte, la copie porte un fragment HTML.
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);
        var entry = new ClipboardEntry { Content = "hello", HtmlData = "<b>hello</b>" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert : l'existant prend le HTML de la dernière copie.
        _repoMock.Verify(r => r.SetHtmlDataAsync(42, "<b>hello</b>", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_WithDuplicateWithoutHtml_ShouldClearExistingHtml()
    {
        // Arrange : doublon texte, la copie ne porte pas de HTML.
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert : null transmis — l'entrée reflète la dernière copie.
        _repoMock.Verify(r => r.SetHtmlDataAsync(42, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_SetsActiveWorkspaceBeforeDuplicateLookup()
    {
        // Arrange : le doublon n'est trouvé que si l'entrée porte déjà le workspace
        // actif au moment de FindDuplicateIdAsync.
        _settings.ActiveWorkspaceId = 7;
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.Is<ClipboardEntry>(e => e.WorkspaceId == 7), It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.TouchCapturedAtAsync(42, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithoutDuplicate_ShouldPersistWithoutTouch()
    {
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.TrimAsync(_settings.MaxHistorySize, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.TouchCapturedAtAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithValidEntry_ShouldPersistAndTrim()
    {
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.TrimAsync(_settings.MaxHistorySize, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithContentExceedingMaxLength_ShouldNotCallRepository()
    {
        // Arrange
        _settings.MaxContentLength = 10;
        var entry = new ClipboardEntry { Content = new string('a', 11) };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithFiles_WhenCaptureFilesDisabled_ShouldNotCallRepository()
    {
        // Arrange
        _settings.CaptureFiles = false;
        var entry = new ClipboardEntry { Content = @"C:\some\file.txt", ContentType = ContentType.Files };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithText_WhenCaptureTextDisabled_ShouldNotCallRepository()
    {
        // Arrange
        _settings.CaptureText = false;
        var entry = new ClipboardEntry { Content = "hello" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddEntryAsync_WithSecret_ShouldNotCallRepository()
    {
        // Arrange : réglages par défaut (détection active), la copie porte un jeton.
        var entry = new ClipboardEntry { Content = "token: squ_0123456789abcdef0123456789abcdef01234567" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert : rien n'entre en base, pas même la recherche de doublon.
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
        _repoMock.Verify(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddEntryAsync_WithSecret_WhenDetectionDisabled_ShouldPersist()
    {
        // Arrange : détection décochée — la même copie entre comme une copie ordinaire.
        _settings.DetectSensitiveContent = false;
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "token: squ_0123456789abcdef0123456789abcdef01234567" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_WithHtml_ShouldPersistItWithTheEntry()
    {
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello", HtmlData = "<b>hello</b>" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.Is<ClipboardEntry>(e => e.HtmlData == "<b>hello</b>"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_WithHtml_WhenCaptureHtmlDisabled_ShouldPersistTextWithoutHtml()
    {
        // Arrange : capture du HTML désactivée, l'entrée part en texte seul.
        _settings.CaptureHtml = false;
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello", HtmlData = "<b>hello</b>" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.Is<ClipboardEntry>(e => e.HtmlData == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_WithHtmlOverMaxContentLength_ShouldPersistTextWithoutHtml()
    {
        // Arrange : le HTML dépasse le plafond, pas le texte.
        _settings.MaxContentLength = 20;
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello", HtmlData = new string('a', 21) };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.Is<ClipboardEntry>(e => e.HtmlData == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddEntryAsync_WithDuplicate_WhenCaptureHtmlDisabled_ShouldLeaveExistingHtml()
    {
        // Arrange : doublon texte, capture du HTML désactivée — l'existant reste intact.
        _settings.CaptureHtml = false;
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(42);
        var entry = new ClipboardEntry { Content = "hello", HtmlData = "<b>hello</b>" };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.SetHtmlDataAsync(It.IsAny<int>(), It.IsAny<string?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetHtmlDataAsync_RendLaValeurDuDepot()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetHtmlDataAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync("<b>x</b>");
        var sut = CreateSut();

        // Act
        var html = await sut.GetHtmlDataAsync(7);

        // Assert
        Assert.Equal("<b>x</b>", html);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithImage_WhenCaptureImagesDisabled_ShouldNotCallRepository()
    {
        // Arrange
        _settings.CaptureImages = false;
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = CreatePngBytes(20, 20),
        };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithEnabledType_ShouldStillPersist()
    {
        // Non-régression : un type activé passe le filtre, indépendamment des autres réglages.
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry { Content = "hello", ContentType = ContentType.Text };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        _repoMock.Verify(r => r.AddAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithNormalAspectRatio_ShouldGenerateBoundedThumbnail()
    {
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = CreatePngBytes(200, 100),
        };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        Assert.NotNull(entry.ThumbnailData);
        Assert.NotEmpty(entry.ThumbnailData);

        var thumbnail = BitmapFrame.Create(new MemoryStream(entry.ThumbnailData), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.True(thumbnail.PixelWidth <= 48);
        Assert.True(thumbnail.PixelHeight <= 48);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithCorruptImageData_ShouldStillPersistWithoutThumbnail()
    {
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = [0x00, 0x01, 0x02, 0x03],
        };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        Assert.Null(entry.ThumbnailData);
        _repoMock.Verify(r => r.AddAsync(entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static byte[] CreatePngBytes(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [Fact]
    public async Task ClipboardService_PinEntryAsync_WithExistingEntry_ShouldUpdateIsPinned()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "hello", IsPinned = false };
        _repoMock
            .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(entry);
        var sut = CreateSut();

        // Act
        await sut.PinEntryAsync(1, true);

        // Assert
        _repoMock.Verify(r => r.UpdateAsync(
            It.Is<ClipboardEntry>(e => e.IsPinned),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClipboardService_PinEntryAsync_WithNonExistingEntry_ShouldNotThrow()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClipboardEntry?)null);
        var sut = CreateSut();

        // Act & Assert
        await sut.PinEntryAsync(1, true);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_ResolveTagNameAsync_WithExactMatch_ShouldReturnCanonicalName()
    {
        // Arrange
        _tagRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }, new Tag { Id = 2, Name = "front" }]);
        var sut = CreateSut();

        // Act : casse différente → correspondance exacte insensible à la casse
        var result = await sut.ResolveTagNameAsync("PROD");

        // Assert
        Assert.Equal("prod", result);
    }

    [Fact]
    public async Task ClipboardService_ResolveTagNameAsync_WithTypo_ShouldReturnClosestTag()
    {
        // Arrange
        _tagRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }, new Tag { Id = 2, Name = "front" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.ResolveTagNameAsync("pord");

        // Assert
        Assert.Equal("prod", result);
    }

    [Fact]
    public async Task ClipboardService_ResolveTagNameAsync_WithNoCloseTag_ShouldReturnNull()
    {
        // Arrange
        _tagRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 1, Name = "prod" }, new Tag { Id = 2, Name = "front" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.ResolveTagNameAsync("xyz123");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ClipboardService_AssignGroupAsync_WithExistingEntry_ShouldUpdateGroupId()
    {
        // Arrange
        var entry = new ClipboardEntry { Id = 1, Content = "hello", GroupId = null };
        _repoMock
            .Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(entry);
        var sut = CreateSut();

        // Act
        await sut.AssignGroupAsync(1, 3);

        // Assert
        _repoMock.Verify(r => r.UpdateAsync(
            It.Is<ClipboardEntry>(e => e.GroupId == 3),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WithEmptyQuery_ShouldReturnAllEntriesNotFuzzy()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "hello" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("", SearchMode.Auto);

        // Assert
        Assert.False(result.IsFuzzyResult);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WithExactMode_ShouldOnlyCallFts5()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "test"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "hello" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("test", SearchMode.Exact);

        // Assert
        _repoMock.Verify(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(result.IsFuzzyResult);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WithThreeOrMoreExactResults_ShouldNotFallbackToFuzzy()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClipboardEntry { Id = 1, Content = "a" },
                new ClipboardEntry { Id = 2, Content = "b" },
                new ClipboardEntry { Id = 3, Content = "c" },
            ]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("test", SearchMode.Auto);

        // Assert
        Assert.Equal(3, result.Entries.Count);
        Assert.False(result.IsFuzzyResult);
        _repoMock.Verify(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WithFewerThanThreeExactResults_ShouldFallbackToFuzzy()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "test"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "test" }]);
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClipboardEntry { Id = 1, Content = "test" },
                new ClipboardEntry { Id = 2, Content = "other" },
                new ClipboardEntry { Id = 3, Content = "other" },
                new ClipboardEntry { Id = 4, Content = "other" },
                new ClipboardEntry { Id = 5, Content = "other" },
            ]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("test", SearchMode.Auto);

        // Assert
        Assert.True(result.IsFuzzyResult);
        Assert.Equal(5, result.FuzzyCandidatesScored);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_Fuzzy_ScoresPreviewWithoutContent()
    {
        // Arrange : candidats de liste — aperçu seul, texte intégral non chargé
        // (le score doit porter sur l'aperçu, pas lever sur Content).
        static ClipboardEntry ListEntry(int id, string preview)
        {
            var entry = new ClipboardEntry { Id = id, Content = preview };
            entry.MarkContentNotLoaded();
            return entry;
        }

        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "invention"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                ListEntry(1, "invention récente"),
                ListEntry(2, "autre chose"),
                ListEntry(3, "autre chose"),
                ListEntry(4, "autre chose"),
                ListEntry(5, "autre chose"),
            ]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("invention", SearchMode.Auto);

        // Assert : sans exception, seule l'entrée dont l'aperçu contient la requête.
        Assert.True(result.IsFuzzyResult);
        Assert.Equal(5, result.FuzzyCandidatesScored);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(1, entry.Id);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WhenFts5SearchThrowsSqliteException_ShouldFallbackToFuzzy()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "guillemet non fermé\""), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SqliteException("fts5: syntax error near \"", 1));
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "guillemet non fermé" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("guillemet non fermé\"", SearchMode.Auto);

        // Assert
        Assert.True(result.IsFuzzyResult);
        _repoMock.Verify(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SmartSearchAsync_Auto_WhenFtsFindsFewerThanThree_KeepsLiteralMatchesOutsideFuzzyCandidates()
    {
        // Arrange : the literal match is too old to be among the fuzzy candidates.
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "%Zo"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.ContainsText == "%Zo" && c.SearchText == null), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 99, Content = "%Zorbalune" }]);
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClipboardEntry { Id = 1, Content = "other" },
                new ClipboardEntry { Id = 2, Content = "other" },
            ]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("%Zo", SearchMode.Auto);

        // Assert
        Assert.Equal(99, Assert.Single(result.Entries).Id);
    }

    [Fact]
    public async Task SmartSearchAsync_Auto_WhenFtsAndLiteralReachThree_SkipsFuzzy()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText == "test"), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "test" }]);
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.ContainsText == "test" && c.SearchText == null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClipboardEntry { Id = 1, Content = "test" },
                new ClipboardEntry { Id = 2, Content = "contest" },
                new ClipboardEntry { Id = 3, Content = "attestation" },
            ]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("test", SearchMode.Auto);

        // Assert
        Assert.Equal([1, 2, 3], result.Entries.Select(e => e.Id));
        Assert.False(result.IsFuzzyResult);
        _repoMock.Verify(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SmartSearchAsync_Exact_DoesNotRunLiteralSearch()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetEntriesAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var sut = CreateSut();

        // Act
        await sut.SmartSearchAsync("%Zo", SearchMode.Exact);

        // Assert
        _repoMock.Verify(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.ContainsText != null), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClipboardService_SmartSearchAsync_WithFuzzyMode_ShouldSkipFts5()
    {
        // Arrange
        _repoMock
            .Setup(r => r.GetRecentCandidatesAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "test" }]);
        var sut = CreateSut();

        // Act
        var result = await sut.SmartSearchAsync("test", SearchMode.Fuzzy);

        // Assert
        _repoMock.Verify(r => r.GetEntriesAsync(It.Is<EntryCriteria>(c => c.SearchText != null), It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(result.IsFuzzyResult);
    }

    [Theory]
    [InlineData(2000, 40)]  // bande horizontale, rapport 50:1
    [InlineData(40, 2000)]  // bande verticale, même bug en miroir
    public async Task ClipboardService_AddEntryAsync_WithExtremeAspectRatioImage_ShouldStillGenerateThumbnail(
        int width, int height)
    {
        // Rapport d'aspect > maxDimension (48) : la petite dimension arrondissait à
        // 0 pixel et la génération de vignette échouait silencieusement.
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = CreatePngBytes(width, height),
        };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        Assert.NotNull(entry.ThumbnailData);
        Assert.NotEmpty(entry.ThumbnailData);

        var thumbnail = BitmapFrame.Create(
            new MemoryStream(entry.ThumbnailData), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.True(thumbnail.PixelWidth >= 1);
        Assert.True(thumbnail.PixelHeight >= 1);
    }

    [Fact]
    public async Task ClipboardService_AddEntryAsync_WithImageSmallerThanThumbnailSize_ShouldNotUpscale()
    {
        // Garde-fou sur le relèvement d'échelle : il ne doit s'appliquer qu'aux
        // rapports d'aspect extrêmes, jamais agrandir une petite image.
        // Arrange
        _repoMock
            .Setup(r => r.FindDuplicateIdAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int?)null);
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = CreatePngBytes(20, 20),
        };
        var sut = CreateSut();

        // Act
        await sut.AddEntryAsync(entry);

        // Assert
        Assert.NotNull(entry.ThumbnailData);
        var thumbnail = BitmapFrame.Create(
            new MemoryStream(entry.ThumbnailData), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal(20, thumbnail.PixelWidth);
        Assert.Equal(20, thumbnail.PixelHeight);
    }
}
