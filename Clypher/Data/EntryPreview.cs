namespace Clypher.Data;

public static class EntryPreview
{
    /// <summary>Nombre maximal de caractères de l'aperçu.</summary>
    public const int MaxLength = 300;

    /// <summary>Rend les <see cref="MaxLength"/> premiers caractères de
    /// <paramref name="content"/>, sans couper une paire de substitution.</summary>
    public static string From(string content)
    {
        if (content.Length <= MaxLength) return content;
        var length = char.IsHighSurrogate(content[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return content[..length];
    }
}
