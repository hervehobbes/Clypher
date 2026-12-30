namespace Clypher.Models;

/// <summary>Format du <see cref="ClipboardEntry.Content"/> d'une entrée
/// <see cref="ContentType.Files"/> : un chemin par ligne, séparés par « \n » seul.</summary>
public static class FileListContent
{
    /// <summary>Séparateur des chemins dans <see cref="ClipboardEntry.Content"/>.</summary>
    public const char Separator = '\n';

    /// <summary>Joint des chemins en contenu d'entrée <see cref="ContentType.Files"/>.</summary>
    public static string Join(IEnumerable<string> paths) => string.Join(Separator, paths);

    /// <summary>Découpe un contenu d'entrée <see cref="ContentType.Files"/> en chemins :
    /// « \r » final retiré, lignes vides écartées.</summary>
    public static string[] Split(string content) =>
        content
            .Split(Separator)
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0)
            .ToArray();
}
