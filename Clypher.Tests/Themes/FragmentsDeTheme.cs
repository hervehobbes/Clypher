using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Clypher.Services;

namespace Clypher.Tests.Themes;

/// <summary>
/// Lit les fragments de thème embarqués dans l'assembly Clypher, sans passer par WPF.
/// Les tests de contrat (complétude, contraste, format) n'ont pas besoin d'un thread STA :
/// ce ne sont que des couleurs dans du XML.
/// </summary>
internal static partial class FragmentsDeTheme
{
    [GeneratedRegex(@"\{StaticResource\s+([A-Za-z0-9_]+)\}")]
    private static partial Regex ReferenceStaticResource { get; }

    private const string Prefixe = "Clypher.Themes.Fragments.";

    private static readonly Assembly Assembly = typeof(ThemePalette).Assembly;

    public static IEnumerable<string> Noms()
        => Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefixe, StringComparison.Ordinal))
            .Select(n => n[Prefixe.Length..]);

    /// <summary>Identifiants déduits des fichiers présents (Colors.{Id}.xml).</summary>
    public static IEnumerable<string> IdentifiantsPresents()
        => Noms()
            .Where(n => n.StartsWith("Colors.", StringComparison.Ordinal))
            .Select(n => n["Colors.".Length..^".xml".Length]);

    public static string Lire(string nom)
    {
        using var flux = Assembly.GetManifestResourceStream(Prefixe + nom)
            ?? throw new InvalidOperationException($"Fragment absent : {nom}");
        using var lecteur = new StreamReader(flux);
        return lecteur.ReadToEnd();
    }

    /// <summary>Un fragment n'a pas d'élément racine : on lui en pose un pour le parser.</summary>
    private static XElement Racine(string nom)
        => XElement.Parse($"""
            <r xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            {Lire(nom)}
            </r>
            """);

    private static readonly XName ClefXaml =
        XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

    /// <summary>Clés définies par un fragment.</summary>
    public static HashSet<string> ClefsDefinies(string nom)
        => [.. Racine(nom).Elements()
            .Select(e => e.Attribute(ClefXaml)?.Value)
            .Where(c => c is not null)
            .Select(c => c!)];

    /// <summary>Clés référencées en {StaticResource ...} par un fragment.</summary>
    public static HashSet<string> ClefsReferencees(string nom)
        => [.. ReferenceStaticResource.Matches(Lire(nom))
            .Select(m => m.Groups[1].Value)];

    /// <summary>Couleur d'une clé (élément &lt;Color&gt; ou &lt;SolidColorBrush&gt;).</summary>
    public static string? Hex(string nom, string clef)
    {
        var element = Racine(nom).Elements()
            .FirstOrDefault(e => e.Attribute(ClefXaml)?.Value == clef);
        if (element is null) return null;

        return element.Attribute("Color")?.Value ?? element.Value.Trim();
    }
}
