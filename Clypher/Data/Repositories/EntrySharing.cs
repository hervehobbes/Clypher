namespace Clypher.Data.Repositories;

/// <summary>Fragments SQL de la règle de partage entre workspaces (ARCHITECTURE.md, « Workspaces and sharing »).
/// Le paramètre entry est l'alias, ou le nom de table, de clipboard_entry dans la requête
/// appelante : une constante du code, jamais une valeur.</summary>
internal static class EntrySharing
{
    /// <summary>Vrai si l'entrée est dans un groupe partagé ou porte un tag partagé.
    /// COALESCE : group_id NULL rend l'IN UNKNOWN en logique ternaire de SQLite ;
    /// rabattu à 0, le prédicat est total et survit à la négation (TrimAsync).</summary>
    public static string IsShared(string entry) => $"""
        (COALESCE({entry}.group_id IN (SELECT id FROM clip_group WHERE is_shared = 1), 0)
         OR EXISTS (SELECT 1 FROM entry_tag shared_et
                    JOIN tag shared_t ON shared_t.id = shared_et.tag_id
                    WHERE shared_et.entry_id = {entry}.id AND shared_t.is_shared = 1))
        """;

    /// <summary>Vrai si l'entrée est visible dans le workspace @workspaceId (posé par
    /// l'appelant) : rangée dans ce workspace, ou partagée.</summary>
    public static string VisibleInWorkspace(string entry) =>
        $"({entry}.workspace_id = @workspaceId OR {IsShared(entry)})";
}
