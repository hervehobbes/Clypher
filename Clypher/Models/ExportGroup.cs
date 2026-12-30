namespace Clypher.Models;

public sealed class ExportGroup
{
    public string Name { get; set; } = string.Empty;
    public bool IsDeletable { get; set; } = true;

    /// <summary>Entrées du groupe visibles depuis tous les workspaces. Absent des fichiers
    /// antérieurs au partage : false.</summary>
    public bool IsShared { get; set; }
}
