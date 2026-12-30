using System.IO;
using System.Text;
using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;
using Moq;

namespace Clypher.Tests.Services;

public class DittoImportServiceTests : IDisposable
{
    private readonly Mock<IClipboardRepository> _repoMock = new();
    private readonly AppSettings _settings = new();
    private readonly List<ClipboardEntry> _inserees = [];
    private readonly string _dossierTemp =
        Path.Combine(Path.GetTempPath(), "clypher-tests-ditto-" + Guid.NewGuid().ToString("N"));

    public DittoImportServiceTests()
    {
        _repoMock
            .Setup(r => r.AddAsync(It.IsAny<ClipboardEntry>(), It.IsAny<CancellationToken>()))
            .Callback<ClipboardEntry, CancellationToken>((entry, _) => _inserees.Add(entry))
            .Returns(Task.CompletedTask);
    }

    private DittoImportService CreateSut() =>
        new(_repoMock.Object, new AppSettingsService(_settings));

    /// <summary>Crée une base Ditto miniature et la remplit.</summary>
    private string CreerBase(Action<SqliteConnection> remplir)
    {
        Directory.CreateDirectory(_dossierTemp);
        var chemin = Path.Combine(_dossierTemp, "Ditto.db");
        // Pooling=False : sinon le handle poolé verrouille le fichier et le
        // Dispose de la classe ne peut pas supprimer le dossier temporaire.
        using var connection = new SqliteConnection($"Data Source={chemin};Pooling=False");
        connection.Open();

        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE Main(lID INTEGER PRIMARY KEY AUTOINCREMENT, lDate INTEGER,
              mText TEXT, lShortCut INTEGER, lDontAutoDelete INTEGER, CRC INTEGER,
              bIsGroup INTEGER, lParentID INTEGER, QuickPasteText TEXT,
              clipOrder REAL, clipGroupOrder REAL, globalShortCut INTEGER,
              lastPasteDate INTEGER, stickyClipOrder REAL, stickyClipGroupOrder REAL,
              MoveToGroupShortCut INTEGER, GlobalMoveToGroupShortCut INTEGER);

            CREATE TABLE Data(lID INTEGER PRIMARY KEY AUTOINCREMENT, lParentID INTEGER,
              strClipBoardFormat TEXT, ooData BLOB);
            """;
        create.ExecuteNonQuery();

        remplir(connection);
        return chemin;
    }

    private static void InsererMain(SqliteConnection connection, long id, long date, int bIsGroup = 0)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Main(lID, lDate, mText, bIsGroup) VALUES (@id, @date, 'tronqué', @group)";
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@date", date);
        command.Parameters.AddWithValue("@group", bIsGroup);
        command.ExecuteNonQuery();
    }

    private static void InsererData(SqliteConnection connection, long parentId, string format, byte[] blob)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Data(lParentID, strClipBoardFormat, ooData) VALUES (@parent, @format, @blob)";
        command.Parameters.AddWithValue("@parent", parentId);
        command.Parameters.AddWithValue("@format", format);
        command.Parameters.AddWithValue("@blob", blob);
        command.ExecuteNonQuery();
    }

    /// <summary>PNG 1×1 valide, en octets littéraux : pas de dépendance WPF pour le fabriquer.</summary>
    private static readonly byte[] Png1x1 =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41, 0x54,
        0x78, 0x9C, 0x62, 0x00, 0x01, 0x00, 0x00, 0x05, 0x00, 0x01,
        0x0D, 0x0A, 0x2D, 0xB4,
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    /// <summary>Blob CF_HDROP à un fichier (struct DROPFILES + liste double nul).</summary>
    private static byte[] CreerFileDrop(params string[] chemins)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(20);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(1);
        foreach (var chemin in chemins)
            writer.Write(Encoding.Unicode.GetBytes(chemin + "\0"));
        writer.Write(Encoding.Unicode.GetBytes("\0"));
        writer.Flush();
        return stream.ToArray();
    }

    [Fact]
    public async Task ImporterAsync_UnClipParType_ImporteTexteImageEtFichiers()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
            InsererMain(connection, 2, 1_700_000_001);
            InsererData(connection, 2, "PNG", Png1x1);
            InsererMain(connection, 3, 1_700_000_002);
            InsererData(connection, 3, "CF_HDROP", CreerFileDrop(@"C:\Temp\a.txt"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(3, rapport.ClipsLus);
        Assert.Equal((1, 1, 1), (rapport.TexteImporte, rapport.ImagesImportees, rapport.FichiersImportes));
        Assert.Equal(3, rapport.TotalImporte);
        Assert.All(_inserees, entry => Assert.Equal("Ditto", entry.SourceApp));
        // L'import ignore délibérément MaxHistorySize : jamais de trim.
        _repoMock.Verify(r => r.TrimAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImporterAsync_lDate_EstConvertiEnHeureLocale()
    {
        const long timeT = 1_700_000_000;
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, timeT);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
        });

        await CreateSut().ImporterAsync(chemin);

        var attendu = DateTimeOffset.FromUnixTimeSeconds(timeT).LocalDateTime;
        var entry = Assert.Single(_inserees);
        Assert.Equal(attendu, entry.CapturedAt);
    }

    [Fact]
    public async Task ImporterAsync_CaptureImagesDesactive_ImageIgnoree()
    {
        _settings.CaptureImages = false;
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "PNG", Png1x1);
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(0, rapport.TotalImporte);
        Assert.Equal(1, rapport.IgnoresPreference);
        Assert.Empty(_inserees);
    }

    [Fact]
    public async Task ImporterAsync_CaptureTextDesactive_TexteIgnore()
    {
        _settings.CaptureText = false;
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.IgnoresPreference);
        Assert.Empty(_inserees);
    }

    [Fact]
    public async Task ImporterAsync_CaptureFilesDesactive_FichiersIgnores()
    {
        _settings.CaptureFiles = false;
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_HDROP", CreerFileDrop(@"C:\Temp\a.txt"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.IgnoresPreference);
        Assert.Empty(_inserees);
    }

    [Fact]
    public async Task ImporterAsync_TexteAvecHtml_RangeLeHtml()
    {
        // Le blob « HTML Format » de Ditto est le HGLOBAL brut du presse-papiers :
        // de l'UTF-8 terminé par un nul, pas de l'UTF-16.
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
            InsererData(connection, 1, "HTML Format", Encoding.UTF8.GetBytes("<b>Bonjour</b>\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.TexteImporte);
        var entry = Assert.Single(_inserees);
        Assert.Equal("<b>Bonjour</b>", entry.HtmlData);
    }

    [Fact]
    public async Task ImporterAsync_CaptureHtmlDesactive_TexteSansHtml()
    {
        _settings.CaptureHtml = false;
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
            InsererData(connection, 1, "HTML Format", Encoding.UTF8.GetBytes("<b>Bonjour</b>\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.TexteImporte);
        var entry = Assert.Single(_inserees);
        Assert.Null(entry.HtmlData);
    }

    [Fact]
    public async Task ImporterAsync_ImageAvecHtml_PasDeHtml()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "PNG", Png1x1);
            InsererData(connection, 1, "HTML Format", Encoding.UTF8.GetBytes("<html>\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.ImagesImportees);
        var entry = Assert.Single(_inserees);
        Assert.Equal(ContentType.Image, entry.ContentType);
        Assert.Null(entry.HtmlData);
    }

    [Fact]
    public async Task ImporterAsync_FormatSeulCFDib_ClipIgnore()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_DIB", new byte[100]);
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.ClipsLus);
        Assert.Equal(1, rapport.IgnoresFormat);
        Assert.Equal(0, rapport.TotalImporte);
    }

    [Fact]
    public async Task ImporterAsync_GroupeDitto_JamaisLu()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000, bIsGroup: 1);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("dans le groupe\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(0, rapport.ClipsLus);
        Assert.Equal(0, rapport.TotalImporte);
        Assert.Empty(_inserees);
    }

    [Fact]
    public async Task ImporterAsync_DataOrpheline_Ignoree()
    {
        var chemin = CreerBase(connection =>
        {
            // lParentID = 999 n'existe pas dans Main : le JOIN l'écarte.
            InsererData(connection, 999, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("orphelin\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(0, rapport.ClipsLus);
        Assert.Equal(0, rapport.TotalImporte);
    }

    [Fact]
    public async Task ImporterAsync_BlobTexteVide_ErreurEtImportContinue()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("\0"));
            InsererMain(connection, 2, 1_700_000_001);
            InsererData(connection, 2, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Sain\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.Erreurs);
        Assert.Equal(1, rapport.TexteImporte);
        var entry = Assert.Single(_inserees);
        Assert.Equal("Sain", entry.Content);
    }

    [Fact]
    public async Task ImporterAsync_ClipTroisFormats_UneSeuleEntreeTexte()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_TEXT", Encoding.Latin1.GetBytes("ascii\0"));
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
            InsererData(connection, 1, "HTML Format", Encoding.UTF8.GetBytes("<html>\0"));
        });

        var rapport = await CreateSut().ImporterAsync(chemin);

        Assert.Equal(1, rapport.ClipsLus);
        Assert.Equal(1, rapport.TexteImporte);
        var entry = Assert.Single(_inserees);
        Assert.Equal(ContentType.Text, entry.ContentType);
        Assert.Equal("Bonjour", entry.Content);
    }

    [Fact]
    public async Task ImporterAsync_Image_PngBrutEtVignette()
    {
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "PNG", Png1x1);
        });

        await CreateSut().ImporterAsync(chemin);

        var entry = Assert.Single(_inserees);
        Assert.Equal(ContentType.Image, entry.ContentType);
        Assert.Equal("[Image]", entry.Content);
        // Le blob PNG est inséré brut, sans réencodage.
        Assert.Equal(Png1x1, entry.ImageData);
        // La vignette suit la même chaîne que la capture ; en cas d'échec elle
        // reste null sans faire échouer l'entrée — on ne teste ici que le cas
        // nominal, disponible car les tests tournent avec WPF.
        Assert.NotNull(entry.ThumbnailData);
    }

    [Fact]
    public async Task ImporterAsync_BaseOuvrantePasDePermutation_LaBaseSourceEstIntacte()
    {
        // L'import ne doit jamais écrire dans Ditto.db : vérifié par la copie
        // temporaire — la taille du fichier source ne change pas.
        var chemin = CreerBase(connection =>
        {
            InsererMain(connection, 1, 1_700_000_000);
            InsererData(connection, 1, "CF_UNICODETEXT", Encoding.Unicode.GetBytes("Bonjour\0"));
        });
        var tailleAvant = new FileInfo(chemin).Length;

        await CreateSut().ImporterAsync(chemin);

        Assert.Equal(tailleAvant, new FileInfo(chemin).Length);
    }

    [Fact]
    public void PurgerCopiesOrphelines_SupprimeLesSeulsDossiersClypherDitto()
    {
        Directory.CreateDirectory(_dossierTemp);
        var dossierA = Path.Combine(_dossierTemp, "clypher-ditto-aaa");
        Directory.CreateDirectory(dossierA);
        File.WriteAllText(Path.Combine(dossierA, "Ditto.db"), "copie en clair");
        Directory.CreateDirectory(Path.Combine(_dossierTemp, "clypher-ditto-bbb"));
        var dossierAutre = Path.Combine(_dossierTemp, "autre-dossier");
        Directory.CreateDirectory(dossierAutre);
        var fichier = Path.Combine(_dossierTemp, "clypher-ditto-fichier.txt");
        File.WriteAllText(fichier, "un fichier, pas un dossier");

        var supprimes = DittoImportService.PurgerCopiesOrphelines(_dossierTemp);

        Assert.Equal(2, supprimes);
        Assert.False(Directory.Exists(Path.Combine(_dossierTemp, "clypher-ditto-aaa")));
        Assert.False(Directory.Exists(Path.Combine(_dossierTemp, "clypher-ditto-bbb")));
        Assert.True(Directory.Exists(dossierAutre));
        Assert.True(File.Exists(fichier));
    }

    [Fact]
    public void PurgerCopiesOrphelines_DossierParentAbsent_RetourneZero()
    {
        var supprimes = DittoImportService.PurgerCopiesOrphelines(Path.Combine(_dossierTemp, "inexistant"));

        Assert.Equal(0, supprimes);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dossierTemp))
        {
            Directory.Delete(_dossierTemp, recursive: true);
        }
        GC.SuppressFinalize(this);
    }
}
