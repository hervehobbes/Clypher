using System.Windows;
using System.Windows.Media.Imaging;
using Hardcodet.Wpf.TaskbarNotification;

namespace Clypher.Services;

/// <summary>Applique l'icône choisie au tray et aux fenêtres (ressource dynamique
/// <see cref="ResourceKey"/>). L'icône de l'exécutable, fixée à la compilation, ne suit pas.</summary>
public static class AppIconService
{
    /// <summary>Clé de la ressource lue par les fenêtres en <c>{DynamicResource}</c>.</summary>
    public const string ResourceKey = "AppIcon";

    /// <summary>Applique l'icône <paramref name="id"/> (l'icône d'origine si l'identifiant est inconnu).</summary>
    public static void Apply(string? id)
    {
        if (Application.Current is not { } app) return;

        var uri = AppIconCatalog.IcoUri(id);
        // BitmapFrame garde tout le .ico : WPF y choisit la bonne taille pour la barre de
        // titre et Alt+Tab (c'est ce que produisait l'ancien Icon="pack://..." du XAML).
        app.Resources[ResourceKey] = BitmapFrame.Create(uri);

        if (app.TryFindResource("TrayIcon") is not TaskbarIcon tray) return;

        // Icon (System.Drawing.Icon) l'emporte sur IconSource chez Hardcodet : garder les
        // deux ferait deux chemins concurrents. GetResourceStream : compatible single-file.
        using var stream = Application.GetResourceStream(uri)!.Stream;
        var precedente = tray.Icon;
        tray.Icon = new System.Drawing.Icon(stream, new System.Drawing.Size(16, 16));
        precedente?.Dispose();
    }
}
