using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Clypher.Services;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettingsService _settingsService;

    public SettingsViewModel ViewModel { get; }

    private SettingsTarget? _pendingTarget;
    private bool _closeWithoutPrompt;
    private readonly Func<bool> _hasUnsavedForm;
    private readonly WorkspacesView _workspacesView;
    private readonly WorkspacesViewModel _workspacesViewModel;

#pragma warning disable S107 // Constructeur alimenté par l'injection de dépendances
    public SettingsWindow(
        SettingsViewModel viewModel,
        TransformRulesViewModel transformRulesViewModel,
        ScriptsViewModel scriptsViewModel,
        GroupsViewModel groupsViewModel,
        WorkspacesViewModel workspacesViewModel,
        TagsManagementViewModel tagsManagementViewModel,
        ExportImportView exportImportView,
        StatisticsViewModel statisticsViewModel,
        ErrorsViewModel errorsViewModel,
        AppSettingsService settingsService)
#pragma warning restore S107
    {
        InitializeComponent();

        _settingsService = settingsService;
        var settings = settingsService.Current;
        _workspacesViewModel = workspacesViewModel;
        if (settings.SettingsWindowWidth is { } width) Width = width;
        if (settings.SettingsWindowHeight is { } height) Height = height;
        // Avant Show() : CenterOwner ne marche pas sans Owner (fenêtre de tray), et le
        // centrage WPF de secours vise l'écran principal même en multi-écrans.
        WindowPlacer.RestoreOrCenter(this, settings.SettingsWindowLeft, settings.SettingsWindowTop);
        ViewModel = viewModel;
        DataContext = viewModel;
        _hasUnsavedForm = () => transformRulesViewModel.HasUnsavedForm
            || scriptsViewModel.HasUnsavedForm
            || groupsViewModel.HasUnsavedForm;
        // Enregistrer et Annuler ont déjà tranché pour les réglages Général : la fermeture
        // qui suit ne redemande que pour les formulaires.
        viewModel.Saved += (_, _) => CloseWithoutPrompt();
        viewModel.Cancelled += (_, _) => CloseWithoutPrompt();

        // L'onglet Import/Export vit dans cette fenêtre : sans ce rechargement, le
        // prochain enregistrement d'une règle ou d'un script réécrirait par-dessus
        // l'import la copie que les deux ViewModels ont prise à l'ouverture.
        exportImportView.RulesOrScriptsImported += (_, _) =>
        {
            transformRulesViewModel.Reload();
            scriptsViewModel.Reload();
        };

        // Écouter les changements de propriétés du ViewModel pour donner le focus au TextBox
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        TransformRulesTab.Content = new TransformRulesView { DataContext = transformRulesViewModel };
        ScriptsTab.Content = new ScriptsView { DataContext = scriptsViewModel };
        GroupsTab.Content = new GroupsView { DataContext = groupsViewModel };
        // RessourcesInvariantesTests resolves the type of an injected view from this
        // "Content = new …" form only: keep it and read the view back from the tab.
        WorkspacesTab.Content = new WorkspacesView { DataContext = workspacesViewModel };
        _workspacesView = (WorkspacesView)WorkspacesTab.Content;
        TagsTab.Content = new TagsManagementView { DataContext = tagsManagementViewModel };
        ImportExportTab.Content = exportImportView;
        StatisticsTab.Content = new StatisticsView { DataContext = statisticsViewModel };
        ErrorsTab.Content = new ErrorsView { DataContext = errorsViewModel };

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionInfoText.Text = $"Clypher v{version?.ToString(3)} — build {BuildInfo.BuildDate}";

        Loaded += OnLoaded;
        Closing += OnClosing;
        MainTabControl.SelectionChanged += OnMainTabSelectionChanged;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // Les formulaires d'abord : ni Enregistrer ni Annuler ne les concernent. Puis les réglages
        // Général, sauf si Enregistrer ou Annuler viennent de trancher.
        if (!ViewModel.ConfirmDiscardForms(_hasUnsavedForm())
            || (!_closeWithoutPrompt && !ViewModel.ConfirmClose()))
        {
            e.Cancel = true;
            // La fenêtre reste ouverte : la prochaine fermeture doit tout redemander.
            _closeWithoutPrompt = false;
            return;
        }

        PersistWindowBounds();
    }

    private void CloseWithoutPrompt()
    {
        _closeWithoutPrompt = true;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // Enregistrer / Annuler ne concernent que l'onglet Général ; partout ailleurs, tout est déjà
    // enregistré, et le pied ne propose que Fermer.
    private void UpdateFooter()
    {
        var isGeneral = MainTabControl.SelectedItem == GeneralTab;
        SaveCancelButtons.Visibility = isGeneral ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Visibility = isGeneral ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateFooter();
        _ = ViewModel.RefreshTrashAsync();

        if (_pendingTarget is { } target)
        {
            _pendingTarget = null;
            Navigate(target);
        }
    }

    /// <summary>Affiche l'onglet de <paramref name="target"/> et focalise son champ
    /// éventuel. Avant le chargement de la fenêtre, la cible est retenue et appliquée
    /// au Loaded.</summary>
    public void Navigate(SettingsTarget target)
    {
        if (!IsLoaded)
        {
            _pendingTarget = target;
            return;
        }

        MainTabControl.SelectedItem = TabItemOf(target.Tab);
        if (target.Field is not { } field) return;

        // A window already open may show an existing workspace: back to creation mode first.
        if (field == SettingsField.WorkspaceName) _workspacesViewModel.NewWorkspaceCommand.Execute(null);

        var control = FieldControl(field);
        // Le contenu d'un onglet n'entre dans l'arbre visuel qu'à la mise en page qui
        // suit sa sélection : focaliser tout de suite échouerait en silence.
        Dispatcher.InvokeAsync(() =>
        {
            control.BringIntoView();
            Keyboard.Focus(control);
            if (control is TextBox { IsReadOnly: false } textBox) textBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private TabItem TabItemOf(SettingsTab tab) => tab switch
    {
        SettingsTab.General => GeneralTab,
        SettingsTab.Hotkey => HotkeyTab,
        SettingsTab.ExcludedApps => ExcludedAppsTab,
        SettingsTab.TransformRules => TransformRulesTab,
        SettingsTab.Scripts => ScriptsTab,
        SettingsTab.Groups => GroupsTab,
        SettingsTab.Workspaces => WorkspacesTab,
        SettingsTab.Tags => TagsTab,
        SettingsTab.ImportExport => ImportExportTab,
        SettingsTab.Statistics => StatisticsTab,
        SettingsTab.Errors => ErrorsTab,
        _ => throw new ArgumentOutOfRangeException(nameof(tab), tab, null),
    };

    private Control FieldControl(SettingsField field) => field switch
    {
        SettingsField.MaxHistorySize => MaxHistorySizeTextBox,
        SettingsField.MaxContentLength => MaxContentLengthTextBox,
        SettingsField.MultiPasteSeparator => MultiPasteSeparatorTextBox,
        SettingsField.DeletedEntriesRetentionDays => DeletedEntriesRetentionDaysTextBox,
        SettingsField.Vacuum => VacuumButton,
        SettingsField.WorkspaceName => _workspacesView.NameTextBox,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    private void OnMainTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bulle depuis les ComboBox de l'onglet : ne réagir qu'au TabControl.
        if (!ReferenceEquals(e.OriginalSource, MainTabControl)) return;

        UpdateFooter();
        if (MainTabControl.SelectedItem == GeneralTab)
            _ = ViewModel.RefreshTrashAsync();

        if (MainTabControl.SelectedItem != ErrorsTab) return;

        _settingsService.Current.ErrorsLastSeenAt = DateTime.Now;
        _settingsService.Save();
    }

    private void PersistWindowBounds()
    {
        // Agrandie ou réduite, la fenêtre garde sa position et sa taille normales dans RestoreBounds.
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        var settings = _settingsService.Current;
        settings.SettingsWindowLeft = bounds.Left;
        settings.SettingsWindowTop = bounds.Top;
        settings.SettingsWindowWidth = bounds.Width;
        settings.SettingsWindowHeight = bounds.Height;
        _settingsService.Save();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Donner le focus au TextBox quand on commence la capture
        // Utiliser Dispatcher pour s'assurer que le binding a été mis à jour
        if (e.PropertyName == nameof(SettingsViewModel.IsCapturingHotkey) && ViewModel.IsCapturingHotkey)
        {
            Dispatcher.BeginInvoke(() =>
            {
                HotkeyTextBox.Focus();
                Keyboard.Focus(HotkeyTextBox);
            });
        }
    }

    private void OnHotkeyPreviewKeyDown(object sender, KeyEventArgs e) => ViewModel.OnHotkeyCapture(e);
}
