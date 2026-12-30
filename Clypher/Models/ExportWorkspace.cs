namespace Clypher.Models;

public sealed class ExportWorkspace
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Couleur au format #RRGGBB, ou null (tirée de la palette à l'import).</summary>
    public string? Color { get; set; }
}
