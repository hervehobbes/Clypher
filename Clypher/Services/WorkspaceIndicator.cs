using System.Globalization;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Services;

/// <summary>Ce que l'interface montre du workspace actif : bandeau de la fenêtre de recherche et infobulle du tray.</summary>
/// <param name="BannerName">Nom du bandeau ; null sur le défaut (pas de bandeau).</param>
/// <param name="BannerColor">Couleur #RRGGBB du bandeau ; null sur le défaut.</param>
/// <param name="TrayToolTip">Infobulle de l'icône du tray.</param>
public sealed record WorkspaceIndicator(string? BannerName, string? BannerColor, string TrayToolTip)
{
    /// <summary>L'indicateur de <paramref name="active"/>.</summary>
    public static WorkspaceIndicator For(Workspace active, CultureInfo? culture) => active.IsDefault
        ? new(null, null, "Clypher")
        : new(active.Name, active.Color, string.Format(AppCulture.Formatting,
            Strings.ResourceManager.GetString(nameof(Strings.Tray_Tooltip_Workspace), culture)!, active.Name));
}
