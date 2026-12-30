using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Interop;
using Clypher.Helpers;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class SettingsViewModel : BaseViewModel
{
    private readonly AppSettingsService _settingsService;
    private readonly IHotkeyService _hotkeyService;
    private readonly IClipboardRepository _clipboardRepository;
    private readonly string _databasePath;
    private readonly IWindowsStartup _windowsStartup;

    private int _maxHistorySize;
    private int _maxContentLength;
    private string _hotkeyDisplay;
    private bool _isCapturingHotkey;
    private string? _selectedRunningApp;
    private string _themePreference;
    private string _appIcon;
    private bool _captureText;
    private bool _captureImages;
    private bool _captureFiles;
    private bool _captureHtml;
    private bool _compactEntryDisplay;
    private bool _imageHoverPreview;
    private bool _respectClipboardExclusionFormats;
    private bool _detectSensitiveContent;
    private string _multiPasteSeparator;
    private bool _startWithWindows;
    private int _deletedEntriesRetentionDays;
    private string? _vacuumResult;
    private bool _vacuumResultIsError;
    private readonly IConfirmationDialogService _confirmation;
    private readonly IUnsavedChangesPrompt _unsavedChangesPrompt;
    private TrashContents _trash;
    private string? _trashStatus;

    public int MaxHistorySize
    {
        get => _maxHistorySize;
        set => SetProperty(ref _maxHistorySize, value);
    }

    /// <summary>Jours avant purge des entrées supprimées (0 = désactivé).</summary>
    public int DeletedEntriesRetentionDays
    {
        get => _deletedEntriesRetentionDays;
        set => SetProperty(ref _deletedEntriesRetentionDays, value);
    }

    public int MaxContentLength
    {
        get => _maxContentLength;
        set => SetProperty(ref _maxContentLength, value);
    }

    /// <summary>Capturer le contenu texte depuis le presse-papiers.</summary>
    public bool CaptureText
    {
        get => _captureText;
        set => SetProperty(ref _captureText, value);
    }

    /// <summary>Capturer les images depuis le presse-papiers.</summary>
    public bool CaptureImages
    {
        get => _captureImages;
        set => SetProperty(ref _captureImages, value);
    }

    /// <summary>Capturer les listes de fichiers (chemins copiés) depuis le presse-papiers.</summary>
    public bool CaptureFiles
    {
        get => _captureFiles;
        set => SetProperty(ref _captureFiles, value);
    }

    /// <summary>Capturer la mise en forme HTML posée à côté du texte.</summary>
    public bool CaptureHtml
    {
        get => _captureHtml;
        set => SetProperty(ref _captureHtml, value);
    }

    /// <summary>Affichage compact des entrées (masque la 2e ligne application/heure).</summary>
    public bool CompactEntryDisplay
    {
        get => _compactEntryDisplay;
        set => SetProperty(ref _compactEntryDisplay, value);
    }

    /// <summary>Afficher un aperçu de l'image au survol d'une entrée de type image.</summary>
    public bool ImageHoverPreview
    {
        get => _imageHoverPreview;
        set => SetProperty(ref _imageHoverPreview, value);
    }

    /// <summary>Respecter les formats par lesquels une application demande que son
    /// contenu ne soit pas historisé (mots de passe, navigation privée).</summary>
    public bool RespectClipboardExclusionFormats
    {
        get => _respectClipboardExclusionFormats;
        set => SetProperty(ref _respectClipboardExclusionFormats, value);
    }

    /// <summary>Ne pas capturer les textes qui contiennent un secret reconnu.</summary>
    public bool DetectSensitiveContent
    {
        get => _detectSensitiveContent;
        set => SetProperty(ref _detectSensitiveContent, value);
    }

    /// <summary>Séparateur inséré entre les entrées lors d'un collage multiple
    /// (Alt+Entrée), sous forme échappée ("\n", "\t"...).</summary>
    public string MultiPasteSeparator
    {
        get => _multiPasteSeparator;
        set => SetProperty(ref _multiPasteSeparator, value);
    }

    /// <summary>Résultat de la dernière compaction (« 42,1 Mo → 38,7 Mo (3,4 Mo libérés) »)
    /// ou message d'échec. Vide tant que la compaction n'a jamais été lancée.</summary>
    public string? VacuumResult
    {
        get => _vacuumResult;
        private set => SetProperty(ref _vacuumResult, value);
    }

    /// <summary>Vrai quand VacuumResult porte un échec (affiché en rouge).</summary>
    public bool VacuumResultIsError
    {
        get => _vacuumResultIsError;
        private set => SetProperty(ref _vacuumResultIsError, value);
    }

    /// <summary>Contenu de la corbeille (« Corbeille : 12 éléments et 1 workspace. ») ou
    /// « La corbeille est vide. ». Vide tant que RefreshTrashAsync n'a pas tourné.</summary>
    public string? TrashStatus
    {
        get => _trashStatus;
        private set => SetProperty(ref _trashStatus, value);
    }

    /// <summary>Inscription au démarrage de Windows. Appliquée immédiatement au registre,
    /// puis relue : si l'écriture a échoué, la case revient à l'état réel.</summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (!SetProperty(ref _startWithWindows, value)) return;
            _windowsStartup.SetEnabled(value);
            SetProperty(ref _startWithWindows, _windowsStartup.IsEnabled());
        }
    }

    /// <summary>Entrées du sélecteur de thème, « Suivre le système » en tête.</summary>
#pragma warning disable S2325, CA1822 // Lue par {Binding ThemesDisponibles} (SettingsWindow.xaml) : doit rester d'instance
    public IReadOnlyList<OptionDeTheme> ThemesDisponibles => ThemePalette.Options;
#pragma warning restore S2325, CA1822

    /// <summary>Préférence de thème ("System", ou un identifiant de thème). Appliquée et
    /// persistée immédiatement à la sélection (pas besoin de redémarrer).</summary>
    public string ThemePreference
    {
        get => _themePreference;
        set
        {
            // Le ComboBox est lié en TwoWay sur SelectedValue : si sa liste n'est pas encore
            // peuplée au moment où il applique la sélection, WPF réécrit null dans la
            // propriété. Sans ce garde-fou, ouvrir la fenêtre des paramètres pourrait
            // remettre le thème par défaut ET persister la valeur vide.
            if (value is null || !ThemePalette.EstUneOption(value)) return;

            if (SetProperty(ref _themePreference, value))
            {
                ThemeService.Apply(value);
                _settingsService.Current.ThemePreference = value;
                _settingsService.Save();
            }
        }
    }

    /// <summary>Entrées du sélecteur d'icône.</summary>
#pragma warning disable S2325, CA1822 // Lue par {Binding IconesDisponibles} (SettingsWindow.xaml) : doit rester d'instance
    public IReadOnlyList<OptionIcone> IconesDisponibles => AppIconCatalog.Options;
#pragma warning restore S2325, CA1822

    /// <summary>Icône de l'application (identifiant de <see cref="AppIconCatalog"/>). Appliquée
    /// et persistée immédiatement à la sélection.</summary>
    public string AppIcon
    {
        get => _appIcon;
        set
        {
            // Même garde-fou que ThemePreference : le ComboBox peut réécrire null avant d'être peuplé.
            if (!AppIconCatalog.EstUneOption(value)) return;

            if (SetProperty(ref _appIcon, value))
            {
                AppIconService.Apply(value);
                _settingsService.Current.AppIcon = value;
                _settingsService.Save();
            }
        }
    }

    public string HotkeyDisplay
    {
        get => _hotkeyDisplay;
        private set => SetProperty(ref _hotkeyDisplay, value);
    }

    public uint PendingModifiers { get; private set; }
    public uint PendingVirtualKey { get; private set; }

    public bool IsCapturingHotkey
    {
        get => _isCapturingHotkey;
        private set
        {
            // Quand on entre en mode capture, on met à jour l'affichage pour montrer l'état d'attente
            if (SetProperty(ref _isCapturingHotkey, value) && value)
            {
                HotkeyDisplay = Strings.Settings_Status_WaitingForHotkey;
            }
        }
    }

    public ObservableCollection<string> ExcludedApps { get; }
    public ObservableCollection<string> RunningApps { get; }

    public string? SelectedRunningApp
    {
        get => _selectedRunningApp;
        set
        {
            if (SetProperty(ref _selectedRunningApp, value))
            {
                ((RelayCommand)AddRunningAppCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand StartHotkeyCaptureCommand { get; }
    public ICommand ValidateHotkeyCommand { get; }
    public ICommand RemoveExcludedAppCommand { get; }
    public ICommand OpenSettingsFolderCommand { get; }
    public ICommand AddRunningAppCommand { get; }
    public ICommand RefreshRunningAppsCommand { get; }
    public ICommand VacuumCommand { get; }
    public ICommand EmptyTrashCommand { get; }

    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public SettingsViewModel(AppSettingsService settingsService, IHotkeyService hotkeyService,
        IClipboardRepository clipboardRepository, string databasePath, IWindowsStartup windowsStartup,
        IConfirmationDialogService confirmation, IUnsavedChangesPrompt unsavedChangesPrompt)
    {
        _settingsService = settingsService;
        _hotkeyService = hotkeyService;
        _clipboardRepository = clipboardRepository;
        _databasePath = databasePath;
        _windowsStartup = windowsStartup;
        _confirmation = confirmation;
        _unsavedChangesPrompt = unsavedChangesPrompt;

        var settings = settingsService.Current;
        _maxHistorySize = settings.MaxHistorySize;
        _maxContentLength = settings.MaxContentLength;
        _deletedEntriesRetentionDays = settings.DeletedEntriesRetentionDays;
        // Une préférence inconnue (thème retiré, settings.json bricolé) laisserait le
        // sélecteur vide : on retombe sur « Suivre le système », comme ThemeService.
        _themePreference = ThemePalette.EstUneOption(settings.ThemePreference)
            ? settings.ThemePreference
            : "System";
        _appIcon = AppIconCatalog.EstUneOption(settings.AppIcon) ? settings.AppIcon : AppIconCatalog.DefaultId;
        _captureText = settings.CaptureText;
        _captureImages = settings.CaptureImages;
        _captureFiles = settings.CaptureFiles;
        _captureHtml = settings.CaptureHtml;
        _compactEntryDisplay = settings.CompactEntryDisplay;
        _imageHoverPreview = settings.ImageHoverPreview;
        _respectClipboardExclusionFormats = settings.RespectClipboardExclusionFormats;
        _detectSensitiveContent = settings.DetectSensitiveContent;
        _multiPasteSeparator = settings.MultiPasteSeparator;
        _startWithWindows = windowsStartup.IsEnabled();
        _hotkeyDisplay = BuildHotkeyDisplay(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        ExcludedApps = new ObservableCollection<string>(settings.ExcludedApps);
        RunningApps = new ObservableCollection<string>();
        LoadRunningApps();

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(Cancel);
        StartHotkeyCaptureCommand = new RelayCommand(StartHotkeyCapture);
        ValidateHotkeyCommand = new RelayCommand(ValidateHotkey, CanValidateHotkey);
        RemoveExcludedAppCommand = new RelayCommand<string>(RemoveExcludedApp);
        OpenSettingsFolderCommand = new RelayCommand(OpenSettingsFolder);
        AddRunningAppCommand = new RelayCommand(AddRunningApp, CanAddRunningApp);
        RefreshRunningAppsCommand = new RelayCommand(LoadRunningApps);
        VacuumCommand = new AsyncRelayCommand(CompactDatabaseAsync);
        EmptyTrashCommand = new AsyncRelayCommand(EmptyTrashAsync, () => !_trash.IsEmpty);
    }

    /// <summary>Compaction manuelle de la base (VACUUM) : tailles avant/après
    /// affichées dans VacuumResult. Aucun retry — un échec (base verrouillée
    /// par une écriture concurrente notamment) est journalisé sous la
    /// catégorie « vacuum » et affiché en rouge.</summary>
    private async Task CompactDatabaseAsync()
    {
        try
        {
            var before = new FileInfo(_databasePath).Length;
            await _clipboardRepository.VacuumAsync();
            var after = new FileInfo(_databasePath).Length;
            VacuumResultIsError = false;
            VacuumResult = string.Format(AppCulture.Formatting, Strings.Settings_Status_VacuumResult,
                FileSizeFormatter.Format(before), FileSizeFormatter.Format(after),
                FileSizeFormatter.Format(Math.Max(0, before - after)));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("vacuum", ex);
            VacuumResultIsError = true;
            VacuumResult = Strings.Settings_Status_VacuumFailed;
        }
    }

    /// <summary>Recompte la corbeille, puis met à jour TrashStatus et la disponibilité
    /// d'EmptyTrashCommand. Un échec est journalisé (« trash ») et grise le bouton.</summary>
    public async Task RefreshTrashAsync()
    {
        try
        {
            _trash = await _clipboardRepository.CountTrashAsync();
            TrashStatus = _trash.IsEmpty
                ? Strings.Settings_Status_TrashEmpty
                : string.Format(AppCulture.Formatting, Strings.Settings_Status_TrashContents,
                    TrashContents.Describe(_trash, Strings.Culture));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("trash", ex);
            _trash = default;
            TrashStatus = null;
        }

        ((AsyncRelayCommand)EmptyTrashCommand).RaiseCanExecuteChanged();
    }

    // Recompte d'abord : la corbeille a pu changer depuis l'affichage (onglet
    // Workspaces, purge automatique), et la confirmation doit dire le vrai contenu.
    private async Task EmptyTrashAsync()
    {
        await RefreshTrashAsync();
        if (_trash.IsEmpty) return;

        var message = string.Format(AppCulture.Formatting, Strings.Common_Confirm_EmptyTrash,
            TrashContents.Describe(_trash, Strings.Culture));
        if (!_confirmation.Confirm(message, Strings.Common_Confirm_Title_Delete)) return;

        try
        {
            await _clipboardRepository.EmptyTrashAsync();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("trash", ex);
            VacuumResultIsError = true;
            VacuumResult = Strings.Settings_Status_EmptyTrashFailed;
            await RefreshTrashAsync();
            return;
        }

        await CompactDatabaseAsync();
        await RefreshTrashAsync();
    }

    private void OpenSettingsFolder() => FolderOpener.Open(_settingsService.SettingsFolderPath);

    private static string BuildHotkeyDisplay(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((modifiers & 0x0008) != 0) parts.Add("Win");

        var key = KeyInterop.KeyFromVirtualKey((int)virtualKey);
        parts.Add(key.ToString());

        return string.Join("+", parts);
    }

    private void StartHotkeyCapture()
    {
        // Réinitialiser les valeurs pending quand on commence une nouvelle capture
        PendingModifiers = 0;
        PendingVirtualKey = 0;
        IsCapturingHotkey = true;
    }

    public void OnHotkeyCapture(KeyEventArgs e)
    {
        if (!IsCapturingHotkey) return;
        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            CancelHotkeyCapture();
            return;
        }

        // Modificateur seul, Win compris : la combinaison n'est pas complète, on n'affiche
        // que les modificateurs enfoncés.
        if (IsModifierKey(key))
        {
            UpdateLiveHotkeyDisplay();
            return;
        }

        var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;

        // Combinaison retenue en attente : l'enregistrement se fait au clic sur Valider.
        var mods = CurrentModifierFlags();
        PendingModifiers = mods;
        PendingVirtualKey = vk;
        HotkeyDisplay = BuildHotkeyDisplay(mods, vk);
        ((RelayCommand)ValidateHotkeyCommand).RaiseCanExecuteChanged();
    }

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    /// <summary>Modificateurs enfoncés, au format MOD_* de RegisterHotKey.</summary>
    private static uint CurrentModifierFlags()
    {
        uint mods = 0;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= 0x0002;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= 0x0001;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= 0x0004;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= 0x0008;
        return mods;
    }

    private void CancelHotkeyCapture()
    {
        IsCapturingHotkey = false;
        PendingModifiers = 0;
        PendingVirtualKey = 0;
        // Restaurer l'affichage du raccourci actuel depuis les settings
        var settings = _settingsService.Current;
        HotkeyDisplay = BuildHotkeyDisplay(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        ((RelayCommand)ValidateHotkeyCommand).RaiseCanExecuteChanged();
    }

    private bool CanValidateHotkey()
    {
        // La validation est possible seulement si on est en mode capture
        // et qu'on a une touche principale valide (pas seulement des modificateurs)
        return IsCapturingHotkey && PendingVirtualKey != 0;
    }

    private void ValidateHotkey()
    {
        // Si pas de combinaison valide, retour au mode capture
        if (!CanValidateHotkey())
        {
            return;
        }

        // Enregistrer immédiatement le raccourci
        var settings = _settingsService.Current;
        settings.HotkeyModifiers = PendingModifiers;
        settings.HotkeyVirtualKey = PendingVirtualKey;
        _hotkeyService.Reregister(PendingModifiers, PendingVirtualKey);
        _settingsService.Save();

        // Sortir du mode capture
        IsCapturingHotkey = false;
        PendingModifiers = 0;
        PendingVirtualKey = 0;
        ((RelayCommand)ValidateHotkeyCommand).RaiseCanExecuteChanged();
    }

    private void UpdateLiveHotkeyDisplay()
    {
        // Afficher les modificateurs en temps réel pendant la capture
        var parts = new List<string>();
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        if (parts.Count > 0)
        {
            HotkeyDisplay = string.Join("+", parts) + "+...";
        }
        else
        {
            HotkeyDisplay = Strings.Settings_Status_WaitingForHotkey;
        }
    }

    private static string NormalizeAppName(string name)
    {
        name = name.Trim().ToLowerInvariant();
        if (name.EndsWith(".exe", StringComparison.Ordinal))
        {
            name = name[..^4];
        }
        return name;
    }

    private void RemoveExcludedApp(string? app)
    {
        if (app is not null && ExcludedApps.Remove(app))
        {
            PersistExcludedApps();
        }
    }

    // Liste à effet immédiat, comme les Groupes et les Tags : Enregistrer et Annuler ne la
    // concernent pas. Seule la liste est écrite dans Current ; les réglages simples en
    // attente restent dans le ViewModel jusqu'à Save().
    private void PersistExcludedApps()
    {
        _settingsService.Current.ExcludedApps = ExcludedApps.ToList();
        _settingsService.Save();
    }

    private void Save()
    {
        ApplyPendingChanges();
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Vrai si un réglage de l'onglet Général diffère de ce qui est enregistré.</summary>
    public bool HasPendingChanges
    {
        get
        {
            var settings = _settingsService.Current;
            return MaxHistorySize != settings.MaxHistorySize
                || MaxContentLength != settings.MaxContentLength
                || DeletedEntriesRetentionDays != settings.DeletedEntriesRetentionDays
                || CaptureText != settings.CaptureText
                || CaptureImages != settings.CaptureImages
                || CaptureFiles != settings.CaptureFiles
                || CaptureHtml != settings.CaptureHtml
                || CompactEntryDisplay != settings.CompactEntryDisplay
                || ImageHoverPreview != settings.ImageHoverPreview
                || RespectClipboardExclusionFormats != settings.RespectClipboardExclusionFormats
                || DetectSensitiveContent != settings.DetectSensitiveContent
                || MultiPasteSeparator != settings.MultiPasteSeparator;
        }
    }

    /// <summary>À la fermeture de la fenêtre (Fermer, croix, Alt+F4) : si des réglages Général
    /// sont en attente, demande s'il faut les enregistrer. Rend false si l'utilisateur annule la
    /// fermeture.</summary>
    public bool ConfirmClose()
    {
        if (!HasPendingChanges) return true;

        switch (_unsavedChangesPrompt.Ask())
        {
            case UnsavedChangesChoice.Save:
                ApplyPendingChanges();
                return true;
            case UnsavedChangesChoice.Discard:
                return true;
            default:
                return false;
        }
    }

    /// <summary>À la fermeture de la fenêtre : si un formulaire (Règles, Scripts, Groupes) n'est pas
    /// validé, demande s'il faut l'abandonner. Rend false si l'utilisateur garde la fenêtre ouverte.</summary>
    public bool ConfirmDiscardForms(bool hasUnsavedForm) =>
        !hasUnsavedForm
        || _confirmation.Confirm(
            Strings.Settings_Confirm_DiscardFormsOnClose,
            Strings.Settings_Confirm_UnsavedChanges_Title,
            Strings.ConfirmDialog_Btn_Discard);

    // Seuls les réglages de l'onglet Général attendent Enregistrer : les listes, le raccourci
    // (bouton Valider), le thème et le démarrage avec Windows s'appliquent tout de suite.
    private void ApplyPendingChanges()
    {
        var settings = _settingsService.Current;
        settings.MaxHistorySize = MaxHistorySize;
        settings.MaxContentLength = MaxContentLength;
        settings.DeletedEntriesRetentionDays = DeletedEntriesRetentionDays;
        settings.CaptureText = CaptureText;
        settings.CaptureImages = CaptureImages;
        settings.CaptureFiles = CaptureFiles;
        settings.CaptureHtml = CaptureHtml;
        settings.CompactEntryDisplay = CompactEntryDisplay;
        settings.ImageHoverPreview = ImageHoverPreview;
        settings.RespectClipboardExclusionFormats = RespectClipboardExclusionFormats;
        settings.DetectSensitiveContent = DetectSensitiveContent;
        settings.MultiPasteSeparator = MultiPasteSeparator;
        _settingsService.Save();
    }

    private bool CanAddRunningApp()
        => !string.IsNullOrWhiteSpace(SelectedRunningApp) && !ExcludedApps.Contains(NormalizeAppName(SelectedRunningApp));

    private void AddRunningApp()
    {
        if (SelectedRunningApp is null) return;

        var normalized = NormalizeAppName(SelectedRunningApp);
        if (!ExcludedApps.Contains(normalized))
        {
            ExcludedApps.Add(normalized);
            PersistExcludedApps();
        }
        SelectedRunningApp = null;
    }

    private void LoadRunningApps()
    {
        RunningApps.Clear();

        // Nom du processus actuel pour l'exclure
        var currentProcessName = Process.GetCurrentProcess().ProcessName;

        // Ensemble pour éviter les doublons (plusieurs instances du même exe)
        var appNames = new HashSet<string>();

        try
        {
#pragma warning disable S3267 // ProcessName peut lever : l'accès doit rester dans le try de la boucle
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    var processName = process.ProcessName;

                    // Ignorer Clypher lui-même et les processus sans nom
                    if (string.IsNullOrEmpty(processName) ||
                        processName.Equals(currentProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Normaliser et ajouter
                    var normalized = NormalizeAppName(processName);
                    appNames.Add(normalized);
                }
                catch
                {
                    // Certains processus système peuvent lever des exceptions lors de l'accès à ProcessName
                }
            }
#pragma warning restore S3267

            // Trier alphabétiquement et remplir la collection
            foreach (var appName in appNames.OrderBy(n => n))
            {
                RunningApps.Add(appName);
            }
        }
        catch
        {
            // En cas d'erreur, laisser la liste vide
        }
    }

    private void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);
}
