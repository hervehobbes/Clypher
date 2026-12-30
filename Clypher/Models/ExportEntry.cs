using System.Text.Json.Serialization;

namespace Clypher.Models;

public sealed class ExportEntry
{
    public string Content { get; set; } = string.Empty;
    public string ContentType { get; set; } = "Text";
    public string? SourceApp { get; set; }
    public DateTime CapturedAt { get; set; }
    public bool IsPinned { get; set; }
    public string? GroupName { get; set; }
    public List<string> Tags { get; set; } = [];

    /// <summary>Nom du workspace de l'entrée ; null = workspace par défaut.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WorkspaceName { get; set; }

    /// <summary>Octets de l'image, sérialisés en base64 par System.Text.Json.
    /// Absent des entrées non-image (et des fichiers d'export antérieurs).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte[]? ImageData { get; set; }

    /// <summary>Fragment CF_HTML de l'entrée, tel que rangé en base. Absent des entrées
    /// sans HTML (et des fichiers d'export antérieurs).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HtmlData { get; set; }
}
