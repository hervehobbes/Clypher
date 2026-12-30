namespace Clypher.Models;

/// <summary>
/// Champs sur lesquels les entrées du presse-papiers peuvent être triées.
/// </summary>
public enum EntrySortField
{
    /// <summary>Tri par date de capture</summary>
    Date,
    /// <summary>Tri par contenu</summary>
    Content,
    /// <summary>Tri par application source</summary>
    SourceApp,
    /// <summary>Tri par type de contenu</summary>
    ContentType,
    /// <summary>Tri par nombre de collages (compteur d'usage)</summary>
    PasteCount,
    /// <summary>Tri par date du dernier collage (repli sur la date de capture si jamais collée)</summary>
    LastPastedAt
}
