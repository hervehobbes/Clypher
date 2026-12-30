namespace Clypher.Models;

public sealed class ExportFile
{
    public int Version { get; set; } = 1;
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public List<ExportEntry> Entries { get; set; } = [];
    /// <summary>
    /// Tous les groupes (y compris vides) avec leurs drapeaux de protection et de partage.
    /// Optionnel à l'import (fichiers v1 anciens) : liste vide si absent.
    /// </summary>
    public List<ExportGroup> Groups { get; set; } = [];

    /// <summary>
    /// Toutes les règles de transformation, jeu par défaut compris.
    /// Optionnel à l'import (fichiers exportés avant l'ajout de ce champ) : liste vide si absent.
    /// </summary>
    public List<ExportRule> TransformRules { get; set; } = [];

    /// <summary>
    /// Tous les scripts, jeu par défaut compris.
    /// Optionnel à l'import (fichiers exportés avant l'ajout de ce champ) : liste vide si absent.
    /// </summary>
    public List<ExportScript> Scripts { get; set; } = [];

    /// <summary>
    /// Les workspaces actifs hors défaut, avec leur couleur.
    /// Optionnel à l'import (fichiers exportés avant l'ajout de ce champ) : liste vide si absent.
    /// </summary>
    public List<ExportWorkspace> Workspaces { get; set; } = [];

    /// <summary>
    /// Tous les tags (y compris sans entrée) avec leur drapeau de partage.
    /// Optionnel à l'import (fichiers antérieurs) : liste vide si absent.
    /// </summary>
    public List<ExportTag> Tags { get; set; } = [];
}
