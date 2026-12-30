namespace Clypher.Models;

/// <summary>Une ligne affichée de l'aide des raccourcis clavier (F1) : la combinaison de
/// touches et sa description, déjà résolues. Produite par ShortcutCatalog.Rows.</summary>
public sealed class RaccourciAide
{
    /// <summary>Combinaison de touches affichée en colonne « raccourci » (ex. « Ctrl+S »).</summary>
    public string Touche { get; set; } = string.Empty;

    /// <summary>Description de l'action déclenchée par la combinaison.</summary>
    public string Description { get; set; } = string.Empty;
}
