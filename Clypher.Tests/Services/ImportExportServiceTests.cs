using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

public partial class ImportExportServiceTests : IDisposable
{
    private readonly Mock<IClipboardRepository> _clipboardRepoMock = new();
    private readonly Mock<IClipGroupRepository> _groupRepoMock = new();
    private readonly Mock<ITagRepository> _tagRepoMock = new();
    private readonly Mock<ITransformRuleRepository> _transformRuleRepoMock = new();
    private readonly Mock<IScriptRepository> _scriptRepoMock = new();
    private readonly Mock<IWorkspaceRepository> _workspaceRepoMock = new();
    private readonly List<string> _tempFiles = [];

    private static readonly JsonSerializerOptions CamelCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions CamelCaseInsensitiveOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    [GeneratedRegex("\"workspaceName\"")]
    private static partial Regex WorkspaceNameKey { get; }

    public ImportExportServiceTests()
    {
        _clipboardRepoMock
            .Setup(r => r.GetActiveEntriesForExportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<ClipboardEntry>());
        _groupRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Empty<ClipGroup>());
        // Sans Setup, un mock loose renvoie null pour un IReadOnlyList<T> et le
        // Select d'ExportAsync lèverait une NullReferenceException partout.
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(Array.Empty<TransformRule>());
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(Array.Empty<ClypherScript>());
        // Même raison pour les tags : sans Setup, un mock loose rend null pour
        // IEnumerable<Tag> et le Select de la section « tags » lèverait
        // une NullReferenceException partout.
        _tagRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Tag>());
        // Seul le défaut existe : les tests d'import qui créent ou restaurent un
        // workspace surchargent ces setups.
        _workspaceRepoMock
            .Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Workspace> { new() { Id = Workspace.DefaultId } });
        _workspaceRepoMock
            .Setup(r => r.GetDeletedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Workspace>());
    }

    private ImportExportService CreateSut() =>
        new(_clipboardRepoMock.Object, _groupRepoMock.Object, _tagRepoMock.Object,
            _transformRuleRepoMock.Object, _scriptRepoMock.Object, _workspaceRepoMock.Object);

    private string CreateTempFile(string? content = null)
    {
        var path = Path.GetTempFileName();
        _tempFiles.Add(path);
        if (content is not null)
        {
            File.WriteAllText(path, content);
        }
        return path;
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

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            if (File.Exists(file)) File.Delete(file);
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldProduceValidJson()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new()
            {
                Id = 1, Content = "hello", CapturedAt = DateTime.UtcNow,
                Tags = [new Tag { Id = 1, Name = "important" }],
            },
            new() { Id = 2, Content = "world", CapturedAt = DateTime.UtcNow },
        };
        var groups = new List<ClipGroup> { new() { Id = 1, Name = "Travail" } };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, groups);

        // Assert
        Assert.True(File.Exists(path));
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Equal(2, file.Entries.Count);
        Assert.Equal(1, file.Version);
        Assert.True((DateTime.UtcNow - file.ExportedAt) < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldIncludeGroupName()
    {
        // Arrange
        var entries = new List<ClipboardEntry> { new() { Id = 1, Content = "hello", GroupId = 5 } };
        var groups = new List<ClipGroup> { new() { Id = 5, Name = "Travail" } };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, groups);

        // Assert
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.Equal("Travail", file!.Entries[0].GroupName);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeAllGroupsWithIsDeletable()
    {
        // Arrange : un groupe protégé (IsDeletable=false), un groupe vide, et un groupe
        // normal référencé par une entrée. Tous doivent figurer dans la section « groups ».
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "hello", GroupId = 2 },
        };
        var groups = new List<ClipGroup>
        {
            new() { Id = 2, Name = "Travail", IsDeletable = true },
            new() { Id = 3, Name = "Secret", IsDeletable = false },
            new() { Id = 4, Name = "Vide", IsDeletable = true },
        };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, groups);

        // Assert : tous les groupes (y compris le groupe vide) sont présents, avec
        // isDeletable au format camelCase.
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Equal(3, file!.Groups.Count);
        Assert.Contains(file.Groups, g => g.Name == "Secret" && g.IsDeletable == false);
        Assert.Contains(file.Groups, g => g.Name == "Vide" && g.IsDeletable == true);
        Assert.Contains(file.Groups, g => g.Name == "Travail" && g.IsDeletable == true);
        // camelCase : la clé sérialisée est « isDeletable », pas « IsDeletable ».
        Assert.Contains("\"isDeletable\"", json);
        Assert.DoesNotContain("\"IsDeletable\"", json);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeGroupIsShared()
    {
        // Arrange : un groupe partagé et un non partagé — le drapeau doit sortir tel quel.
        var groups = new List<ClipGroup>
        {
            new() { Id = 2, Name = "Partagé", IsShared = true },
            new() { Id = 3, Name = "Local", IsShared = false },
        };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], groups);

        // Assert : IsShared préservé dans la section « groups », clé camelCase dans le JSON brut.
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Contains(file!.Groups, g => g.Name == "Partagé" && g.IsShared == true);
        Assert.Contains(file.Groups, g => g.Name == "Local" && g.IsShared == false);
        Assert.Contains("\"isShared\"", json);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeAllTagsWithIsShared()
    {
        // Arrange : un tag partagé et un tag sans entrée non partagé — tous deux
        // doivent figurer dans la section « tags », avec leur drapeau de partage.
        _tagRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new Tag { Id = 1, Name = "adresse", IsShared = true },
                new Tag { Id = 2, Name = "vide", IsShared = false },
            });
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : tous les tags exportés, même sans entrée, drapeau préservé.
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Contains(file!.Tags, t => t.Name == "adresse" && t.IsShared == true);
        Assert.Contains(file.Tags, t => t.Name == "vide" && t.IsShared == false);
        Assert.Contains("\"tags\"", json);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithThumbnailData_ShouldNotIncludeThumbnailInOutput()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "hello", CapturedAt = DateTime.UtcNow, ThumbnailData = [1, 2, 3] },
        };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert
        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("thumbnail", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithImageEntry_ShouldEmbedImageDataAsBase64()
    {
        // Arrange : cas réel de SearchAsync — ImageData null sur l'entrée, le dépôt
        // fournit les octets (PNG 4×4 décodable).
        var png = CreatePngBytes(4, 4);
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "[Image]", ContentType = ContentType.Image, CapturedAt = DateTime.UtcNow },
        };
        _clipboardRepoMock
            .Setup(r => r.GetImageDataAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(png);
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : le JSON embarque les octets en base64 (sérialisation System.Text.Json).
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"imageData\"", json);
        Assert.Contains(Convert.ToBase64String(png), json);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithImageEntry_ShouldFetchImageDataFromRepository()
    {
        // Arrange : piège central — SearchAsync ne charge pas image_data, ImageData est
        // null sur l'entrée reçue par ExportAsync. Les octets DOIVENT être relus par id.
        var bytes = new byte[] { 10, 20, 30, 40 };
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 7, Content = "[Image]", ContentType = ContentType.Image, CapturedAt = DateTime.UtcNow },
        };
        _clipboardRepoMock
            .Setup(r => r.GetImageDataAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bytes);
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : relecture par id effectuée une seule fois, octets présents dans le JSON.
        _clipboardRepoMock.Verify(
            r => r.GetImageDataAsync(7, It.IsAny<CancellationToken>()), Times.Once);
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains(Convert.ToBase64String(bytes), json);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithTextEntry_ShouldNotEmitImageDataProperty()
    {
        // Arrange
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "hello", CapturedAt = DateTime.UtcNow },
        };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : ni propriété imageData dans le JSON, ni appel au dépôt.
        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("imageData", json);
        _clipboardRepoMock.Verify(
            r => r.GetImageDataAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithHtmlEntry_ShouldFetchAndEmbedHtmlData()
    {
        // Arrange : entrée texte sans HtmlData chargé, le dépôt fournit le fragment.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 7, Content = "hello", CapturedAt = DateTime.UtcNow },
        };
        _clipboardRepoMock
            .Setup(r => r.GetHtmlDataAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync("<b>hello</b>");
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : relecture par id effectuée une seule fois, fragment présent dans le JSON.
        _clipboardRepoMock.Verify(
            r => r.GetHtmlDataAsync(7, It.IsAny<CancellationToken>()), Times.Once);
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"htmlData\"", json);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Equal("<b>hello</b>", file!.Entries[0].HtmlData);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithTextEntryWithoutHtml_ShouldNotEmitHtmlDataProperty()
    {
        // Arrange : le dépôt ne trouve pas de HTML pour cette entrée.
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "hello", CapturedAt = DateTime.UtcNow },
        };
        _clipboardRepoMock
            .Setup(r => r.GetHtmlDataAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : la propriété htmlData est absente du JSON, la relecture a bien eu lieu.
        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("htmlData", json);
        _clipboardRepoMock.Verify(
            r => r.GetHtmlDataAsync(1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeTransformRules()
    {
        // Arrange : deux règles rendues par le dépôt, la première couvre les options
        // non par défaut (regex, multiline, désactivée, systématique, ordre décalé).
        var ruleId = Guid.Parse("12345678-1234-1234-1234-1234567890ab");
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule
            {
                Id = ruleId,
                Name = "Espaces multiples",
                Pattern = @"\s+",
                Replacement = " ",
                IsRegex = true,
                IgnoreCase = false,
                Multiline = true,
                Singleline = false,
                IsEnabled = false,
                ExecutionMode = ExecutionMode.Systematique,
                Order = 3,
            },
            new TransformRule { Name = "Littéral", Pattern = "a", Replacement = "b" },
        });
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : chaque propriété de la première règle est vérifiée individuellement.
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Equal(2, file!.TransformRules.Count);
        var rule = file.TransformRules[0];
        Assert.Equal(ruleId, rule.Id);
        Assert.Equal("Espaces multiples", rule.Name);
        Assert.Equal(@"\s+", rule.Pattern);
        Assert.Equal(" ", rule.Replacement);
        Assert.True(rule.IsRegex);
        Assert.False(rule.IgnoreCase);
        Assert.True(rule.Multiline);
        Assert.False(rule.Singleline);
        Assert.False(rule.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, rule.ExecutionMode);
        Assert.Equal(3, rule.Order);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeScripts()
    {
        // Arrange : deux scripts rendus par le dépôt, le premier désactivé et
        // systématique, avec un ordre décalé.
        var scriptId = Guid.Parse("87654321-4321-4321-4321-ba9876543210");
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new ClypherScript
            {
                Id = scriptId,
                Name = "Majuscules",
                Code = "return text.toUpperCase();",
                IsEnabled = false,
                ExecutionMode = ExecutionMode.Systematique,
                Order = 5,
            },
            new ClypherScript { Name = "Trim", Code = "return text.trim();" },
        });
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : chaque propriété du premier script est vérifiée individuellement.
        var json = await File.ReadAllTextAsync(path);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.Equal(2, file!.Scripts.Count);
        var script = file.Scripts[0];
        Assert.Equal(scriptId, script.Id);
        Assert.Equal("Majuscules", script.Name);
        Assert.Equal("return text.toUpperCase();", script.Code);
        Assert.False(script.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, script.ExecutionMode);
        Assert.Equal(5, script.Order);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_WithoutRulesOrScripts_ShouldEmitEmptyLists()
    {
        // Arrange : les dépôts rendent des listes vides (comportement par défaut du
        // constructeur de test).
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : les deux sections sont présentes dans le fichier, non nulles et vides.
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"transformRules\": []", json);
        Assert.Contains("\"scripts\": []", json);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        Assert.NotNull(file!.TransformRules);
        Assert.Empty(file.TransformRules);
        Assert.NotNull(file.Scripts);
        Assert.Empty(file.Scripts);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldNotEmitLastUsedAt()
    {
        // Arrange : une règle et un script portant tous deux un LastUsedAt fraîchement
        // utilisé — la propriété ne doit exister nulle part dans le format d'export.
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule { Name = "Règle", LastUsedAt = DateTime.UtcNow },
        });
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new ClypherScript { Name = "Script", LastUsedAt = DateTime.UtcNow },
        });
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : verrouille la décision « LastUsedAt hors format » — échoue si
        // quelqu'un ajoute la propriété aux modèles d'export.
        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("lastUsedAt", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportExportService_ExportAsync_ShouldSerializeExecutionModeAsString()
    {
        // Arrange : une règle Systematique et un script ALaDemande.
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule { Name = "R", ExecutionMode = ExecutionMode.Systematique },
        });
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new ClypherScript { Name = "S", ExecutionMode = ExecutionMode.ALaDemande },
        });
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, [], []);

        // Assert : le texte brut porte les noms d'enum, jamais un entier.
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains("\"Systematique\"", json);
        Assert.Contains("\"ALaDemande\"", json);
        Assert.DoesNotContain("\"executionMode\": 0", json);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithNumericExecutionMode_ShouldStillDeserialize()
    {
        // Arrange : fichier où executionMode est un entier. Le
        // convertisseur de chaîne relit aussi les nombres : l'import l'accepte et
        // la règle arrive avec son mode (compatibilité ascendante du format).
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "transformRules": [
                    { "name": "Ancienne", "pattern": "p", "replacement": "r", "executionMode": 0 }
                ]
            }
            """;
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        Assert.Equal(1, result.ImportedRules);
        Assert.NotNull(saved);
        var rule = Assert.Single(saved!);
        Assert.Equal(ExecutionMode.Systematique, rule.ExecutionMode);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithValidFile_ShouldInsertEntries()
    {
        // Arrange
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry { Content = "one", CapturedAt = DateTime.UtcNow.AddMinutes(-1) },
                new ExportEntry { Content = "two", CapturedAt = DateTime.UtcNow.AddMinutes(-2) },
                new ExportEntry { Content = "three", CapturedAt = DateTime.UtcNow.AddMinutes(-3) },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        _clipboardRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        Assert.Equal(3, result.Imported);
        Assert.Equal(0, result.Skipped);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithImageData_ShouldRestoreImageAndThumbnail()
    {
        // Arrange : une entrée image avec son base64 (PNG 4×4 décodable) dans le fichier.
        var png = CreatePngBytes(4, 4);
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry
                {
                    Content = "[Image]",
                    ContentType = "Image",
                    CapturedAt = DateTime.UtcNow.AddMinutes(-1),
                    ImageData = png,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : l'entrée insérée porte les octets d'origine et une vignette régénérée.
        Assert.NotNull(inserted);
        Assert.Equal(png, inserted!.ImageData);
        Assert.NotNull(inserted.ThumbnailData);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Failed);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithoutImageData_ShouldLeaveImageDataNull()
    {
        // Arrange : fichier v1 exporté avant le champ imageData — aucune trace d'imageData (rétrocompatibilité).
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "entries": [
                    { "content": "hello", "contentType": "Text", "capturedAt": "2026-01-01T00:00:00Z" }
                ]
            }
            """;
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : entrée insérée sans ImageData ni ThumbnailData, aucun échec.
        Assert.NotNull(inserted);
        Assert.Null(inserted!.ImageData);
        Assert.Null(inserted.ThumbnailData);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Failed);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithHtmlData_ShouldRestoreIt()
    {
        // Arrange : une entrée texte porte son fragment CF_HTML dans le fichier.
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry
                {
                    Content = "hello",
                    CapturedAt = DateTime.UtcNow.AddMinutes(-1),
                    HtmlData = "<b>hello</b>",
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : l'entrée insérée porte le fragment d'origine.
        Assert.NotNull(inserted);
        Assert.Equal("<b>hello</b>", inserted!.HtmlData);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Failed);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithoutHtmlData_ShouldLeaveHtmlDataNull()
    {
        // Arrange : fichier v1 exporté avant le champ htmlData — aucune trace d'htmlData (rétrocompatibilité).
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "entries": [
                    { "content": "hello", "contentType": "Text", "capturedAt": "2026-01-01T00:00:00Z" }
                ]
            }
            """;
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        Assert.NotNull(inserted);
        Assert.Null(inserted!.HtmlData);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Failed);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithDuplicate_ShouldSkipEntry()
    {
        // Arrange
        var capturedAt = DateTime.UtcNow.AddMinutes(-1);
        _clipboardRepoMock
            .Setup(r => r.GetActiveEntriesForExportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "dup", CapturedAt = capturedAt }]);
        var exportFile = new ExportFile { Entries = [new ExportEntry { Content = "dup", CapturedAt = capturedAt }] };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        _clipboardRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(1, result.Skipped);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_DoesNotReadTheCappedList()
    {
        // Arrange : le dédoublonnage passe par la lecture d'export sans plafond —
        // la liste plafonnée à 500 (GetEntriesAsync) ne doit plus être consultée.
        var exportFile = new ExportFile { Entries = [new ExportEntry { Content = "hello", CapturedAt = DateTime.UtcNow }] };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert
        _clipboardRepoMock.Verify(r => r.GetEntriesAsync(It.IsAny<EntryCriteria>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithNewGroupName_ShouldCreateGroup()
    {
        // Arrange
        var exportFile = new ExportFile { Entries = [new ExportEntry { Content = "hello", GroupName = "NouveauGroupe" }] };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        _groupRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()))
            .Callback<ClipGroup, CancellationToken>((g, _) => g.Id = 99)
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert
        _groupRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipGroup>(g => g.Name == "NouveauGroupe"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithExistingGroupName_ShouldReuseGroup()
    {
        // Arrange
        _groupRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 10, Name = "Travail" }]);
        var exportFile = new ExportFile { Entries = [new ExportEntry { Content = "hello", GroupName = "travail" }] };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert
        _groupRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()), Times.Never);
        _clipboardRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipboardEntry>(e => e.GroupId == 10),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithGroupsSection_ShouldCreateGroupWithIsDeletable()
    {
        // Arrange : section « groups » contenant un groupe protégé absent de la base.
        _groupRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()))
            .Callback<ClipGroup, CancellationToken>((g, _) => g.Id = 77)
            .Returns(Task.CompletedTask);
        var exportFile = new ExportFile
        {
            Groups = [new ExportGroup { Name = "Secret", IsDeletable = false }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : le groupe est créé avec son flag is_deletable préservé (false = protégé).
        _groupRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipGroup>(g => g.Name == "Secret" && g.IsDeletable == false),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithExistingGroupDifferentFlag_ShouldNotOverwriteFlag()
    {
        // Arrange : le groupe existe localement en non protégé (IsDeletable=true),
        // le fichier l'exporte en protégé (IsDeletable=false). L'import ne doit ni
        // l'écraser, ni appeler UpdateAsync.
        _groupRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 10, Name = "Travail", IsDeletable = true }]);
        var exportFile = new ExportFile
        {
            Groups = [new ExportGroup { Name = "Travail", IsDeletable = false }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : aucune création, aucune mise à jour — le flag local prime.
        _groupRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()), Times.Never);
        _groupRepoMock.Verify(r => r.UpdateAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithGroupsSection_ShouldCreateGroupWithIsShared()
    {
        // Arrange : section « groups » contenant un groupe partagé absent de la base.
        _groupRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()))
            .Callback<ClipGroup, CancellationToken>((g, _) => g.Id = 78)
            .Returns(Task.CompletedTask);
        var exportFile = new ExportFile
        {
            Groups = [new ExportGroup { Name = "Partagé", IsShared = true }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : le groupe est créé avec son drapeau de partage préservé.
        _groupRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipGroup>(g => g.Name == "Partagé" && g.IsShared == true),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithExistingGroupDifferentSharing_ShouldNotOverwrite()
    {
        // Arrange : le groupe existe localement non partagé, le fichier l'exporte
        // partagé. L'import ne doit ni créer, ni mettre à jour — le local prime.
        _groupRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipGroup { Id = 10, Name = "Travail", IsShared = false }]);
        var exportFile = new ExportFile
        {
            Groups = [new ExportGroup { Name = "Travail", IsShared = true }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : aucune création, aucune mise à jour.
        _groupRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()), Times.Never);
        _groupRepoMock.Verify(r => r.UpdateAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithoutIsSharedKey_ShouldCreateUnsharedGroup()
    {
        // Arrange : fichier écrit à la main sans la clé isShared (format antérieur au
        // partage) — le groupe doit être créé non partagé, comme avant.
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "groups": [{ "name": "Ancien", "isDeletable": true }]
            }
            """;
        _groupRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()))
            .Callback<ClipGroup, CancellationToken>((g, _) => g.Id = 79)
            .Returns(Task.CompletedTask);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : clé absente = false, le groupe n'est pas partagé.
        _groupRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipGroup>(g => g.Name == "Ancien" && g.IsDeletable == true && g.IsShared == false),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithTagsSection_ShouldCreateSharedTag()
    {
        // Arrange : base vide, la section contient un tag partagé.
        _tagRepoMock
            .Setup(r => r.GetOrCreateAsync("adresse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tag { Id = 42, Name = "adresse", IsShared = false });
        var exportFile = new ExportFile
        {
            Tags = [new ExportTag { Name = "adresse", IsShared = true }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : le tag est créé puis marqué partagé, une fois chacun.
        _tagRepoMock.Verify(r => r.GetOrCreateAsync("adresse", It.IsAny<CancellationToken>()), Times.Once);
        _tagRepoMock.Verify(r => r.SetSharedAsync(42, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithTagsSection_ShouldCreateUnusedTag()
    {
        // Arrange : un tag sans aucune entrée dans le fichier — la seule section
        // suffit à le créer.
        _tagRepoMock
            .Setup(r => r.GetOrCreateAsync("vide", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tag { Id = 43, Name = "vide", IsShared = false });
        var exportFile = new ExportFile
        {
            Tags = [new ExportTag { Name = "vide", IsShared = false }],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : créé, jamais marqué partagé.
        _tagRepoMock.Verify(r => r.GetOrCreateAsync("vide", It.IsAny<CancellationToken>()), Times.Once);
        _tagRepoMock.Verify(r => r.SetSharedAsync(
            It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithExistingTag_ShouldNotChangeSharing()
    {
        // Arrange : la base connaît déjà « Adresse » non partagé ; le fichier dit
        // « adresse » partagé — le local prime. « neuf », absent, doit être créé :
        // preuve que la section est parcourue malgré le tag connu.
        _tagRepoMock
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Tag { Id = 7, Name = "Adresse", IsShared = false }]);
        _tagRepoMock
            .Setup(r => r.GetOrCreateAsync("neuf", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Tag { Id = 8, Name = "neuf", IsShared = false });
        var exportFile = new ExportFile
        {
            Tags =
            [
                new ExportTag { Name = "adresse", IsShared = true },
                new ExportTag { Name = "neuf", IsShared = false },
            ],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : rien pour « adresse » (comparaison sans casse), « neuf » créé.
        _tagRepoMock.Verify(r => r.GetOrCreateAsync(
            It.Is<string>(n => string.Equals(n, "adresse", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<CancellationToken>()), Times.Never);
        _tagRepoMock.Verify(r => r.SetSharedAsync(
            It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        _tagRepoMock.Verify(r => r.GetOrCreateAsync("neuf", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithInvalidTagNames_ShouldSkipThem()
    {
        // Arrange : noms invalides — vide et avec espace — ignorés comme dans
        // ImportTagsAsync, plutôt que de faire échouer l'import.
        var exportFile = new ExportFile
        {
            Tags =
            [
                new ExportTag { Name = "", IsShared = true },
                new ExportTag { Name = "deux mots", IsShared = true },
            ],
            Entries = [],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : aucun tag créé.
        _tagRepoMock.Verify(r => r.GetOrCreateAsync(
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithoutGroupsSection_ShouldKeepLegacyOnTheFlyCreation()
    {
        // Arrange : fichier v1 ancien sans section « groups », un groupe référencé
        // uniquement par une entrée. Doit être créé à la volée avec IsDeletable=true
        // (comportement historique, non-régression).
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "entries": [
                    { "content": "hello", "groupName": "LegacyGroup" }
                ]
            }
            """;
        _groupRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipGroup>(), It.IsAny<CancellationToken>()))
            .Callback<ClipGroup, CancellationToken>((g, _) => g.Id = 55)
            .Returns(Task.CompletedTask);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : création à la volée avec le défaut IsDeletable=true.
        _groupRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipGroup>(g => g.Name == "LegacyGroup" && g.IsDeletable == true),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithInvalidJson_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var path = CreateTempFile("{ invalid json }");
        var sut = CreateSut();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ImportAsync(path));
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithVersion2File_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var path = CreateTempFile("""{ "version": 2, "entries": [] }""");
        var sut = CreateSut();

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ImportAsync(path));
        Assert.Contains("Unsupported file format", ex.Message);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithOneFailingEntry_ShouldContinueAndReportFailed()
    {
        // Arrange
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry { Content = "one", CapturedAt = DateTime.UtcNow.AddMinutes(-1) },
                new ExportEntry { Content = "two", CapturedAt = DateTime.UtcNow.AddMinutes(-2) },
                new ExportEntry { Content = null!, CapturedAt = DateTime.UtcNow.AddMinutes(-3) },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        Assert.Equal(2, result.Imported);
        Assert.Equal(1, result.Failed);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithTags_ShouldAddValidTagsAndSkipInvalid()
    {
        // Arrange
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry
                {
                    Content = "hello", CapturedAt = DateTime.UtcNow,
                    Tags = ["prod", "front", "bad tag", ""],
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : tags valides ajoutés, tags invalides (espace / vide) ignorés
        _tagRepoMock.Verify(r => r.AddTagToEntryAsync(It.IsAny<int>(), "prod", It.IsAny<CancellationToken>()), Times.Once);
        _tagRepoMock.Verify(r => r.AddTagToEntryAsync(It.IsAny<int>(), "front", It.IsAny<CancellationToken>()), Times.Once);
        _tagRepoMock.Verify(r => r.AddTagToEntryAsync(
            It.IsAny<int>(), It.Is<string>(s => s.Contains(' ') || s.Length == 0), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithUnknownRuleId_ShouldAddRule()
    {
        // Arrange : dépôt vide, fichier portant une règle complète.
        var ruleId = Guid.Parse("12345678-1234-1234-1234-1234567890ab");
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule
                {
                    Id = ruleId,
                    Name = "Espaces multiples",
                    Pattern = @"\s+",
                    Replacement = " ",
                    IsRegex = true,
                    IgnoreCase = false,
                    Multiline = true,
                    Singleline = false,
                    IsEnabled = false,
                    ExecutionMode = ExecutionMode.Systematique,
                    Order = 3,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : une écriture, la règle importée vérifiée propriété par propriété,
        // LastUsedAt null (absent du format).
        Assert.Equal(1, result.ImportedRules);
        Assert.Equal(0, result.ImportedScripts);
        _transformRuleRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(saved);
        var rule = Assert.Single(saved!);
        Assert.Equal(ruleId, rule.Id);
        Assert.Equal("Espaces multiples", rule.Name);
        Assert.Equal(@"\s+", rule.Pattern);
        Assert.Equal(" ", rule.Replacement);
        Assert.True(rule.IsRegex);
        Assert.False(rule.IgnoreCase);
        Assert.True(rule.Multiline);
        Assert.False(rule.Singleline);
        Assert.False(rule.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, rule.ExecutionMode);
        Assert.Equal(3, rule.Order);
        Assert.Null(rule.LastUsedAt);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithKnownRuleId_ShouldKeepLocalRule()
    {
        // Arrange : le dépôt connaît déjà la règle (Id X, nom local, LastUsedAt non
        // nul) ; le fichier porte le même Id avec un autre nom. L'existant prime.
        var ruleId = Guid.NewGuid();
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule { Id = ruleId, Name = "Locale", LastUsedAt = DateTime.UtcNow },
        });
        var exportFile = new ExportFile
        {
            TransformRules = [new ExportRule { Id = ruleId, Name = "Importée" }],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : aucune écriture — la règle locale est conservée telle quelle.
        _transformRuleRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, result.ImportedRules);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithMixOfKnownAndUnknownRules_ShouldAppendOnlyUnknown()
    {
        // Arrange : une règle connue en base ; le fichier la porte plus deux inconnues.
        var knownId = Guid.NewGuid();
        var firstNewId = Guid.NewGuid();
        var secondNewId = Guid.NewGuid();
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule { Id = knownId, Name = "Locale" },
        });
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule { Id = knownId, Name = "Connue" },
                new ExportRule { Id = firstNewId, Name = "Nouvelle 1" },
                new ExportRule { Id = secondNewId, Name = "Nouvelle 2" },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : l'existante d'abord (inchangée), puis les deux ajoutées.
        Assert.Equal(2, result.ImportedRules);
        Assert.NotNull(saved);
        Assert.Equal(3, saved!.Count);
        Assert.Equal(knownId, saved[0].Id);
        Assert.Equal("Locale", saved[0].Name);
        Assert.Equal(firstNewId, saved[1].Id);
        Assert.Equal(secondNewId, saved[2].Id);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithUnknownScriptId_ShouldAddScript()
    {
        // Arrange : dépôt vide, fichier portant un script complet.
        var scriptId = Guid.Parse("87654321-4321-4321-4321-ba9876543210");
        var exportFile = new ExportFile
        {
            Scripts =
            [
                new ExportScript
                {
                    Id = scriptId,
                    Name = "Majuscules",
                    Code = "return text.toUpperCase();",
                    IsEnabled = false,
                    ExecutionMode = ExecutionMode.Systematique,
                    Order = 5,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<ClypherScript>? saved = null;
        _scriptRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ClypherScript>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : une écriture, le script importé vérifié propriété par propriété,
        // LastUsedAt null (absent du format).
        Assert.Equal(1, result.ImportedScripts);
        Assert.Equal(0, result.ImportedRules);
        _scriptRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(saved);
        var script = Assert.Single(saved!);
        Assert.Equal(scriptId, script.Id);
        Assert.Equal("Majuscules", script.Name);
        Assert.Equal("return text.toUpperCase();", script.Code);
        Assert.False(script.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, script.ExecutionMode);
        Assert.Equal(5, script.Order);
        Assert.Null(script.LastUsedAt);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithKnownScriptId_ShouldKeepLocalScript()
    {
        // Arrange : le dépôt connaît déjà le script ; le fichier porte le même Id.
        var scriptId = Guid.NewGuid();
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new ClypherScript { Id = scriptId, Name = "Local", LastUsedAt = DateTime.UtcNow },
        });
        var exportFile = new ExportFile
        {
            Scripts = [new ExportScript { Id = scriptId, Name = "Importé" }],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : aucune écriture — le script local est conservé tel quel.
        _scriptRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, result.ImportedScripts);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithoutRulesOrScriptsSection_ShouldNotTouchRepositories()
    {
        // Arrange : fichier v1 ancien, sans les clés transformRules ni scripts.
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "entries": [
                    { "content": "hello", "contentType": "Text", "capturedAt": "2026-01-01T00:00:00Z" }
                ]
            }
            """;
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : l'entrée s'importe, les dépôts de règles/scripts restent intouchés.
        _clipboardRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Once);
        _transformRuleRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()), Times.Never);
        _scriptRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.ImportedRules);
        Assert.Equal(0, result.ImportedScripts);
    }

    [Fact]
    public async Task ImportExportService_ImportAsync_WithRuleWithoutId_ShouldAssignNewId()
    {
        // Arrange : règle sans clé id (fichier retouché à la main) : un Id doit être
        // généré plutôt que de laisser Guid.Empty se dupliquer.
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "transformRules": [
                    { "name": "Sans id", "pattern": "p", "replacement": "r" }
                ]
            }
            """;
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert
        Assert.Equal(1, result.ImportedRules);
        Assert.NotNull(saved);
        var rule = Assert.Single(saved!);
        Assert.NotEqual(Guid.Empty, rule.Id);
    }

    [Fact]
    public async Task ImportExportService_ExportThenImport_ShouldPreserveRulesAndScripts()
    {
        // Arrange : deux règles et deux scripts en base, exportés puis réimportés sur
        // des dépôts vides — l'aller-retour ne doit rien perdre.
        var ruleA = new TransformRule { Name = "Règle A", Pattern = "a", Replacement = "b", Order = 0 };
        var ruleB = new TransformRule
        {
            Name = "Règle B",
            Pattern = "c",
            Replacement = "d",
            IsRegex = true,
            IgnoreCase = false,
            Multiline = true,
            Singleline = false,
            IsEnabled = false,
            ExecutionMode = ExecutionMode.Systematique,
            Order = 1,
        };
        var scriptA = new ClypherScript { Name = "Script A", Code = "return input;", Order = 0 };
        var scriptB = new ClypherScript
        {
            Name = "Script B",
            Code = "return input.trim();",
            IsEnabled = false,
            ExecutionMode = ExecutionMode.Systematique,
            Order = 1,
        };
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[] { ruleA, ruleB });
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[] { scriptA, scriptB });
        var path = CreateTempFile();
        var sut = CreateSut();
        await sut.ExportAsync(path, [], []);

        // Act : réimport du même fichier sur des dépôts vides.
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(Array.Empty<TransformRule>());
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(Array.Empty<ClypherScript>());
        List<TransformRule>? savedRules = null;
        List<ClypherScript>? savedScripts = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => savedRules = list.ToList())
            .Returns(Task.CompletedTask);
        _scriptRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ClypherScript>, CancellationToken>((list, _) => savedScripts = list.ToList())
            .Returns(Task.CompletedTask);
        var result = await sut.ImportAsync(path);

        // Assert : les quatre éléments reviennent avec leurs Id et leurs propriétés.
        Assert.Equal(2, result.ImportedRules);
        Assert.Equal(2, result.ImportedScripts);
        Assert.NotNull(savedRules);
        Assert.NotNull(savedScripts);
        Assert.Equal(ruleA.Id, savedRules!.Single(r => r.Name == "Règle A").Id);
        Assert.Equal(ruleA.Pattern, savedRules.Single(r => r.Name == "Règle A").Pattern);
        Assert.Equal(ruleB.Id, savedRules.Single(r => r.Name == "Règle B").Id);
        Assert.True(savedRules.Single(r => r.Name == "Règle B").IsRegex);
        Assert.Equal(scriptA.Id, savedScripts!.Single(s => s.Name == "Script A").Id);
        Assert.Equal(scriptA.Code, savedScripts.Single(s => s.Name == "Script A").Code);
        Assert.Equal(scriptB.Id, savedScripts.Single(s => s.Name == "Script B").Id);
        Assert.Equal(ExecutionMode.Systematique, savedScripts.Single(s => s.Name == "Script B").ExecutionMode);
    }

    [Fact]
    public async Task ImportAsync_AutomaticRule_IsImportedDisabledByDefault()
    {
        // Arrange : the file brings an enabled systematic rule, which would rewrite
        // every paste without the user having accepted it.
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule
                {
                    Name = "Réécriture",
                    Pattern = "a",
                    Replacement = "b",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.Systematique,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : imported, hence counted, but disabled ; the mode is left as in the file.
        Assert.Equal(1, result.ImportedRules);
        Assert.NotNull(saved);
        var rule = Assert.Single(saved!);
        Assert.False(rule.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, rule.ExecutionMode);
    }

    [Fact]
    public async Task ImportAsync_AutomaticScript_IsImportedDisabledByDefault()
    {
        // Arrange : same as above with an enabled systematic script.
        var exportFile = new ExportFile
        {
            Scripts =
            [
                new ExportScript
                {
                    Name = "Majuscules",
                    Code = "return text.toUpperCase();",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.Systematique,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<ClypherScript>? saved = null;
        _scriptRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ClypherScript>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : imported, hence counted, but disabled ; the mode is left as in the file.
        Assert.Equal(1, result.ImportedScripts);
        Assert.NotNull(saved);
        var script = Assert.Single(saved!);
        Assert.False(script.IsEnabled);
        Assert.Equal(ExecutionMode.Systematique, script.ExecutionMode);
    }

    [Fact]
    public async Task ImportAsync_UnknownExecutionModeNumber_IsImportedDisabledByDefault()
    {
        // Arrange : a hand-edited file with an execution mode outside the enumeration.
        // The converter accepts the number, so only an explicit on-demand mode is trusted.
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "transformRules": [
                    { "name": "Inconnue", "pattern": "a", "replacement": "b", "isEnabled": true, "executionMode": 7 }
                ]
            }
            """;
        List<TransformRule>? saved = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => saved = list.ToList())
            .Returns(Task.CompletedTask);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : imported but disabled ; the unknown mode is kept as read.
        Assert.Equal(1, result.ImportedRules);
        Assert.NotNull(saved);
        var rule = Assert.Single(saved!);
        Assert.False(rule.IsEnabled);
        Assert.Equal((ExecutionMode)7, rule.ExecutionMode);
    }

    [Fact]
    public async Task ImportAsync_AutomaticTransformations_AreEnabledWhenAccepted()
    {
        // Arrange : an enabled systematic rule and script, the user having agreed to them.
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule
                {
                    Name = "Réécriture",
                    Pattern = "a",
                    Replacement = "b",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.Systematique,
                },
            ],
            Scripts =
            [
                new ExportScript
                {
                    Name = "Majuscules",
                    Code = "return text.toUpperCase();",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.Systematique,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<TransformRule>? savedRules = null;
        List<ClypherScript>? savedScripts = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => savedRules = list.ToList())
            .Returns(Task.CompletedTask);
        _scriptRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ClypherScript>, CancellationToken>((list, _) => savedScripts = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path, enableAutomaticTransformations: true);

        // Assert : both are imported with the state of the file.
        Assert.Equal(1, result.ImportedRules);
        Assert.Equal(1, result.ImportedScripts);
        Assert.True(Assert.Single(savedRules!).IsEnabled);
        Assert.True(Assert.Single(savedScripts!).IsEnabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAsync_OnDemandTransformations_KeepTheirEnabledState(bool enableAutomaticTransformations)
    {
        // Arrange : on-demand items and disabled ones keep the state of the file,
        // whether or not the user agreed to the automatic ones.
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule
                {
                    Name = "À la demande",
                    Pattern = "a",
                    Replacement = "b",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.ALaDemande,
                },
                new ExportRule
                {
                    Name = "Désactivée",
                    Pattern = "c",
                    Replacement = "d",
                    IsEnabled = false,
                    ExecutionMode = ExecutionMode.Systematique,
                },
            ],
            Scripts =
            [
                new ExportScript
                {
                    Name = "Trim",
                    Code = "return text.trim();",
                    IsEnabled = true,
                    ExecutionMode = ExecutionMode.ALaDemande,
                },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        List<TransformRule>? savedRules = null;
        List<ClypherScript>? savedScripts = null;
        _transformRuleRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TransformRule>, CancellationToken>((list, _) => savedRules = list.ToList())
            .Returns(Task.CompletedTask);
        _scriptRepoMock
            .Setup(r => r.ReplaceAllAsync(It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ClypherScript>, CancellationToken>((list, _) => savedScripts = list.ToList())
            .Returns(Task.CompletedTask);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path, enableAutomaticTransformations);

        // Assert : the on-demand ones stay enabled, the disabled one stays disabled.
        Assert.Equal(2, result.ImportedRules);
        Assert.Equal(1, result.ImportedScripts);
        Assert.NotNull(savedRules);
        Assert.NotNull(savedScripts);
        Assert.True(savedRules!.Single(r => r.Name == "À la demande").IsEnabled);
        Assert.False(savedRules.Single(r => r.Name == "Désactivée").IsEnabled);
        Assert.True(Assert.Single(savedScripts!).IsEnabled);
    }

    [Fact]
    public async Task CountNewAutomaticTransformations_IgnoresKnownDisabledAndOnDemand()
    {
        // Arrange : nine items, of which three would add an automatic transformation:
        // the new systematic rule, the new systematic script and the rule without Id.
        // A known Id counts for nothing, whatever its state in the file.
        var knownRuleId = Guid.NewGuid();
        var knownScriptId = Guid.NewGuid();
        _transformRuleRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new TransformRule { Id = knownRuleId, Name = "Locale" },
        });
        _scriptRepoMock.Setup(r => r.GetAll()).Returns(new[]
        {
            new ClypherScript { Id = knownScriptId, Name = "Local" },
        });
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule { Id = Guid.NewGuid(), Name = "Nouvelle auto", Pattern = "a", Replacement = "b", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
                new ExportRule { Id = knownRuleId, Name = "Connue auto", Pattern = "a", Replacement = "b", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
                new ExportRule { Id = Guid.NewGuid(), Name = "Nouvelle désactivée", Pattern = "a", Replacement = "b", IsEnabled = false, ExecutionMode = ExecutionMode.Systematique },
                new ExportRule { Id = Guid.NewGuid(), Name = "Nouvelle à la demande", Pattern = "a", Replacement = "b", IsEnabled = true, ExecutionMode = ExecutionMode.ALaDemande },
                new ExportRule { Name = "Sans id", Pattern = "a", Replacement = "b", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
            ],
            Scripts =
            [
                new ExportScript { Id = Guid.NewGuid(), Name = "Nouveau auto", Code = "return text;", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
                new ExportScript { Id = knownScriptId, Name = "Connu auto", Code = "return text;", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
                new ExportScript { Id = Guid.NewGuid(), Name = "Nouveau désactivé", Code = "return text;", IsEnabled = false, ExecutionMode = ExecutionMode.Systematique },
                new ExportScript { Id = Guid.NewGuid(), Name = "Nouveau à la demande", Code = "return text;", IsEnabled = true, ExecutionMode = ExecutionMode.ALaDemande },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var count = await sut.CountNewAutomaticTransformationsAsync(path);

        // Assert
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task CountNewAutomaticTransformations_WritesNothing()
    {
        // Arrange : a file whose automatic rule and script an import would write.
        var exportFile = new ExportFile
        {
            TransformRules =
            [
                new ExportRule { Name = "Réécriture", Pattern = "a", Replacement = "b", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
            ],
            Scripts =
            [
                new ExportScript { Name = "Majuscules", Code = "return text.toUpperCase();", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var count = await sut.CountNewAutomaticTransformationsAsync(path);

        // Assert : both are seen, yet no rule, script or entry is written.
        Assert.Equal(2, count);
        _transformRuleRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<CancellationToken>()), Times.Never);
        _scriptRepoMock.Verify(r => r.ReplaceAllAsync(
            It.IsAny<IEnumerable<ClypherScript>>(), It.IsAny<CancellationToken>()), Times.Never);
        _clipboardRepoMock.Verify(r => r.AddAsync(
            It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExportAsync_WritesWorkspaceNameAndSection()
    {
        // Arrange : le défaut et « Tests » actifs, une entrée dans chacun. Le défaut
        // ne porte jamais de nom dans le fichier — c'est le marqueur i18n du format.
        _workspaceRepoMock
            .Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Workspace>
            {
                new() { Id = Workspace.DefaultId },
                new() { Id = 2, Name = "Tests", Color = "#0063B1" },
            });
        var entries = new List<ClipboardEntry>
        {
            new() { Id = 1, Content = "general", CapturedAt = DateTime.UtcNow },
            new() { Id = 2, Content = "en tests", CapturedAt = DateTime.UtcNow, WorkspaceId = 2 },
        };
        var path = CreateTempFile();
        var sut = CreateSut();

        // Act
        await sut.ExportAsync(path, entries, []);

        // Assert : une seule occurrence de workspaceName (celle de « Tests »),
        // la section ne contient que « Tests » avec sa couleur.
        var json = await File.ReadAllTextAsync(path);
        Assert.Single(WorkspaceNameKey.Matches(json));
        Assert.Contains("\"workspaceName\": \"Tests\"", json);
        var file = JsonSerializer.Deserialize<ExportFile>(json, CamelCaseInsensitiveOptions);
        Assert.NotNull(file);
        var section = Assert.Single(file!.Workspaces);
        Assert.Equal("Tests", section.Name);
        Assert.Equal("#0063B1", section.Color);
        Assert.Null(file.Entries.Single(e => e.Content == "general").WorkspaceName);
        Assert.Equal("Tests", file.Entries.Single(e => e.Content == "en tests").WorkspaceName);
    }

    [Fact]
    public async Task ImportAsync_CreatesUnknownWorkspaceWithFileColor()
    {
        // Arrange : « Tests » inconnu de la base, exporté avec sa couleur.
        _workspaceRepoMock
            .Setup(r => r.AddAsync(It.IsAny<Workspace>(), It.IsAny<CancellationToken>()))
            .Callback<Workspace, CancellationToken>((w, _) => w.Id = 7)
            .Returns(Task.CompletedTask);
        var exportFile = new ExportFile
        {
            Workspaces = [new ExportWorkspace { Name = "Tests", Color = "#CA5010" }],
            Entries = [new ExportEntry { Content = "hello", CapturedAt = DateTime.UtcNow, WorkspaceName = "Tests" }],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var sut = CreateSut();

        // Act
        await sut.ImportAsync(path);

        // Assert : création avec la couleur du fichier, entrée dirigée vers l'id neuf.
        _workspaceRepoMock.Verify(r => r.AddAsync(
            It.Is<Workspace>(w => w.Name == "Tests" && w.Color == "#CA5010"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(inserted);
        Assert.Equal(7, inserted!.WorkspaceId);
    }

    [Fact]
    public async Task ImportAsync_RestoresDeletedWorkspaceThenImportsIntoIt()
    {
        // Arrange : « Tests » en corbeille (nom réservé) ; deux entrées à y importer.
        _workspaceRepoMock
            .Setup(r => r.GetDeletedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Workspace>
            {
                new() { Id = 5, Name = "Tests", DeletedAt = DateTime.Now.AddDays(-1) },
            });
        var exportFile = new ExportFile
        {
            Workspaces = [new ExportWorkspace { Name = "Tests", Color = "#D13438" }],
            Entries =
            [
                new ExportEntry { Content = "un", CapturedAt = DateTime.UtcNow.AddMinutes(-1), WorkspaceName = "Tests" },
                new ExportEntry { Content = "deux", CapturedAt = DateTime.UtcNow.AddMinutes(-2), WorkspaceName = "Tests" },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : restauré une seule fois malgré deux entrées, aucune recréation,
        // les deux entrées atterrissent dans l'id restauré.
        _workspaceRepoMock.Verify(r => r.RestoreAsync(5, It.IsAny<CancellationToken>()), Times.Once);
        _workspaceRepoMock.Verify(r => r.AddAsync(It.IsAny<Workspace>(), It.IsAny<CancellationToken>()), Times.Never);
        _clipboardRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipboardEntry>(e => e.WorkspaceId == 5),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal(2, result.Imported);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportAsync_EntriesRestoredWithWorkspace_AreNotReimported(bool withSection)
    {
        // Arrange : « Tests » en corbeille avec son entrée « un » ; la restauration la
        // rend active. Le fichier la réimporte, avec ou sans section « workspaces ».
        var capturedAt = DateTime.UtcNow.AddMinutes(-1);
        var restored = false;
        _workspaceRepoMock
            .Setup(r => r.GetDeletedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Workspace> { new() { Id = 5, Name = "Tests", DeletedAt = DateTime.Now } });
        _workspaceRepoMock
            .Setup(r => r.RestoreAsync(5, It.IsAny<CancellationToken>()))
            .Callback(() => restored = true)
            .Returns(Task.CompletedTask);
        _clipboardRepoMock
            .Setup(r => r.GetActiveEntriesForExportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => restored
                ? [new ClipboardEntry { Id = 1, Content = "un", CapturedAt = capturedAt, WorkspaceId = 5 }]
                : []);
        var exportFile = new ExportFile
        {
            Workspaces = withSection ? [new ExportWorkspace { Name = "Tests" }] : [],
            Entries = [new ExportEntry { Content = "un", CapturedAt = capturedAt, WorkspaceName = "Tests" }],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : l'entrée revenue avec le workspace compte comme existante.
        _clipboardRepoMock.Verify(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Skipped);
    }

    [Fact]
    public async Task ImportAsync_OldFileWithoutWorkspace_GoesToDefault()
    {
        // Arrange : fichier v1 exporté avant les workspaces — aucune trace de workspace.
        var json = """
            {
                "version": 1,
                "exportedAt": "2026-01-01T00:00:00Z",
                "entries": [
                    { "content": "hello", "contentType": "Text", "capturedAt": "2026-01-01T00:00:00Z" }
                ]
            }
            """;
        ClipboardEntry? inserted = null;
        _clipboardRepoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((e, _) => inserted = e);
        var path = CreateTempFile(json);
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : entrée dans le défaut, aucun workspace créé ni restauré.
        Assert.NotNull(inserted);
        Assert.Equal(Workspace.DefaultId, inserted!.WorkspaceId);
        _workspaceRepoMock.Verify(r => r.AddAsync(It.IsAny<Workspace>(), It.IsAny<CancellationToken>()), Times.Never);
        _workspaceRepoMock.Verify(r => r.RestoreAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(1, result.Imported);
    }

    [Fact]
    public async Task ImportAsync_DeduplicatesPerWorkspace()
    {
        // Arrange : « dup » existe déjà dans le défaut ; « Tests » est actif. Le même
        // (contenu, date) importé dans « Tests » passe, importé dans le défaut saute.
        var capturedAt = DateTime.UtcNow.AddMinutes(-1);
        _clipboardRepoMock
            .Setup(r => r.GetActiveEntriesForExportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ClipboardEntry { Id = 1, Content = "dup", CapturedAt = capturedAt, WorkspaceId = Workspace.DefaultId }]);
        _workspaceRepoMock
            .Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Workspace>
            {
                new() { Id = Workspace.DefaultId },
                new() { Id = 2, Name = "Tests" },
            });
        var exportFile = new ExportFile
        {
            Entries =
            [
                new ExportEntry { Content = "dup", CapturedAt = capturedAt, WorkspaceName = "Tests" },
                new ExportEntry { Content = "dup", CapturedAt = capturedAt },
            ],
        };
        var path = CreateTempFile(JsonSerializer.Serialize(exportFile, CamelCaseOptions));
        var sut = CreateSut();

        // Act
        var result = await sut.ImportAsync(path);

        // Assert : seule la entrée de « Tests » est insérée, celle du défaut saute.
        _clipboardRepoMock.Verify(r => r.AddAsync(
            It.Is<ClipboardEntry>(e => e.WorkspaceId == 2),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Skipped);
    }
}
