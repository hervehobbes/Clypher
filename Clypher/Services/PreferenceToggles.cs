namespace Clypher.Services;

/// <summary>Réglage booléen que la palette de commandes inverse sans passer par la
/// fenêtre Paramètres.</summary>
public enum PreferenceToggle
{
    StartWithWindows,
    CaptureText,
    CaptureImages,
    CaptureFiles,
    RespectClipboardExclusion,
    CompactDisplay,
    ImageHoverPreview,
}

/// <summary>Lit et modifie les préférences réglables depuis la palette de commandes :
/// le thème, le mode de la recherche par tags et les bascules, dans settings.json, sauf
/// le démarrage avec Windows qui vit dans le registre.</summary>
public sealed class PreferenceToggles
{
    private readonly AppSettingsService _settingsService;
    private readonly IWindowsStartup _windowsStartup;

    public PreferenceToggles(AppSettingsService settingsService, IWindowsStartup windowsStartup)
    {
        _settingsService = settingsService;
        _windowsStartup = windowsStartup;
    }

    /// <summary>Vrai si le réglage est actif.</summary>
    public bool IsOn(PreferenceToggle toggle)
    {
        var settings = _settingsService.Current;
        return toggle switch
        {
            PreferenceToggle.StartWithWindows => _windowsStartup.IsEnabled(),
            PreferenceToggle.CaptureText => settings.CaptureText,
            PreferenceToggle.CaptureImages => settings.CaptureImages,
            PreferenceToggle.CaptureFiles => settings.CaptureFiles,
            PreferenceToggle.RespectClipboardExclusion => settings.RespectClipboardExclusionFormats,
            PreferenceToggle.CompactDisplay => settings.CompactEntryDisplay,
            PreferenceToggle.ImageHoverPreview => settings.ImageHoverPreview,
            _ => throw new ArgumentOutOfRangeException(nameof(toggle), toggle, null),
        };
    }

    /// <summary>Inverse le réglage et le persiste aussitôt.</summary>
    public void Toggle(PreferenceToggle toggle)
    {
        if (toggle == PreferenceToggle.StartWithWindows)
        {
            _windowsStartup.SetEnabled(!_windowsStartup.IsEnabled());
            return;
        }

        var settings = _settingsService.Current;
        switch (toggle)
        {
            case PreferenceToggle.CaptureText: settings.CaptureText = !settings.CaptureText; break;
            case PreferenceToggle.CaptureImages: settings.CaptureImages = !settings.CaptureImages; break;
            case PreferenceToggle.CaptureFiles: settings.CaptureFiles = !settings.CaptureFiles; break;
            case PreferenceToggle.RespectClipboardExclusion: settings.RespectClipboardExclusionFormats = !settings.RespectClipboardExclusionFormats; break;
            case PreferenceToggle.CompactDisplay: settings.CompactEntryDisplay = !settings.CompactEntryDisplay; break;
            case PreferenceToggle.ImageHoverPreview: settings.ImageHoverPreview = !settings.ImageHoverPreview; break;
            default: throw new ArgumentOutOfRangeException(nameof(toggle), toggle, null);
        }
        _settingsService.Save();
    }

    /// <summary>Préférence de thème enregistrée ("System" ou un identifiant de thème).</summary>
    public string ThemePreference => _settingsService.Current.ThemePreference;

    /// <summary>Enregistre aussitôt la préférence de thème. L'appelant l'applique
    /// (ThemeService.Apply), comme le sélecteur des Paramètres.</summary>
    public void SetTheme(string preference)
    {
        _settingsService.Current.ThemePreference = preference;
        _settingsService.Save();
    }

    /// <summary>Mode de la recherche par tags enregistré ("And" ou "Or").</summary>
    public string TagSearchMode => _settingsService.Current.TagSearchMode;

    /// <summary>Enregistre aussitôt le mode de la recherche par tags, comme le sélecteur
    /// de l'onglet Tags.</summary>
    public void SetTagSearchMode(string mode)
    {
        _settingsService.Current.TagSearchMode = mode;
        _settingsService.Save();
    }
}
