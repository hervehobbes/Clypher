namespace Clypher.Data;

/// <summary>Turns the text typed in the search box into an FTS5 MATCH expression.</summary>
internal static class FtsQuery
{
    /// <summary>Returns one quoted prefix term per whitespace-separated word, implicitly
    /// ANDed: FTS5 operators and punctuation typed by the user lose their meaning.</summary>
    public static string FromUserText(string text) =>
        string.Join(' ', text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => $"\"{word.Replace("\"", "\"\"")}\"*"));
}
