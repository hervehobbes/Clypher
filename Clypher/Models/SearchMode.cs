namespace Clypher.Models;

public enum SearchMode
{
    /// <summary>FTS5 d'abord, fuzzy en fallback si moins de 3 résultats exacts.</summary>
    Auto,
    /// <summary>FTS5 uniquement.</summary>
    Exact,
    /// <summary>FuzzySharp uniquement.</summary>
    Fuzzy
}
