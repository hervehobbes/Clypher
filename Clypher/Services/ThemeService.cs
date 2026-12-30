using System.Windows;
using Clypher.Interop;

namespace Clypher.Services;

/// <summary>
/// Applique la préférence de thème : compose la palette via <see cref="ThemePalette"/>,
/// l'injecte dans <c>Application.Resources</c>, et aligne <see cref="Application.ThemeMode"/>
/// sur la polarité du thème (c'est lui qui pilote la barre de titre et les rendus natifs).
///
/// La préférence vaut soit « System » (suivre le thème clair/sombre de Windows, avec les
/// thèmes Clypher), soit l'identifiant d'un thème de <see cref="ThemePalette.Themes"/>.
/// </summary>
public static class ThemeService
{
    private static string _preference = "System";

    /// <summary>
    /// Le dictionnaire actuellement injecté, gardé pour le remplacer à l'identique.
    /// On ne peut pas le retrouver par son <c>Source</c> comme le faisait la version
    /// précédente : une palette composée n'a pas d'URI, elle est parsée en mémoire.
    /// </summary>
    private static ResourceDictionary? _paletteInjectee;

    static ThemeService()
    {
        // En mode « Suivre le système », rejouer la composition quand Windows change de
        // thème (WPF fait déjà l'équivalent pour le dictionnaire Fluent).
        ThemeHelper.ThemeChanged += (_, _) =>
        {
            if (_preference == "System")
            {
                Application.Current?.Dispatcher.Invoke(AppliquerPalette);
            }
        };
    }

    /// <summary>Applique la préférence ("System", ou un identifiant de thème).</summary>
    public static void Apply(string preference)
    {
        _preference = preference;
        AppliquerPalette();
    }

    /// <summary>Thème effectif pour la préférence courante.</summary>
    public static ThemeDefinition ThemeEffectif()
    {
        if (_preference != "System")
        {
            return ThemePalette.Trouver(_preference) ?? ThemePalette.Defaut;
        }

        var id = ThemeHelper.IsDarkTheme() ? "Dark" : "Light";
        return ThemePalette.Trouver(id) ?? ThemePalette.Defaut;
    }

    private static void AppliquerPalette()
    {
        if (Application.Current is not { } app) return;

        var theme = ThemeEffectif();

        // ThemeMode échange le dictionnaire Fluent en place (index 0) ; notre palette est
        // ajoutée APRÈS, donc ses surcharges l'emportent quoi qu'il arrive.
        app.ThemeMode = theme.EstClair ? ThemeMode.Light : ThemeMode.Dark;

        var palette = ThemePalette.Composer(theme);
        var dicts = app.Resources.MergedDictionaries;

        if (_paletteInjectee is not null && dicts.Remove(_paletteInjectee))
        {
            // Retirée puis rajoutée en queue : garantit qu'elle reste après Fluent.
        }

        dicts.Add(palette);
        _paletteInjectee = palette;

        // Sans ce rebond, changer de thème laisse les barres de titre déjà ouvertes sur
        // l'ancienne couleur jusqu'à leur réouverture (le helper ne s'exécute qu'au Loaded).
        foreach (Window w in app.Windows)
        {
            WindowCaption.Appliquer(w);
        }
    }
}
