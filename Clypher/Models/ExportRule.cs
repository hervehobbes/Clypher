using System.Text.Json.Serialization;

namespace Clypher.Models;

/// <summary>Règle de transformation telle qu'elle figure dans un fichier d'export JSON.</summary>
public sealed class ExportRule
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Pattern { get; set; } = string.Empty;
    public string Replacement { get; set; } = string.Empty;
    public bool IsRegex { get; set; }
    public bool IgnoreCase { get; set; }
    public bool Multiline { get; set; }
    public bool Singleline { get; set; }
    public bool IsEnabled { get; set; }
    /// <summary>Sérialisé en chaîne (« Systematique » / « ALaDemande »), jamais en entier :
    /// le format de fichier ne doit pas dépendre de l'ordre de déclaration de l'enum, même
    /// convention que la colonne execution_mode en base. Le convertisseur relit aussi les
    /// entiers, donc les fichiers exportés par les premières versions restent lisibles.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ExecutionMode ExecutionMode { get; set; }
    public int Order { get; set; }

    // LastUsedAt est volontairement absent du format : c'est une donnée d'usage
    // personnelle, sans intérêt pour la machine qui réimportera la règle.
}
