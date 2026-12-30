using System.IO;
using Clypher.Models;
using Microsoft.Data.Sqlite;

namespace Clypher.Services;

/// <summary>
/// Importe les clips d'une base Ditto dans l'historique Clypher. Un clip =
/// une ligne Main + N lignes Data (une par format de presse-papiers) ; la
/// décision du format à lire revient à <see cref="DittoFormatSelector"/>, le
/// décodage à <see cref="DittoBlobDecoder"/>.
/// </summary>
public sealed class DittoImportService : IDittoImportService
{
    private const string SourceApp = "Ditto";
    private const string PrefixeDossierTemp = "clypher-ditto-";

    private readonly IClipboardRepository _repository;
    private readonly AppSettingsService _settingsService;

    public DittoImportService(IClipboardRepository repository, AppSettingsService settingsService)
    {
        _repository = repository;
        _settingsService = settingsService;
    }

    /// <inheritdoc />
    /// <remarks>La base peut être ouverte par Ditto : on n'y touche jamais en
    /// écriture, et même la lecture passe par une copie temporaire (wal et shm
    /// frères compris, pour un contenu à jour).</remarks>
    public string? TrouverBaseParDefaut()
    {
        var chemin = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ditto", "Ditto.db");
        return File.Exists(chemin) ? chemin : null;
    }

    public async Task<DittoImportReport> ImporterAsync(string cheminBase, CancellationToken ct = default)
    {
        // Dossier temporaire dédié plutôt qu'un simple fichier : il reçoit aussi
        // les frères -wal/-shm, que SQLite s'attend à trouver à côté de la base.
        var dossierTemp = Path.Combine(Path.GetTempPath(), PrefixeDossierTemp + Guid.NewGuid().ToString("N"));
        var copie = Path.Combine(dossierTemp, "Ditto.db");
        try
        {
            Directory.CreateDirectory(dossierTemp);
            File.Copy(cheminBase, copie);
            foreach (var suffixe in new[] { "-wal", "-shm" })
            {
                var frere = cheminBase + suffixe;
                if (File.Exists(frere)) File.Copy(frere, copie + suffixe);
            }

            return await ImporterDepuisCopieAsync(copie, ct);
        }
        finally
        {
            try { Directory.Delete(dossierTemp, recursive: true); } catch { /* meilleur effort */ }
        }
    }

    /// <summary>Supprime les sous-dossiers <c>clypher-ditto-*</c> de
    /// <paramref name="dossierParent"/>, copies laissées par un import interrompu
    /// (crash, processus tué). Retourne le nombre de dossiers supprimés.</summary>
    /// <remarks>Au démarrage seulement : l'instance unique garantit qu'aucun import
    /// n'est en cours, ce que le timer de purge ne garantirait pas.</remarks>
    internal static int PurgerCopiesOrphelines(string dossierParent)
    {
        if (!Directory.Exists(dossierParent)) return 0;

        var supprimes = 0;
        foreach (var dossier in Directory.EnumerateDirectories(dossierParent, PrefixeDossierTemp + "*"))
        {
            try
            {
                Directory.Delete(dossier, recursive: true);
                supprimes++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Meilleur effort : retenté au prochain démarrage.
            }
        }
        return supprimes;
    }

    private async Task<DittoImportReport> ImporterDepuisCopieAsync(string chemin, CancellationToken ct)
    {
        // ReadOnly et sans PRAGMA key : la base Ditto n'est pas chiffrée, et le
        // bundle e_sqlcipher lit le clair tant qu'aucune clé n'est fournie.
        // Pooling=False : sans cela, le handle du fichier resterait ouvert après
        // Dispose et la suppression du dossier temporaire échouerait silencieusement.
        using var connection = new SqliteConnection($"Data Source={chemin};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(ct);

        // Première passe, sans les blobs : la base pèse des mégaoctets, on ne charge
        // pas tout en mémoire. Le JOIN écarte de lui-même les lignes Data orphelines
        // (résidus de suppressions).
        var clips = new Dictionary<long, (long Date, List<string> Formats)>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT m.lID, m.lDate, d.strClipBoardFormat
                FROM Main m JOIN Data d ON d.lParentID = m.lID
                WHERE m.bIsGroup = 0
                ORDER BY m.lID
                """;
            using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = reader.GetInt64(0);
                if (!clips.TryGetValue(id, out var clip))
                {
                    clip = (reader.GetInt64(1), []);
                    clips.Add(id, clip);
                }
                clip.Formats.Add(reader.GetString(2));
            }
        }

        var texte = 0;
        var images = 0;
        var fichiers = 0;
        var ignoresPreference = 0;
        var ignoresFormat = 0;
        var erreurs = 0;
        var settings = _settingsService.Current;

        foreach (var (id, clip) in clips)
        {
            ct.ThrowIfCancellationRequested();

            var selection = DittoFormatSelector.Select(clip.Formats);
            if (selection is null)
            {
                ignoresFormat++;
                continue;
            }

            var type = selection.Value.Type;
            // Règle d'admission de ClipboardService.AddEntryAsync : c'est elle
            // qui fait foi pour les types de contenus capturés.
            var autorise = type switch
            {
                ContentType.Text => settings.CaptureText,
                ContentType.Image => settings.CaptureImages,
                ContentType.Files => settings.CaptureFiles,
                _ => true,
            };
            if (!autorise)
            {
                ignoresPreference++;
                continue;
            }

            try
            {
                var blob = await LireBlobAsync(connection, id, selection.Value.Format, ct);
                var entry = ConstruireEntry(type, blob, clip.Date);
                // Content null ou vide après décodage : entrée inexploitable.
                if (entry is null)
                {
                    erreurs++;
                    continue;
                }

                if (type == ContentType.Image && entry.ImageData is { Length: > 0 } imageData)
                {
                    entry.ThumbnailData = ThumbnailGenerator.TryGenerate(imageData);
                }

                // Le HTML suit le texte, comme à la capture : jamais seul, jamais pour une
                // image ou des fichiers.
                if (type == ContentType.Text && settings.CaptureHtml
                    && DittoFormatSelector.ContainsHtml(clip.Formats)
                    && await LireBlobAsync(connection, id, DittoFormatSelector.HtmlFormat, ct) is { } htmlBlob)
                {
                    entry.HtmlData = DittoBlobDecoder.DecodeHtml(htmlBlob);
                }

                await _repository.AddAsync(entry, ct);
                switch (type)
                {
                    case ContentType.Text: texte++; break;
                    case ContentType.Image: images++; break;
                    case ContentType.Files: fichiers++; break;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Une entrée en erreur ne fait jamais échouer l'import entier.
                erreurs++;
            }
        }

        return new DittoImportReport(clips.Count, texte, images, fichiers,
            ignoresPreference, ignoresFormat, erreurs);
    }

    private static async Task<byte[]?> LireBlobAsync(SqliteConnection connection, long id, string format, CancellationToken ct)
    {
        using var command = connection.CreateCommand();
        // COLLATE NOCASE : la colonne n'a pas de collation propre (c'est l'index
        // Data_ParentId_Format qui la porte côté Ditto), et le sélecteur a promis
        // une comparaison insensible à la casse.
        command.CommandText = "SELECT ooData FROM Data WHERE lParentID = @id AND strClipBoardFormat = @fmt COLLATE NOCASE";
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@fmt", format);
        return await command.ExecuteScalarAsync(ct) as byte[];
    }

    /// <summary>Construit l'entrée Clypher d'un clip, ou null si son contenu
    /// est vide après décodage (texte vide, liste de fichiers illisible, image
    /// sans octets) — l'appelant route alors vers Erreurs.</summary>
    private static ClipboardEntry? ConstruireEntry(ContentType type, byte[]? blob, long date)
    {
        var content = type switch
        {
            ContentType.Files => DittoBlobDecoder.DecodeFileDrop(blob ?? []),
            ContentType.Image => blob is { Length: > 0 } ? "[Image]" : null,
            _ => DittoBlobDecoder.DecodeUnicodeText(blob ?? []),
        };
        if (string.IsNullOrEmpty(content)) return null;

        return new ClipboardEntry
        {
            // lDate est un time_t UTC en secondes ; Clypher stocke l'heure locale
            // (App.xaml.cs utilise DateTime.Now à la capture).
            CapturedAt = DateTimeOffset.FromUnixTimeSeconds(date).LocalDateTime,
            ContentType = type,
            SourceApp = SourceApp,
            IsPinned = false,
            GroupId = null,
            Content = content,
            // Le blob PNG brut, sans réencodage : la signature a déjà été vérifiée
            // sur la base réelle (cf. DittoFormatSelector).
            ImageData = type == ContentType.Image && blob is { Length: > 0 } ? blob : null,
        };
    }
}
