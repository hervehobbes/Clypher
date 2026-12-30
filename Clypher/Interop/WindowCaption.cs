using System.Windows;
using System.Windows.Media;
using Clypher.Services;

namespace Clypher.Interop;

/// <summary>
/// Pose la couleur de barre de titre DWM (fond, texte, boutons système) d'après le thème
/// Clypher courant, pour les fenêtres à chrome natif. Windows peint sinon la barre avec la
/// couleur d'accentuation système, indépendamment du thème de l'application.
/// </summary>
internal static class WindowCaption
{
    /// <summary>Applique la palette courante à une fenêtre. No-op sur <see cref="WindowStyle.None"/>
    /// (pas de barre native à colorer) et si DWM refuse l'attribut (Windows &lt; 11 build 22000).</summary>
    internal static void Appliquer(Window window)
    {
        if (window.WindowStyle == WindowStyle.None) return;

        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var background = ((SolidColorBrush)window.FindResource("BrushBackground")).Color;
        var foreground = ((SolidColorBrush)window.FindResource("BrushTextPrimary")).Color;
        var estClair = ThemeService.ThemeEffectif().EstClair;

        var captionColor = VersColorRef(background);
        var textColor = VersColorRef(foreground);
        var darkMode = estClair ? 0 : 1;

        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_CAPTION_COLOR, in captionColor, sizeof(int));
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_TEXT_COLOR, in textColor, sizeof(int));
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, in darkMode, sizeof(int));
    }

    /// <summary>Conversion vers un COLORREF (<c>0x00BBGGRR</c>) : l'ordre des octets est
    /// inversé par rapport à <see cref="Color"/> (RGB). DWM attend cet ordre — une inversion
    /// donne un résultat plausible mais faux (bleu et rouge permutés), sans erreur.</summary>
    internal static int VersColorRef(Color couleur) => couleur.R | (couleur.G << 8) | (couleur.B << 16);
}
