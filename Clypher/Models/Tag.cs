namespace Clypher.Models;

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Entrées visibles depuis tous les workspaces (ARCHITECTURE.md, « Workspaces and sharing »).</summary>
    public bool IsShared { get; set; }
}
