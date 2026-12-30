using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clypher.Data;
using Clypher.Data.Repositories;
using Clypher.Helpers;
using Clypher.Interop;
using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Clypher.Views;
using Hardcodet.Wpf.TaskbarNotification;

namespace Clypher;

public partial class App : Application
{
    private static readonly int ShowMessageId = (int)NativeMethods.RegisterWindowMessage("Clypher_ShowQuickSearch");
    private Mutex? _mutex;

    private HwndSource? _messageWindow;
    private TaskbarIcon? _trayIcon;
#pragma warning disable CA1859 // Type d'interface voulu : dépendre du contrat, pas de l'implémentation
    private IClipboardService? _clipboardService;
#pragma warning restore CA1859
    private HotkeyService? _hotkeyService;
    private QuickSearchWindow? _quickSearchWindow;
    private ITextTransformService? _transformService;
    private ScriptingService? _scriptingService;
    private AppSettingsService? _settingsService;
    private ClipboardExclusionDetector? _exclusionDetector;
    private readonly WpfClipboardFormatProbe _clipboardProbe = new();
    private ClipGroupRepository? _groupRepository;
    private ITagRepository? _tagRepository;
    private IStatisticsRepository? _statisticsRepository;
    private IImportExportService? _importExportService;
    private IDittoImportService? _dittoImportService;
    private IDittoExportService? _dittoExportService;
#pragma warning disable CA1859 // Type d'interface voulu : dépendre du contrat, pas de l'implémentation
    private IErrorLogReader? _errorLogReader;
#pragma warning restore CA1859
    private DbConnectionFactory? _dbConnectionFactory;
    private WorkspaceRepository? _workspaceRepository;
    private WorkspaceService? _workspaceService;
    private WorkspaceIndicator? _workspaceIndicator;
    private IReadOnlyList<Workspace> _availableWorkspaces = Array.Empty<Workspace>();
    private System.Windows.Controls.MenuItem? _trayWorkspacesMenu;
    private IClipboardRepository? _clipboardRepository;
    private SettingsWindow? _settingsWindow;
    private System.Threading.Timer? _purgeTimer;
    private DispatcherTimer? _clipboardDebounce;
    private const int ClipboardDebounceMs = 300;

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Les cultures ambiantes du thread UI ne sont fiables qu'un instant : un composant
        // du démarrage les réécrit avec la culture système après OnStartup. Les capturer
        // dès la première instruction, laisser CLYPHER_UI_CULTURE
        // les remplacer si posée, puis les épingler sur les ressources et le formatage WPF.
        PinCultures(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

        EventManager.RegisterClassHandler(typeof(Window), Window.LoadedEvent,
            new RoutedEventHandler((sender, _) => WindowCaption.Appliquer((Window)sender)));

        var dataDirArg = ParseDataDirArg(e.Args);
        if (!string.IsNullOrEmpty(dataDirArg))
        {
            Environment.SetEnvironmentVariable("CLYPHER_DATA_DIR", dataDirArg);
        }

        DispatcherUnhandledException += (_, ex) =>
        {
            ErrorLog.Write("crash", ex.Exception);
            ex.Handled = false;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            if (ex.ExceptionObject is Exception exception) ErrorLog.Write("crash", exception);
        };

        var mutex = new Mutex(initiallyOwned: true, InstanceNames.MutexName, out var createdNew);
        if (!createdNew)
        {
            var existingHandle = NativeMethods.FindWindow(null, InstanceNames.ListenerWindow);
            if (existingHandle != IntPtr.Zero)
            {
                NativeMethods.PostMessage(existingHandle, (uint)ShowMessageId, IntPtr.Zero, IntPtr.Zero);
            }
            mutex.Dispose();
            Shutdown();
            return;
        }
        _mutex = mutex;

        base.OnStartup(e);

        var connectionFactory = new DbConnectionFactory();
        _dbConnectionFactory = connectionFactory;
        using (var connection = connectionFactory.CreateOpenConnection())
        {
            MigrationRunner.RunMigrations(connection);
        }

        var repository = new ClipboardRepository(connectionFactory);
        _clipboardRepository = repository;
        var tagRepository = new TagRepository(connectionFactory);
        _tagRepository = tagRepository;
        _groupRepository = new ClipGroupRepository(connectionFactory);
        _statisticsRepository = new StatisticsRepository(connectionFactory);
        _errorLogReader = new ErrorLogReader();
        _settingsService = new AppSettingsService();
        _workspaceRepository = new WorkspaceRepository(connectionFactory);
        _workspaceService = new WorkspaceService(_workspaceRepository, _settingsService);
        await _workspaceService.EnsureActiveIsValidAsync();
        _exclusionDetector = new ClipboardExclusionDetector(_clipboardProbe);
        ThemeService.Apply(_settingsService.Current.ThemePreference);
        var transformRuleRepository = new TransformRuleRepository(connectionFactory);
        var scriptRepository = new ScriptRepository(connectionFactory);
        _clipboardService = new ClipboardService(repository, tagRepository, _settingsService);
        _importExportService = new ImportExportService(repository, _groupRepository, tagRepository, transformRuleRepository, scriptRepository, _workspaceRepository);
        _dittoImportService = new DittoImportService(repository, _settingsService);
        _dittoExportService = new DittoExportService(repository);

        // Purge des éléments supprimés dépassant le seuil de rétention, et plafond du
        // dossier logs\ : une fois au démarrage, puis toutes les 24 h tant que
        // l'application vit dans le tray.
        _ = _clipboardService.PurgeDeletedAsync(_settingsService.Current.DeletedEntriesRetentionDays);
        _ = PurgeErrorLogsAsync();
        _purgeTimer = new System.Threading.Timer(
            state =>
            {
                _ = _clipboardService.PurgeDeletedAsync(_settingsService.Current.DeletedEntriesRetentionDays);
                _ = PurgeErrorLogsAsync();
            },
            state: null,
            dueTime: TimeSpan.FromHours(24),
            period: TimeSpan.FromHours(24));

        // Hors du timer de purge : il pourrait supprimer la copie d'un import en cours.
        _ = Task.Run(() => DittoImportService.PurgerCopiesOrphelines(Path.GetTempPath()));

        _transformService = new TextTransformService(transformRuleRepository);
        _scriptingService = new ScriptingService(scriptRepository);

        _trayIcon = (TaskbarIcon)FindResource("TrayIcon");
        AppIconService.Apply(_settingsService.Current.AppIcon);
        if (_settingsService.WereReset)
        {
            new TrayNotificationService(_trayIcon).ShowError(
                Clypher.Resources.Strings.Tray_Notification_SettingsResetTitle,
                Clypher.Resources.Strings.Tray_Notification_SettingsReset);
        }

        // Sous-menu Workspaces en tête du menu du tray : son contenu
        // est reconstruit à chaque rafraîchissement de l'indicateur, et à chaque
        // ouverture — IsCheckable inverse la coche au clic, même sur l'actif.
        _trayWorkspacesMenu = new System.Windows.Controls.MenuItem
        {
            Header = Clypher.Resources.Strings.Tray_Menu_Workspaces,
        };
        _trayWorkspacesMenu.SubmenuOpened += (_, _) => RebuildTrayWorkspacesMenu();
        _trayIcon.ContextMenu!.Items.Insert(0, _trayWorkspacesMenu);
        _trayIcon.ContextMenu!.Items.Insert(1, new System.Windows.Controls.Separator());

        _ = RefreshWorkspaceIndicatorAsync();
        // Abonnement unique : la fenêtre de recherche n'est construite qu'au premier
        // raccourci, mais l'indicateur doit suivre les bascules dès le démarrage.
        _workspaceService.ActiveWorkspaceChanged += (_, _) => _ = RefreshWorkspaceIndicatorAsync();

        var parameters = new HwndSourceParameters(InstanceNames.ListenerWindow)
        {
            WindowStyle = 0,
            Width = 0,
            Height = 0,
            ParentWindow = IntPtr.Zero, // top-level cachée (pas WS_VISIBLE) : trouvable via FindWindow, contrairement à HWND_MESSAGE
        };
        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);
        NativeMethods.AddClipboardFormatListener(_messageWindow.Handle);
        _clipboardDebounce = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(ClipboardDebounceMs)
        };
        _clipboardDebounce.Tick += (_, _) =>
        {
            _clipboardDebounce.Stop();
            OnClipboardUpdated();
        };

        _hotkeyService = new HotkeyService(_messageWindow, _settingsService.Current);
        if (!_hotkeyService.Register())
        {
            Debug.WriteLine("Clypher: failed to register the global hotkey.");
        }
        _hotkeyService.HotkeyPressed += OnHotkeyPressed;

        // Coût de première construction (~120 ms mesurés, davantage en profil réel),
        // déplacé pendant que Clypher est au repos dans le tray,
        // tray, plutôt que payé au premier appui du raccourci. Délai choisi pour
        // laisser le démarrage (migrations, tray, hotkey ci-dessus) se stabiliser
        // avant d'ajouter la charge du préchauffage.
        var warmupTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(QuickSearchWarmupDelaySeconds)
        };
        warmupTimer.Tick += (_, _) =>
        {
            warmupTimer.Stop();
            EnsureQuickSearchWindow().WarmUp();
        };
        warmupTimer.Start();
    }

    private const int QuickSearchWarmupDelaySeconds = 3;

    private bool IsOwnPaste() => _clipboardProbe.IsFormatAvailable(ClipboardMarker.InternalPasteFormat);

    private bool IsExcludedByFormat()
    {
        if (_exclusionDetector is null || _settingsService is null) return false;
        var reason = _exclusionDetector.GetExclusionReason(_settingsService.Current);
        if (reason is null) return false;
        Debug.WriteLine($"Clypher: capture ignored, exclusion format \"{reason}\"");
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_CLIPBOARDUPDATE)
        {
            if (IsOwnPaste()) return IntPtr.Zero;
            if (IsExcludedByFormat()) return IntPtr.Zero;
            _clipboardDebounce?.Stop();   // ≡ KillTimer
            _clipboardDebounce?.Start();  // ≡ SetTimer
        }
        else if (msg == ShowMessageId)
        {
            OnHotkeyPressed(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    private async void OnClipboardUpdated()
    {
        if (IsOwnPaste())
        {
            return; // notre propre collage, pas une vraie copie utilisateur
        }

        if (IsExcludedByFormat())
        {
            return; // le presse-papiers peut avoir changé pendant le debounce
        }

        try
        {
            string content;
            ContentType contentType;
            byte[]? imageData = null;
            string? htmlData = null;

            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>();
                content = FileListContent.Join(files);
                contentType = ContentType.Files;
            }
            else if (Clipboard.ContainsImage())
            {
                content = "[Image]";
                contentType = ContentType.Image;
                // Éviter l'encodage PNG si les images ne sont pas capturées : AddEntryAsync
                // rejetterait l'entrée de toute façon (règle d'admission de référence).
                if (_settingsService is { } settings && settings.Current.CaptureImages
                    && Clipboard.GetImage() is { } image)
                {
                    imageData = EncodeImageToPng(image);
                }
            }
            else if (Clipboard.ContainsText())
            {
                content = Clipboard.GetText();
                contentType = ContentType.Text;
                // Même court-circuit que l'image : AddEntryAsync jetterait le HTML de toute façon.
                if (_settingsService is { } settings && settings.Current.CaptureHtml)
                {
                    htmlData = ReadHtml();
                }
            }
            else
            {
                return;
            }

            var sourceApp = GetForegroundProcessName();
            var entry = new ClipboardEntry
            {
                Content = content,
                ContentType = contentType,
                SourceApp = sourceApp,
                CapturedAt = DateTime.Now,
                ImageData = imageData,
                HtmlData = htmlData,
            };

#pragma warning disable S8969 // CS8602 sans ce ! : le compilateur ne prouve pas la non-nullité ici
            await _clipboardService!.AddEntryAsync(entry);
#pragma warning restore S8969
        }
        catch (Exception ex)
        {
            ErrorLog.Write("clipboard-capture", ex);
        }
    }

    // Lu à part : un CF_HTML illisible ne doit jamais faire perdre le texte.
    private static string? ReadHtml()
    {
        try
        {
            return Clipboard.ContainsText(TextDataFormat.Html)
                ? HtmlClipboardContent.Normalize(Clipboard.GetText(TextDataFormat.Html))
                : null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("clipboard-html", ex);
            return null;
        }
    }

    private static byte[] EncodeImageToPng(System.Windows.Media.Imaging.BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static string? GetForegroundProcessName()
    {
        try
        {
            var hwnd = NativeMethods.GetForegroundWindow();
            NativeMethods.GetWindowThreadProcessId(hwnd, out var processId);
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("source-app", ex);
            return null;
        }
    }

    private void OnShowSettingsClick(object sender, RoutedEventArgs e) => ShowSettings();

    private void ShowSettings(SettingsTarget? target = null)
    {
        WindowActivator.ShowOrActivate(_settingsWindow, w => _settingsWindow = w,
            () =>
            {
                var window = new SettingsWindow(
                    new SettingsViewModel(_settingsService!, _hotkeyService!, _clipboardRepository!,
                        _dbConnectionFactory!.DatabasePath, new WindowsStartup(), new ConfirmationDialogService(),
                        new UnsavedChangesPrompt()),
                    new TransformRulesViewModel(_transformService!, new ConfirmationDialogService()),
                    new ScriptsViewModel(_scriptingService!, new ConfirmationDialogService()),
                    new GroupsViewModel(_groupRepository!, new ConfirmationDialogService()),
                    new WorkspacesViewModel(_workspaceRepository!, _workspaceService!, new ConfirmationDialogService()),
                    new TagsManagementViewModel(_tagRepository!, _clipboardService!, _settingsService!),
                    new ExportImportView(_clipboardService!, _groupRepository!, _importExportService!, _dittoImportService!, _dittoExportService!, _settingsService!),
                    new StatisticsViewModel(_statisticsRepository!, _workspaceRepository!),
                    new ErrorsViewModel(_errorLogReader!, new ConfirmationDialogService(), new WpfClipboardTextWriter()),
                    _settingsService!);
                // À la fermeture, pas à la sauvegarde : l'onglet Workspaces persiste
                // en base immédiatement, et l'indicateur couvre aussi une annulation.
                window.Closed += (_, _) => _ = RefreshWorkspaceIndicatorAsync();
                return window;
            });
        // Après ShowOrActivate, et non dans la fabrique : si les Paramètres sont déjà
        // ouverts, la fabrique ne tourne pas, et l'onglet demandé serait ignoré.
        if (target is { } t) _settingsWindow?.Navigate(t);
    }

    private void ShowSettingsWithGroupTab() => ShowSettings(new SettingsTarget(SettingsTab.Groups));

    /// <summary>Recalcule l'indicateur du workspace actif (infobulle du tray, bandeau
    /// de la recherche, sous-menu du tray) depuis la base et le pousse aux affichages
    /// existants. Appelée au démarrage, à chaque bascule et à la fermeture des
    /// Paramètres : jamais sur le raccourci, qui rejoue le cache.</summary>
    private async Task RefreshWorkspaceIndicatorAsync()
    {
        var activeWorkspaces = await _workspaceRepository!.GetActiveAsync();
        _availableWorkspaces = activeWorkspaces;

        var workspace = await _workspaceRepository.GetByIdAsync(_workspaceService!.ActiveWorkspaceId)
            ?? new Workspace { Id = Workspace.DefaultId };
        var indicator = WorkspaceIndicator.For(workspace, Clypher.Resources.Strings.Culture);
        _workspaceIndicator = indicator;
        _trayIcon!.ToolTipText = indicator.TrayToolTip;
        _quickSearchWindow?.ViewModel.SetWorkspaceIndicator(indicator);
        _quickSearchWindow?.ViewModel.SetAvailableWorkspaces(activeWorkspaces);

        RebuildTrayWorkspacesMenu();
    }

    /// <summary>Fills the tray Workspaces submenu from the cache, active one checked,
    /// then "New workspace…".</summary>
    private void RebuildTrayWorkspacesMenu()
    {
        _trayWorkspacesMenu!.Items.Clear();
        foreach (var ws in _availableWorkspaces)
        {
            var id = ws.Id;
            var item = new System.Windows.Controls.MenuItem
            {
                // Le nom est une donnée : un TextBlock en Header évite qu'un « _ »
                // devienne une touche d'accès.
                Header = new System.Windows.Controls.TextBlock
                {
                    Text = WorkspaceService.DisplayName(ws, Clypher.Resources.Strings.Culture),
                },
                // Sans IsCheckable, le template Fluent (SubmenuItemTemplateKey) laisse la
                // case de coche repliée : IsChecked seul n'affiche rien.
                IsCheckable = true,
                IsChecked = ws.Id == _workspaceService!.ActiveWorkspaceId,
            };
            item.Click += (_, _) => _ = _workspaceService.SwitchToAsync(id);
            _trayWorkspacesMenu.Items.Add(item);
        }

        _trayWorkspacesMenu.Items.Add(new System.Windows.Controls.Separator());
        var newWorkspaceItem = new System.Windows.Controls.MenuItem { Header = Clypher.Resources.Strings.Tray_Menu_NewWorkspace };
        newWorkspaceItem.Click += (_, _) => ShowSettings(new SettingsTarget(SettingsTab.Workspaces, SettingsField.WorkspaceName));
        _trayWorkspacesMenu.Items.Add(newWorkspaceItem);
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        if (_quickSearchWindow is { IsVisible: true })
        {
            _quickSearchWindow.Hide();
            return;
        }

        var previousForegroundWindow = NativeMethods.GetForegroundWindow();
        var window = EnsureQuickSearchWindow();
        if (_workspaceIndicator is { } i) window.ViewModel.SetWorkspaceIndicator(i);
        window.ViewModel.SetAvailableWorkspaces(_availableWorkspaces);
        window.PrepareForShow(previousForegroundWindow);
        window.Show();

        var handle = new WindowInteropHelper(window).Handle;
        ForegroundActivator.ActivateAndWait(handle);
    }

    /// <summary>La fenêtre vit toute la session (Hide sur désactivation, jamais
    /// Close) : construite et abonnée une seule fois, puis réaffichée par
    /// PrepareForShow qui remet l'état à zéro. IsLoaded couvre une fenêtre
    /// fermée malgré tout (Alt+F4) : la recréer plutôt que réafficher une
    /// fenêtre fermée.</summary>
    private QuickSearchWindow EnsureQuickSearchWindow()
    {
        var window = _quickSearchWindow;
        if (window is not { IsLoaded: true })
        {
            var confirmationDialogService = new ConfirmationDialogService();
            var viewModel = new QuickSearchViewModel(_clipboardService!, confirmationDialogService, _groupRepository, _settingsService!, new TrayNotificationService(_trayIcon!));
            EventHandler reloadOnSwitch = (_, _) => viewModel.ReloadForWorkspace();
            _workspaceService!.ActiveWorkspaceChanged += reloadOnSwitch;
            window = new QuickSearchWindow(viewModel, _clipboardService!, _transformService!, _scriptingService!, _settingsService!, _errorLogReader!, new PreferenceToggles(_settingsService!, new WindowsStartup()));
            window.WorkspaceSwitchRequested += (sender, id) => _ = _workspaceService.SwitchToAsync(id);
            window.SettingsRequested += (_, _) => ShowSettings();
            window.SettingsTargetRequested += (_, target) => ShowSettings(target);
            window.CreateGroupRequested += (_, _) => ShowSettingsWithGroupTab();
            window.ExitRequested += (_, _) => OnExitClick(this, new RoutedEventArgs());
            // Une fenêtre fermée par Alt+F4 est recréée au raccourci suivant : sans ce
            // retrait, l'ancien ViewModel resterait abonné, donc vivant et rechargé pour rien.
            window.Closed += (_, _) => _workspaceService.ActiveWorkspaceChanged -= reloadOnSwitch;
            _quickSearchWindow = window;
        }
        return window;
    }

    private void OnTrayDoubleClick(object sender, RoutedEventArgs e) => OnHotkeyPressed(this, EventArgs.Empty);

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        _hotkeyService?.Dispose();
        if (_messageWindow is not null)
        {
            NativeMethods.RemoveClipboardFormatListener(_messageWindow.Handle);
            _messageWindow.Dispose();
        }
        _trayIcon?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _purgeTimer?.Dispose();
        _mutex?.ReleaseMutex();
        base.OnExit(e);
    }

    internal static string? ParseDataDirArg(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--data-dir") return args[i + 1];
        }
        return null;
    }

    /// <summary>Fixe les cultures de résolution des ressources et de formatage WPF pour
    /// toute la vie de l'application : <see cref="CultureInfo.CurrentCulture"/> et
    /// <see cref="CultureInfo.CurrentUICulture"/> capturées au tout début du démarrage,
    /// remplacées par CLYPHER_UI_CULTURE (levier de développement, documenté dans le
    /// README) si posée et valide. <c>Strings.Culture</c> suit la culture UI (langue des
    /// libellés) ; <see cref="FrameworkElement.LanguageProperty"/> suit la culture de
    /// formatage (dates, nombres dans les <c>StringFormat</c>) — les deux via un unique
    /// <c>OverrideMetadata</c> global, pas fenêtre par fenêtre. <see cref="AppCulture.Formatting"/>
    /// reçoit la même valeur, pour le formatage côté C# (hors XAML). Aucune des deux
    /// cultures ambiantes du thread UI n'est fiable après <c>OnStartup</c>.</summary>
    private static void PinCultures(CultureInfo capturedCulture, CultureInfo capturedUICulture)
    {
        CultureInfo? requested = null;
        var requestedName = Environment.GetEnvironmentVariable("CLYPHER_UI_CULTURE");
        if (!string.IsNullOrWhiteSpace(requestedName))
        {
            try
            {
                requested = CultureInfo.GetCultureInfo(requestedName);
            }
            catch (CultureNotFoundException)
            {
                // Culture inconnue : on retombe sur les cultures capturées au démarrage.
            }
        }

        Clypher.Resources.Strings.Culture = requested ?? capturedUICulture;

        var formattingCulture = requested ?? capturedCulture;
        AppCulture.Formatting = formattingCulture;
        if (!string.IsNullOrEmpty(formattingCulture.IetfLanguageTag))
        {
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(formattingCulture.IetfLanguageTag)));
        }
    }

    /// <summary>Applique le plafond du dossier logs\ : supprime les journaux les plus
    /// anciens au-delà de <see cref="ErrorLogRetention.MaxFiles"/>. Les fichiers non
    /// reconnus comme journaux (diagnostic <c>{category}.log</c>) ne sont pas purgés.
    /// Appelée au démarrage et par le timer de purge 24 h — jamais depuis
    /// <c>ErrorLog.Write</c>.</summary>
    private async Task PurgeErrorLogsAsync()
    {
        try
        {
            if (_errorLogReader is null)
            {
                return;
            }

            var entries = await _errorLogReader.ListAsync();
            var excess = ErrorLogRetention.SelectForDeletion(entries, ErrorLogRetention.MaxFiles);
            if (excess.Count > 0)
            {
                await _errorLogReader.DeleteAllAsync(excess);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("log-retention", ex);
        }
    }
}
