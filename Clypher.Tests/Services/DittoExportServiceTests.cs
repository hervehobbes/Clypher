using System.IO;
using System.IO.Compression;
using System.Text;
using Clypher.Models;
using Clypher.Services;
using Microsoft.Data.Sqlite;
using Moq;

namespace Clypher.Tests.Services;

public class DittoExportServiceTests : IDisposable
{
    private readonly Mock<IClipboardRepository> _repoMock = new();
    private readonly List<ClipboardEntry> _entrees = [];
    private readonly string _dossierTemp =
        Path.Combine(Path.GetTempPath(), "clypher-tests-dto-export-" + Guid.NewGuid().ToString("N"));

    public DittoExportServiceTests()
    {
        _repoMock
            .Setup(r => r.GetActiveEntriesForExportAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_entrees);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dossierTemp))
        {
            Directory.Delete(_dossierTemp, recursive: true);
        }
        GC.SuppressFinalize(this);
    }

    private DittoExportService CreateSut() => new(_repoMock.Object);

    private static ClipboardEntry Texte(string contenu, DateTime? capture = null) => new()
    {
        Content = contenu,
        ContentType = ContentType.Text,
        CapturedAt = capture ?? new DateTime(2026, 1, 1, 12, 0, 0),
    };

    private async Task<(string Chemin, DittoExportReport Rapport)> Exporter()
    {
        Directory.CreateDirectory(_dossierTemp);
        var chemin = Path.Combine(_dossierTemp, "export.dto");
        var rapport = await CreateSut().ExportAsync(chemin);
        return (chemin, rapport);
    }

    private static SqliteConnection OuvrirDto(string chemin)
    {
        // Pooling=False : le handle ne doit pas survivre à la connexion, sinon le
        // Dispose de la classe ne peut pas supprimer le dossier temporaire.
        var connection = new SqliteConnection($"Data Source={chemin};Mode=ReadOnly;Pooling=False");
        connection.Open();
        return connection;
    }

    private static List<T> Lire<T>(string chemin, string sql, Func<SqliteDataReader, T> mapper)
    {
        using var connection = OuvrirDto(chemin);
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // sql ne vient que de littéraux et d'identifiants entiers du test
        command.CommandText = sql;
#pragma warning restore CA2100
        var lignes = new List<T>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) lignes.Add(mapper(reader));
        return lignes;
    }

    private static List<(long Id, long lVersion, string mText)> LireMains(string chemin) =>
        Lire(chemin, "SELECT lID, lVersion, mText FROM Main ORDER BY lID",
            r => (r.GetInt64(0), r.GetInt64(1), r.GetString(2)));

    private static List<(long ParentId, string Format, long OriginalSize, byte[] Blob)> LireDatas(string chemin) =>
        Lire(chemin, "SELECT lParentID, strClipBoardFormat, lOriginalSize, ooData FROM Data ORDER BY lID",
            r => (r.GetInt64(0), r.GetString(1), r.GetInt64(2), (byte[])r.GetValue(3)));

    private static byte[] Decompresser(byte[] blob)
    {
        using var zlib = new ZLibStream(new MemoryStream(blob), CompressionMode.Decompress);
        using var sortie = new MemoryStream();
        zlib.CopyTo(sortie);
        return sortie.ToArray();
    }

    /// <summary>Décode les octets UTF-16 en retirant le terminateur (2 octets nuls).</summary>
    private static string VersTexte(byte[] octets) => Encoding.Unicode.GetString(octets, 0, octets.Length - 2);

    [Fact]
    public async Task Export_CreeLeSchemaAttendu()
    {
        _entrees.Add(Texte("a"));
        var (chemin, _) = await Exporter();

        // Tables utilisateurs exactement Main et Data (sqlite_sequence, interne à
        // AUTOINCREMENT, exclue) ; ni index ni trigger.
        var objets = Lire(chemin,
            "SELECT type, name FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name",
            r => (r.GetString(0), r.GetString(1)));
        Assert.Equal([("table", "Data"), ("table", "Main")], objets);

        var indexEtTriggers = Lire(chemin,
            "SELECT COUNT(*) FROM sqlite_master WHERE type IN ('index', 'trigger')",
            r => r.GetInt64(0));
        Assert.Equal(0L, Assert.Single(indexEtTriggers));

        var colonnesMain = Lire(chemin, "PRAGMA table_info(Main)",
            r => (r.GetString(1), r.GetString(2)));
        Assert.Equal([("lID", "INTEGER"), ("lVersion", "INTEGER"), ("mText", "TEXT")], colonnesMain);

        var colonnesData = Lire(chemin, "PRAGMA table_info(Data)",
            r => (r.GetString(1), r.GetString(2)));
        Assert.Equal(
        [
            ("lID", "INTEGER"), ("lParentID", "INTEGER"), ("strClipBoardFormat", "TEXT"),
            ("lOriginalSize", "INTEGER"), ("ooData", "BLOB"),
        ], colonnesData);

        Assert.Equal(1L, Assert.Single(LireMains(chemin)).lVersion);
    }

    [Fact]
    public async Task Export_TexteRelisibleApresDecompressionZlib()
    {
        // 96 caractères une fois aplatis : sert aussi la vérification du libellé tronqué.
        var contenu = "aa\r\nbb " + new string('c', 90);
        _entrees.Add(Texte(contenu));
        var (chemin, _) = await Exporter();

        var data = Assert.Single(LireDatas(chemin));

        // Format déclaré à Ditto : CF_UNICODETEXT, texte tel quel.
        Assert.Equal("CF_UNICODETEXT", data.Format);

        var octets = Decompresser(data.Blob);
        // lOriginalSize == taille décompressée, terminateur compris (c'est la taille
        // du buffer que Ditto alloue pour uncompress()).
        Assert.Equal(data.OriginalSize, octets.Length);
        Assert.Equal(contenu, VersTexte(octets));

        // Terminateur : deux octets nuls finaux, rien de plus.
        Assert.Equal(0, octets[^1]);
        Assert.Equal(0, octets[^2]);
        Assert.Equal(Encoding.Unicode.GetByteCount(contenu) + 2, octets.Length);

        // mText : libellé une ligne, blancs aplatis, coupé à 80 caractères + "...".
        var main = Assert.Single(LireMains(chemin));
        Assert.Equal("aa bb " + new string('c', 74) + "...", main.mText);
    }

    [Fact]
    public async Task Export_EcritDuPlusRecentAuPlusAncien()
    {
        // Ordre du repository : du plus récent au plus ancien.
        var heure = new DateTime(2026, 1, 1, 12, 0, 0);
        _entrees.Add(Texte("recent", heure));
        _entrees.Add(Texte("milieu", heure.AddHours(-1)));
        _entrees.Add(Texte("ancien", heure.AddHours(-2)));
        var (chemin, _) = await Exporter();

        // lID croissant = du plus récent au plus ancien : Ditto relit en lID DESC et
        // remonte chaque clip en tête, l'ordre chronologique s'en déduit.
        var mains = LireMains(chemin);
        Assert.Equal(["recent", "milieu", "ancien"], mains.Select(m => m.mText));
        Assert.Equal([1L, 2L, 3L], mains.Select(m => m.Id));
    }

    [Fact]
    public async Task Export_EntreeFichiers_UnCheminParLigne()
    {
        // Stockage Clypher d'une entrée Files : chemins joints par "\n" (App.xaml.cs).
        _entrees.Add(new ClipboardEntry
        {
            Content = @"C:\Temp\a.txt" + "\n" + @"C:\Temp\b.txt",
            ContentType = ContentType.Files,
            CapturedAt = new DateTime(2026, 1, 1),
        });
        var (chemin, _) = await Exporter();

        var data = Assert.Single(LireDatas(chemin));
        Assert.Equal(@"C:\Temp\a.txt" + "\r\n" + @"C:\Temp\b.txt", VersTexte(Decompresser(data.Blob)));
    }

    [Fact]
    public async Task Export_IgnoreLesImages_EtLesCompte()
    {
        _entrees.Add(Texte("ok"));
        _entrees.Add(new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, CapturedAt = new DateTime(2026, 1, 1) });
        _entrees.Add(new ClipboardEntry { Content = "[Image]", ContentType = ContentType.Image, CapturedAt = new DateTime(2026, 1, 1) });
        var (chemin, rapport) = await Exporter();

        Assert.Equal(new DittoExportReport(1, 2), rapport);
        Assert.Single(LireMains(chemin));
        Assert.Single(LireDatas(chemin));
    }

    [Fact]
    public async Task Export_ExclutLaCorbeille()
    {
        _entrees.Add(Texte("active"));
        var supprimee = Texte("a la corbeille");
        supprimee.DeletedAt = new DateTime(2026, 1, 2);
        _entrees.Add(supprimee);
        var (chemin, rapport) = await Exporter();

        Assert.Equal(1, rapport.EntreesExportees);
        Assert.Equal("active", Assert.Single(LireMains(chemin)).mText);
    }
}
