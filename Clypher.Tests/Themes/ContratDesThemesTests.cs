using System.Globalization;
using System.Text.RegularExpressions;
using Clypher.Services;

namespace Clypher.Tests.Themes;

/// <summary>
/// Le contrat que tout thème doit honorer. C'est ce fichier qui rend sûre la
/// transcription en masse des palettes (déléguée à un modèle tiers) : une palette
/// incomplète, mal formée ou illisible ne peut pas passer en silence.
/// </summary>
public partial class ContratDesThemesTests
{
    [GeneratedRegex("^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexBienForme { get; }

    public static TheoryData<string> Identifiants()
    {
        var data = new TheoryData<string>();
        foreach (var theme in ThemePalette.Themes) data.Add(theme.Id);
        return data;
    }

    /// <summary>
    /// Les couleurs que la couche de pinceaux Fluent réclame et que les voiles de polarité
    /// ne fournissent pas : c'est, par construction, ce qu'un thème doit apporter. Calculé
    /// plutôt que recopié — une montée de .NET qui ajoute une clé fait rougir les tests au
    /// lieu de produire un thème silencieusement incomplet.
    /// </summary>
    private static HashSet<string> ClefsAttendues(bool estClair)
    {
        var polarite = estClair ? "Light" : "Dark";
        var referencees = FragmentsDeTheme.ClefsReferencees($"Fluent.Brushes.{polarite}.xml");
        referencees.ExceptWith(FragmentsDeTheme.ClefsDefinies($"Overlays.{polarite}.xml"));
        return referencees;
    }

    /// <summary>Jetons consommés par les vues en DynamicResource (cf. Themes/Theme.xaml).</summary>
    private static readonly string[] JetonsClypher =
    [
        "BrushBackground", "BrushBackgroundAlt", "BrushSurface", "BrushBorder",
        "BrushAccent", "BrushAccentHover", "BrushTextPrimary", "BrushTextSecondary",
        "BrushTextMuted", "BrushDanger", "BrushSuccess",
        "BrushSelection", "BrushOnAccent",
    ];

    /// <summary>
    /// Garde-fou sur le garde-fou : si l'extraction changeait de forme (clés renommées,
    /// regex de {StaticResource} qui ne mord plus), ClefsAttendues renverrait un ensemble
    /// vide et TOUS les tests de complétude passeraient au vert sans rien vérifier.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeContratNEstPasVide(bool estClair)
    {
        var attendues = ClefsAttendues(estClair);

        Assert.True(attendues.Count >= 25, $"Seulement {attendues.Count} clés attendues.");
        Assert.Contains("ClypherAccentFill", attendues);
        Assert.Contains("TextFillColorPrimary", attendues);
    }

    [Fact]
    public void LeSelecteur_ProposeSuivreLeSystemePuisTousLesThemes()
    {
        var options = ThemePalette.Options;

        Assert.Equal("System", options[0].Id);
        Assert.Equal(ThemePalette.Themes.Count + 1, options.Count);
        Assert.Equal(ThemePalette.Themes.Select(t => t.Id), options.Skip(1).Select(o => o.Id));
    }

    [Theory]
    [InlineData("System", true)]
    [InlineData("Dark", true)]
    [InlineData("CatppuccinMocha", true)]
    [InlineData("ThemeRetireDepuis", false)]
    [InlineData("", false)]
    public void EstUneOption_DistingueLesPreferencesAcceptables(string id, bool attendu)
    {
        // C'est ce prédicat qui empêche un settings.json périmé de laisser le sélecteur vide.
        Assert.Equal(attendu, ThemePalette.EstUneOption(id));
    }

    [Fact]
    public void ChaqueThemeEnregistreAUnFragment_EtReciproquement()
    {
        var enregistres = ThemePalette.Themes.Select(t => t.Id).ToHashSet();
        var presents = FragmentsDeTheme.IdentifiantsPresents().ToHashSet();

        Assert.Equal(enregistres.OrderBy(x => x), presents.OrderBy(x => x));
    }

    [Theory]
    [MemberData(nameof(Identifiants))]
    public void UnTheme_FournitToutesLesCouleursQueFluentReclame(string id)
    {
        var theme = ThemePalette.Trouver(id)!;
        var definies = FragmentsDeTheme.ClefsDefinies($"Colors.{id}.xml");

        var manquantes = ClefsAttendues(theme.EstClair).Except(definies).OrderBy(x => x).ToArray();

        Assert.Empty(manquantes);
    }

    [Theory]
    [MemberData(nameof(Identifiants))]
    public void UnTheme_FournitTousLesJetonsClypher(string id)
    {
        var definies = FragmentsDeTheme.ClefsDefinies($"Colors.{id}.xml");

        var manquants = JetonsClypher.Except(definies).OrderBy(x => x).ToArray();

        Assert.Empty(manquants);
    }

    [Theory]
    [MemberData(nameof(Identifiants))]
    public void UnTheme_NeDefinitQueDesHexBienFormes(string id)
    {
        var nom = $"Colors.{id}.xml";

        var malFormees = FragmentsDeTheme.ClefsDefinies(nom)
            .Select(clef => (clef, hex: FragmentsDeTheme.Hex(nom, clef)))
            .Where(x => x.hex is null || !HexBienForme.IsMatch(x.hex))
            .Select(x => $"{x.clef} = {x.hex}")
            .OrderBy(x => x)
            .ToArray();

        // Le #RGB court est rejeté volontairement : il est valide en XAML mais rend les
        // palettes incomparables d'un thème à l'autre.
        Assert.Empty(malFormees);
    }

    [Theory]
    [MemberData(nameof(Identifiants))]
    public void UnTheme_EstLisible(string id)
    {
        var nom = $"Colors.{id}.xml";

        // Seuils WCAG 2.1 : 4.5:1 pour du texte courant, 3:1 pour du texte secondaire
        // (assimilé à du grand texte / élément non essentiel).
        Assert.True(Contraste(nom, "BrushTextPrimary", "BrushBackground") >= 4.5,
            $"{id} : texte principal illisible sur le fond.");
        Assert.True(Contraste(nom, "BrushTextPrimary", "BrushSurface") >= 4.5,
            $"{id} : texte principal illisible sur les surfaces.");
        Assert.True(Contraste(nom, "BrushTextMuted", "BrushBackground") >= 3.0,
            $"{id} : texte atténué illisible sur le fond.");
    }

    [Theory]
    [MemberData(nameof(Identifiants))]
    public void UnTheme_ALAccentLisibleSurSonFond(string id)
    {
        var nom = $"Colors.{id}.xml";

        // ClypherAccentText sert au texte d'accent (liens, valeurs mises en avant) : c'est
        // la seule couleur d'accent qui doit contraster, le remplissage n'a pas à le faire.
        Assert.True(Contraste(nom, "ClypherAccentText", "BrushBackground") >= 3.0,
            $"{id} : texte d'accent illisible sur le fond.");
    }

    private static double Contraste(string nom, string premierPlan, string arrierePlan)
    {
        var l1 = Luminance(FragmentsDeTheme.Hex(nom, premierPlan)!);
        var l2 = Luminance(FragmentsDeTheme.Hex(nom, arrierePlan)!);
        var (clair, sombre) = l1 >= l2 ? (l1, l2) : (l2, l1);
        return (clair + 0.05) / (sombre + 0.05);
    }

    /// <summary>Luminance relative WCAG. Un canal alpha éventuel est ignoré.</summary>
    private static double Luminance(string hex)
    {
        var chiffres = hex.TrimStart('#');
        if (chiffres.Length == 8) chiffres = chiffres[2..];

        double Canal(int index)
        {
            var octet = int.Parse(chiffres.Substring(index * 2, 2), NumberStyles.HexNumber);
            var c = octet / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(0) + 0.7152 * Canal(1) + 0.0722 * Canal(2);
    }
}
