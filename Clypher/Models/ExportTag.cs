namespace Clypher.Models;

public sealed class ExportTag
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Entrées portant ce tag visibles depuis tous les workspaces.</summary>
    public bool IsShared { get; set; }
}
