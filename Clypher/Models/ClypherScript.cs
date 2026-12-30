namespace Clypher.Models;

public sealed class ClypherScript
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nom affiché dans l'UI.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Code JavaScript.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Quand le script s'applique.</summary>
    public ExecutionMode ExecutionMode { get; set; } = ExecutionMode.ALaDemande;

    /// <summary>Si false, le script est ignoré.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Ordre d'exécution (croissant).</summary>
    public int Order { get; set; } = 0;

    /// <summary>Dernière utilisation au collage via la palette ; null = jamais
    /// utilisée. Absente de l'ancien format JSON de persistance → null.</summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>Copie profonde du script (Id conservé, toutes les autres propriétés copiées).</summary>
    public ClypherScript Clone() => new()
    {
        Id = Id,
        Name = Name,
        Code = Code,
        ExecutionMode = ExecutionMode,
        IsEnabled = IsEnabled,
        Order = Order,
        LastUsedAt = LastUsedAt,
    };
}
