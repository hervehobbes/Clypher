namespace Clypher.Models;

public enum EntryDeletionFilter
{
    Active,   // deleted_at IS NULL — défaut
    Deleted,  // deleted_at IS NOT NULL
    All       // aucun filtre
}
