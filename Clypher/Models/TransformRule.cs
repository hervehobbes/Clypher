namespace Clypher.Models;

public sealed class TransformRule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nom affiché dans l'UI.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Pattern regex ou texte littéral.</summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>
    /// Texte de remplacement.
    /// En mode regex : supporte les groupes de capture ($1, $2, ...).
    /// En mode littéral : texte brut.
    /// </summary>
    public string Replacement { get; set; } = string.Empty;

    /// <summary>Si false, le pattern est échappé (Regex.Escape) avant application.</summary>
    public bool IsRegex { get; set; } = false;

    /// <summary>Insensible à la casse.</summary>
    public bool IgnoreCase { get; set; } = true;

    /// <summary>Mode multiline (^ et $ correspondent à chaque ligne).</summary>
    public bool Multiline { get; set; } = false;

    /// <summary>Singleline / Dotall (. correspond aussi aux sauts de ligne).</summary>
    public bool Singleline { get; set; } = false;

    /// <summary>Si false, la règle est ignorée lors de l'application.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Quand la règle s'applique.</summary>
    public ExecutionMode ExecutionMode { get; set; } = ExecutionMode.ALaDemande;

    /// <summary>Ordre d'application (croissant).</summary>
    public int Order { get; set; } = 0;

    /// <summary>Dernière utilisation au collage via la palette ; null = jamais
    /// utilisée. Absente de l'ancien format JSON de persistance → null.</summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>Copie profonde de la règle (Id conservé, toutes les autres propriétés copiées).</summary>
    public TransformRule Clone() => new()
    {
        Id = Id,
        Name = Name,
        Pattern = Pattern,
        Replacement = Replacement,
        IsRegex = IsRegex,
        IgnoreCase = IgnoreCase,
        Multiline = Multiline,
        Singleline = Singleline,
        IsEnabled = IsEnabled,
        ExecutionMode = ExecutionMode,
        Order = Order,
        LastUsedAt = LastUsedAt,
    };
}
