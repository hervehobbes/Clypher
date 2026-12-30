using System.Globalization;

namespace Clypher.Models;

/// <summary>Un fichier de journal d'erreur (ou de crash), décrit à partir de son nom de
/// fichier. <see cref="Context"/> et <see cref="FilePath"/> sont renseignés par l'appelant
/// (<c>ErrorLogReader</c>) après lecture du contenu ; la fabrique <see cref="TryFromFileName"/>
/// ne lit que le nom.</summary>
public sealed record ErrorLogEntry(string Category, DateTime Timestamp, string? Context, string FilePath, string FileName)
{
    public const string CrashCategory = "crash";
    private const string CrashPrefix = "crash-";
    private const string ErrorSuffix = "-error-";
    private const string Extension = ".log";
    private const string TimestampFormat = "yyyyMMdd-HHmmss";

    /// <summary>Reconnaît <c>{category}-error-{yyyyMMdd-HHmmss}.log</c> (ancien format à la
    /// seconde, fichiers déjà sur disque), <c>{category}-error-{yyyyMMdd-HHmmss-fff}.log</c>
    /// et sa forme suffixée <c>-fff-2</c> (anti-collision), ainsi que <c>crash-{…}.log</c>
    /// (catégorie <c>crash</c>). Rejette tout le reste, notamment les fichiers de diagnostic
    /// <c>{category}.log</c>.</summary>
    public static bool TryFromFileName(string fileName, out ErrorLogEntry? entry)
    {
        entry = null;

        if (!fileName.EndsWith(Extension, StringComparison.Ordinal))
        {
            return false;
        }

        var stem = fileName[..^Extension.Length];
        string category;
        string timestampPart;

        if (stem.StartsWith(CrashPrefix, StringComparison.Ordinal))
        {
            category = CrashCategory;
            timestampPart = stem[CrashPrefix.Length..];
        }
        else
        {
            var separatorIndex = stem.IndexOf(ErrorSuffix, StringComparison.Ordinal);
            if (separatorIndex <= 0)
            {
                return false;
            }

            category = stem[..separatorIndex];
            timestampPart = stem[(separatorIndex + ErrorSuffix.Length)..];
        }

        if (!TryParseTimestamp(timestampPart, out var timestamp))
        {
            return false;
        }

        entry = new ErrorLogEntry(category, timestamp, Context: null, FilePath: string.Empty, fileName);
        return true;
    }

    /// <summary>Accepte les trois formes d'horodatage : à la seconde (fichiers existants),
    /// à la milliseconde, et à la milliseconde suivie d'un suffixe anti-collision
    /// numérique, alors ignoré.</summary>
    private static bool TryParseTimestamp(string part, out DateTime timestamp)
    {
        timestamp = default;

        var segments = part.Split('-');
        if (segments.Length is < 2 or > 4)
        {
            return false;
        }

        if (!DateTime.TryParseExact($"{segments[0]}-{segments[1]}", TimestampFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp))
        {
            return false;
        }

        // Troisième segment : les millisecondes, exactement trois chiffres.
        if (segments.Length >= 3)
        {
            if (segments[2].Length != 3 || !segments[2].All(char.IsDigit))
            {
                return false;
            }

            timestamp = timestamp.AddMilliseconds(int.Parse(segments[2], CultureInfo.InvariantCulture));
        }

        // Quatrième segment : suffixe anti-collision, au moins un chiffre, ignoré.
        return segments.Length != 4 || (segments[3].Length > 0 && segments[3].All(char.IsDigit));
    }
}
