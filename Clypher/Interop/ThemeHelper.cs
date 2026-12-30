namespace Clypher.Interop;

/// <summary>
/// Détection du thème Windows (sombre/clair) via le registre.
/// </summary>
internal static class ThemeHelper
{
    private const string RegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string RegistryValue = "AppsUseLightTheme";

    /// <summary>
    /// Détecte si Windows utilise un thème sombre pour les applications.
    /// </summary>
    public static bool IsDarkTheme()
    {
        try
        {
            return GetThemeFromRegistry();
        }
        catch
        {
            // Fallback : par défaut sombre (pour Clypher)
            return true;
        }
    }

    private static bool GetThemeFromRegistry()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegistryKey);
            if (key == null) return true;

            var value = key.GetValue(RegistryValue);
            if (value == null) return true;

            // AppsUseLightTheme = 0 → sombre, = 1 → clair
            return Convert.ToInt32(value) == 0;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// Déclenche le rechargement du thème quand Windows change de mode.
    /// </summary>
    public static event EventHandler? ThemeChanged;

    static ThemeHelper()
    {
        // S'abonner aux changements de paramètres système
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) =>
        {
            if (e.Category == Microsoft.Win32.UserPreferenceCategory.General)
            {
                ThemeChanged?.Invoke(null, EventArgs.Empty);
            }
        };
    }
}
