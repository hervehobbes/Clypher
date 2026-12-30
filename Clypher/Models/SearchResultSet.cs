namespace Clypher.Models;

public sealed record SearchResultSet(
    IReadOnlyList<ClipboardEntry> Entries,

    /// <summary>true si les résultats viennent (au moins en partie) du mode fuzzy.</summary>
    bool IsFuzzyResult,

    /// <summary>Nombre d'entrées scorées lors de la passe fuzzy (0 si non déclenchée).</summary>
    int FuzzyCandidatesScored
);
