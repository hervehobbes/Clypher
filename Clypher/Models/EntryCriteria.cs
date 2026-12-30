namespace Clypher.Models;

/// <summary>
/// Critères de filtrage et de tri pour la récupération des entrées du presse-papiers.
/// </summary>
public record EntryCriteria
{
    /// <summary>
    /// Filtre par groupe (null = tous les groupes).
    /// </summary>
    public int? GroupId { get; init; }

    /// <summary>
    /// Filtre par workspace (null = tous les workspaces).
    /// </summary>
    public int? WorkspaceId { get; init; }

    /// <summary>
    /// Filtre par type de contenu (null = tous les types).
    /// </summary>
    public ContentType? ContentType { get; init; }

    /// <summary>
    /// Filtre par application source (null ou vide = toutes les applications).
    /// </summary>
    public string? SourceApp { get; init; }

    /// <summary>Borne basse INCLUSIVE sur captured_at (null = pas de borne).</summary>
    public DateTime? CapturedFrom { get; init; }

    /// <summary>Borne haute EXCLUSIVE sur captured_at (null = pas de borne).</summary>
    public DateTime? CapturedToExclusive { get; init; }

    /// <summary>
    /// Texte de recherche (null = pas de recherche FTS).
    /// </summary>
    public string? SearchText { get; init; }

    /// <summary>Regular expression matched against the text of the entries ("/r" search;
    /// null = no regex filter). Exclusive of <see cref="SearchText"/>.</summary>
    public string? RegexPattern { get; init; }

    /// <summary>Literal text the entries' text must contain, case-insensitive for ASCII
    /// letters only (null = no substring filter).</summary>
    public string? ContainsText { get; init; }

    /// <summary>
    /// Champ de tri (par défaut Date).
    /// </summary>
    public EntrySortField SortField { get; init; } = EntrySortField.Date;

    /// <summary>
    /// Direction de tri (par défaut Desc).
    /// </summary>
    public SortDirection SortDirection { get; init; } = SortDirection.Desc;

    /// <summary>Noms de tags à filtrer (résolus, sans faute — la résolution floue se fait en amont, dans le ViewModel/Service).</summary>
    public IReadOnlyList<string>? TagNames { get; init; }

    /// <summary>And = l'entrée doit avoir tous les tags listés. Or = au moins un.</summary>
    public TagMatchMode TagMatchMode { get; init; } = TagMatchMode.And;

    /// <summary>Filtre sur l'état de suppression logique.</summary>
    public EntryDeletionFilter DeletionFilter { get; init; } = EntryDeletionFilter.Active;

    /// <summary>
    /// Critères par défaut : aucun filtre, tri par date descendant.
    /// </summary>
    public static readonly EntryCriteria Default = new();
}
