using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Un thème du sélecteur : identité, libellé affiché, polarité.</summary>
/// <param name="Id">
/// Identifiant persisté dans <c>AppSettings.ThemePreference</c>, et nom du fragment de
/// couleurs (<c>Themes/Fragments/Colors.{Id}.xml</c>).
/// </param>
/// <param name="Libelle">Libellé affiché dans Paramètres → Général.</param>
/// <param name="EstClair">
/// Vrai pour un thème de polarité claire. Détermine le jeu de voiles employé ET le
/// <see cref="ThemeMode"/> passé à WPF (barre de titre, rendus natifs).
/// </param>
public sealed record ThemeDefinition(string Id, string Libelle, bool EstClair);

/// <summary>Une entrée du sélecteur de thème (un thème, ou « Suivre le système »).</summary>
public sealed record OptionDeTheme(string Id, string Libelle);

/// <summary>
/// Compose le dictionnaire de ressources d'un thème.
///
/// Le thème Fluent de WPF est en deux couches : des <c>&lt;Color&gt;</c> brutes, puis
/// ~518 pinceaux qui les référencent en <c>{StaticResource}</c>. Or un
/// <c>StaticResource</c> ne franchit PAS la frontière de fichier : merger un dictionnaire
/// de couleurs à côté de Fluent ne recolore rien. Trois câblages ont été essayés et
/// rejetés — enveloppe autonome, enveloppe mergée dans
/// <c>Application.Resources</c>, couleurs et pinceaux mergés à plat côte à côte : les
/// trois lèvent « Impossible de trouver la ressource nommée … », car chaque pinceau est
/// construit en différé, avec pour seul contexte son propre fichier. La seule forme qui
/// fonctionne est celle qu'emploie Fluent lui-même : couleurs et pinceaux dans un SEUL
/// document, parsé d'un coup.
///
/// D'où cette classe : elle recolle trois fragments (voiles de polarité, couleurs du
/// thème, pinceaux Fluent) en un document unique et le parse. Le coût est un parsing
/// XAML par changement de thème — quelques millisecondes, une fois par bascule.
/// </summary>
public static class ThemePalette
{
    /// <summary>
    /// Thèmes proposés, dans l'ordre d'affichage du sélecteur.
    ///
    /// Les identifiants « Dark » et « Light » sont ceux que persistait déjà
    /// <c>AppSettings.ThemePreference</c> avant le système de thèmes : les conserver rend
    /// la migration inutile, un settings.json existant continue de fonctionner.
    /// </summary>
    public static readonly IReadOnlyList<ThemeDefinition> Themes =
    [
        new("Dark", "Clypher Dark", EstClair: false),
        new("Light", "Clypher Light", EstClair: true),
        new("CatppuccinMocha", "Catppuccin Mocha", EstClair: false),
        new("CatppuccinLatte", "Catppuccin Latte", EstClair: true),
        new("CatppuccinFrappe", "Catppuccin Frappé", EstClair: false),
        new("CatppuccinMacchiato", "Catppuccin Macchiato", EstClair: false),
        new("Dracula", "Dracula", EstClair: false),
        new("Nord", "Nord", EstClair: false),
        new("TokyoNight", "Tokyo Night", EstClair: false),
        new("TokyoNightStorm", "Tokyo Night Storm", EstClair: false),
        new("TokyoNightDay", "Tokyo Night Day", EstClair: true),
        new("GruvboxDark", "Gruvbox Dark", EstClair: false),
        new("GruvboxLight", "Gruvbox Light", EstClair: true),
        new("RosePine", "Rosé Pine", EstClair: false),
        new("RosePineMoon", "Rosé Pine Moon", EstClair: false),
        new("RosePineDawn", "Rosé Pine Dawn", EstClair: true),
        new("SolarizedDark", "Solarized Dark", EstClair: false),
        new("SolarizedLight", "Solarized Light", EstClair: true),
        new("OneDark", "One Dark", EstClair: false),
        new("Monokai", "Monokai", EstClair: false),
    ];

    /// <summary>Thème de repli quand la préférence enregistrée ne correspond à rien.</summary>
    public static ThemeDefinition Defaut => Themes[0];

    /// <summary>
    /// Entrées du sélecteur de Paramètres → Général : « Suivre le système » d'abord, puis
    /// les thèmes. « System » n'est pas un thème (il en désigne un selon le réglage de
    /// Windows), d'où une liste distincte de <see cref="Themes"/>. Propriété calculée
    /// (et non figée au chargement du type) : un accès avant <c>App.PinCultures</c>
    /// figerait le libellé « Suivre le système » dans la mauvaise culture.
    /// </summary>
    public static IReadOnlyList<OptionDeTheme> Options =>
    [
        new("System", Strings.Settings_Theme_FollowSystem),
        .. Themes.Select(t => new OptionDeTheme(t.Id, t.Libelle)),
    ];

    /// <summary>Vrai si <paramref name="id"/> est une valeur acceptable de préférence.</summary>
    public static bool EstUneOption(string id)
        => Options.Any(o => o.Id == id);

    public static ThemeDefinition? Trouver(string id)
        => Themes.FirstOrDefault(t => t.Id == id);

    /// <summary>Compose le dictionnaire de <paramref name="theme"/>, prêt à merger.</summary>
    public static ResourceDictionary Composer(ThemeDefinition theme)
    {
        var polarite = theme.EstClair ? "Light" : "Dark";

        var xaml = $"""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            {LireFragment($"Overlays.{polarite}.xml")}
            {LireFragment($"Colors.{theme.Id}.xml")}
            {LireFragment($"Fluent.Brushes.{polarite}.xml")}
            </ResourceDictionary>
            """;

        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    private static string LireFragment(string nom)
    {
        var ressource = $"Clypher.Themes.Fragments.{nom}";
        using var flux = Assembly.GetExecutingAssembly().GetManifestResourceStream(ressource)
            ?? throw new InvalidOperationException($"Theme fragment not found: {ressource}");
        using var lecteur = new StreamReader(flux);
        return lecteur.ReadToEnd();
    }
}
