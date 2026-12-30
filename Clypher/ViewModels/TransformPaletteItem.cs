using Clypher.Models;

namespace Clypher.ViewModels;

/// <summary>Une ligne cochable de la palette de transformations : une règle ou un
/// script actif en mode « À la demande ». La coche porte un rang (1-based ;
/// l'ordre de cochage est l'ordre d'exécution) maintenu par
/// <see cref="TransformPaletteComposer.Toggle"/> ; 0 = décoché.</summary>
public sealed class TransformPaletteItem : BaseViewModel
{
    private bool _isChecked;
    private int _rank;

    public TransformKind Kind { get; private init; }
    public Guid Id { get; private init; }
    public string Name { get; private init; } = string.Empty;

    /// <summary>Règle sous-jacente (Kind == Rule), sinon null.</summary>
    public TransformRule? Rule { get; private init; }

    /// <summary>Script sous-jacent (Kind == Script), sinon null.</summary>
    public ClypherScript? Script { get; private init; }

    /// <summary>Dernière utilisation au collage (null = jamais), recopiée du modèle
    /// sous-jacent à la construction — sert au tri par récence.</summary>
    public DateTime? LastUsedAt { get; private init; }

    /// <summary>Ordre de déclaration du modèle sous-jacent — départage le tri par
    /// récence ; distinct du rang de cochage.</summary>
    public int Order { get; private init; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value)) OnPropertyChanged(nameof(RankText));
        }
    }

    /// <summary>Rang de cochage, 1-based, dense à partir de 1 (0 = décoché).</summary>
    public int Rank
    {
        get => _rank;
        set
        {
            if (SetProperty(ref _rank, value)) OnPropertyChanged(nameof(RankText));
        }
    }

    /// <summary>Texte de la case : le rang si cochée, vide sinon — la case cochée
    /// affiche son rang.</summary>
    public string RankText => IsChecked ? Rank.ToString() : string.Empty;

    /// <summary>Glyphe Segoe Fluent Icons en tête de ligne : distingue règles
    /// (crayon, ) et scripts (chevrons de code, ) en plus des
    /// titres de section.</summary>
    public string Glyph => Kind == TransformKind.Rule ? "" : "";

    public static TransformPaletteItem FromRule(TransformRule rule) => new()
    {
        Kind = TransformKind.Rule,
        Id = rule.Id,
        Name = rule.Name,
        Rule = rule,
        LastUsedAt = rule.LastUsedAt,
        Order = rule.Order,
    };

    public static TransformPaletteItem FromScript(ClypherScript script) => new()
    {
        Kind = TransformKind.Script,
        Id = script.Id,
        Name = script.Name,
        Script = script,
        LastUsedAt = script.LastUsedAt,
        Order = script.Order,
    };
}

/// <summary>Titre de section (« Règles » / « Scripts ») dans la liste plate de la
/// palette ; non cochable, sauté par la navigation clavier.</summary>
public sealed class TransformPaletteSectionHeader
{
    public string Title { get; }

    public TransformPaletteSectionHeader(string title) => Title = title;
}
