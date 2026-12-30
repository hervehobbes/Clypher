namespace Clypher.Models;

/// <summary>Un espace de travail. Le défaut (id 1) n'a pas de nom : son libellé vient des ressources.</summary>
public class Workspace
{
    public const int DefaultId = 1;

    public int Id { get; set; }
    public string? Name { get; set; }

    /// <summary>Couleur au format #RRGGBB, ou null.</summary>
    public string? Color { get; set; }

    public DateTime? DeletedAt { get; set; }

    public bool IsDefault => Id == DefaultId;
}
