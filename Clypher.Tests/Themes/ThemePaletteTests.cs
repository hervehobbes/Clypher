using System.Windows.Media;
using Clypher.Services;

namespace Clypher.Tests.Themes;

/// <summary>
/// Vérifie qu'un thème composé recolore RÉELLEMENT la couche Fluent — l'objet même du
/// chantier. Un test qui ne contrôlerait que les jetons Brush* passerait au vert avec des
/// ComboBox restées bleu Windows.
/// </summary>
[Collection(WpfApplicationCollection.Name)]
public class ThemePaletteTests(WpfApplicationFixture wpf)
{
    private static Color CouleurDe(System.Windows.ResourceDictionary dict, string clef)
        => ((SolidColorBrush)dict[clef]).Color;

    public static TheoryData<string> Identifiants()
    {
        var data = new TheoryData<string>();
        foreach (var theme in ThemePalette.Themes) data.Add(theme.Id);
        return data;
    }

    /// <summary>
    /// Tous les thèmes, pas seulement le pilote : un fragment malformé ne se manifesterait
    /// autrement qu'au démarrage de l'application, sous forme de plantage.
    /// </summary>
    [Theory]
    [MemberData(nameof(Identifiants))]
    public void Composer_ProduitUnDictionnaireQuiSeParse(string id)
    {
        var nbClefs = wpf.Invoke(() => ThemePalette.Composer(ThemePalette.Trouver(id)!).Keys.Count);

        // Les 518 pinceaux Fluent, plus les voiles et les couleurs du thème.
        Assert.True(nbClefs > 500, $"{id} : seulement {nbClefs} clés composées.");
    }

    [Fact]
    public void Composer_LesPinceauxFluentPrennentLAccentDuTheme()
    {
        var mauve = Color.FromRgb(0xCB, 0xA6, 0xF7);

        var couleurs = wpf.Invoke(() =>
        {
            var dict = ThemePalette.Composer(ThemePalette.Trouver("CatppuccinMocha")!);
            return new[]
            {
                // Le remplissage d'accent : boutons primaires, cases à cocher cochées.
                CouleurDe(dict, "AccentFillColorDefaultBrush"),
                CouleurDe(dict, "CheckBoxCheckBackgroundFillChecked"),
                CouleurDe(dict, "AccentButtonBackground"),
            };
        });

        Assert.All(couleurs, c => Assert.Equal(mauve, c));
    }

    [Fact]
    public void Composer_LesPinceauxFluentPrennentLesFondsEtTextesDuTheme()
    {
        var (fond, texte) = wpf.Invoke(() =>
        {
            var dict = ThemePalette.Composer(ThemePalette.Trouver("CatppuccinMocha")!);
            return (CouleurDe(dict, "SolidBackgroundFillColorBaseBrush"),
                    CouleurDe(dict, "TextFillColorPrimaryBrush"));
        });

        Assert.Equal(Color.FromRgb(0x1E, 0x1E, 0x2E), fond);
        Assert.Equal(Color.FromRgb(0xCD, 0xD6, 0xF4), texte);
    }

    [Fact]
    public void Composer_ExposeLesJetonsClypher()
    {
        var couleur = wpf.Invoke(() =>
        {
            var dict = ThemePalette.Composer(ThemePalette.Trouver("CatppuccinMocha")!);
            return CouleurDe(dict, "BrushBackground");
        });

        Assert.Equal(Color.FromRgb(0x1E, 0x1E, 0x2E), couleur);
    }

    /// <summary>
    /// Le soulignement de focus des TextBox est un LinearGradientBrush, pas un
    /// SolidColorBrush : il vérifie que les fragments à enfants survivent à l'extraction.
    /// </summary>
    [Fact]
    public void Composer_ConserveLesPinceauxDegrades()
    {
        // Les objets WPF appartiennent au thread STA de la fixture : on lit tout ce dont
        // l'assertion a besoin AVANT de repasser sur le thread du test.
        var (type, nbEtapes) = wpf.Invoke(() =>
        {
            var dict = ThemePalette.Composer(ThemePalette.Trouver("CatppuccinMocha")!);
            var pinceau = dict["TextControlElevationBorderFocusedBrush"];
            return (pinceau.GetType(), (pinceau as LinearGradientBrush)?.GradientStops.Count ?? 0);
        });

        Assert.Equal(typeof(LinearGradientBrush), type);
        Assert.NotEqual(0, nbEtapes);
    }
}
