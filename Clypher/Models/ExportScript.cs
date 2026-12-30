using System.Text.Json.Serialization;

namespace Clypher.Models;

/// <summary>Script tel qu'il figure dans un fichier d'export JSON.</summary>
public sealed class ExportScript
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    /// <summary>Sérialisé en chaîne (« Systematique » / « ALaDemande »), jamais en entier :
    /// le format de fichier ne doit pas dépendre de l'ordre de déclaration de l'enum, même
    /// convention que la colonne execution_mode en base. Le convertisseur relit aussi les
    /// entiers, donc les fichiers exportés par les premières versions restent lisibles.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ExecutionMode ExecutionMode { get; set; }
    public bool IsEnabled { get; set; }
    public int Order { get; set; }

    // LastUsedAt est volontairement absent du format (cf. ExportRule).
}
