using Clypher.Data.Repositories;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Services;
using Clypher.Tests.Helpers;
using Microsoft.Data.Sqlite;

namespace Clypher.Tests.Repositories;

public class ClipboardRepositoryTests : IDisposable
{
    private static readonly string[] ChromeEtNotepad = ["chrome.exe", "notepad.exe"];
    private static readonly string[] NotepadSeul = ["notepad.exe"];
    private static readonly string[] ChromeSeul = ["chrome.exe"];
    private static readonly string[] ChromeEtPhotoshop = ["chrome.exe", "photoshop.exe"];
    private readonly SqliteConnection _connection;
    private readonly ClipboardRepository _sut;

    public ClipboardRepositoryTests()
    {
        _connection = DbTestHelper.CreateInMemoryDatabase();
        _sut = new ClipboardRepository(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    // En place des wrappers de production supprimés faute d'appelant : les tests FTS5, de
    // groupe et de tri qui s'en servaient passent par GetEntriesAsync.
    private Task<IEnumerable<ClipboardEntry>> SearchAsync(string query, CancellationToken ct = default) =>
        _sut.GetEntriesAsync(new EntryCriteria
        {
            SearchText = query,
            SortField = EntrySortField.Date,
            SortDirection = SortDirection.Desc,
        }, ct);

    private Task<IEnumerable<ClipboardEntry>> GetAllAsync(int? groupId = null, CancellationToken ct = default) =>
        _sut.GetEntriesAsync(new EntryCriteria
        {
            GroupId = groupId,
            SortField = EntrySortField.Date,
            SortDirection = SortDirection.Desc,
        }, ct);

    [Fact]
    public async Task ClipboardRepository_AddAsync_WithValidEntry_ShouldPersistEntry()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "hello",
            ContentType = ContentType.Text,
            SourceApp = "notepad",
            CapturedAt = DateTime.Now,
        };

        // Act
        await _sut.AddAsync(entry, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("hello", result.Content);
        Assert.Equal("notepad", result.SourceApp);
        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task ClipboardRepository_GetAllAsync_ShouldReturnEntriesNewestFirst()
    {
        // Arrange
        var older = new ClipboardEntry { Content = "older", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-10) };
        var middle = new ClipboardEntry { Content = "middle", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-5) };
        var newest = new ClipboardEntry { Content = "newest", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(older, CancellationToken.None);
        await _sut.AddAsync(middle, CancellationToken.None);
        await _sut.AddAsync(newest, CancellationToken.None);

        // Act
        var result = (await GetAllAsync(ct: CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("newest", result[0].Preview);
        Assert.Equal("middle", result[1].Preview);
        Assert.Equal("older", result[2].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetAllAsync_ShouldReturnPinnedEntriesFirst()
    {
        // Arrange
        var normal1 = new ClipboardEntry { Content = "normal1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, IsPinned = false };
        var normal2 = new ClipboardEntry { Content = "normal2", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-1), IsPinned = false };
        var pinned = new ClipboardEntry { Content = "pinned", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-20), IsPinned = true };
        await _sut.AddAsync(normal1, CancellationToken.None);
        await _sut.AddAsync(normal2, CancellationToken.None);
        await _sut.AddAsync(pinned, CancellationToken.None);

        // Act
        var result = (await GetAllAsync(ct: CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("pinned", result[0].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_SearchAsync_WithMatchingQuery_ShouldReturnResults()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "connexion base de données SQLite", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var result = (await SearchAsync("SQLite", ct: CancellationToken.None)).ToList();

        // Assert
        Assert.NotEmpty(result);
        Assert.Contains("SQLite", result[0].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_SearchAsync_WithNonMatchingQuery_ShouldReturnEmpty()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "bonjour", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var result = await SearchAsync("xyznotfound", ct: CancellationToken.None);

        // Assert
        Assert.Empty(result);
    }

    [Theory]
    [InlineData("guillemet non fermé\"")]
    [InlineData("%Zo")]
    [InlineData("%")]
    [InlineData("a OR")]
    [InlineData("NOT (")]
    [InlineData("col:value*")]
    public async Task GetEntriesAsync_WithFts5SyntaxInSearchText_DoesNotThrow(string text)
    {
        // Arrange
        await AddEntryAsync("bonjour");

        // Act
        var exception = await Record.ExceptionAsync(() => SearchAsync(text, ct: CancellationToken.None));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task GetEntriesAsync_WithSearchText_MatchesWordPrefixes()
    {
        // Arrange
        var matching = await AddEntryAsync("%Zorbalune=42;x");
        await AddEntryAsync("autre chose");

        // Act
        var result = (await SearchAsync("Zorba", ct: CancellationToken.None)).ToList();

        // Assert
        Assert.Equal(matching, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetEntriesAsync_WithContainsText_MatchesLiteralSubstringIgnoringAsciiCase()
    {
        // Arrange
        var matching = await AddEntryAsync("%Zorbalune=42;x");
        await AddEntryAsync("Zorbalune sans pourcent");
        await AddEntryAsync("100% zinc");

        // Act
        var criteria = new EntryCriteria { ContainsText = "%z" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal(matching, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetEntriesAsync_WithContainsText_TreatsLikeWildcardsLiterally()
    {
        // Arrange
        var matching = await AddEntryAsync("a_b");
        await AddEntryAsync("axb");

        // Act
        var criteria = new EntryCriteria { ContainsText = "a_b" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal(matching, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetEntriesAsync_WithContainsText_ExcludesImages()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { ContainsText = "image" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task ClipboardRepository_SearchAsync_WithEmptyQuery_ShouldReturnAllEntries()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "first", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "second", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var result = await SearchAsync("", ct: CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count());
    }

    [Fact]
    public async Task ClipboardRepository_GetRecentCandidatesAsync_ShouldReturnTextEntries()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "bonjour", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var result = (await _sut.GetRecentCandidatesAsync(200, null, ct: CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("bonjour", result[0].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_HardDeleteAsync_WithExistingId_ShouldRemoveEntry()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "to delete", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        await _sut.HardDeleteAsync(entry.Id, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ClipboardRepository_AddAsync_WithThumbnailData_ShouldPersistAndReturnIt()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ThumbnailData = [1, 2, 3, 4],
        };

        // Act
        await _sut.AddAsync(entry, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, result.ThumbnailData);
    }

    [Fact]
    public async Task ClipboardRepository_AddAsync_WithImageData_ShouldPersistAndReturnIt()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [5, 6, 7, 8],
        };

        // Act
        await _sut.AddAsync(entry, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(new byte[] { 5, 6, 7, 8 }, result.ImageData);
    }

    [Fact]
    public async Task AddAsync_WithHtmlData_ShouldPersistItVerbatim()
    {
        // Arrange : fragment CF_HTML avec en-tête et caractères non ASCII, rangé tel quel.
        var html = "Version:0.9\r\nStartHTML:00000097\r\n<html><body><b>Été 😀</b></body></html>";
        var entry = new ClipboardEntry
        {
            Content = "Été 😀",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = html,
        };

        // Act
        await _sut.AddAsync(entry, CancellationToken.None);
        var result = await _sut.GetHtmlDataAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.Equal(html, result);
    }

    [Fact]
    public async Task AddAsync_WithoutHtmlData_ShouldStoreNull()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "hello", ContentType = ContentType.Text, CapturedAt = DateTime.Now };

        // Act
        await _sut.AddAsync(entry, CancellationToken.None);
        var result = await _sut.GetHtmlDataAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetHtmlDataAsync_WithUnknownId_ShouldReturnNull()
    {
        // Act
        var result = await _sut.GetHtmlDataAsync(999, CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldNotLoadHtmlData()
    {
        // Arrange : html_data n'est relu par aucune lecture d'entrée.
        var entry = new ClipboardEntry
        {
            Content = "hello",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = "<b>hello</b>",
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Null(result.HtmlData);
    }

    [Fact]
    public async Task SetHtmlDataAsync_ShouldReplaceHtmlAndKeepContent()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "hello",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = "<b>hello</b>",
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        await _sut.SetHtmlDataAsync(entry.Id, "<i>hello</i>", CancellationToken.None);
        var html = await _sut.GetHtmlDataAsync(entry.Id, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert : le HTML est remplacé, le texte brut inchangé.
        Assert.Equal("<i>hello</i>", html);
        Assert.NotNull(result);
        Assert.Equal("hello", result.Content);
    }

    [Fact]
    public async Task SetHtmlDataAsync_WithNull_ShouldClearHtml()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "hello",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = "<b>hello</b>",
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        await _sut.SetHtmlDataAsync(entry.Id, null, CancellationToken.None);
        var html = await _sut.GetHtmlDataAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.Null(html);
    }

    [Fact]
    public async Task UpdateContentAsync_ShouldClearHtmlData()
    {
        // Arrange : modifier le texte invalide le HTML, qui ne lui correspondrait plus.
        var entry = new ClipboardEntry
        {
            Content = "avant",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = "<b>avant</b>",
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        await _sut.UpdateContentAsync(entry.Id, "après", CancellationToken.None);
        var html = await _sut.GetHtmlDataAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.Null(html);
    }

    [Fact]
    public async Task ClipboardRepository_UpdateContentAsync_ShouldUpdateOnlyContent()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "before", ContentType = ContentType.Text, CapturedAt = DateTime.Now, IsPinned = true };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        await _sut.UpdateContentAsync(entry.Id, "after", CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("after", result.Content);
        Assert.True(result.IsPinned);
    }

    [Fact]
    public async Task ClipboardRepository_UpdateAsync_ShouldPersistChanges()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = "pin me", ContentType = ContentType.Text, CapturedAt = DateTime.Now, IsPinned = false };
        await _sut.AddAsync(entry, CancellationToken.None);
        entry.IsPinned = true;

        // Act
        await _sut.UpdateAsync(entry, CancellationToken.None);
        var result = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.IsPinned);
    }

    [Fact]
    public async Task ClipboardRepository_GetAllAsync_WithGroupFilter_ShouldReturnOnlyGroupEntries()
    {
        // Arrange
        var groupRepository = new ClipGroupRepository(_connection);
        var group = new ClipGroup { Name = "Travail" };
        await groupRepository.AddAsync(group);

        await _sut.AddAsync(new ClipboardEntry { Content = "in group 1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = group.Id });
        await _sut.AddAsync(new ClipboardEntry { Content = "in group 2", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = group.Id });
        await _sut.AddAsync(new ClipboardEntry { Content = "no group", ContentType = ContentType.Text, CapturedAt = DateTime.Now });

        // Act
        var result = await GetAllAsync(group.Id, CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithContentTypeFilter_ShouldReturnOnlyMatchingType()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "[img1]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "text1", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "[img2]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { ContentType = ContentType.Text };
        var result = await _sut.GetEntriesAsync(criteria, CancellationToken.None);

        // Assert
        var list = result.ToList();
        Assert.Single(list);
        Assert.Equal("text1", list[0].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithCapturedRange_ShouldExcludeEntriesOutside()
    {
        // Arrange — captured_at est écrit en heure locale : les bornes le sont aussi.
        var today = DateTime.Today;
        await _sut.AddAsync(new ClipboardEntry { Content = "hier", ContentType = ContentType.Text, CapturedAt = today.AddDays(-1).AddHours(12) }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "aujourd'hui", ContentType = ContentType.Text, CapturedAt = today.AddHours(10) }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "ce soir", ContentType = ContentType.Text, CapturedAt = today.AddDays(1).AddSeconds(-1) }, CancellationToken.None);

        // Act
        var (from, toExclusive) = PeriodRange.Resolve(EntryPeriodFilter.Today, today);
        var criteria = new EntryCriteria { CapturedFrom = from, CapturedToExclusive = toExclusive };
        var result = await _sut.GetEntriesAsync(criteria, CancellationToken.None);

        // Assert
        var contents = result.Select(e => e.Preview).ToList();
        Assert.Equal(2, contents.Count);
        Assert.DoesNotContain("hier", contents);
        Assert.Contains("aujourd'hui", contents);
        Assert.Contains("ce soir", contents);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByDateDesc_ShouldReturnNewestFirst()
    {
        // Arrange
        var older = new ClipboardEntry { Content = "older", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-10) };
        var middle = new ClipboardEntry { Content = "middle", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-5) };
        var newest = new ClipboardEntry { Content = "newest", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(older, CancellationToken.None);
        await _sut.AddAsync(middle, CancellationToken.None);
        await _sut.AddAsync(newest, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SortField = EntrySortField.Date, SortDirection = SortDirection.Desc };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("newest", result[0].Preview);
        Assert.Equal("middle", result[1].Preview);
        Assert.Equal("older", result[2].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByDateAsc_ShouldReturnOldestFirst()
    {
        // Arrange
        var older = new ClipboardEntry { Content = "older", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-10) };
        var newest = new ClipboardEntry { Content = "newest", ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(older, CancellationToken.None);
        await _sut.AddAsync(newest, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SortField = EntrySortField.Date, SortDirection = SortDirection.Asc };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("older", result[0].Preview);
        Assert.Equal("newest", result[1].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByContentDesc_ShouldReturnReverseAlphabetical()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "alpha", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "zeta", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "beta", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SortField = EntrySortField.Content, SortDirection = SortDirection.Desc };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("zeta", result[0].Preview);
        Assert.Equal("beta", result[1].Preview);
        Assert.Equal("alpha", result[2].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortBySourceAppDesc_ShouldReturnNullSourceLast()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, SourceApp = "app1", CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, SourceApp = null, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "c", ContentType = ContentType.Text, SourceApp = "app2", CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SortField = EntrySortField.SourceApp, SortDirection = SortDirection.Desc };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal("c", result[0].Preview); // app2
        Assert.Equal("a", result[1].Preview); // app1
        Assert.Equal("b", result[2].Preview); // null en dernier
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByContentTypeDesc_ShouldReturnTextBeforeImage()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "[img]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SortField = EntrySortField.ContentType, SortDirection = SortDirection.Desc };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert: "Text" > "Image" alphabétiquement
        Assert.Equal(ContentType.Text, result[0].ContentType);
        Assert.Equal(ContentType.Text, result[1].ContentType);
        Assert.Equal(ContentType.Image, result[2].ContentType);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithContentTypeFilterAndSort_ShouldCombineBoth()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now.AddMinutes(-1) }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "[img]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act: filtrer texte uniquement, trier par date desc
        var criteria = new EntryCriteria
        {
            ContentType = ContentType.Text,
            SortField = EntrySortField.Date,
            SortDirection = SortDirection.Desc
        };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("b", result[0].Preview); // texte le plus récent
        Assert.Equal("a", result[1].Preview);
        Assert.All(result, e => Assert.Equal(ContentType.Text, e.ContentType));
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_ShouldNotLoadImageData()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "[img]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4, 5],
            ThumbnailData = [9, 8, 7]
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var criteria = EntryCriteria.Default;
        var result = await _sut.GetEntriesAsync(criteria, CancellationToken.None);

        // Assert
        var fetched = result.First();
        Assert.NotNull(fetched.ThumbnailData);
        Assert.Equal(new byte[] { 9, 8, 7 }, fetched.ThumbnailData);
        // ImageData ne doit PAS être chargé par GetEntriesAsync
        Assert.Null(fetched.ImageData);
    }

    [Fact]
    public async Task GetEntriesAsync_WithHtmlData_ShouldFlagHasHtmlWithoutLoadingIt()
    {
        // Arrange
        var entry = new ClipboardEntry
        {
            Content = "x",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
            HtmlData = "<b>x</b>"
        };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None);

        // Assert
        var fetched = result.First();
        Assert.True(fetched.HasHtml);
        // html_data ne doit PAS être chargé par GetEntriesAsync
        Assert.Null(fetched.HtmlData);
    }

    [Fact]
    public async Task GetEntriesAsync_WithoutHtmlData_ShouldNotFlagHasHtml()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "texte seul", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None);

        // Assert
        Assert.False(result.First().HasHtml);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithSearchText_ShouldUseFts()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "hello world", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "goodbye moon", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SearchText = "hello" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Contains("hello", result[0].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithSearchTextAndGroupFilter_ShouldCombineBoth()
    {
        // Arrange
        var groupRepository = new ClipGroupRepository(_connection);
        var group = new ClipGroup { Name = "Test" };
        await groupRepository.AddAsync(group);

        await _sut.AddAsync(new ClipboardEntry { Content = "hello in group", ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = group.Id }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "hello no group", ContentType = ContentType.Text, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SearchText = "hello", GroupId = group.Id };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("hello in group", result[0].Preview);
    }

    private async Task<int> AddEntryAsync(string content, int? groupId = null)
    {
        var entry = new ClipboardEntry { Content = content, ContentType = ContentType.Text, CapturedAt = DateTime.Now, GroupId = groupId };
        await _sut.AddAsync(entry, CancellationToken.None);
        return entry.Id;
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithTagNamesAnd_ShouldReturnOnlyEntriesWithAllTags()
    {
        // Arrange
        var tagRepo = new TagRepository(_connection);
        var a = await AddEntryAsync("a");
        var b = await AddEntryAsync("b");
        var c = await AddEntryAsync("c");
        await tagRepo.AddTagToEntryAsync(a, "prod");
        await tagRepo.AddTagToEntryAsync(a, "front");
        await tagRepo.AddTagToEntryAsync(b, "prod");
        await tagRepo.AddTagToEntryAsync(c, "front");

        // Act
        var criteria = new EntryCriteria { TagNames = ["prod", "front"], TagMatchMode = TagMatchMode.And };
        var result = (await _sut.GetEntriesAsync(criteria)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("a", result[0].Preview);
        // LoadTagsAsync remplit bien les tags de l'entrée
        Assert.Equal(["front", "prod"], result[0].Tags.Select(t => t.Name).ToList());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithTagNamesOr_ShouldReturnEntriesWithAnyTag()
    {
        // Arrange
        var tagRepo = new TagRepository(_connection);
        var a = await AddEntryAsync("a");
        var b = await AddEntryAsync("b");
        var c = await AddEntryAsync("c");
        var d = await AddEntryAsync("d"); // aucun tag
        await tagRepo.AddTagToEntryAsync(a, "prod");
        await tagRepo.AddTagToEntryAsync(a, "front");
        await tagRepo.AddTagToEntryAsync(b, "prod");
        await tagRepo.AddTagToEntryAsync(c, "front");

        // Act
        var criteria = new EntryCriteria { TagNames = ["prod", "front"], TagMatchMode = TagMatchMode.Or };
        var result = (await _sut.GetEntriesAsync(criteria)).ToList();

        // Assert
        Assert.Equal(3, result.Count);
        Assert.DoesNotContain(result, e => e.Preview == "d");
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithTagAndGroupFilter_ShouldCombineBoth()
    {
        // Arrange
        var groupRepo = new ClipGroupRepository(_connection);
        var group = new ClipGroup { Name = "G" };
        await groupRepo.AddAsync(group);
        var tagRepo = new TagRepository(_connection);
        var inGroup = await AddEntryAsync("in group", group.Id);
        var outGroup = await AddEntryAsync("out group");
        await tagRepo.AddTagToEntryAsync(inGroup, "prod");
        await tagRepo.AddTagToEntryAsync(outGroup, "prod");

        // Act
        var criteria = new EntryCriteria { TagNames = ["prod"], GroupId = group.Id };
        var result = (await _sut.GetEntriesAsync(criteria)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("in group", result[0].Preview);
    }

    [Fact]
    public async Task GetEntriesAsync_WithRegexPattern_ReturnsOnlyMatchingEntries()
    {
        // Arrange
        var matching = await AddEntryAsync("facture-123");
        await AddEntryAsync("facture-abc");

        // Act
        var criteria = new EntryCriteria { RegexPattern = @"facture-\d+" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal(matching, result[0].Id);
    }

    [Fact]
    public async Task GetEntriesAsync_WithRegexPattern_IgnoresCase()
    {
        // Arrange
        var upper = await AddEntryAsync("FACTURE");
        await AddEntryAsync("divers");

        // Act
        var criteria = new EntryCriteria { RegexPattern = "facture" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal(upper, result[0].Id);
    }

    [Fact]
    public async Task GetEntriesAsync_WithRegexPattern_ExcludesImages()
    {
        // Arrange : le contenu d'une image vaut « [Image] » (App.xaml.cs), que le motif
        // trouverait sans l'exclusion des images.
        await _sut.AddAsync(new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, CapturedAt = DateTime.Now }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { RegexPattern = "image" };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetEntriesAsync_WithRegexPattern_CombinesWithGroupFilter()
    {
        // Arrange
        var groupRepo = new ClipGroupRepository(_connection);
        var wanted = new ClipGroup { Name = "Factures" };
        var other = new ClipGroup { Name = "Archives" };
        await groupRepo.AddAsync(wanted);
        await groupRepo.AddAsync(other);
        var inWanted = await AddEntryAsync("facture-123", wanted.Id);
        await AddEntryAsync("divers", wanted.Id);
        await AddEntryAsync("facture-123", other.Id);

        // Act
        var criteria = new EntryCriteria { RegexPattern = @"facture-\d+", GroupId = wanted.Id };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal(inWanted, result[0].Id);
    }

    [Fact]
    public async Task ClipboardRepository_HardDeleteAsync_ShouldCascadeToEntryTag()
    {
        // Arrange
        var tagRepo = new TagRepository(_connection);
        var id = await AddEntryAsync("x");
        await tagRepo.AddTagToEntryAsync(id, "prod");
        Assert.Single(await tagRepo.GetForEntryAsync(id));

        // Act
        await _sut.HardDeleteAsync(id, CancellationToken.None);

        // Assert : l'association entry_tag est nettoyée par le ON DELETE CASCADE
        Assert.Empty(await tagRepo.GetForEntryAsync(id));
        // le tag lui-même n'est pas supprimé
        Assert.Contains(await tagRepo.GetAllAsync(), t => t.Name == "prod");
    }

    // --- Soft delete / corbeille (migration 0008) ---

    private async Task<int> CreateProtectedGroupAsync(string name = "Coffre")
    {
        var groupRepo = new ClipGroupRepository(_connection);
        var group = new ClipGroup { Name = name, IsDeletable = false };
        await groupRepo.AddAsync(group);
        return group.Id;
    }

    private async Task MarkDeletedAsync(int id, int daysAgo)
    {
        using var cmd = _connection.CreateCommand();
        // 'localtime' pour écrire dans le référentiel de la colonne (heure locale).
        cmd.CommandText = "UPDATE clipboard_entry SET deleted_at = datetime('now', 'localtime', @d) WHERE id = @id";
        cmd.Parameters.AddWithValue("@d", $"-{daysAgo} days");
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task SoftDeleteAsync_SetsDeletedAt()
    {
        // Arrange
        var id = await AddEntryAsync("to soft delete");

        // Act
        await _sut.SoftDeleteAsync(id, CancellationToken.None);

        // Assert : invisible en filtre Active, visible en filtre Deleted.
        var active = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active });
        var deleted = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted });
        Assert.DoesNotContain(active, e => e.Id == id);
        Assert.Contains(deleted, e => e.Id == id);
        Assert.True(deleted.First(e => e.Id == id).IsDeleted);
    }

    [Fact]
    public async Task SoftDeleteAsync_WritesLocalTime()
    {
        // Arrange
        var id = await AddEntryAsync("to soft delete");

        // Act
        await _sut.SoftDeleteAsync(id, CancellationToken.None);

        // Assert : deleted_at en heure locale. Un écart en jours masquerait le décalage
        // de fuseau (même piège que les tests de tri sur COALESCE) : seule une fenêtre
        // courte discrimine un datetime('now') nu, qui serait décalé de la valeur du
        // fuseau (2 h en France l'été) — et ne passerait pas sous la minute.
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.NotNull(fetched!.DeletedAt);
        Assert.True((DateTime.Now - fetched.DeletedAt!.Value).Duration() < TimeSpan.FromMinutes(1),
            $"deleted_at = {fetched.DeletedAt:o}, DateTime.Now = {DateTime.Now:o}");
    }

    [Fact]
    public async Task SoftDeleteAsync_IgnoresEntryInProtectedGroup()
    {
        // Arrange
        var groupId = await CreateProtectedGroupAsync();
        var id = await AddEntryAsync("protected", groupId);

        // Act
        await _sut.SoftDeleteAsync(id, CancellationToken.None);

        // Assert : reste active (deleted_at IS NULL).
        var fetched = await _sut.GetByIdAsync(id);
        Assert.NotNull(fetched);
        Assert.Null(fetched!.DeletedAt);
    }

    [Fact]
    public async Task HardDeleteAsync_IgnoresEntryInProtectedGroup()
    {
        // Arrange
        var groupId = await CreateProtectedGroupAsync();
        var id = await AddEntryAsync("protected", groupId);

        // Act
        await _sut.HardDeleteAsync(id, CancellationToken.None);

        // Assert : l'entrée protégée est toujours là.
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task RestoreAsync_ClearsDeletedAt()
    {
        // Arrange
        var id = await AddEntryAsync("to restore");
        await _sut.SoftDeleteAsync(id, CancellationToken.None);
        Assert.True((await _sut.GetByIdAsync(id))!.IsDeleted);

        // Act
        await _sut.RestoreAsync(id, CancellationToken.None);

        // Assert : de nouveau active.
        var fetched = await _sut.GetByIdAsync(id);
        Assert.NotNull(fetched);
        Assert.Null(fetched!.DeletedAt);
    }

    [Fact]
    public async Task PurgeDeletedAsync_RespectsThreshold()
    {
        // Arrange : deux entrées supprimées, l'une « il y a 10 jours », l'autre « il y a 2 jours ».
        var oldId = await AddEntryAsync("old deleted");
        var recentId = await AddEntryAsync("recent deleted");
        await _sut.SoftDeleteAsync(oldId, CancellationToken.None);
        await _sut.SoftDeleteAsync(recentId, CancellationToken.None);
        await MarkDeletedAsync(oldId, daysAgo: 10);
        await MarkDeletedAsync(recentId, daysAgo: 2);

        // Act : seuil à 5 jours → seule l'entrée « il y a 10 jours » est purgée.
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert
        Assert.Equal(1, purged);
        Assert.Null(await _sut.GetByIdAsync(oldId));
        Assert.NotNull(await _sut.GetByIdAsync(recentId));
    }

    [Fact]
    public async Task PurgeDeletedAsync_RespectsThreshold_KeepsEntriesWithinWindow()
    {
        // Arrange : entrée supprimée « il y a 2 jours ».
        var id = await AddEntryAsync("recent");
        await _sut.SoftDeleteAsync(id, CancellationToken.None);
        await MarkDeletedAsync(id, daysAgo: 2);

        // Act : seuil large (15 jours) → rien n'est purgé.
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 15, CancellationToken.None);

        // Assert
        Assert.Equal(0, purged);
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task PurgeDeletedAsync_ZeroDaysDoesNothing()
    {
        // Arrange
        var id = await AddEntryAsync("deleted");
        await _sut.SoftDeleteAsync(id, CancellationToken.None);

        // Act
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 0, CancellationToken.None);

        // Assert : 0 = purge désactivée, l'entrée est conservée.
        Assert.Equal(0, purged);
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task PurgeDeletedAsync_IgnoresProtectedGroup()
    {
        // Arrange : entrée supprimée « il y a 10 jours » appartenant à un groupe protégé
        // (état théoriquement impossible mais défensif).
        var groupId = await CreateProtectedGroupAsync();
        var id = await AddEntryAsync("protected", groupId);
        await MarkDeletedAsync(id, daysAgo: 10);

        // Act : seuil à 5 jours — l'entrée protégée ne doit pas être purgée.
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert
        Assert.Equal(0, purged);
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task PurgeDeletedAsync_UsesSameTimeReferenceAsDeletedAt()
    {
        // Arrange : deux entrées soft-deletées, deleted_at (heure locale, référentiel de
        // la colonne) calé à ±1 h autour du seuil de 5 jours : 5 j + 1 h (au-delà) et
        // 4 j + 23 h (en deçà). Si le seuil comparait dans un autre référentiel que
        // deleted_at, le décalage de fuseau ferait dévier le verdict de plusieurs heures
        // — exactement le créneau testé. (Sur une machine réglée en UTC, ce test passe
        // quel que soit le correctif : inhérent, il ne discrimine que fuseau non nul.)
        var olderId = await AddEntryAsync("deleted 5 days + 1 hour ago");
        var newerId = await AddEntryAsync("deleted 4 days + 23 hours ago");
        await _sut.SoftDeleteAsync(olderId, CancellationToken.None);
        await _sut.SoftDeleteAsync(newerId, CancellationToken.None);
        using (var cmd = _connection.CreateCommand())
        {
            cmd.CommandText = "UPDATE clipboard_entry SET deleted_at = datetime('now', 'localtime', @d1, @d2) WHERE id = @id";
            cmd.Parameters.AddWithValue("@d1", "-5 days");
            cmd.Parameters.AddWithValue("@d2", "-1 hours");
            cmd.Parameters.AddWithValue("@id", olderId);
            await cmd.ExecuteNonQueryAsync();
        }
        using (var cmd = _connection.CreateCommand())
        {
            cmd.CommandText = "UPDATE clipboard_entry SET deleted_at = datetime('now', 'localtime', @d1, @d2) WHERE id = @id";
            cmd.Parameters.AddWithValue("@d1", "-4 days");
            cmd.Parameters.AddWithValue("@d2", "-23 hours");
            cmd.Parameters.AddWithValue("@id", newerId);
            await cmd.ExecuteNonQueryAsync();
        }

        // Act : seuil à 5 jours → seule l'entrée à 5 j + 1 h est purgée.
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert : exactement la première, pas l'autre.
        Assert.Equal(1, purged);
        Assert.Null(await _sut.GetByIdAsync(olderId, CancellationToken.None));
        Assert.NotNull(await _sut.GetByIdAsync(newerId, CancellationToken.None));
    }

    [Fact]
    public async Task Migrations_AppliedThroughDeletedAtLocaltime()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 10
        // (alignement de deleted_at sur l'heure locale) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 10";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_AppliedThroughListIndexes()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 13
        // (index d'ouverture de la palette) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 13";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_CreateListIndexes()
    {
        // Les deux index mesurés sur une base volumineuse doivent
        // exister après migration : source_app (GetDistinctSourceAppsAsync) et le
        // tri par défaut de GetEntriesAsync.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('ix_clipboard_entry_source_app', 'ix_clipboard_entry_sort')";
        Assert.Equal(2L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_AppliedThroughPreviewColumn()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 14
        // (colonne preview rangée avant content) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 14";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task AddAsync_WritesPreview()
    {
        // Arrange
        await AddEntryAsync(new string('c', 1000));

        // Act + Assert : preview porte les 300 premiers caractères du contenu.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT preview FROM clipboard_entry";
        var preview = Convert.ToString(await cmd.ExecuteScalarAsync());
        Assert.NotNull(preview);
        Assert.Equal(300, preview.Length);
        Assert.Equal(new string('c', 300), preview);
    }

    [Fact]
    public async Task UpdateAsync_RewritesPreview()
    {
        // Arrange
        var entry = new ClipboardEntry { Content = new string('c', 1000), ContentType = ContentType.Text, CapturedAt = DateTime.Now };
        await _sut.AddAsync(entry, CancellationToken.None);

        // Act : le contenu change, l'aperçu doit suivre.
        entry.Content = "nouveau contenu court";
        await _sut.UpdateAsync(entry, CancellationToken.None);

        // Assert
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT preview FROM clipboard_entry WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", entry.Id);
        Assert.Equal("nouveau contenu court", Convert.ToString(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task UpdateContentAsync_RewritesPreview()
    {
        // Arrange
        var id = await AddEntryAsync(new string('c', 1000));

        // Act
        await _sut.UpdateContentAsync(id, "contenu remplacé", CancellationToken.None);

        // Assert
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT preview FROM clipboard_entry WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        Assert.Equal("contenu remplacé", Convert.ToString(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task GetEntriesAsync_ReturnsPreviewWithoutContent()
    {
        // Arrange
        await AddEntryAsync(new string('d', 1000));

        // Act
        var result = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active })).ToList();

        // Assert : la liste porte l'aperçu, pas le texte intégral.
        var entry = Assert.Single(result);
        Assert.Equal(300, entry.Preview.Length);
        Assert.False(entry.IsContentLoaded);
    }

    [Fact]
    public async Task GetRecentCandidatesAsync_ReturnsPreviewWithoutContent()
    {
        // Arrange
        await AddEntryAsync(new string('d', 1000));

        // Act
        var result = (await _sut.GetRecentCandidatesAsync(10)).ToList();

        // Assert : candidats de la recherche floue — aperçu, sans texte ni image.
        var entry = Assert.Single(result);
        Assert.Equal(300, entry.Preview.Length);
        Assert.False(entry.IsContentLoaded);
        Assert.Null(entry.ImageData);
    }

    [Fact]
    public async Task GetRecentCandidatesAsync_WithHtmlData_ShouldFlagHasHtml()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "x", ContentType = ContentType.Text, CapturedAt = DateTime.Now, HtmlData = "<b>x</b>" }, CancellationToken.None);

        // Act
        var result = (await _sut.GetRecentCandidatesAsync(10)).ToList();

        // Assert
        Assert.Single(result);
        Assert.True(result[0].HasHtml);
    }

    [Fact]
    public async Task LoadContentAsync_LoadsFullContentOfListEntries()
    {
        // Arrange
        var longContent = new string('f', 1000);
        await AddEntryAsync(longContent);
        var entry = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active })).Single();

        // Act
        await _sut.LoadContentAsync([entry]);

        // Assert : le texte intégral est chargé, l'aperçu inchangé.
        Assert.True(entry.IsContentLoaded);
        Assert.Equal(longContent, entry.Content);
        Assert.Equal(300, entry.Preview.Length);
    }

    [Fact]
    public async Task LoadContentAsync_KeepsAlreadyLoadedContent()
    {
        // Arrange : entrée de liste dont le contenu en mémoire a été remplacé.
        await AddEntryAsync(new string('g', 1000));
        var entry = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active })).Single();
        entry.Content = "contenu en mémoire";

        // Act : LoadContentAsync ne touche que les entrées non chargées.
        await _sut.LoadContentAsync([entry]);

        // Assert
        Assert.Equal("contenu en mémoire", entry.Content);
    }

    [Fact]
    public async Task Migrations_AppliedThroughCandidatesIndex()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 15
        // (index des candidats de la recherche floue) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 15";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_AppliedThroughHtmlData()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 17
        // (colonne html_data du format riche) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 17";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_AppliedThroughSharedGroupsTags()
    {
        // La base de test est créée par RunMigrations depuis zéro : la migration 18
        // (partage des groupes et des tags) doit y être enregistrée.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM schema_version WHERE version = 18";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migrations_CreateCandidatesIndex()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_clipboard_entry_captured'";
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task GetEntriesAsync_ActiveFilter_ExcludesDeleted()
    {
        // Arrange
        var id = await AddEntryAsync("active");
        var toDelete = await AddEntryAsync("to delete");
        await _sut.SoftDeleteAsync(toDelete, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active });

        // Assert
        var list = result.ToList();
        Assert.Contains(list, e => e.Id == id);
        Assert.DoesNotContain(list, e => e.Id == toDelete);
    }

    [Fact]
    public async Task GetEntriesAsync_DeletedFilter_ExcludesActive()
    {
        // Arrange
        await AddEntryAsync("active");
        var toDelete = await AddEntryAsync("deleted");
        await _sut.SoftDeleteAsync(toDelete, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted });

        // Assert
        var list = result.ToList();
        Assert.Single(list);
        Assert.Equal(toDelete, list[0].Id);
    }

    [Fact]
    public async Task GetEntriesAsync_AllFilter_IncludesBoth()
    {
        // Arrange
        var activeId = await AddEntryAsync("active");
        var deletedId = await AddEntryAsync("deleted");
        await _sut.SoftDeleteAsync(deletedId, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.All });

        // Assert
        var ids = result.Select(e => e.Id).ToList();
        Assert.Contains(activeId, ids);
        Assert.Contains(deletedId, ids);
    }

    [Fact]
    public async Task TrimAsync_SoftDeletesOldest_SkipsPinnedAndProtected()
    {
        // Arrange : 4 entrées actives candidates au trim, plus une épinglée et une
        // protégée (immunisées). Limite MaxHistorySize à 2 → seules les 2 entrées
        // les plus anciennes non épinglées/non protégées basculent en soft delete.
        var groupId = await CreateProtectedGroupAsync();

        // Épinglée : insérée puis marquée épinglée.
        var pinned = new ClipboardEntry { Content = "pinned", ContentType = ContentType.Text, CapturedAt = DateTime.Now, IsPinned = true };
        await _sut.AddAsync(pinned, CancellationToken.None);
        // Protégée (groupe is_deletable = 0).
        await AddEntryAsync("protected", groupId);
        // 4 entrées candidates, par ordre chronologique croissant.
        await AddEntryAsync("cand1");
        await AddEntryAsync("cand2");
        await AddEntryAsync("cand3");
        await AddEntryAsync("cand4");

        // Act : on garde les 2 plus récentes parmi les candidats (cand3, cand4).
        await _sut.TrimAsync(maxSize: 2, CancellationToken.None);

        // Assert : cand1 et cand2 soft-deletées ; épinglée et protégée intactes.
        var active = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active }))
            .Select(e => e.Preview).ToList();
        Assert.Contains("cand3", active);
        Assert.Contains("cand4", active);
        Assert.Contains("pinned", active);
        Assert.Contains("protected", active);
        Assert.DoesNotContain("cand1", active);
        Assert.DoesNotContain("cand2", active);

        var deleted = await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted });
        Assert.Equal(2, deleted.Count());
    }

    [Fact]
    public async Task TrimAsync_WritesLocalTime()
    {
        // Arrange : deux entrées, limite à 1 → la plus ancienne bascule en soft delete.
        var olderId = await AddEntryAsync("older");
        await AddEntryAsync("newer");

        // Act
        await _sut.TrimAsync(maxSize: 1, CancellationToken.None);

        // Assert : deleted_at en heure locale (cf. SoftDeleteAsync_WritesLocalTime
        // pour le choix de la fenêtre d'une minute).
        var fetched = await _sut.GetByIdAsync(olderId, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.NotNull(fetched!.DeletedAt);
        Assert.True((DateTime.Now - fetched.DeletedAt!.Value).Duration() < TimeSpan.FromMinutes(1),
            $"deleted_at = {fetched.DeletedAt:o}, DateTime.Now = {DateTime.Now:o}");
    }

    [Fact]
    public async Task ClipboardRepository_GetDistinctSourceAppsAsync_ShouldReturnDistinctSortedValues()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "chrome.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "c", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);

        // Act
        var result = await _sut.GetDistinctSourceAppsAsync();

        // Assert : valeurs distinctes, triées alphabétiquement (NOCASE).
        Assert.Equal(ChromeEtNotepad, result);
    }

    [Fact]
    public async Task ClipboardRepository_GetDistinctSourceAppsAsync_ShouldIgnoreNullAndEmptySourceApp()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "b", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = null }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "c", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "" }, CancellationToken.None);

        // Act
        var result = await _sut.GetDistinctSourceAppsAsync();

        // Assert
        Assert.Equal(NotepadSeul, result);
    }

    [Fact]
    public async Task ClipboardRepository_GetDistinctSourceAppsAsync_ShouldIncludeAppsFromSoftDeletedEntries()
    {
        // Arrange : une app présente uniquement sur une entrée supprimée logiquement.
        await _sut.AddAsync(new ClipboardEntry { Content = "a", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "chrome.exe" }, CancellationToken.None);
        var deletedId = await AddEntryWithAppAsync("deleted", "photoshop.exe");
        await _sut.SoftDeleteAsync(deletedId, CancellationToken.None);

        // Act
        var result = await _sut.GetDistinctSourceAppsAsync();

        // Assert : la liste ne filtre pas deleted_at (choix assumé).
        Assert.Equal(ChromeEtPhotoshop, result);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithSourceAppFilter_ShouldReturnOnlyMatchingApp()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "np1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "ch1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "chrome.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "np2", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(new EntryCriteria { SourceApp = "notepad.exe" }, CancellationToken.None);

        // Assert
        var list = result.ToList();
        Assert.Equal(2, list.Count);
        Assert.All(list, e => Assert.Equal("notepad.exe", e.SourceApp));
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithNullSourceApp_ShouldNotFilter()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "np1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "ch1", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "chrome.exe" }, CancellationToken.None);

        // Act
        var result = await _sut.GetEntriesAsync(new EntryCriteria { SourceApp = null }, CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_WithSourceAppAndContentTypeFilter_ShouldCombineBoth()
    {
        // Arrange
        await _sut.AddAsync(new ClipboardEntry { Content = "np-text", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "[np-img]", ContentType = ContentType.Image, CapturedAt = DateTime.Now, SourceApp = "notepad.exe" }, CancellationToken.None);
        await _sut.AddAsync(new ClipboardEntry { Content = "ch-text", ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = "chrome.exe" }, CancellationToken.None);

        // Act
        var criteria = new EntryCriteria { SourceApp = "notepad.exe", ContentType = ContentType.Text };
        var result = await _sut.GetEntriesAsync(criteria, CancellationToken.None);

        // Assert : les deux filtres cohabitent dans la même requête.
        var list = result.ToList();
        Assert.Single(list);
        Assert.Equal("np-text", list[0].Preview);
    }

    private async Task<int> AddEntryWithAppAsync(string content, string sourceApp)
    {
        var entry = new ClipboardEntry { Content = content, ContentType = ContentType.Text, CapturedAt = DateTime.Now, SourceApp = sourceApp };
        await _sut.AddAsync(entry, CancellationToken.None);
        return entry.Id;
    }

    // --- Compteurs d'usage (migration 0009) ---

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithSingleId_ShouldIncrementCountAndSetLastPastedAt()
    {
        // Arrange
        var id = await AddEntryAsync("single");

        // Act
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(1, fetched!.PasteCount);
        Assert.NotNull(fetched.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_CalledTwiceOnSameId_ShouldIncrementToTwo()
    {
        // Arrange
        var id = await AddEntryAsync("twice");

        // Act
        await _sut.MarkPastedAsync([id], CancellationToken.None);
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(2, fetched!.PasteCount);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithMultipleIds_ShouldIncrementAllAndLeaveWitnessUntouched()
    {
        // Arrange
        var id1 = await AddEntryAsync("un");
        var id2 = await AddEntryAsync("deux");
        var id3 = await AddEntryAsync("trois");
        var witnessId = await AddEntryAsync("temoin");

        // Act
        await _sut.MarkPastedAsync([id1, id2, id3], CancellationToken.None);

        // Assert
        var marked = (await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None))
            .Where(e => e.Id != witnessId).ToList();
        Assert.Equal(3, marked.Count);
        Assert.All(marked, e =>
        {
            Assert.Equal(1, e.PasteCount);
            Assert.NotNull(e.LastPastedAt);
        });

        var witness = await _sut.GetByIdAsync(witnessId, CancellationToken.None);
        Assert.NotNull(witness);
        Assert.Equal(0, witness!.PasteCount);
        Assert.Null(witness.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithDuplicateIdsInList_ShouldCountOnce()
    {
        // Arrange
        var id = await AddEntryAsync("dup");

        // Act
        await _sut.MarkPastedAsync([id, id, id], CancellationToken.None);

        // Assert : dédoublonnage — un collage = +1, pas +3.
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(1, fetched!.PasteCount);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithEmptyList_ShouldDoNothing()
    {
        // Arrange
        var id = await AddEntryAsync("untouched");

        // Act : liste vide = no-op sans requête, aucune exception.
        await _sut.MarkPastedAsync([], CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(0, fetched!.PasteCount);
        Assert.Null(fetched.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithUnknownId_ShouldDoNothing()
    {
        // Arrange
        var id = await AddEntryAsync("real");

        // Act : id inexistant ignoré silencieusement.
        await _sut.MarkPastedAsync([id + 1000], CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(0, fetched!.PasteCount);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_WithProtectedGroupEntry_ShouldIncrementAnyway()
    {
        // Arrange : la protection is_deletable = 0 porte sur la suppression,
        // pas sur les statistiques d'usage.
        var groupId = await CreateProtectedGroupAsync();
        var id = await AddEntryAsync("protected", groupId);

        // Act
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal(1, fetched!.PasteCount);
        Assert.NotNull(fetched.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_AfterMarkPasted_ShouldMapUsageCounters()
    {
        // Arrange : GetEntriesAsync passe par MapRowWithoutImageData (sans image_data).
        var id = await AddEntryAsync("mapped");
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Act
        var result = (await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None)).ToList();

        // Assert
        var fetched = result.Single(e => e.Id == id);
        Assert.Equal(1, fetched.PasteCount);
        Assert.NotNull(fetched.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_GetByIdAsync_AfterMarkPasted_ShouldMapUsageCounters()
    {
        // Arrange : GetByIdAsync (MapRow) et GetEntriesAsync (MapRowWithoutImageData) —
        // garde-fou sur le rang des ordinaux (paste_count, last_pasted_at) dans les
        // deux mappers, pas sur la requête.
        var id = await AddEntryAsync("ordinal");
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Act
        var byId = await _sut.GetByIdAsync(id, CancellationToken.None);
        var viaEntries = (await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None))
            .Single(e => e.Id == id);

        // Assert
        Assert.NotNull(byId);
        Assert.Equal(1, byId!.PasteCount);
        Assert.NotNull(byId.LastPastedAt);
        Assert.Equal(1, viaEntries.PasteCount);
        Assert.NotNull(viaEntries.LastPastedAt);
    }

    [Fact]
    public async Task ClipboardRepository_UpdateContentAsync_OnContentChange_ShouldReindexFts()
    {
        // Arrange : non-régession FTS — le trigger restreint à AFTER UPDATE OF content
        // doit toujours réindexer quand le contenu change.
        var id = await AddEntryAsync("contenu initial fable");

        // Act
        await _sut.UpdateContentAsync(id, "nouveau contenu zodiac", CancellationToken.None);

        // Assert : la recherche retrouve le nouveau contenu, plus l'ancien.
        Assert.Single(await SearchAsync("zodiac", ct: CancellationToken.None));
        Assert.Empty(await SearchAsync("fable", ct: CancellationToken.None));
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_AfterIncrement_ShouldKeepFtsIndexConsistent()
    {
        // Arrange : non-régession FTS — l'UPDATE de compteurs ne touche pas content,
        // il ne doit plus déclencher la réindexation mais l'index reste exact.
        var id = await AddEntryAsync("lettre cruciale");

        // Act
        await _sut.MarkPastedAsync([id], CancellationToken.None);

        // Assert : l'entrée reste trouvable via FTS.
        var results = (await SearchAsync("cruciale", ct: CancellationToken.None)).ToList();
        Assert.Single(results);
        Assert.Equal(id, results[0].Id);
    }

    // --- Tris « Fréquence » / « Dernier usage » ---

    private async Task<int> AddEntryCapturedAtAsync(string content, DateTime capturedAt)
    {
        var entry = new ClipboardEntry { Content = content, ContentType = ContentType.Text, CapturedAt = capturedAt };
        await _sut.AddAsync(entry, CancellationToken.None);
        return entry.Id;
    }

    private async Task MarkPastedTimesAsync(int id, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await _sut.MarkPastedAsync([id], CancellationToken.None);
        }
    }

    private async Task<List<ClipboardEntry>> SortByAsync(EntrySortField field, SortDirection direction)
    {
        var criteria = new EntryCriteria { SortField = field, SortDirection = direction };
        return (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByPasteCountDesc_ShouldReturnMostPastedFirst()
    {
        // Arrange : entrées à 3, 1 et 0 collages.
        var three = await AddEntryAsync("trois");
        var one = await AddEntryAsync("un");
        var zero = await AddEntryAsync("zero");
        await MarkPastedTimesAsync(three, 3);
        await MarkPastedTimesAsync(one, 1);

        // Act
        var result = await SortByAsync(EntrySortField.PasteCount, SortDirection.Desc);

        // Assert : ordre 3, 1, 0.
        Assert.Equal(["trois", "un", "zero"], result.Select(e => e.Preview).ToList());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByPasteCountAsc_ShouldReturnLeastPastedFirst()
    {
        // Arrange
        var three = await AddEntryAsync("trois");
        var one = await AddEntryAsync("un");
        var zero = await AddEntryAsync("zero");
        await MarkPastedTimesAsync(three, 3);
        await MarkPastedTimesAsync(one, 1);

        // Act
        var result = await SortByAsync(EntrySortField.PasteCount, SortDirection.Asc);

        // Assert : ordre inverse 0, 1, 3.
        Assert.Equal(["zero", "un", "trois"], result.Select(e => e.Preview).ToList());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByPasteCountTie_ShouldBreakByCapturedAtDescInBothDirections()
    {
        // Arrange : égalité de paste_count, dates de capture différentes.
        var oldId = await AddEntryCapturedAtAsync("vieille", DateTime.Now.AddMinutes(-10));
        var recentId = await AddEntryCapturedAtAsync("recente", DateTime.Now.AddMinutes(-5));
        await MarkPastedTimesAsync(oldId, 1);
        await MarkPastedTimesAsync(recentId, 1);

        // Act : le départage capturé_at DESC est en dur — il ne suit pas sortDirection.
        var desc = await SortByAsync(EntrySortField.PasteCount, SortDirection.Desc);
        var asc = await SortByAsync(EntrySortField.PasteCount, SortDirection.Asc);

        // Assert : la plus récente d'abord dans les deux directions.
        Assert.Equal("recente", desc[0].Preview);
        Assert.Equal("vieille", desc[1].Preview);
        Assert.Equal("recente", asc[0].Preview);
        Assert.Equal("vieille", asc[1].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByLastPastedAtDesc_OldButRecentlyPastedShouldOutrankRecentNeverPasted()
    {
        // Arrange : écarts de quelques minutes/heures, volontairement resserrés pour être
        // sensibles à un décalage de fuseau — un last_pasted_at écrit en
        // UTC ferait échouer ce test sur une machine décalée de l'UTC.
        var pastedId = await AddEntryCapturedAtAsync("ancienne collee", DateTime.Now.AddHours(-2));
        await AddEntryCapturedAtAsync("recente jamais collee", DateTime.Now.AddMinutes(-10));
        await MarkPastedTimesAsync(pastedId, 1);

        // Act
        var result = await SortByAsync(EntrySortField.LastPastedAt, SortDirection.Desc);

        // Assert : le COALESCE(last_pasted_at, captured_at) fait passer la entrée
        // ancienne mais collée récemment devant la entrée récente jamais collée.
        Assert.Equal("ancienne collee", result[0].Preview);
        Assert.Equal("recente jamais collee", result[1].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByLastPastedAtDesc_BothNeverPasted_ShouldFallBackToCapturedAt()
    {
        // Arrange : symétrie du test précédent, aucune des deux entrées jamais collée →
        // le COALESCE retombe intégralement sur captured_at.
        await AddEntryCapturedAtAsync("recente", DateTime.Now.AddMinutes(-10));
        await AddEntryCapturedAtAsync("ancienne", DateTime.Now.AddHours(-2));

        // Act
        var result = await SortByAsync(EntrySortField.LastPastedAt, SortDirection.Desc);

        // Assert
        Assert.Equal("recente", result[0].Preview);
        Assert.Equal("ancienne", result[1].Preview);
    }

    [Fact]
    public async Task ClipboardRepository_MarkPastedAsync_ShouldWriteLastPastedAtInLocalTime()
    {
        // Arrange
        var id = await AddEntryAsync("collee maintenant");

        // Act
        await MarkPastedTimesAsync(id, 1);
        var fetched = await _sut.GetByIdAsync(id, CancellationToken.None);

        // Assert : indépendant du fuseau de la machine — last_pasted_at doit être en heure
        // locale comme captured_at (DateTime.Now), pas en UTC.
        Assert.NotNull(fetched);
        var delta = (DateTime.Now - fetched!.LastPastedAt!.Value).Duration();
        Assert.True(delta < TimeSpan.FromMinutes(1),
            $"last_pasted_at doit être en heure locale comme captured_at (écart mesuré : {delta}).");
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByLastPastedAtDesc_NeverPastedOnly_ShouldMatchDateDescOrder()
    {
        // Arrange : aucune entrée jamais collée → le COALESCE retombe intégralement
        // sur captured_at.
        await AddEntryCapturedAtAsync("vieille", DateTime.Now.AddMinutes(-10));
        await AddEntryCapturedAtAsync("moyenne", DateTime.Now.AddMinutes(-5));
        await AddEntryCapturedAtAsync("recente", DateTime.Now);

        // Act
        var byLastPasted = await SortByAsync(EntrySortField.LastPastedAt, SortDirection.Desc);
        var byDate = await SortByAsync(EntrySortField.Date, SortDirection.Desc);

        // Assert : ordre identique au tri par date.
        Assert.Equal(byDate.Select(e => e.Preview), byLastPasted.Select(e => e.Preview));
        Assert.Equal(["recente", "moyenne", "vieille"], byLastPasted.Select(e => e.Preview).ToList());
    }

    [Fact]
    public async Task ClipboardRepository_GetEntriesAsync_SortByPasteCountDesc_PinnedEntryShouldStayFirst()
    {
        // Arrange : non-régession épinglés — is_pinned DESC reste le préfixe systématique.
        var pinned = new ClipboardEntry { Content = "epinglee", ContentType = ContentType.Text, CapturedAt = DateTime.Now, IsPinned = true };
        await _sut.AddAsync(pinned, CancellationToken.None);
        var unpinnedId = await AddEntryAsync("tres collee");
        await MarkPastedTimesAsync(unpinnedId, 5);

        // Act
        var result = await SortByAsync(EntrySortField.PasteCount, SortDirection.Desc);

        // Assert : l'épinglée à paste_count = 0 reste devant la non-épinglée à 5.
        Assert.Equal("epinglee", result[0].Preview);
        Assert.Equal("tres collee", result[1].Preview);
    }

    // --- Dédup dans le workspace de l'entrée (comportement Ditto) ---

    [Fact]
    public async Task FindDuplicateIdAsync_IdenticalTextDeeperInHistory_ShouldReturnId()
    {
        // Arrange : « aaa » n'est PAS la dernière entrée — l'ancienne dédup
        // (limitée à la dernière entrée capturée) laissait passer ce cas.
        var aaaId = await AddEntryCapturedAtAsync("aaa", DateTime.Now.AddMinutes(-10));
        await AddEntryCapturedAtAsync("bbb", DateTime.Now);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text };

        // Act
        var duplicateId = await _sut.FindDuplicateIdAsync(query, CancellationToken.None);

        // Assert
        Assert.Equal(aaaId, duplicateId);
    }

    [Fact]
    public async Task FindDuplicateIdAsync_TextDifferingOnlyByCase_ShouldReturnNull()
    {
        // Arrange : collation BINARY de la colonne content (égalité binaire demandée).
        await AddEntryCapturedAtAsync("aaa", DateTime.Now);
        var query = new ClipboardEntry { Content = "AAA", ContentType = ContentType.Text };

        // Act & Assert
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_MultipleMatches_ShouldReturnMostRecentId()
    {
        // Arrange : deux « aaa », l'id le plus récent doit gagner.
        var oldId = await AddEntryCapturedAtAsync("aaa", DateTime.Now.AddMinutes(-10));
        var recentId = await AddEntryCapturedAtAsync("aaa", DateTime.Now);
        Assert.True(recentId > oldId);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text };

        // Act & Assert
        Assert.Equal(recentId, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_ImageIdenticalBytes_ShouldReturnId()
    {
        // Arrange : les images partagent toutes content == « [Image] », l'égalité
        // se joue sur les octets de image_data (copie distincte en mémoire pour
        // prouver la comparaison par valeur, pas par référence).
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
        };
        await _sut.AddAsync(entry, CancellationToken.None);
        var query = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = new byte[] { 1, 2, 3, 4 },
        };

        // Act & Assert
        Assert.Equal(entry.Id, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_ImageSameLengthDifferentByte_ShouldReturnNull()
    {
        // Arrange : même longueur, un octet qui diffère.
        await _sut.AddAsync(new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
        }, CancellationToken.None);
        var query = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = [1, 2, 3, 5],
        };

        // Act & Assert
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_ImageDifferentLength_ShouldReturnNull()
    {
        // Arrange : le filtre length(image_data) court-circuite la comparaison des BLOB.
        await _sut.AddAsync(new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
        }, CancellationToken.None);
        var query = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = [1, 2, 3, 4, 5],
        };

        // Act & Assert
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_ImageWithoutImageData_ShouldReturnNull()
    {
        // Arrange : jamais de dédup sans données (null ou tableau vide).
        await _sut.AddAsync(new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
        }, CancellationToken.None);

        // Act & Assert
        var nullQuery = new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, ImageData = null };
        Assert.Null(await _sut.FindDuplicateIdAsync(nullQuery, CancellationToken.None));
        var emptyQuery = new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, ImageData = [] };
        Assert.Null(await _sut.FindDuplicateIdAsync(emptyQuery, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_SameBytesButDifferentContentType_ShouldReturnNull()
    {
        // Arrange : pas de dédup croisée texte ↔ image, le filtre content_type tranche.
        await _sut.AddAsync(new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now,
        }, CancellationToken.None);
        var query = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = [1, 2, 3, 4],
        };

        // Act & Assert
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_EntryOnlyInTrash_ShouldReturnNull()
    {
        // Arrange : l'unique « aaa » est en corbeille (deleted_at NOT NULL).
        var id = await AddEntryCapturedAtAsync("aaa", DateTime.Now);
        await _sut.SoftDeleteAsync(id, CancellationToken.None);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text };

        // Act & Assert : pas de résurrection — AddEntryAsync insérera une nouvelle
        // entrée au lieu de re-timer la supprimée.
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_PinnedAndGroupedDuplicate_ShouldStillMatch()
    {
        // Ditto : épinglage et groupe ne bloquent pas la dédup ; l'entrée remonte
        // en conservant ses marques (aucun filtre is_pinned / group_id).
        var groupId = await CreateProtectedGroupAsync();
        var pinned = new ClipboardEntry
        {
            Content = "aaa",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now.AddMinutes(-5),
            IsPinned = true,
            GroupId = groupId,
        };
        await _sut.AddAsync(pinned, CancellationToken.None);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text };

        // Act & Assert
        Assert.Equal(pinned.Id, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task TouchCapturedAtAsync_ShouldBringEntryBackToTop()
    {
        // Arrange : « aaa » capturée bien avant « bbb ».
        var aaaId = await AddEntryCapturedAtAsync("aaa", DateTime.Now.AddMinutes(-10));
        await AddEntryCapturedAtAsync("bbb", DateTime.Now);

        // Act
        await _sut.TouchCapturedAtAsync(aaaId, CancellationToken.None);

        // Assert : « aaa » est repassée en tête (lecture QuickSearch : date desc), avec
        // une captured_at fraîche en heure locale (même référentiel que AddAsync).
        var history = (await _sut.GetEntriesAsync(EntryCriteria.Default, CancellationToken.None)).ToList();
        Assert.Equal(2, history.Count);
        Assert.Equal(aaaId, history[0].Id);
        Assert.True((DateTime.Now - history[0].CapturedAt).Duration() < TimeSpan.FromMinutes(1),
            $"captured_at = {history[0].CapturedAt:o}, DateTime.Now = {DateTime.Now:o}");
    }

    [Fact]
    public async Task TouchCapturedAtAsync_ShouldOnlyAlterCapturedAt()
    {
        // Arrange : le touch est un simple re-timing — contenu, épinglage, groupe
        // et compteurs d'usage intacts.
        var groupId = await CreateProtectedGroupAsync();
        var entry = new ClipboardEntry
        {
            Content = "epinglee",
            ContentType = ContentType.Text,
            CapturedAt = DateTime.Now.AddMinutes(-5),
            IsPinned = true,
            GroupId = groupId,
        };
        await _sut.AddAsync(entry, CancellationToken.None);
        await _sut.MarkPastedAsync([entry.Id], CancellationToken.None);

        // Act
        await _sut.TouchCapturedAtAsync(entry.Id, CancellationToken.None);

        // Assert
        var fetched = await _sut.GetByIdAsync(entry.Id, CancellationToken.None);
        Assert.NotNull(fetched);
        Assert.Equal("epinglee", fetched!.Content);
        Assert.True(fetched.IsPinned);
        Assert.Equal(groupId, fetched.GroupId);
        Assert.Equal(1, fetched.PasteCount);
    }

    [Fact]
    public async Task GetActiveEntriesForExportAsync_DepasseLePlafondDe500EtExclutLaCorbeille()
    {
        // Arrange : 502 entrées, la plus récente passée à la corbeille.
        var heure = new DateTime(2026, 1, 1, 8, 0, 0);
        var plusRecente = new ClipboardEntry
        {
            Content = "e501",
            ContentType = ContentType.Text,
            CapturedAt = heure.AddMinutes(501),
        };
        for (var i = 0; i <= 501; i++)
        {
            var entry = i == 501
                ? plusRecente
                : new ClipboardEntry { Content = $"e{i}", ContentType = ContentType.Text, CapturedAt = heure.AddMinutes(i) };
            await _sut.AddAsync(entry, CancellationToken.None);
        }
        await _sut.SoftDeleteAsync(plusRecente.Id, CancellationToken.None);

        // Act : la lecture d'export n'a pas de plafond (502 - 1 supprimée = 501),
        // là où GetEntriesAsync tronque à 500.
        var export = (await _sut.GetActiveEntriesForExportAsync(CancellationToken.None)).ToList();
        var liste = (await GetAllAsync(ct: CancellationToken.None)).ToList();

        // Assert
        Assert.Equal(501, export.Count);
        Assert.Equal(500, liste.Count);
        // Du plus récent au plus ancien, chronologie stricte (épinglage ignoré).
        Assert.Equal("e500", export[0].Content);
        Assert.Equal("e0", export[^1].Content);
    }

    [Fact]
    public async Task GetActiveEntriesForExportAsync_LoadsTags()
    {
        // Arrange : une entrée étiquetée, une autre sans.
        var tagRepo = new TagRepository(_connection);
        var avecTag = await AddEntryAsync("avec tag");
        await AddEntryAsync("sans tag");
        await tagRepo.AddTagToEntryAsync(avecTag, "prod");

        // Act
        var export = (await _sut.GetActiveEntriesForExportAsync(CancellationToken.None)).ToList();

        // Assert
        var premiere = export.Single(e => e.Content == "avec tag");
        var seconde = export.Single(e => e.Content == "sans tag");
        Assert.Equal(["prod"], premiere.Tags.Select(t => t.Name).ToList());
        Assert.Empty(seconde.Tags);
    }

    [Fact]
    public async Task GetActiveEntriesForExportAsync_ReadsWorkspaceIdOfAllWorkspaces()
    {
        // Arrange : une entrée dans le défaut, une dans « Tests ».
        var workspaceId = await CreateWorkspaceAsync();
        var idDefaut = await AddEntryAsync("au general");
        var idTests = await AddEntryInWorkspaceAsync("en tests", workspaceId);

        // Act
        var export = (await _sut.GetActiveEntriesForExportAsync(CancellationToken.None)).ToList();

        // Assert : chaque entrée d'export porte le workspace_id de sa ligne.
        Assert.Equal(Workspace.DefaultId, export.Single(e => e.Id == idDefaut).WorkspaceId);
        Assert.Equal(workspaceId, export.Single(e => e.Id == idTests).WorkspaceId);
    }

    // --- Workspaces : périmètre ---

    private async Task<int> CreateWorkspaceAsync(string name = "Tests")
    {
        var workspace = new Workspace { Name = name };
        await new WorkspaceRepository(_connection).AddAsync(workspace);
        return workspace.Id;
    }

    private async Task<int> AddEntryInWorkspaceAsync(
        string content, int workspaceId, DateTime? capturedAt = null, string? sourceApp = null, int? groupId = null)
    {
        var entry = new ClipboardEntry
        {
            Content = content,
            ContentType = ContentType.Text,
            CapturedAt = capturedAt ?? DateTime.Now,
            SourceApp = sourceApp,
            GroupId = groupId,
            WorkspaceId = workspaceId,
        };
        await _sut.AddAsync(entry, CancellationToken.None);
        return entry.Id;
    }

    private async Task<long> ReadWorkspaceIdAsync(int entryId)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT workspace_id FROM clipboard_entry WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", entryId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task MarkWorkspaceDeletedAsync(int workspaceId, int daysAgo)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "UPDATE workspace SET deleted_at = datetime('now', 'localtime', @d) WHERE id = @id";
        cmd.Parameters.AddWithValue("@d", $"-{daysAgo} days");
        cmd.Parameters.AddWithValue("@id", workspaceId);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AddAsync_WritesWorkspaceId()
    {
        // Arrange : premier workspace créé après le défaut, donc d'id 2.
        var workspaceId = await CreateWorkspaceAsync();
        Assert.Equal(2, workspaceId);

        // Act
        var id = await AddEntryInWorkspaceAsync("in tests", workspaceId);

        // Assert
        Assert.Equal(2, await ReadWorkspaceIdAsync(id));
    }

    [Fact]
    public async Task AddAsync_WithoutWorkspaceId_GoesToDefault()
    {
        // Act : WorkspaceId non renseigné (cas des imports Ditto et JSON).
        var id = await AddEntryAsync("no workspace");

        // Assert
        Assert.Equal(1, await ReadWorkspaceIdAsync(id));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_IgnoresOtherWorkspace()
    {
        // Arrange : le texte et l'image n'existent que dans un autre workspace.
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("aaa", workspaceId);
        await _sut.AddAsync(new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
            WorkspaceId = workspaceId,
        }, CancellationToken.None);
        var textQuery = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text };
        var imageQuery = new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, ImageData = [1, 2, 3, 4] };

        // Act & Assert : les requêtes cherchent dans le défaut, où aucun doublon n'existe.
        Assert.Null(await _sut.FindDuplicateIdAsync(textQuery, CancellationToken.None));
        Assert.Null(await _sut.FindDuplicateIdAsync(imageQuery, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_FindsDuplicateInSameNonDefaultWorkspace()
    {
        // Arrange : « aaa » dans les deux workspaces, la copie du défaut étant la plus
        // récente — sans filtre, c'est elle qui gagnerait.
        var workspaceId = await CreateWorkspaceAsync();
        var inWorkspaceId = await AddEntryInWorkspaceAsync("aaa", workspaceId, DateTime.Now.AddMinutes(-10));
        await AddEntryInWorkspaceAsync("aaa", Workspace.DefaultId, DateTime.Now);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text, WorkspaceId = workspaceId };

        // Act & Assert
        Assert.Equal(inWorkspaceId, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_FindsSharedTextFromOtherWorkspace()
    {
        // Arrange : « aaa » rangée dans le défaut (A) au sein d'un groupe partagé ;
        // la copie est cherchée depuis B (ARCHITECTURE.md, « Scope »).
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var inA = await AddEntryInWorkspaceAsync("aaa", Workspace.DefaultId, groupId: g.Id);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text, WorkspaceId = b };

        // Act & Assert : la copie fait remonter l'entrée partagée de A, qui garde
        // son workspace d'origine.
        Assert.Equal(inA, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_FindsSharedTagImageFromOtherWorkspace()
    {
        // Arrange : image rangée dans le défaut (A) et porteuse d'un tag partagé —
        // branche image de la dédup (modèle de …_ImageIdenticalBytes_ShouldReturnId).
        var b = await CreateWorkspaceAsync("B");
        var tagRepo = new TagRepository(_connection);
        var sharedTag = await tagRepo.GetOrCreateAsync("adresse");
        await tagRepo.SetSharedAsync(sharedTag.Id, true);
        var entry = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            CapturedAt = DateTime.Now,
            ImageData = [1, 2, 3, 4],
            WorkspaceId = Workspace.DefaultId,
        };
        await _sut.AddAsync(entry, CancellationToken.None);
        await tagRepo.AddTagToEntryAsync(entry.Id, "adresse");
        var query = new ClipboardEntry
        {
            Content = "[Image]",
            ContentType = ContentType.Image,
            ImageData = new byte[] { 1, 2, 3, 4 },
            WorkspaceId = b,
        };

        // Act & Assert
        Assert.Equal(entry.Id, await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task FindDuplicateIdAsync_IgnoresUnsharedGroupFromOtherWorkspace()
    {
        // Arrange : même texte, mais dans un groupe NON partagé du défaut.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var plain = new ClipGroup { Name = "Privé" };
        await groupRepo.AddAsync(plain);
        await AddEntryInWorkspaceAsync("aaa", Workspace.DefaultId, groupId: plain.Id);
        var query = new ClipboardEntry { Content = "aaa", ContentType = ContentType.Text, WorkspaceId = b };

        // Act & Assert : sans partage, un autre workspace reste invisible.
        Assert.Null(await _sut.FindDuplicateIdAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task GetEntriesAsync_FiltersByWorkspace()
    {
        // Arrange
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("hello default", Workspace.DefaultId);
        await AddEntryInWorkspaceAsync("hello tests", workspaceId);
        await AddEntryInWorkspaceAsync("goodbye tests", workspaceId);

        // Act : la clause workspace cohabite avec le JOIN clipboard_fts.
        var criteria = new EntryCriteria { SearchText = "hello", WorkspaceId = workspaceId };
        var result = (await _sut.GetEntriesAsync(criteria, CancellationToken.None)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("hello tests", result[0].Preview);
    }

    [Fact]
    public async Task GetEntriesAsync_NullWorkspace_ReturnsAll()
    {
        // Arrange
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("in default", Workspace.DefaultId);
        await AddEntryInWorkspaceAsync("in tests", workspaceId);

        // Act
        var result = (await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = null }, CancellationToken.None))
            .Select(e => e.Preview).ToList();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains("in default", result);
        Assert.Contains("in tests", result);
    }

    [Fact]
    public async Task GetRecentCandidatesAsync_FiltersByWorkspace()
    {
        // Arrange
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("in default", Workspace.DefaultId);
        await AddEntryInWorkspaceAsync("in tests", workspaceId);

        // Act
        var result = (await _sut.GetRecentCandidatesAsync(10, null, workspaceId)).ToList();

        // Assert
        Assert.Single(result);
        Assert.Equal("in tests", result[0].Preview);
    }

    [Fact]
    public async Task GetDistinctSourceAppsAsync_FiltersByWorkspace()
    {
        // Arrange
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("a", Workspace.DefaultId, sourceApp: "notepad.exe");
        await AddEntryInWorkspaceAsync("b", workspaceId, sourceApp: "chrome.exe");

        // Act
        var inDefault = await _sut.GetDistinctSourceAppsAsync(Workspace.DefaultId);
        var inWorkspace = await _sut.GetDistinctSourceAppsAsync(workspaceId);

        // Assert
        Assert.Equal(NotepadSeul, inDefault);
        Assert.Equal(ChromeSeul, inWorkspace);
    }

    [Fact]
    public async Task TrimAsync_IgnoresOtherWorkspaces()
    {
        // Arrange : limite 2. Le défaut a 3 entrées ; l'autre workspace en a 3, toutes
        // plus récentes — comptées, elles occuperaient les 2 places du défaut.
        var workspaceId = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("def1", Workspace.DefaultId, DateTime.Now.AddMinutes(-10));
        await AddEntryInWorkspaceAsync("def2", Workspace.DefaultId, DateTime.Now.AddMinutes(-9));
        await AddEntryInWorkspaceAsync("def3", Workspace.DefaultId, DateTime.Now.AddMinutes(-8));
        await AddEntryInWorkspaceAsync("ws1", workspaceId, DateTime.Now.AddMinutes(-3));
        await AddEntryInWorkspaceAsync("ws2", workspaceId, DateTime.Now.AddMinutes(-2));
        await AddEntryInWorkspaceAsync("ws3", workspaceId, DateTime.Now.AddMinutes(-1));

        // Act
        await _sut.TrimAsync(maxSize: 2, CancellationToken.None);

        // Assert : seule la plus ancienne du défaut part ; l'autre workspace est intact.
        var deleted = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted }))
            .Select(e => e.Preview).ToList();
        Assert.Equal(["def1"], deleted);
    }

    [Fact]
    public async Task TrimAsync_SparesSharedGroupEntries()
    {
        // Arrange : dans le défaut, trois entrées dont la plus ancienne rangée dans un
        // groupe partagé — elle ne compte pas dans la limite (ARCHITECTURE.md, « Trimming and purging »).
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var sharedId = await AddEntryInWorkspaceAsync("partagée", Workspace.DefaultId, DateTime.Now.AddMinutes(-3), groupId: g.Id);
        var middleId = await AddEntryInWorkspaceAsync("milieu", Workspace.DefaultId, DateTime.Now.AddMinutes(-2));
        var recentId = await AddEntryInWorkspaceAsync("récente", Workspace.DefaultId, DateTime.Now.AddMinutes(-1));

        // Act : limite 1 — la partagée ne compte pas, la plus récente des comptées
        // reste, le milieu part.
        await _sut.TrimAsync(maxSize: 1, CancellationToken.None);

        // Assert
        var active = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active }))
            .Select(e => e.Id).ToList();
        Assert.Contains(sharedId, active);
        Assert.Contains(recentId, active);
        Assert.DoesNotContain(middleId, active);
        var deleted = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted }))
            .Select(e => e.Id).ToList();
        Assert.Equal([middleId], deleted);
    }

    [Fact]
    public async Task TrimAsync_SparesSharedTagEntries()
    {
        // Arrange : même montage, la plus ancienne porteuse d'un tag partagé.
        var tagRepo = new TagRepository(_connection);
        var sharedTag = await tagRepo.GetOrCreateAsync("adresse");
        await tagRepo.SetSharedAsync(sharedTag.Id, true);
        var sharedId = await AddEntryInWorkspaceAsync("partagée", Workspace.DefaultId, DateTime.Now.AddMinutes(-3));
        await tagRepo.AddTagToEntryAsync(sharedId, "adresse");
        var middleId = await AddEntryInWorkspaceAsync("milieu", Workspace.DefaultId, DateTime.Now.AddMinutes(-2));
        var recentId = await AddEntryInWorkspaceAsync("récente", Workspace.DefaultId, DateTime.Now.AddMinutes(-1));

        // Act
        await _sut.TrimAsync(maxSize: 1, CancellationToken.None);

        // Assert
        var active = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Active }))
            .Select(e => e.Id).ToList();
        Assert.Contains(sharedId, active);
        Assert.Contains(recentId, active);
        Assert.DoesNotContain(middleId, active);
        var deleted = (await _sut.GetEntriesAsync(new EntryCriteria { DeletionFilter = EntryDeletionFilter.Deleted }))
            .Select(e => e.Id).ToList();
        Assert.Equal([middleId], deleted);
    }

    [Fact]
    public async Task PurgeDeletedAsync_PurgesAllWorkspaces()
    {
        // Arrange : une entrée supprimée il y a 10 jours dans chaque workspace.
        var workspaceId = await CreateWorkspaceAsync();
        var inDefault = await AddEntryInWorkspaceAsync("in default", Workspace.DefaultId);
        var inWorkspace = await AddEntryInWorkspaceAsync("in tests", workspaceId);
        await MarkDeletedAsync(inDefault, daysAgo: 10);
        await MarkDeletedAsync(inWorkspace, daysAgo: 10);

        // Act
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert : les deux entrées partent ; le workspace, actif, reste.
        Assert.Equal(2, purged);
        Assert.Null(await _sut.GetByIdAsync(inDefault));
        Assert.Null(await _sut.GetByIdAsync(inWorkspace));
        Assert.NotNull(await new WorkspaceRepository(_connection).GetByIdAsync(workspaceId));
    }

    [Fact]
    public async Task PurgeDeletedAsync_PurgesEmptiedDeletedWorkspace()
    {
        // Arrange : workspace en corbeille depuis 10 jours, avec sa seule entrée.
        var workspaceId = await CreateWorkspaceAsync();
        var id = await AddEntryInWorkspaceAsync("in tests", workspaceId);
        await MarkDeletedAsync(id, daysAgo: 10);
        await MarkWorkspaceDeletedAsync(workspaceId, daysAgo: 10);

        // Act
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert : le compte rendu est celui des entrées, pas des workspaces.
        Assert.Equal(1, purged);
        Assert.Null(await _sut.GetByIdAsync(id));
        Assert.Null(await new WorkspaceRepository(_connection).GetByIdAsync(workspaceId));
    }

    [Fact]
    public async Task PurgeDeletedAsync_KeepsRecentlyDeletedEmptyWorkspace()
    {
        // Arrange : vide, mais en corbeille depuis 2 jours seulement.
        var workspaceId = await CreateWorkspaceAsync();
        await MarkWorkspaceDeletedAsync(workspaceId, daysAgo: 2);

        // Act
        await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert
        Assert.NotNull(await new WorkspaceRepository(_connection).GetByIdAsync(workspaceId));
    }

    [Fact]
    public async Task MoveToWorkspaceAsync_MovesOnlyListedEntriesAndKeepsMetadata()
    {
        // Arrange : une entrée groupée, épinglée, étiquetée, datée ; une voisine qui reste.
        var groupRepo = new ClipGroupRepository(_connection);
        var tagRepo = new TagRepository(_connection);
        var group = new ClipGroup { Name = "Campagne" };
        await groupRepo.AddAsync(group);
        var capturedAt = new DateTime(2026, 10, 9, 10, 0, 0);
        var deplacee = new ClipboardEntry
        {
            Content = "déplacée",
            ContentType = ContentType.Text,
            CapturedAt = capturedAt,
            IsPinned = true,
            GroupId = group.Id,
            WorkspaceId = Workspace.DefaultId,
        };
        await _sut.AddAsync(deplacee, CancellationToken.None);
        await tagRepo.AddTagToEntryAsync(deplacee.Id, "prod");
        var restee = await AddEntryInWorkspaceAsync("restée", Workspace.DefaultId);
        var cible = await CreateWorkspaceAsync();

        // Act
        await _sut.MoveToWorkspaceAsync([deplacee.Id], cible, CancellationToken.None);

        // Assert
        Assert.Equal(cible, await ReadWorkspaceIdAsync(deplacee.Id));
        Assert.Equal(Workspace.DefaultId, await ReadWorkspaceIdAsync(restee));
        var relue = await _sut.GetByIdAsync(deplacee.Id, CancellationToken.None);
        Assert.NotNull(relue);
        Assert.True(relue.IsPinned);
        Assert.Equal(group.Id, relue.GroupId);
        Assert.Equal(capturedAt, relue.CapturedAt);
        Assert.Equal(["prod"], (await tagRepo.GetForEntryAsync(deplacee.Id)).Select(t => t.Name).ToList());
    }

    [Fact]
    public async Task MoveToWorkspaceAsync_DoesNotMergeWithDuplicateInTarget()
    {
        var cible = await CreateWorkspaceAsync();
        await AddEntryInWorkspaceAsync("doublon", cible);
        var copie = await AddEntryInWorkspaceAsync("doublon", Workspace.DefaultId);

        await _sut.MoveToWorkspaceAsync([copie], cible, CancellationToken.None);

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM clipboard_entry WHERE workspace_id = @w AND content = 'doublon'";
        cmd.Parameters.AddWithValue("@w", cible);
        Assert.Equal(2L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task MoveToWorkspaceAsync_EmptyList_DoesNothing()
    {
        var cible = await CreateWorkspaceAsync();
        var id = await AddEntryInWorkspaceAsync("reste", Workspace.DefaultId);

        await _sut.MoveToWorkspaceAsync([], cible, CancellationToken.None);

        Assert.Equal(Workspace.DefaultId, await ReadWorkspaceIdAsync(id));
    }

    [Fact]
    public async Task PurgeDeletedAsync_KeepsDeletedWorkspaceStillHoldingEntries()
    {
        // Arrange : deux workspaces en corbeille depuis 10 jours. L'un garde une entrée
        // supprimée récemment, l'autre une entrée protégée — aucune n'est purgeable.
        var workspaces = new WorkspaceRepository(_connection);
        var recentHolder = await CreateWorkspaceAsync("Recent");
        var protectedHolder = await CreateWorkspaceAsync("Protected");
        var groupId = await CreateProtectedGroupAsync();
        var recentId = await AddEntryInWorkspaceAsync("recent", recentHolder);
        var protectedId = await AddEntryInWorkspaceAsync("protected", protectedHolder, groupId: groupId);
        await MarkDeletedAsync(recentId, daysAgo: 2);
        await MarkDeletedAsync(protectedId, daysAgo: 10);
        await MarkWorkspaceDeletedAsync(recentHolder, daysAgo: 10);
        await MarkWorkspaceDeletedAsync(protectedHolder, daysAgo: 10);

        // Act
        var purged = await _sut.PurgeDeletedAsync(daysThreshold: 5, CancellationToken.None);

        // Assert
        Assert.Equal(0, purged);
        Assert.NotNull(await workspaces.GetByIdAsync(recentHolder));
        Assert.NotNull(await workspaces.GetByIdAsync(protectedHolder));
        Assert.NotNull(await _sut.GetByIdAsync(recentId));
        Assert.NotNull(await _sut.GetByIdAsync(protectedId));
    }

    [Fact]
    public async Task EmptyTrashAsync_DeletesDeletedEntriesRegardlessOfAge()
    {
        // Arrange : une entrée supprimée à l'instant dans le défaut, une supprimée
        // il y a 10 jours dans un autre workspace, une active.
        var workspaceId = await CreateWorkspaceAsync();
        var deletedNow = await AddEntryAsync("supprimée à l'instant");
        await _sut.SoftDeleteAsync(deletedNow, CancellationToken.None);
        var deletedOld = await AddEntryInWorkspaceAsync("supprimée il y a 10 jours", workspaceId);
        await _sut.SoftDeleteAsync(deletedOld, CancellationToken.None);
        await MarkDeletedAsync(deletedOld, daysAgo: 10);
        var active = await AddEntryAsync("active");

        // Act : sans seuil d'âge, les deux supprimées partent.
        var emptied = await _sut.EmptyTrashAsync(CancellationToken.None);

        // Assert
        Assert.Equal(2, emptied);
        Assert.Null(await _sut.GetByIdAsync(deletedNow));
        Assert.Null(await _sut.GetByIdAsync(deletedOld));
        Assert.NotNull(await _sut.GetByIdAsync(active));
    }

    [Fact]
    public async Task EmptyTrashAsync_KeepsProtectedGroupEntries()
    {
        // Arrange : entrée d'un groupe protégé marquée supprimée (état théoriquement
        // impossible mais défensif, même garde que PurgeDeletedAsync).
        var groupId = await CreateProtectedGroupAsync();
        var id = await AddEntryAsync("protected", groupId);
        await MarkDeletedAsync(id, daysAgo: 0);

        // Act
        var emptied = await _sut.EmptyTrashAsync(CancellationToken.None);

        // Assert : l'entrée protégée est toujours là.
        Assert.Equal(0, emptied);
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task EmptyTrashAsync_DeletesEmptiedDeletedWorkspace()
    {
        // Arrange : workspace mis à la corbeille il y a 0 jour, sa seule entrée supprimée.
        var workspaces = new WorkspaceRepository(_connection);
        var workspaceId = await CreateWorkspaceAsync();
        var id = await AddEntryInWorkspaceAsync("in tests", workspaceId);
        await _sut.SoftDeleteAsync(id, CancellationToken.None);
        await MarkWorkspaceDeletedAsync(workspaceId, daysAgo: 0);

        // Act
        var emptied = await _sut.EmptyTrashAsync(CancellationToken.None);

        // Assert : l'entrée et le workspace ont disparu.
        Assert.Equal(1, emptied);
        Assert.Null(await _sut.GetByIdAsync(id));
        Assert.Null(await workspaces.GetByIdAsync(workspaceId));
    }

    [Fact]
    public async Task EmptyTrashAsync_KeepsDeletedWorkspaceHoldingActiveEntry()
    {
        // Arrange : workspace en corbeille qui contient encore une entrée active.
        var workspaces = new WorkspaceRepository(_connection);
        var workspaceId = await CreateWorkspaceAsync();
        var id = await AddEntryInWorkspaceAsync("active dans la corbeille de workspace", workspaceId);
        await MarkWorkspaceDeletedAsync(workspaceId, daysAgo: 0);

        // Act
        await _sut.EmptyTrashAsync(CancellationToken.None);

        // Assert : le workspace et l'entrée restent.
        Assert.NotNull(await workspaces.GetByIdAsync(workspaceId));
        Assert.NotNull(await _sut.GetByIdAsync(id));
    }

    [Fact]
    public async Task CountTrashAsync_CountsWhatEmptyTrashDeletes()
    {
        // Arrange : deux entrées supprimées (dont une dans un workspace en corbeille A,
        // vidable), une entrée protégée supprimée, une active ; un workspace en
        // corbeille B qui contient une entrée active (il ne sera pas compté).
        var workspaces = new WorkspaceRepository(_connection);
        var a = await CreateWorkspaceAsync("A");
        var b = await CreateWorkspaceAsync("B");
        var groupId = await CreateProtectedGroupAsync();
        var deletedDefault = await AddEntryAsync("supprimée défaut");
        await _sut.SoftDeleteAsync(deletedDefault, CancellationToken.None);
        var deletedInA = await AddEntryInWorkspaceAsync("supprimée dans A", a);
        await _sut.SoftDeleteAsync(deletedInA, CancellationToken.None);
        var protectedDeleted = await AddEntryAsync("protégée supprimée", groupId);
        await MarkDeletedAsync(protectedDeleted, daysAgo: 3);
        await AddEntryAsync("active");
        var activeInB = await AddEntryInWorkspaceAsync("active dans B", b);
        await MarkWorkspaceDeletedAsync(a, daysAgo: 5);
        await MarkWorkspaceDeletedAsync(b, daysAgo: 5);

        // Act + Assert : le compte dit exactement ce que le vidage supprimera.
        Assert.Equal(new TrashContents(2, 1), await _sut.CountTrashAsync(CancellationToken.None));

        var emptied = await _sut.EmptyTrashAsync(CancellationToken.None);

        Assert.Equal(2, emptied);
        Assert.Equal(new TrashContents(0, 0), await _sut.CountTrashAsync(CancellationToken.None));
        Assert.Null(await workspaces.GetByIdAsync(a));
        // B reste en corbeille sans être comptable, retenu par son entrée active.
        Assert.NotNull(await workspaces.GetByIdAsync(b));
        Assert.NotNull(await _sut.GetByIdAsync(activeInB));
        Assert.NotNull(await _sut.GetByIdAsync(protectedDeleted));
    }

    [Fact]
    public async Task GetDatabaseSizeAsync_ShrinksAfterEmptyTrashAndVacuum()
    {
        // Arrange : 200 entrées de 10 000 caractères, toutes passées par la corbeille.
        for (var i = 0; i < 200; i++)
        {
            var id = await AddEntryAsync(new string('a', 10_000));
            await _sut.SoftDeleteAsync(id, CancellationToken.None);
        }

        // Act
        var before = await _sut.GetDatabaseSizeAsync(CancellationToken.None);
        await _sut.EmptyTrashAsync(CancellationToken.None);
        await _sut.VacuumAsync(CancellationToken.None);
        var after = await _sut.GetDatabaseSizeAsync(CancellationToken.None);

        // Assert
        Assert.True(before > 0);
        Assert.True(after < before);
    }

    // --- Partage entre workspaces : règle de visibilité (181b) ---

    [Fact]
    public async Task GetEntriesAsync_ShowsSharedGroupEntriesFromOtherWorkspace()
    {
        // Arrange : dans le défaut (A), une entrée d'un groupe partagé et une d'un groupe
        // non partagé ; B est un autre workspace.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var sharedGroup = new ClipGroup { Name = "Signatures", IsShared = true };
        var plainGroup = new ClipGroup { Name = "Privé" };
        await groupRepo.AddAsync(sharedGroup);
        await groupRepo.AddAsync(plainGroup);
        var sharedId = await AddEntryInWorkspaceAsync("partagée", Workspace.DefaultId, groupId: sharedGroup.Id);
        var plainId = await AddEntryInWorkspaceAsync("privée", Workspace.DefaultId, groupId: plainGroup.Id);

        // Act
        var results = await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b });

        // Assert : seule l'entrée du groupe partagé est visible depuis B.
        Assert.Contains(results, e => e.Id == sharedId);
        Assert.DoesNotContain(results, e => e.Id == plainId);
    }

    [Fact]
    public async Task GetEntriesAsync_ShowsSharedTagEntriesFromOtherWorkspace()
    {
        // Arrange : dans le défaut (A), une entrée taguée partagée et une taguée non
        // partagée ; B est un autre workspace.
        var b = await CreateWorkspaceAsync("B");
        var tagRepo = new TagRepository(_connection);
        var sharedTag = await tagRepo.GetOrCreateAsync("adresse");
        await tagRepo.SetSharedAsync(sharedTag.Id, true);
        await tagRepo.GetOrCreateAsync("secret");
        var sharedId = await AddEntryInWorkspaceAsync("avec tag partagé", Workspace.DefaultId);
        await tagRepo.AddTagToEntryAsync(sharedId, "adresse");
        var plainId = await AddEntryInWorkspaceAsync("avec tag privé", Workspace.DefaultId);
        await tagRepo.AddTagToEntryAsync(plainId, "secret");

        // Act
        var results = await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b });

        // Assert : seule l'entrée au tag partagé est visible depuis B.
        Assert.Contains(results, e => e.Id == sharedId);
        Assert.DoesNotContain(results, e => e.Id == plainId);
    }

    [Fact]
    public async Task GetEntriesAsync_SharedVisibility_CombinesWithGroupFilter()
    {
        // Arrange : groupe partagé G, une entrée de G dans A (défaut), une dans B,
        // une entrée hors G dans B.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var inA = await AddEntryInWorkspaceAsync("dans A", Workspace.DefaultId, groupId: g.Id);
        var inB = await AddEntryInWorkspaceAsync("dans B", b, groupId: g.Id);
        await AddEntryInWorkspaceAsync("hors groupe dans B", b);

        // Act : filtre par groupe depuis B.
        var results = (await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b, GroupId = g.Id })).ToList();

        // Assert : les deux entrées de G, et elles seules.
        Assert.Equal(2, results.Count);
        Assert.Contains(results, e => e.Id == inA);
        Assert.Contains(results, e => e.Id == inB);
    }

    [Fact]
    public async Task GetEntriesAsync_SharedVisibility_CombinesWithTagSearch()
    {
        // Arrange
        var b = await CreateWorkspaceAsync("B");
        var tagRepo = new TagRepository(_connection);
        var sharedTag = await tagRepo.GetOrCreateAsync("partagé");
        await tagRepo.SetSharedAsync(sharedTag.Id, true);
        await tagRepo.GetOrCreateAsync("privé");
        var sharedInA = await AddEntryInWorkspaceAsync("taggée partagée dans A", Workspace.DefaultId);
        await tagRepo.AddTagToEntryAsync(sharedInA, "partagé");
        var plainInA = await AddEntryInWorkspaceAsync("taggée privée dans A", Workspace.DefaultId);
        await tagRepo.AddTagToEntryAsync(plainInA, "privé");

        // Act : /t depuis B.
        var bySharedTag = await _sut.GetEntriesAsync(new EntryCriteria
        {
            WorkspaceId = b,
            TagNames = ["partagé"],
            TagMatchMode = TagMatchMode.Or,
        });
        var byPlainTag = await _sut.GetEntriesAsync(new EntryCriteria
        {
            WorkspaceId = b,
            TagNames = ["privé"],
            TagMatchMode = TagMatchMode.Or,
        });

        // Assert : le tag partagé traverse, le tag privé non.
        Assert.Contains(bySharedTag, e => e.Id == sharedInA);
        Assert.DoesNotContain(byPlainTag, e => e.Id == plainInA);
    }

    [Fact]
    public async Task GetEntriesAsync_SharedVisibility_CombinesWithFullTextSearch()
    {
        // Arrange : l'entrée partagée de A porte un mot unique ; B est actif.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var sharedId = await AddEntryInWorkspaceAsync("squorfin unique", Workspace.DefaultId, groupId: g.Id);
        await AddEntryInWorkspaceAsync("tout autre texte", Workspace.DefaultId);

        // Act : recherche plein texte depuis B (chemin JOIN clipboard_fts).
        var results = await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b, SearchText = "squorfin" });

        // Assert : l'entrée partagée de A est trouvée.
        Assert.Contains(results, e => e.Id == sharedId);
    }

    [Fact]
    public async Task GetEntriesAsync_UnsharedGroup_HidesEntriesAgain()
    {
        // Arrange
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var id = await AddEntryInWorkspaceAsync("partagée puis privée", Workspace.DefaultId, groupId: g.Id);
        Assert.Contains(await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b }), e => e.Id == id);

        // Act : le groupe repasse non partagé.
        await groupRepo.UpdateAsync(new ClipGroup { Id = g.Id, Name = g.Name, IsShared = false });

        // Assert : l'entrée de A n'est plus visible depuis B.
        Assert.DoesNotContain(await _sut.GetEntriesAsync(new EntryCriteria { WorkspaceId = b }), e => e.Id == id);
    }

    [Fact]
    public async Task GetRecentCandidatesAsync_IncludesSharedEntriesFromOtherWorkspace()
    {
        // Arrange : dans A, une entrée texte d'un groupe partagé et une non partagée.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        var sharedId = await AddEntryInWorkspaceAsync("partagée candidat", Workspace.DefaultId, groupId: g.Id);
        var plainId = await AddEntryInWorkspaceAsync("privée candidat", Workspace.DefaultId);

        // Act : candidats de la recherche approximative depuis B.
        var candidates = await _sut.GetRecentCandidatesAsync(50, workspaceId: b);

        // Assert
        Assert.Contains(candidates, e => e.Id == sharedId);
        Assert.DoesNotContain(candidates, e => e.Id == plainId);
    }

    [Fact]
    public async Task GetDistinctSourceAppsAsync_IncludesAppsOfSharedEntries()
    {
        // Arrange : dans A, une entrée partagée (groupe partagé) et une non partagée,
        // d'applications sources distinctes.
        var b = await CreateWorkspaceAsync("B");
        var groupRepo = new ClipGroupRepository(_connection);
        var g = new ClipGroup { Name = "Signatures", IsShared = true };
        await groupRepo.AddAsync(g);
        await AddEntryInWorkspaceAsync("partagée", Workspace.DefaultId, sourceApp: "sharedapp.exe", groupId: g.Id);
        await AddEntryInWorkspaceAsync("privée", Workspace.DefaultId, sourceApp: "privateapp.exe");

        // Act : filtre Application depuis B.
        var apps = await _sut.GetDistinctSourceAppsAsync(b);

        // Assert
        Assert.Contains("sharedapp.exe", apps);
        Assert.DoesNotContain("privateapp.exe", apps);
    }
}
