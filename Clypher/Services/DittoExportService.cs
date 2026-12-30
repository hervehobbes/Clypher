using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Clypher.Models;
using Microsoft.Data.Sqlite;

namespace Clypher.Services;

/// <summary>
/// Exporte l'historique actif vers un fichier .dto relisible par « Import Clips »
/// de Ditto : SQLite nu (jamais la base live de Ditto), une ligne Main (libellé)
/// et une ligne Data CF_UNICODETEXT compressée en zlib par entrée. Ditto relit
/// en lID DESC et remonte chaque clip en tête : l'ordre chronologique s'en
/// déduit, à condition d'écrire du plus récent au plus ancien en lID croissant.
/// </summary>
public sealed partial class DittoExportService : IDittoExportService
{
    private const string FormatUnicodeText = "CF_UNICODETEXT";
    private const int LibelleMax = 80;

    private readonly IClipboardRepository _repository;

    public DittoExportService(IClipboardRepository repository)
    {
        _repository = repository;
    }

    public async Task<DittoExportReport> ExportAsync(string filePath, CancellationToken ct = default)
    {
        var entries = await _repository.GetActiveEntriesForExportAsync(ct);

        // Un .dto préexistant ferait échouer les CREATE TABLE : l'export écrase.
        if (File.Exists(filePath)) File.Delete(filePath);

        // Connexion nue, hors DbConnectionFactory : le .dto est du SQLite en clair,
        // c'est le format attendu par Ditto — aucun PRAGMA key, jamais de chiffrement.
        // Pooling=False : sinon le handle poolé survit au Dispose et garde le fichier
        // ouvert (même constat que l'import Ditto).
        using var connection = new SqliteConnection($"Data Source={filePath};Pooling=False");
        await connection.OpenAsync(ct);
        // Cast : BeginTransactionAsync est déclaré sur DbConnection et rend un
        // DbTransaction, alors que SqliteCommand.Transaction exige le type concret.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        using (var create = connection.CreateCommand())
        {
            create.Transaction = transaction;
            create.CommandText = """
                CREATE TABLE Main(lID INTEGER PRIMARY KEY AUTOINCREMENT, lVersion INTEGER, mText TEXT);
                CREATE TABLE Data(lID INTEGER PRIMARY KEY AUTOINCREMENT, lParentID INTEGER, strClipBoardFormat TEXT, lOriginalSize INTEGER, ooData BLOB);
                """;
            await create.ExecuteNonQueryAsync(ct);
        }

        var exportees = 0;
        var imagesIgnorees = 0;
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            // La corbeille n'est jamais exportée (même garde que l'export JSON) :
            // le format ne porte pas les images, elles sont seulement comptées.
            if (entry.DeletedAt is not null) continue;
            if (entry.ContentType == ContentType.Image)
            {
                imagesIgnorees++;
                continue;
            }

            var texte = entry.ContentType == ContentType.Files
                ? ContenuFichiers(entry.Content)
                : entry.Content;

            // CF_UNICODETEXT : UTF-16LE terminé par un caractère nul (2 octets),
            // terminateur couvert par lOriginalSize — c'est lui que Ditto passe à
            // uncompress() comme taille du buffer de destination.
            var octets = new byte[Encoding.Unicode.GetByteCount(texte) + 2];
            Encoding.Unicode.GetBytes(texte, octets);

            long id;
            using (var main = connection.CreateCommand())
            {
                main.Transaction = transaction;
                main.CommandText = "INSERT INTO Main(lVersion, mText) VALUES (1, @mText); SELECT last_insert_rowid();";
                main.Parameters.AddWithValue("@mText", Libelle(entry.Content));
                id = (long)(await main.ExecuteScalarAsync(ct))!;
            }

            using (var data = connection.CreateCommand())
            {
                data.Transaction = transaction;
                data.CommandText = """
                    INSERT INTO Data(lParentID, strClipBoardFormat, lOriginalSize, ooData)
                    VALUES (@parentId, @format, @originalSize, @blob)
                    """;
                data.Parameters.AddWithValue("@parentId", id);
                data.Parameters.AddWithValue("@format", FormatUnicodeText);
                data.Parameters.AddWithValue("@originalSize", octets.Length);
                data.Parameters.AddWithValue("@blob", Compresser(octets));
                await data.ExecuteNonQueryAsync(ct);
            }

            exportees++;
        }

        await transaction.CommitAsync(ct);
        return new DittoExportReport(exportees, imagesIgnorees);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    /// <summary>Libellé une ligne affiché par Ditto : même règle de troncature que
    /// la liste Clypher (<c>TruncateConverter</c>) — blancs aplatis, coupé à
    /// 80 caractères + « ... ».</summary>
    private static string Libelle(string contenu)
    {
        var aplati = WhitespaceRegex().Replace(contenu, " ").Trim();
        return aplati.Length > LibelleMax ? aplati[..LibelleMax] + "..." : aplati;
    }

    /// <summary>Le .dto veut un chemin par ligne, séparateur « \r\n ».</summary>
    private static string ContenuFichiers(string contenu) =>
        string.Join("\r\n", FileListContent.Split(contenu));

    /// <summary>zlib (RFC 1950), pas deflate brut ni gzip : c'est le format
    /// qu'attend <c>uncompress()</c> côté Ditto.</summary>
    private static byte[] Compresser(byte[] donnees)
    {
        using var sortie = new MemoryStream();
        using (var zlib = new ZLibStream(sortie, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(donnees, 0, donnees.Length);
        }
        return sortie.ToArray();
    }
}
