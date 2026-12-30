using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Clypher.Helpers;
using Clypher.Interop;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;

namespace Clypher.Views;

public partial class QuickSearchWindow : Window
{
    private readonly IClipboardService _clipboardService;
    private readonly ITextTransformService _transformService;
    private readonly ScriptingService _scriptingService;
    private readonly AppSettingsService _settingsService;
    private readonly IErrorLogReader _errorLogReader;
    // Fenêtre qui avait le focus avant l'ouverture : cible des collages. Posée
    // par PrepareForShow à chaque affichage, pas à la construction (la fenêtre
    // est réutilisée toute la session).
    private IntPtr _previousForegroundWindow;
    private bool _contextMenuOpen;
    private bool _awaitingContextMenuKeyUp;
    // Vrai pendant le préchauffage au démarrage (App.OnStartup) : la fenêtre est
    // rendue hors écran et transparente pour un premier Show() sans scintillement
    // (WindowStartupLocation ne s'applique qu'à CE Show(), désormais consommé
    // ici — d'où le placement explicite dans PrepareForShow). Garde aussi
    // Deactivated, qui sinon persisterait une taille de fenêtre au démarrage.
    private bool _isWarmingUp;
    private bool _isHelpOverlayVisible;
    private bool _isTransformPaletteVisible;
    private bool _isTransformConfirmVisible;
    private IInputElement? _transformPalettePreviousFocus;
    private bool _isFiltersPaletteVisible;
    private bool _isPeriodCustomVisible;
    private IInputElement? _filtersPalettePreviousFocus;
    private readonly CommandPaletteViewModel _commandPalette;
    private readonly PreferenceToggles _preferences;
    private bool _isCommandPaletteVisible;
    private IInputElement? _commandPalettePreviousFocus;
    private List<TransformPaletteItem> _transformPaletteItems = [];
    private string _transformPaletteQuery = string.Empty;
    // Contenus déjà composés attendant le second Coller après affichage d'échecs ;
    // null hors de cet état.
    private IReadOnlyList<string?>? _transformConfirmContents;
    // Vrai pendant la composition asynchrone de la confirmation : absorbe les
    // Enters répétés (pas de double composition ni de double collage).
    private bool _transformConfirmComposing;
    // Anti-rafale de l'aperçu de la palette : annulé et remplacé à
    // chaque recalcul ; ne fait que jeter un résultat périmé (un script en cours
    // n'est pas interruptible).
    private CancellationTokenSource? _transformPreviewCts;
    // Longueur maximale du texte soumis à l'aperçu (bien au-delà des 3 lignes affichées :
    // une transformation peut allonger le texte).
    private const int TransformPreviewMaxChars = 400;
    private int? _selectionAnchorIndex;
    private bool _suppressSelectionSync;
    // Aperçus déjà décodés, mis en cache pour la vie de la fenêtre — réutilisée
    // toute la session (cf. App.OnHotkeyPressed) : survoler deux fois la même
    // ligne ne relit pas image_data en base, d'une ouverture à l'autre.
    private readonly ImagePreviewCache _previewCache = new(20);

    public QuickSearchViewModel ViewModel { get; }

    /// <summary>Levé quand l'utilisateur clique le bouton d'options ; géré par App pour ouvrir SettingsWindow.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Levé quand la palette de commandes demande les Paramètres sur un onglet,
    /// ou sur un champ précis.</summary>
    public event EventHandler<SettingsTarget>? SettingsTargetRequested;

    /// <summary>Levé quand l'utilisateur choisit un workspace dans la palette ; géré
    /// par App, qui bascule le service du workspace actif.</summary>
    public event EventHandler<int>? WorkspaceSwitchRequested;

    /// <summary>Levé quand l'utilisateur demande à créer un groupe ; ouvre SettingsWindow sur l'onglet Groupes.</summary>
    public event EventHandler? CreateGroupRequested;

    /// <summary>Levé quand l'utilisateur demande à quitter l'application (Ctrl+Q).</summary>
    public event EventHandler? ExitRequested;

    public QuickSearchWindow(QuickSearchViewModel viewModel, IClipboardService clipboardService, ITextTransformService transformService, ScriptingService scriptingService, AppSettingsService settingsService, IErrorLogReader errorLogReader, PreferenceToggles preferences)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        _commandPalette = new CommandPaletteViewModel(IsPaletteCommandAvailable, Strings.Culture, PaletteToggleState, PaletteChoicesOf,
            () => RecentPaletteCommands.Parse(settingsService.Current.RecentPaletteCommands));
        CommandPaletteOverlay.DataContext = _commandPalette;

        IsolatedDataBanner.Visibility =
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLYPHER_DATA_DIR"))
                ? Visibility.Collapsed
                : Visibility.Visible;
        _clipboardService = clipboardService;
        _transformService = transformService;
        _scriptingService = scriptingService;
        _settingsService = settingsService;
        _errorLogReader = errorLogReader;
        _preferences = preferences;

        var settings = _settingsService.Current;
        if (settings.QuickSearchWidth is { } width) Width = width;
        if (settings.QuickSearchHeight is { } height) Height = height;

        viewModel.EntrySelected += OnEntrySelected;
        viewModel.OpenTagsRequested += OnOpenTagsRequested;
        viewModel.EditRequested += OnEditRequested;
        viewModel.PreviewImageRequested += OnPreviewImageRequested;
        viewModel.CreateGroupRequested += OnCreateGroupRequested;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.FiltersPalette.CustomPeriodRequested += OnCustomPeriodRequested;
        Loaded += (_, _) => EntriesList.Focus();
        Activated += (_, _) =>
        {
            ViewModel.RefreshAvailableGroups();
            ViewModel.RefreshAvailableApps();
            RefreshErrorsIndicator();
        };
        Deactivated += (_, _) =>
        {
            if (_isWarmingUp) return;
            if (_contextMenuOpen || OwnedWindows.Count > 0) return;
            ViewModel.CloseTagSuggestions();
            Hide();
            PersistWindowBounds();
        };
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        PreviewTextInput += OnPreviewTextInput;
    }

    private void OnContextMenuOpened(object sender, RoutedEventArgs e)
    {
        _contextMenuOpen = true;
        if (sender is ContextMenu menu)
        {
            menu.DataContext = ViewModel;
            // Ceinture et bretelles : la sélection est déjà poussée à chaque SelectionChanged
            // et à la fin des blocs sous _suppressSelectionSync ; l'appel est idempotent.
            SyncSelectionToViewModel();
            (ViewModel.EditCommand as RelayCommand<ClipboardEntry>)?.RaiseCanExecuteChanged();
        }
    }

    private void OnCreateGroupRequested(object? sender, EventArgs e)
    {
        Hide();
        CreateGroupRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnContextMenuClosed(object sender, RoutedEventArgs e) => _contextMenuOpen = false;

    /// <summary>
    /// Aperçu au survol : alimente le ToolTip de la ligne, ou annule purement son
    /// ouverture hors des entrées image (et quand l'option est décochée).
    /// L'image complète n'est pas chargée par la requête de liste (cf. la règle de
    /// perf sur <c>image_data</c>) : elle est relue à la demande, décodée hors du
    /// thread UI, puis gardée en cache pour les survols suivants.
    /// </summary>
    private void OnEntryToolTipOpening(object sender, ToolTipEventArgs e)
    {
        // ToolTipOpening est un événement routé : il remonte jusqu'ici depuis les
        // enfants qui ont leur propre tooltip (l'icône 📁 et son nom de groupe).
        // Sans ce garde, le e.Handled ci-dessous annulerait leur tooltip.
        if (!ReferenceEquals(e.Source, sender)) return;

        if (sender is not FrameworkElement { DataContext: ClipboardEntry entry, ToolTip: ToolTip tip }
            || !ViewModel.IsImageHoverPreviewEnabled
            || entry.ContentType != ContentType.Image)
        {
            e.Handled = true; // annule l'ouverture : aucun tooltip vide ne s'affiche
            return;
        }

        // Jeton d'identité : la souris peut passer sur une autre ligne avant la fin du
        // chargement, et chaque ligne a son propre ToolTip mais partage ce handler.
        tip.Tag = entry.Id;

        if (_previewCache.TryGet(entry.Id, out var cached))
        {
            tip.DataContext = cached;
            return;
        }

        tip.DataContext = null; // affiche « Chargement… » le temps de la lecture
        _ = LoadHoverPreviewAsync(entry.Id, tip);
    }

    private async Task LoadHoverPreviewAsync(int entryId, ToolTip tip)
    {
        var data = await _clipboardService.GetImageDataAsync(entryId, ct: CancellationToken.None);
        var image = await Task.Run(() => ImagePreviewDecoder.TryDecode(data), CancellationToken.None);
        if (image is null) return;

        _previewCache.Set(entryId, image);

        // La souris a pu quitter la ligne (ou en survoler une autre) entre-temps :
        // ne peindre que si ce ToolTip attend toujours cette image.
        if (tip.Tag is int shown && shown == entryId)
        {
            tip.DataContext = image;
        }
    }

    private void PersistWindowBounds()
    {
        var settings = _settingsService.Current;
        settings.QuickSearchWidth = Width;
        settings.QuickSearchHeight = Height;
        settings.QuickSearchLeft = Left;
        settings.QuickSearchTop = Top;
        _settingsService.Save();
    }

    /// <summary>Prépare la fenêtre à un nouvel affichage : mémorise la fenêtre qui
    /// avait le focus (cible des collages), referme les surcouches par leurs
    /// méthodes dédiées, remet à zéro l'état de session, puis déclenche le
    /// rechargement du ViewModel. Seul chemin de chargement : la fenêtre étant
    /// réutilisée toute la session, OnContentRendered ne se redéclenche pas sur
    /// un Show() de fenêtre masquée.</summary>
#pragma warning disable S3168 // async void voulu : la partie synchrone précède Show() et une exception doit remonter au Dispatcher
    public async void PrepareForShow(IntPtr previousForegroundWindow)
#pragma warning restore S3168
    {
        _previousForegroundWindow = previousForegroundWindow;

        // WindowStartupLocation="CenterScreen" ne s'applique qu'au tout premier
        // Show(), désormais consommé hors écran par le préchauffage (App.OnStartup) :
        // le placement devient donc explicite ici : position mémorisée si un écran
        // la montre encore, sinon centrage sur l'écran actif.
        // Sauté pendant le préchauffage lui-même (la fenêtre reste hors écran).
        if (!_isWarmingUp)
        {
            var settings = _settingsService.Current;
            WindowPlacer.RestoreOrCenter(this, settings.QuickSearchLeft, settings.QuickSearchTop);
        }

        // Confirmation d'abord (au-dessus de la palette), puis palette, puis
        // aide — chacune restitue le focus ; la palette remise son focus
        // mémorisé avant fermeture : il pointe dans la session précédente.
        BackFromTransformConfirm();
        _transformPalettePreviousFocus = null;
        CloseTransformPalette();
        CloseFiltersPalette();
        _filtersPalettePreviousFocus = null;
        CloseCommandPalette();
        _commandPalettePreviousFocus = null;
        CloseHelpOverlay();

        _contextMenuOpen = false;
        _awaitingContextMenuKeyUp = false;
        _transformPaletteItems = [];
        _transformConfirmContents = null;
        _transformConfirmComposing = false;
#pragma warning disable S6966 // Cancel synchrone voulu : pas de point d'attente entre l'annulation et le remplacement du CTS (réentrance UI)
        _transformPreviewCts?.Cancel();
#pragma warning restore S6966
        _transformPreviewCts?.Dispose();
        _transformPreviewCts = null;
        _selectionAnchorIndex = null;
        _suppressSelectionSync = false;

        // Loaded ne se redéclenche pas sur un Show() de fenêtre masquée : rendre
        // le focus à la liste une fois affichée, comme au premier affichage.
        // (Discard : DispatcherOperation est awaitable, CS4014 sinon en async.)
        _ = Dispatcher.BeginInvoke(() => EntriesList.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);

        await ViewModel.PrepareForShowAsync();
    }

    /// <summary>Préchauffe la fenêtre au démarrage (App.OnStartup, 3 s après le
    /// lancement) : une fenêtre WPF jamais affichée ne construit pas son arbre
    /// visuel, un Show() réel est nécessaire pour payer ce coût pendant que
    /// Clypher est au repos plutôt qu'au premier appui du raccourci. Rendue
    /// invisible (opacité nulle, hors écran) car la fenêtre est Topmost — un
    /// Show() nu la ferait apparaître par-dessus tout.</summary>
    public void WarmUp()
    {
        _isWarmingUp = true;
        ShowActivated = false;
        Opacity = 0;
        Left = -32000;
        Top = -32000;

        Show();
        PrepareForShow(IntPtr.Zero);
        Hide();

        Opacity = 1;
        ShowActivated = true;
        _isWarmingUp = false;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuickSearchViewModel.SelectedEntry) && ViewModel.SelectedEntry is { } entry)
        {
            if (EntriesList.SelectedItems.Count == 0)
            {
                // La sélection a été perdue (ex : suppression de l'entrée précédemment
                // sélectionnée, retirée automatiquement de SelectedItems par la ListBox) —
                // la restaurer avant de scroller, sinon l'élément « courant » n'est plus indiqué.
                _suppressSelectionSync = true;
                try { EntriesList.SelectedItems.Add(entry); }
                finally { _suppressSelectionSync = false; }
                // Aucun SelectionChanged traité : pousser la sélection manuellement.
                SyncSelectionToViewModel();
            }
            EntriesList.ScrollIntoView(entry);
        }
    }

    private void OnDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
        => SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshErrorsIndicator()
    {
        var latest = _errorLogReader.GetLatestTimestamp();
        var visible = ErrorsIndicatorRule.IsVisible(latest, _settingsService.Current.ErrorsLastSeenAt);
        ErrorsIndicatorDot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        // Palette de transformations ouverte, sans sa confirmation : la frappe la filtre,
        // jamais la recherche derrière l'overlay. Espace n'y entre pas : c'est la coche.
        if (_isTransformPaletteVisible && !_isTransformConfirmVisible)
        {
            if (!string.IsNullOrWhiteSpace(e.Text) && !char.IsControl(e.Text[0]))
            {
                SetTransformPaletteQuery(_transformPaletteQuery + e.Text);
            }
            e.Handled = true;
            return;
        }

        // Confirmation de la palette ouverte (par-dessus la palette) ou aide F1 :
        // aucune saisie de texte possible — absorbe pour ne pas rebasculer
        // dans la recherche derrière l'overlay.
        if (_isTransformPaletteVisible || _isTransformConfirmVisible || _isHelpOverlayVisible)
        {
            e.Handled = true;
            return;
        }

        // Sous-overlay de période ouvert par-dessus la palette : la frappe va au DatePicker
        // focalisé, surtout pas à FiltersPalette.Type qui filtrerait la liste derrière.
        if (_isPeriodCustomVisible) return;

        // Palette de commandes ouverte : la frappe filtre ses commandes, jamais la
        // recherche derrière l'overlay.
        if (_isCommandPaletteVisible)
        {
            _commandPalette.Type(e.Text);
            e.Handled = true;
            return;
        }

        // Palette de filtres ouverte : la frappe filtre la liste du niveau
        // courant (HandleFiltersPaletteKey laisse passer les touches productrices
        // de texte jusqu'ici), jamais la recherche derrière l'overlay.
        if (_isFiltersPaletteVisible)
        {
            ViewModel.FiltersPalette.Type(e.Text);
            e.Handled = true;
            return;
        }

        // Déjà en train de taper dans la recherche : laisser faire normalement.
        if (ReferenceEquals(Keyboard.FocusedElement, SearchBox)) return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;

        ViewModel.SearchQuery = e.Text; // remplace, ne concatène pas — nouvelle recherche
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Une même touche (Key) ne figure que dans un des deux switch : une garde when non
        // satisfaite dans HandleListKey ne peut donc tomber sur aucun case de HandleShortcutKey.
        if (HandleOverlayKey(e) || HandleInlineKey(e) || HandleListKey(e)) return;
        HandleShortcutKey(e);
    }

    /// <summary>Overlays ouverts, du plus haut au plus bas : chacun capte le clavier avant
    /// la fenêtre. Vrai si la touche ne doit pas aller plus loin.</summary>
    private bool HandleOverlayKey(KeyEventArgs e)
    {
        // Sous-overlay de période personnalisée ouvert : par-dessus la palette
        // de filtres, mais il ne peut pas tout absorber — ses deux DatePicker se
        // saisissent au clavier. Qu'il absorbe la touche ou la laisse filer au champ
        // focalisé, on rend la main tout de suite : la palette dessous absorberait la
        // frappe pour son filtrage, et le switch plus bas ferait de Suppr une
        // suppression d'entrée. Sortir sans poser e.Handled ne coupe pas le routage :
        // la touche continue jusqu'au DatePicker focalisé.
        if (_isPeriodCustomVisible)
        {
            _ = HandlePeriodCustomKey(e);
            return true;
        }

        // Confirmation de la palette ouverte : par-dessus la palette,
        // elle capte tout le clavier — Entrée colle (bouton par défaut), Échap
        // revient à la palette sans perdre le cochage ; Tab et Entrée/Espace sur un
        // bouton focalisé suivent le routage natif, tout le reste est absorbé.
        if (_isTransformConfirmVisible && HandleTransformConfirmKey(e))
        {
            return true;
        }

        // Palette de transformations ouverte (Ctrl+Entrée) : elle capte tout le
        // clavier (↑/↓ naviguent, Espace coche, Entrée ouvre la confirmation,
        // Échap ferme) ; tout le reste est absorbé pour ne pas piloter la fenêtre
        // derrière l'overlay. Seuls Tab (circulation liste ↔ boutons) et
        // Entrée/Espace sur un bouton focalisé suivent le routage natif.
        if (_isTransformPaletteVisible && HandleTransformPaletteKey(e))
        {
            return true;
        }

        // Palette de filtres ouverte (Ctrl+Shift+L / Ctrl+G/T/E/R) : même contrat —
        // ↑/↓ naviguent, Entrée/→ descendent ou appliquent, ←/Retour arrière et
        // Échap remontent (Échap referme au niveau dimensions, sans déclencher la
        // cascade Échap habituelle), tout le reste est absorbé, y compris F1,
        // Suppr et les raccourcis Ctrl : rien ne pilote la fenêtre derrière
        // l'overlay. Les touches
        // productrices de texte sont lâchées vers OnPreviewTextInput, qui y
        // alimente le filtrage par la frappe.
        if (_isFiltersPaletteVisible && HandleFiltersPaletteKey(e))
        {
            return true;
        }

        // Palette de commandes ouverte (Ctrl+Shift+P) : même contrat que la palette de
        // filtres — elle capte tout le clavier, la frappe filtre la liste.
        if (_isCommandPaletteVisible && HandleCommandPaletteKey(e))
        {
            return true;
        }

        // Aide F1 ouverte : même contrat que les palettes, rien ne pilote la fenêtre derrière.
        if (_isHelpOverlayVisible)
        {
            HandleHelpOverlayKey(e);
            return true;
        }

        return false;
    }

    /// <summary>Raccourcis traités avant les switch : autosuggestion de tags et collage
    /// direct Ctrl+1..9. Vrai si la touche ne doit pas aller plus loin.</summary>
    private bool HandleInlineKey(KeyEventArgs e)
    {
        // Ctrl+Espace ouvre l'autosuggestion de tags (no-op hors modes « /t » et « /g »).
        // Placé avant HandleTagSuggestionKey pour marcher popup fermée (ouverture)
        // comme ouverte (rafraîchissement).
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ViewModel.RequestTagSuggestions();
            e.Handled = true;
            return true;
        }

        // Quand la popup d'autosuggestion de tags est ouverte, elle capte la navigation
        // clavier avant tout le reste (sélection liste, cascade Échap...).
        if (ViewModel.IsTagSuggestionsOpen && HandleTagSuggestionKey(e))
        {
            return true;
        }

        // Ctrl+1..9 et Ctrl+0 (10e entrée) : collage direct de la Nième entrée affichée.
        // Égalité STRICTE sur le
        // modificateur : sur AZERTY, AltGr = Ctrl+Alt, et AltGr+3/4/5… produit #{[ — un
        // HasFlag(Control) collerait une entrée au lieu de taper le caractère.
        // Traité avant les switch et sans garde de focus : le raccourci doit
        // marcher depuis la zone de recherche (filtrer puis coller sans lever les mains).
        if (Keyboard.Modifiers == ModifierKeys.Control && PasteIndexFromKey(e.Key) is { } pasteIndex)
        {
            // Indice hors plage : no-op, mais consommé pour qu'aucun chiffre ne finisse
            // dans la zone de recherche.
            e.Handled = true;
            if (pasteIndex < ViewModel.Results.Count)
            {
                ViewModel.SelectEntry(ViewModel.Results[pasteIndex]);
            }
            return true;
        }

        return false;
    }

    /// <summary>Navigation, collage et suppression sur la liste. Vrai si la touche a été traitée.</summary>
    private bool HandleListKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                // Cascade : vider la recherche, sinon masquer la fenêtre (l'aide F1 est traitée
                // avant, dans HandleOverlayKey).
                ClearSearchOrHide();
                e.Handled = true;
                break;

            case Key.Down:
                MoveSelection(down: true);
                e.Handled = true;
                break;

            case Key.Up:
                MoveSelection(down: false);
                e.Handled = true;
                break;

            case Key.PageDown:
                ViewModel.SelectPageDown();
                e.Handled = true;
                break;

            case Key.PageUp:
                ViewModel.SelectPageUp();
                e.Handled = true;
                break;

            // Alt+Shift+Entrée / Alt+Entrée : collage multiple, ordre inversé puis ordre
            // d'affichage — même garde de focus qu'Entrée simple, placées avant le case
            // Enter générique (même patron que Shift+Suppr avant Suppr —
            // Alt+Shift précède Alt pour la même raison). Avec Alt enfoncé, WPF livre
            // Key.System et range la vraie touche dans SystemKey : un case Key.Enter
            // avec garde Alt ne se déclencherait jamais. e.Handled est obligatoire —
            // une touche System non traitée déclenche le mode menu WPF et un bip.
            case Key.System when e.SystemKey == Key.Enter
                && Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Shift)
                && Keyboard.FocusedElement is not (System.Windows.Controls.Primitives.ButtonBase or ComboBox):
                PasteMultipleSelection(reverseOrder: true);
                e.Handled = true;
                break;

            case Key.System when e.SystemKey == Key.Enter
                && Keyboard.Modifiers == ModifierKeys.Alt
                && Keyboard.FocusedElement is not (System.Windows.Controls.Primitives.ButtonBase or ComboBox):
                PasteMultipleSelection(reverseOrder: false);
                e.Handled = true;
                break;

            // Ctrl+Entrée : palette de transformations — règles puis scripts actifs
            // « À la demande », cochables (ordre d'exécution = ordre de cochage),
            // appliquées au collage par-dessus les systématiques. Même garde de
            // focus qu'Entrée / Alt+Entrée : la palette s'ouvre depuis la liste
            // comme depuis la zone de recherche (filtrer puis agir sans lever les
            // mains), pas depuis un bouton ou une ComboBox.
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control
                && Keyboard.FocusedElement is not (System.Windows.Controls.Primitives.ButtonBase or ComboBox):
                OpenTransformPalette();
                e.Handled = true;
                break;

            // Shift+Entrée : coller en texte seul, sans le HTML de l'entrée. Avant le
            // case Enter générique, qui ne teste pas les modificateurs ; même garde de focus.
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Shift
                && ViewModel.SelectedEntry is { } plainEntry
                && Keyboard.FocusedElement is not (System.Windows.Controls.Primitives.ButtonBase or ComboBox):
                PasteEntry(plainEntry, plainText: true);
                e.Handled = true;
                break;

            // Exclut ButtonBase/ComboBox : sinon Entrée sur le bouton de reset ou une
            // ComboBox de la barre de filtres colle l'entrée sélectionnée au lieu
            // d'activer le contrôle focalisé.
            case Key.Enter when ViewModel.SelectedEntry is { } entry
                && Keyboard.FocusedElement is not (System.Windows.Controls.Primitives.ButtonBase or ComboBox):
                ViewModel.SelectEntry(entry);
                e.Handled = true;
                break;

            case Key.Delete when Keyboard.Modifiers == ModifierKeys.Shift
                    && !ReferenceEquals(Keyboard.FocusedElement, SearchBox)
                    && ViewModel.EffectiveSelection.Count > 0:
                ViewModel.ForceDeleteEntriesCommand.Execute(ViewModel.EffectiveSelection);
                _selectionAnchorIndex = null;
                e.Handled = true;
                break;

            case Key.Delete when !ReferenceEquals(Keyboard.FocusedElement, SearchBox) && ViewModel.EffectiveSelection.Count > 0:
                ViewModel.DeleteEntriesCommand.Execute(ViewModel.EffectiveSelection);
                _selectionAnchorIndex = null;
                e.Handled = true;
                break;

            case Key.F3 when ViewModel.SelectedEntry is { ContentType: ContentType.Text } textEntry:
                ViewModel.EditCommand.Execute(textEntry);
                e.Handled = true;
                break;

            case Key.F3 when ViewModel.SelectedEntry is { ContentType: ContentType.Image } imageEntry:
                ViewModel.PreviewImageCommand.Execute(imageEntry);
                e.Handled = true;
                break;
        }

        return e.Handled;
    }

    /// <summary>Raccourcis de commande de la fenêtre (Ctrl+lettre, F1, F11, menu contextuel).</summary>
    private void HandleShortcutKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F11 when Keyboard.Modifiers == ModifierKeys.Shift:
                ViewModel.ResetFiltersCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.A when Keyboard.Modifiers == ModifierKeys.Control && !ReferenceEquals(Keyboard.FocusedElement, SearchBox):
                SelectAllEntries();
                e.Handled = true;
                break;

            case Key.Q when Keyboard.Modifiers == ModifierKeys.Control:
                // La sortie ne masque pas la fenêtre : Deactivated n'enregistrerait jamais
                // la position ni la taille de cette dernière session.
                PersistWindowBounds();
                ExitRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;

            // F1 : Overlay d'aide
            case Key.F1:
                ToggleHelpOverlay();
                e.Handled = true;
                break;

            // Ctrl+G : Palette de filtres, directement au niveau valeurs Groupe
            case Key.G when Keyboard.Modifiers == ModifierKeys.Control:
                OpenFiltersPalette(FiltersPaletteDimensionKind.Group);
                e.Handled = true;
                break;

            // Ctrl+Shift+L : palette de filtres (niveau dimensions). Garde stricte sur
            // les modificateurs : ne capte pas Ctrl+F.
            case Key.L when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                OpenFiltersPalette();
                e.Handled = true;
                break;

            // Ctrl+F : Focus SearchBox.
            case Key.F when Keyboard.Modifiers == ModifierKeys.Control:
                SearchBox.Focus();
                e.Handled = true;
                break;

            // Ctrl+T : Palette de filtres, niveau valeurs Type
            case Key.T when Keyboard.Modifiers == ModifierKeys.Control:
                OpenFiltersPalette(FiltersPaletteDimensionKind.Type);
                e.Handled = true;
                break;

            // Ctrl+E : Palette de filtres, niveau valeurs Application
            case Key.E when Keyboard.Modifiers == ModifierKeys.Control:
                OpenFiltersPalette(FiltersPaletteDimensionKind.App);
                e.Handled = true;
                break;

            // Ctrl+R : Palette de filtres, niveau valeurs État (la garde stricte
            // ne capte pas Ctrl+Shift+R, restauration, plus bas dans le switch)
            case Key.R when Keyboard.Modifiers == ModifierKeys.Control:
                OpenFiltersPalette(FiltersPaletteDimensionKind.State);
                e.Handled = true;
                break;

            // Ctrl+O ou Ctrl+, (OemComma) : Paramètres
            case Key.O when Keyboard.Modifiers == ModifierKeys.Control:
            case Key.OemComma when Keyboard.Modifiers == ModifierKeys.Control:
                SettingsRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;

            // Ctrl+Shift+P : palette de commandes (comme VS Code). Garde stricte sur les
            // modificateurs : Ctrl+P seul reste Épingler.
            case Key.P when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                OpenCommandPalette();
                e.Handled = true;
                break;

            // Ctrl+W : palette directement au second niveau « Changer de workspace… »
            case Key.W when Keyboard.Modifiers == ModifierKeys.Control:
                OpenCommandPalette(PaletteCommandId.ChooseWorkspace);
                e.Handled = true;
                break;

            // Ctrl+P : Toggle épingler (si multiple : tout épingler si au moins un non-épinglé, sinon tout désépingler)
            case Key.P when Keyboard.Modifiers == ModifierKeys.Control:
                TogglePinSelection();
                e.Handled = true;
                break;

            // Ctrl+S : Palette de filtres, niveau valeurs Tri (comme Ctrl+G/T/E/R
            // pour leur dimension). Le sens reste sur Ctrl+Shift+S, ci-dessous.
            case Key.S when Keyboard.Modifiers == ModifierKeys.Control:
                OpenFiltersPalette(FiltersPaletteDimensionKind.Sort);
                e.Handled = true;
                break;

            // Ctrl+Shift+S : Inverser sens du tri
            case Key.S when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                ToggleSortDirection();
                e.Handled = true;
                break;

            // Ctrl+I : Tags
            case Key.I when Keyboard.Modifiers == ModifierKeys.Control:
                if (ViewModel.SelectedEntry is { } tagsEntry)
                {
                    ViewModel.OpenTagsCommand.Execute(tagsEntry);
                }
                e.Handled = true;
                break;

            // Ctrl+Shift+D : Suppression forcée (sans confirmation)
            case Key.D when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                DeleteSelectionFromShortcut(force: true);
                e.Handled = true;
                break;

            // Ctrl+D : Supprimer (alternative à Suppr)
            case Key.D when Keyboard.Modifiers == ModifierKeys.Control:
                DeleteSelectionFromShortcut(force: false);
                e.Handled = true;
                break;

            // Ctrl+Shift+R : Restaurer la sélection (no-op sur une entrée non supprimée :
            // RestoreEntriesAsync filtre sur DeletedAt). Pas de remise à zéro de l'ancre —
            // hors vue « Supprimés », la restauration ne retire aucune ligne de la liste.
            case Key.R when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift):
                RestoreSelectionFromShortcut();
                e.Handled = true;
                break;

            // Ctrl+Z : annuler la dernière suppression douce. Sur la zone de recherche,
            // l'évènement n'est pas consommé : l'annulation native du TextBox reste prioritaire.
            case Key.Z when Keyboard.Modifiers == ModifierKeys.Control
                    && !ReferenceEquals(Keyboard.FocusedElement, SearchBox):
                ViewModel.UndoDeleteCommand.Execute(null);
                _selectionAnchorIndex = null;
                e.Handled = true;
                break;

            case Key.Apps:
            case Key.F10 when Keyboard.Modifiers == ModifierKeys.Shift:
                _awaitingContextMenuKeyUp = true;
                e.Handled = true;
                break;
        }
    }

    /// <summary>Échap hors overlay : vide la recherche et rend le focus à la liste, ou
    /// masque la fenêtre si la recherche est déjà vide.</summary>
    private void ClearSearchOrHide()
    {
        if (!string.IsNullOrEmpty(ViewModel.SearchQuery))
        {
            ViewModel.SearchQuery = string.Empty;
            EntriesList.Focus();
        }
        else
        {
            Hide();
        }
    }

    /// <summary>↓/↑ : déplace l'entrée courante ; avec Shift, étend la sélection depuis l'ancre.</summary>
    private void MoveSelection(bool down)
    {
        var extend = Keyboard.Modifiers == ModifierKeys.Shift;
        if (extend)
        {
            _selectionAnchorIndex ??= ViewModel.SelectedIndex;
        }

        if (down)
        {
            ViewModel.SelectNext();
        }
        else
        {
            ViewModel.SelectPrevious();
        }

        if (extend)
        {
            ApplyRangeSelection();
        }
        else
        {
            _selectionAnchorIndex = ViewModel.SelectedIndex;
            ApplySingleSelection();
        }
    }

    /// <summary>Ctrl+D / Ctrl+Shift+D : supprime la sélection, sauf depuis la zone de
    /// recherche ou sans sélection. La touche est consommée dans tous les cas.</summary>
    private void DeleteSelectionFromShortcut(bool force)
    {
        if (ReferenceEquals(Keyboard.FocusedElement, SearchBox) || ViewModel.EffectiveSelection.Count == 0) return;

        var command = force ? ViewModel.ForceDeleteEntriesCommand : ViewModel.DeleteEntriesCommand;
        command.Execute(ViewModel.EffectiveSelection);
        _selectionAnchorIndex = null;
    }

    /// <summary>Ctrl+Shift+R : restaure la sélection, sauf depuis la zone de recherche ou
    /// sans sélection. La touche est consommée dans tous les cas.</summary>
    private void RestoreSelectionFromShortcut()
    {
        if (ReferenceEquals(Keyboard.FocusedElement, SearchBox) || ViewModel.EffectiveSelection.Count == 0) return;

        ViewModel.RestoreCommand.Execute(ViewModel.EffectiveSelection);
    }

    private void ApplySingleSelection()
    {
        _suppressSelectionSync = true;
        try
        {
            EntriesList.SelectedItems.Clear();
            if (ViewModel.SelectedEntry is { } entry)
            {
                EntriesList.SelectedItems.Add(entry);
                EntriesList.ScrollIntoView(entry);
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }
        // Aucun SelectionChanged traité : pousser la sélection manuellement.
        SyncSelectionToViewModel();
    }

    /// <summary>Sélectionne toutes les entrées de la liste (Ctrl+A et palette de
    /// commandes), l'ancre sur la première, l'entrée courante sur la dernière.</summary>
    private void SelectAllEntries()
    {
        _suppressSelectionSync = true;
        try
        {
            EntriesList.SelectedItems.Clear();
            foreach (var item in ViewModel.Results)
            {
                EntriesList.SelectedItems.Add(item);
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }
        // Aucun SelectionChanged traité : pousser la sélection manuellement.
        SyncSelectionToViewModel();
        _selectionAnchorIndex = 0;
        if (ViewModel.Results.Count > 0)
        {
            ViewModel.SelectedIndex = ViewModel.Results.Count - 1;
        }
    }

    private void ApplyRangeSelection()
    {
        if (_selectionAnchorIndex is not { } anchor) return;
        var start = Math.Min(anchor, ViewModel.SelectedIndex);
        var end = Math.Max(anchor, ViewModel.SelectedIndex);

        _suppressSelectionSync = true;
        try
        {
            EntriesList.SelectedItems.Clear();
            for (var i = start; i <= end && i < ViewModel.Results.Count; i++)
            {
                if (i >= 0) EntriesList.SelectedItems.Add(ViewModel.Results[i]);
            }
            if (ViewModel.SelectedEntry is { } entry)
            {
                EntriesList.ScrollIntoView(entry);
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }
        // Aucun SelectionChanged traité : pousser la sélection manuellement.
        SyncSelectionToViewModel();
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (!_awaitingContextMenuKeyUp) return;
        if (e.Key != Key.Apps && e.Key != Key.F10) return;

        _awaitingContextMenuKeyUp = false;
        OpenContextMenuForSelection();
        e.Handled = true;
    }

    private void OpenContextMenuForSelection()
    {
        if (ViewModel.SelectedEntry is not { } entry) return;
        if (EntriesList.ContextMenu is not { } menu) return;

        EntriesList.ScrollIntoView(entry);
        EntriesList.UpdateLayout();

        if (EntriesList.ItemContainerGenerator.ContainerFromItem(entry) is ListBoxItem container)
        {
            _contextMenuOpen = true; // avant IsOpen=true, ne pas compter sur Opened seul
            menu.Placement = PlacementMode.Bottom;
            menu.PlacementTarget = container;
            menu.IsOpen = true;
        }
    }

    private void OnEntriesListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Le ListBox natif (SelectionMode="Extended") gère déjà clic simple,
        // Ctrl+clic, Shift+clic et Ctrl+Shift+clic — on ne fait QUE garder le
        // focus clavier sur la liste, sans toucher à e.Handled ni à la sélection.
        EntriesList.Focus();
    }

    private void OnEntriesListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionSync) return;

        ViewModel.SelectedIndex = EntriesList.SelectedIndex;
        _selectionAnchorIndex = EntriesList.SelectedIndex;
        SyncSelectionToViewModel();
    }

    /// <summary>Pousse la sélection réelle de la ListBox vers le ViewModel.</summary>
    private void SyncSelectionToViewModel() =>
        ViewModel.SetSelection(EntriesList.SelectedItems.Cast<ClipboardEntry>().ToList());

    private void OnEntriesListPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _contextMenuOpen = true; // avant l'ouverture native du menu, évite la course
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<ListBoxItem>(source) is { } item &&
            item.DataContext is ClipboardEntry entry)
        {
            var index = EntriesList.Items.IndexOf(entry);

            // Clic droit hors de la sélection courante : sélectionner uniquement l'item cliqué
            // (comportement Windows standard). Clic droit dans la sélection : la conserver.
            if (!EntriesList.SelectedItems.Contains(entry))
            {
                _suppressSelectionSync = true;
                try
                {
                    EntriesList.SelectedItems.Clear();
                    EntriesList.SelectedItems.Add(entry);
                }
                finally
                {
                    _suppressSelectionSync = false;
                }
                // Aucun SelectionChanged traité : pousser la sélection manuellement.
                SyncSelectionToViewModel();
                _selectionAnchorIndex = index;
            }

            ViewModel.SelectedIndex = index;
        }
    }

    /// <summary>Indice 0-based de l'entrée visée par Ctrl+1..9 et Ctrl+0 (10e entrée ;
    /// rangée du haut ou pavé numérique), ou null si la touche n'est pas un chiffre.
    /// Ne teste pas les modificateurs : c'est à l'appelant (cf. piège AltGr).</summary>
    internal static int? PasteIndexFromKey(Key key) => key switch
    {
        >= Key.D1 and <= Key.D9 => key - Key.D1,
        >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad1,
        Key.D0 or Key.NumPad0 => 9,
        _ => null,
    };

    private static T? FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        var current = source;
        while (current is not null)
        {
            if (current is T match) return match;
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OnEntriesListMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.SelectedEntry is { } entry)
        {
            ViewModel.SelectEntry(entry);
        }
    }

    private void OnOpenTagsRequested(object? sender, ClipboardEntry entry)
    {
        var vm = new TagsViewModel(_clipboardService, entry);
        var win = new TagsWindow(vm) { Owner = this };
        win.ShowDialog();
    }

    /// <summary>
    /// Navigation clavier dans la popup d'autosuggestion de tags. Retourne true si la touche
    /// a été consommée (la logique clavier normale est alors court-circuitée).
    /// </summary>
    private bool HandleTagSuggestionKey(KeyEventArgs e)
    {
        // Avec Alt enfoncé, WPF livre Key.System et la vraie touche dans SystemKey :
        // normaliser ici (uniquement dans cette méthode) pour qu'Alt+Entrée garde la
        // priorité de la popup, comme l'ancien raccourci de collage multiple avant le
        // remap. Pas de normalisation dans OnPreviewKeyDown : elle y
        // changerait le routage des autres raccourcis.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Down:
                ViewModel.MoveSuggestionSelection(+1);
                e.Handled = true;
                return true;
            case Key.Up:
                ViewModel.MoveSuggestionSelection(-1);
                e.Handled = true;
                return true;
            case Key.Tab:
            case Key.Enter:
                AcceptCurrentTagSuggestion();
                e.Handled = true;
                return true;
            case Key.Escape:
                // Ferme uniquement la popup, sans déclencher la cascade Échap habituelle.
                ViewModel.CloseTagSuggestions();
                e.Handled = true;
                return true;
            default:
                return false;
        }
    }

    private void AcceptCurrentTagSuggestion()
    {
        if (ViewModel.SelectedSuggestionIndex < 0 ||
            ViewModel.SelectedSuggestionIndex >= ViewModel.TagSuggestions.Count) return;

        var tag = ViewModel.TagSuggestions[ViewModel.SelectedSuggestionIndex];
        ViewModel.AcceptSuggestion(tag);
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }

    private void OnTagSuggestionClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<ListBoxItem>(source) is { DataContext: string tag })
        {
            ViewModel.AcceptSuggestion(tag);
            SearchBox.Focus();
            SearchBox.CaretIndex = SearchBox.Text.Length;
            e.Handled = true;
        }
    }

    // Chaque sorte de fenêtre F3 garde sa propre place : get/set désignent sa propriété d'AppSettings.
    private void ShowF3Window(Window window, Func<AppSettings, WindowBounds?> get, Action<AppSettings, WindowBounds> set)
    {
        WindowPlacer.PlaceOnOwnerMonitor(window, get(_settingsService.Current));
        window.Closing += (_, _) =>
        {
            set(_settingsService.Current, WindowPlacer.NormalBounds(window));
            _settingsService.Save();
        };
        window.ShowDialog();
    }

    private async void OnEditRequested(object? sender, ClipboardEntry entry)
    {
        // Topmost="True" laisserait EditEntryWindow s'ouvrir invisible derrière
        // cette fenêtre tant qu'elle reste active : on la cache d'abord.
        Hide();
        await _clipboardService.EnsureContentAsync([entry], ct: CancellationToken.None);

        var vm = new EditEntryViewModel(_clipboardService, entry);
        var win = new EditEntryWindow(vm) { Owner = this };
        if (entry.HasHtml)
            ShowF3Window(win, s => s.EditHtmlWindowBounds, (s, b) => s.EditHtmlWindowBounds = b);
        else
            ShowF3Window(win, s => s.EditTextWindowBounds, (s, b) => s.EditTextWindowBounds = b);

        Show();
        Activate();
        await ViewModel.RefreshAsync();
    }

    private void OnPreviewImageRequested(object? sender, ClipboardEntry entry)
    {
        // Lecture seule : on cache la fenêtre principale le temps de la prévisualisation
        // (même raison que OnEditRequested), sans RefreshAsync derrière (rien n'est modifié).
        Hide();

        var vm = new ImagePreviewViewModel(_clipboardService, entry);
        var win = new ImagePreviewWindow(vm) { Owner = this };
        ShowF3Window(win, s => s.ImagePreviewWindowBounds, (s, b) => s.ImagePreviewWindowBounds = b);

        Show();
        Activate();
    }

    private void OnSortDirectionToggleClick(object sender, RoutedEventArgs e) => ToggleSortDirection();

    /// <summary>Inverse le sens du tri (Ctrl+Shift+S, flèche du tri, palette de commandes).</summary>
    private void ToggleSortDirection()
    {
        ViewModel.SortDirection = ViewModel.SortDirection == Models.SortDirection.Asc
            ? Models.SortDirection.Desc
            : Models.SortDirection.Asc;
    }

    /// <summary>Réaffiche la palette après un collage abandonné faute d'avoir pu
    /// réactiver la fenêtre cible. La fenêtre a été masquée (Hide), pas fermée : sa
    /// recherche, ses filtres et sa sélection sont intacts, et sa réapparition est le
    /// signal d'échec — l'utilisateur réessaie avec Entrée. Appelée depuis un thread de
    /// pool, d'où le passage par le Dispatcher.</summary>
    private void RestoreAfterFailedActivation()
    {
        Debug.WriteLine("Clypher: paste aborted — the target window could not be reactivated.");
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            Show();
            ForegroundActivator.ActivateAndWait(new WindowInteropHelper(this).Handle);
        });
    }

    private void OnEntrySelected(object? sender, ClipboardEntry entry) => PasteEntry(entry, plainText: false);

    private void PasteEntry(ClipboardEntry entry, bool plainText)
    {
        Hide();

        var targetWindow = _previousForegroundWindow;
        Task.Run(() =>
        {
            if (!ForegroundActivator.ActivateAndWait(targetWindow))
            {
                RestoreAfterFailedActivation();
                return;
            }
            Thread.Sleep(50);
            Application.Current.Dispatcher.InvokeAsync(async () => await PasteEntryAsync(entry, plainText));
        }, CancellationToken.None);
    }

    private async Task PasteEntryAsync(ClipboardEntry entry, bool plainText)
    {
        await _clipboardService.EnsureContentAsync([entry], ct: CancellationToken.None);
        var data = new System.Windows.DataObject();

        switch (entry.ContentType)
        {
            case ContentType.Text:
                var textToPaste = _transformService.Apply(entry.Content);
                textToPaste = await _scriptingService.ApplySystematicAsync(EntryForScripts(entry, textToPaste), ct: CancellationToken.None);
                data.SetText(textToPaste);
                if (HtmlClipboardContent.CanPasteWith(entry.Content, textToPaste, plainText)
                    && await _clipboardService.GetHtmlDataAsync(entry.Id, ct: CancellationToken.None) is { } html)
                {
                    data.SetText(html, TextDataFormat.Html);
                }
                break;

            case ContentType.Image:
                var imageBytes = entry.ImageData is { Length: > 0 } loaded
                    ? loaded
                    : await _clipboardService.GetImageDataAsync(entry.Id, ct: CancellationToken.None);

                if (imageBytes is not { Length: > 0 })
                {
                    Exception ex = new Exception(message: $"Image entry {entry.Id} has no data.");
                    ErrorLog.Write("paste", ex, $"Image entry {entry.Id} has no data.");
                    return; // on ne colle rien plutôt que de coller "[Image]"
                }

                using (var stream = new MemoryStream(imageBytes))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    data.SetImage(bitmap);
                }
                break;

            case ContentType.Files:
                var paths = FileListContent.Split(entry.Content);
                var fileList = new StringCollection();
                fileList.AddRange(paths);
                data.SetFileDropList(fileList);
                break;

            default:
                data.SetText(entry.Content);
                break;
        }

        SendPasteAsync(data);
        await MarkPastedSafeAsync([entry.Id]);
    }

    /// <summary>
    /// Modificateurs encore enfoncés, parmi Alt (VK_MENU), Maj (VK_SHIFT), Ctrl
    /// (VK_CONTROL), Win gauche et Win droit, dans cet ordre de relâchement.
    /// Pur : le test d'enfoncement arrive en délégué — GetAsyncKeyState en
    /// production (état clavier réel, la file de messages du thread ne reflète
    /// plus rien à ce point), prédicat simple en test unitaire.
    /// </summary>
    internal static ushort[] ModifiersToRelease(Func<ushort, bool> isDown)
    {
        ushort[] candidates =
        [
            NativeMethods.VK_MENU,
            NativeMethods.VK_SHIFT,
            NativeMethods.VK_CONTROL,
            NativeMethods.VK_LWIN,
            NativeMethods.VK_RWIN,
        ];
        return candidates.Where(isDown).ToArray();
    }

    /// <summary>Relâche par SendInput, en un seul appel, les modificateurs
    /// encore enfoncés (cf. ModifiersToRelease). No-op si aucun.</summary>
    private static void ReleaseModifierKeys()
    {
        var toRelease = ModifiersToRelease(vk => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0);
        if (toRelease.Length == 0) return;

        var inputs = toRelease.Select(vk => new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new() { ki = new() { wVk = vk, dwFlags = NativeMethods.KEYEVENTF_KEYUP } },
        }).ToArray();
        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    /// <summary>
    /// Pose le DataObject sur le presse-papiers avec le marqueur de collage interne,
    /// puis envoie la séquence Ctrl+V par SendInput. Commun au collage simple
    /// (PasteEntryAsync) et au collage multiple — ne jamais dupliquer cette séquence :
    /// le marqueur interne et l'ordre des INPUT sont des points sensibles validés.
    /// </summary>
    private static void SendPasteAsync(System.Windows.DataObject data)
    {
        // Piège Ditto (src/SendKeys.cpp::AllKeysUp, en tête de SendPaste) :
        // « having other keys down interferes with sending ctrl-v, -c and -x ».
        // L'utilisateur tient encore Alt (déclencheur Alt+Entrée) : sans ce
        // relâchement la cible reçoit Ctrl+Alt+V et ne colle rien.
        ReleaseModifierKeys();

        data.SetData(ClipboardMarker.InternalPasteFormat, true);
        Clipboard.SetDataObject(data, copy: true);

        var inputs = new NativeMethods.INPUT[]
        {
            new() { type = NativeMethods.INPUT_KEYBOARD, u = new() { ki = new() { wVk = NativeMethods.VK_CONTROL } } },
            new() { type = NativeMethods.INPUT_KEYBOARD, u = new() { ki = new() { wVk = NativeMethods.VK_V } } },
            new()
            {
                type = NativeMethods.INPUT_KEYBOARD,
                u = new() { ki = new() { wVk = NativeMethods.VK_V, dwFlags = NativeMethods.KEYEVENTF_KEYUP } },
            },
            new()
            {
                type = NativeMethods.INPUT_KEYBOARD,
                u = new() { ki = new() { wVk = NativeMethods.VK_CONTROL, dwFlags = NativeMethods.KEYEVENTF_KEYUP } },
            },
        };
        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    /// <summary>Enregistre le collage des entrées (compteurs d'usage). Appelé APRÈS
    /// SendPasteAsync pour ne jamais retarder le collage ; un échec de persistance est
    /// journalisé et avalé — il ne doit pas casser un collage réussi.</summary>
    private async Task MarkPastedSafeAsync(IReadOnlyCollection<int> ids)
    {
        try
        {
            await _clipboardService.MarkPastedAsync(ids, ct: CancellationToken.None);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("usage-counters", ex, "Failed to update usage counters.");
        }
    }

    /// <summary>
    /// Entrées collables d'une multi-sélection, dans l'ordre d'affichage de la liste
    /// (pas l'ordre de clic) : texte et fichiers (contenu texte dans les deux cas),
    /// images exclues (pas de représentation texte utile). Sélection vide → fallback
    /// sur l'entrée courante, puis liste vide si rien.
    /// </summary>
    private List<ClipboardEntry> GetMultiPasteEntries()
    {
        var selected = ViewModel.EffectiveSelection.ToHashSet();
        return ViewModel.Results
            .Where(selected.Contains)
            .Where(e => e.ContentType is ContentType.Text or ContentType.Files)
            .ToList();
    }

    /// <summary>Point d'entrée du collage multiple (Alt+Entrée, Alt+Shift+Entrée
    /// pour l'ordre inversé ; Ctrl+Entrée y ajoute les transformations cochées de
    /// la palette) : masque la fenêtre, réactive la cible puis colle — même
    /// séquence que OnEntrySelected, à ne pas réinventer (le masquage avant
    /// réactivation rend le collage fiable). <paramref name="composedContents"/>
    /// fourni court-circuite la composition : contenus déjà composés par la
    /// confirmation de la palette après y avoir montré les échecs.</summary>
    private void PasteMultipleSelection(bool reverseOrder, IReadOnlyList<TransformPaletteItem>? manualTransforms = null, IReadOnlyList<string?>? composedContents = null)
    {
        var entries = GetMultiPasteEntries();
        if (entries.Count == 0) return; // que des images ou sélection vide : ne rien coller, ne pas masquer

        Hide();

        var targetWindow = _previousForegroundWindow;
        Task.Run(() =>
        {
            if (!ForegroundActivator.ActivateAndWait(targetWindow))
            {
                RestoreAfterFailedActivation();
                return;
            }
            Thread.Sleep(50);
            Application.Current.Dispatcher.InvokeAsync(async () => await PasteMultipleEntriesAsync(entries, reverseOrder, manualTransforms ?? [], composedContents));
        }, CancellationToken.None);
    }

    /// <summary>
    /// Colle les entrées reçues d'un coup, jointes par le séparateur configuré
    /// (dans l'ordre d'affichage reçu, ou inversé si <paramref name="reverseOrder"/>
    /// — l'inversion vit dans MultiPasteComposer, pas ici). Chaque entrée texte
    /// passe les transformations systématiques (règles puis scripts) PUIS, le cas
    /// échéant, les transformations cochées de la palette dans l'ordre de rang
    /// (l'orchestration vit dans TransformPaletteComposer, les délégués ici ne
    /// font qu'appliquer) ; les entrées fichier sont collées telles quelles
    /// (leurs chemins, un par ligne — le collage simple ne les transforme pas
    /// non plus). Aucune transformation cochée → collage identique à Alt+Entrée.
    /// <paramref name="composedContents"/> fourni : contenus déjà
    /// composés en amont, on ne rejoue ni règles ni scripts.
    /// </summary>
    private async Task PasteMultipleEntriesAsync(
        IReadOnlyList<ClipboardEntry> entries,
        bool reverseOrder,
        IReadOnlyList<TransformPaletteItem> manualTransforms,
        IReadOnlyList<string?>? composedContents = null)
    {
        var separator = SeparatorEscaping.Decode(_settingsService.Current.MultiPasteSeparator);
        var contents = composedContents ?? await ComposeContentsAsync(entries, manualTransforms, failures: null);

        if (MultiPasteComposer.Compose(contents, separator, reverseOrder) is not { } joined) return;

        var data = new System.Windows.DataObject();
        data.SetText(joined);
        SendPasteAsync(data);
        await MarkPastedSafeAsync(entries.Select(e => e.Id).ToList());
    }

    /// <summary>Composition des contenus pour le collage multiple : délégués
    /// réels (règles, scripts), orchestration dans TransformPaletteComposer.
    /// <paramref name="failures"/> collecte les échecs des
    /// transformations cochées pour affichage palette ; les échecs du chemin
    /// systématique ne sont que journalés (ErrorLog, dans les services).</summary>
    private async Task<IReadOnlyList<string?>> ComposeContentsAsync(
        IReadOnlyList<ClipboardEntry> entries,
        IReadOnlyList<TransformPaletteItem> manualTransforms,
        ICollection<TransformFailure>? failures)
    {
        await _clipboardService.EnsureContentAsync(entries, ct: CancellationToken.None);
        return await TransformPaletteComposer.ComposeContentsAsync(
            entries,
            manualTransforms,
            applySystematic: (entry, content) =>
            {
                var transformed = _transformService.Apply(content);
                return _scriptingService.ApplySystematicAsync(EntryForScripts(entry, transformed), ct: CancellationToken.None);
            },
            applyManual: (entry, current, item) => item.Kind == TransformKind.Rule
                ? Task.FromResult(_transformService.Preview(current, [item.Rule!], failures))
                : _scriptingService.ApplyOnDemandAsync(item.Script!, EntryForScripts(entry, current), failures: failures, ct: CancellationToken.None));
    }

    /// <summary>Copie d'entrée pour l'exécution des scripts : contenu remplacé par
    /// le texte déjà transformé (chaque script voit le résultat des étapes
    /// précédentes), métadonnées d'origine conservées.</summary>
    private static ClipboardEntry EntryForScripts(ClipboardEntry entry, string content) => new()
    {
        Id = entry.Id,
        Content = content,
        ContentType = entry.ContentType,
        SourceApp = entry.SourceApp,
        CapturedAt = entry.CapturedAt,
        IsPinned = entry.IsPinned,
        GroupId = entry.GroupId,
        Tags = entry.Tags,
    };

    /// <summary>Aide F1 ouverte : Échap et F1 la referment, les touches de défilement la font
    /// défiler, tout le reste est absorbé.</summary>
    private void HandleHelpOverlayKey(KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.F1)
        {
            CloseHelpOverlay();
        }
        else
        {
            HelpView.ScrollByKey(e.Key);
        }
        e.Handled = true;
    }

    private void ToggleHelpOverlay()
    {
        _isHelpOverlayVisible = !_isHelpOverlayVisible;
        HelpOverlay.Visibility = _isHelpOverlayVisible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseHelpOverlay()
    {
        _isHelpOverlayVisible = false;
        HelpOverlay.Visibility = Visibility.Collapsed;
        // Focus retour sur la liste
        EntriesList.Focus();
    }

    private void OnHelpOverlayCloseClick(object sender, RoutedEventArgs e)
    {
        CloseHelpOverlay();
    }

    // --- Palette de transformations (Ctrl+Entrée) ---

    /// <summary>Ouvre la palette : règles puis scripts actifs « À la demande »,
    /// dans l'ordre de déclaration de chaque service. Ne modifie ni la sélection
    /// ni la recherche ; le focus est mémorisé pour être restitué à la fermeture.
    /// L'overlay d'aide et la popup de tags sont refermés au passage (la palette
    /// passe devant et capte tout le clavier). Si rien n'est disponible, la
    /// palette s'ouvre quand même avec un message explicatif.</summary>
    private void OpenTransformPalette()
    {
        if (_isTransformPaletteVisible) return;

        _transformPalettePreviousFocus = Keyboard.FocusedElement;
        ViewModel.CloseTagSuggestions();
        if (_isHelpOverlayVisible)
        {
            _isHelpOverlayVisible = false;
            HelpOverlay.Visibility = Visibility.Collapsed;
        }

        var ruleItems = TransformPaletteComposer.SortByRecency(_transformService.Rules
            .Where(r => r.IsEnabled && r.ExecutionMode == ExecutionMode.ALaDemande)
            .Select(TransformPaletteItem.FromRule)
            .ToList());
        var scriptItems = TransformPaletteComposer.SortByRecency(_scriptingService.Scripts
            .Where(s => s.IsEnabled && s.ExecutionMode == ExecutionMode.ALaDemande)
            .Select(TransformPaletteItem.FromScript)
            .ToList());
        _transformPaletteItems = [.. ruleItems, .. scriptItems];

        _transformPaletteQuery = string.Empty;
        RebuildTransformPaletteRows();

        var empty = _transformPaletteItems.Count == 0;
        TransformPaletteEmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        TransformPaletteList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        TransformPaletteQueryLine.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

        _isTransformPaletteVisible = true;
        TransformPaletteOverlay.Visibility = Visibility.Visible;
        UpdateTransformPaletteCount();
        SetTransformPreview(string.Empty, string.Empty); // pas d'aperçu de l'ouverture précédente
        _ = RefreshTransformPreviewAsync();

        TransformPaletteList.SelectedIndex = -1;
        if (empty)
        {
            TransformPalettePasteButton.Focus();
        }
        else
        {
            MoveTransformPaletteSelection(+1); // premier item cochable (en-têtes sautés)
            TransformPaletteList.Focus();
        }
    }

    /// <summary>Reconstruit les lignes de la palette selon la frappe : items filtrés par
    /// début de mot du nom, en-tête d'une section seulement si elle a un item visible,
    /// et ligne de frappe (la frappe, ou l'invite quand elle est vide).</summary>
    private void RebuildTransformPaletteRows()
    {
        var visible = TransformPaletteComposer.FilterByName(
            _transformPaletteItems, _transformPaletteQuery, AppCulture.Formatting);
        var ruleItems = visible.Where(i => i.Kind == TransformKind.Rule).ToList();
        var scriptItems = visible.Where(i => i.Kind == TransformKind.Script).ToList();

        var rows = new List<object>(visible.Count + 2);
        if (ruleItems.Count > 0) rows.Add(new TransformPaletteSectionHeader(Strings.QuickSearch_Palette_Section_Rules));
        rows.AddRange(ruleItems);
        if (scriptItems.Count > 0) rows.Add(new TransformPaletteSectionHeader(Strings.QuickSearch_Palette_Section_Scripts));
        rows.AddRange(scriptItems);
        TransformPaletteList.ItemsSource = rows;

        var hasQuery = _transformPaletteQuery.Length > 0;
        TransformPaletteQueryText.Text = _transformPaletteQuery;
        TransformPaletteQueryText.Visibility = hasQuery ? Visibility.Visible : Visibility.Collapsed;
        TransformPaletteQueryHint.Visibility = hasQuery ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Remplace la frappe de la palette, refiltre et sélectionne le premier item
    /// visible.</summary>
    private void SetTransformPaletteQuery(string query)
    {
        _transformPaletteQuery = query;
        RebuildTransformPaletteRows();
        TransformPaletteList.SelectedIndex = -1;
        MoveTransformPaletteSelection(+1);
    }

    /// <summary>Ferme la palette sans coller et restitue le focus là où il était
    /// à l'ouverture (liste ou recherche) ; repli sur la liste si l'élément
    /// mémorisé n'est plus focusable.</summary>
    private void CloseTransformPalette()
    {
        if (!_isTransformPaletteVisible) return;
        _isTransformPaletteVisible = false;
        TransformPaletteOverlay.Visibility = Visibility.Collapsed;
        if (_transformPalettePreviousFocus?.Focus() != true)
        {
            EntriesList.Focus();
        }
    }

    /// <summary>Clavier de la palette ouverte : ↑/↓ naviguent entre items cochables
    /// (en-têtes de section sautés), Espace coche/décoche l'item courant, Entrée
    /// ouvre la confirmation, Échap ferme sans coller. Retour arrière
    /// efface un caractère de la frappe, les touches productrices de texte filent
    /// vers OnPreviewTextInput qui filtre la liste. Retourne false
    /// pour laisser le routage natif opérer (Tab : circulation liste ↔ boutons ;
    /// Entrée/Espace : activation d'un bouton focalisé) ; toute autre touche est
    /// absorbée — la fenêtre derrière l'overlay ne doit pas réagir.</summary>
    private bool HandleTransformPaletteKey(KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return false;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space)
            return false;

        switch (e.Key)
        {
            case Key.Escape:
                CloseTransformPalette();
                break;
            case Key.Up:
                MoveTransformPaletteSelection(-1);
                break;
            case Key.Down:
                MoveTransformPaletteSelection(+1);
                break;
            case Key.Space:
                ToggleTransformPaletteCurrent();
                break;
            case Key.Enter:
                OpenTransformConfirm();
                break;
            case Key.Back:
                if (_transformPaletteQuery.Length > 0) SetTransformPaletteQuery(_transformPaletteQuery[..^1]);
                break;
            default:
                // Frappe : lâchée vers OnPreviewTextInput, qui filtre la liste. Espace est
                // traité plus haut (coche) avant d'arriver ici.
                if (ProducesTextInput(e)) return false;
                break;
        }
        e.Handled = true;
        return true;
    }

    /// <summary>Déplace l'item courant de la palette d'un cran (delta ±1), en
    /// sautant les en-têtes de section ; borné aux extrémités.</summary>
    private void MoveTransformPaletteSelection(int delta)
    {
        var items = TransformPaletteList.Items;
        if (items.Count == 0) return;

        var index = TransformPaletteList.SelectedIndex;
        do
        {
            index += delta;
        }
        while (index >= 0 && index < items.Count && items[index] is not TransformPaletteItem);

        if (index < 0 || index >= items.Count) return;
        TransformPaletteList.SelectedIndex = index;
        TransformPaletteList.ScrollIntoView(items[index]);
    }

    /// <summary>Coche/décoche l'item courant de la liste (Espace, ou clic).</summary>
    private void ToggleTransformPaletteCurrent()
    {
        if (TransformPaletteList.SelectedItem is TransformPaletteItem item)
        {
            ToggleTransformPaletteItem(item);
        }
    }

    private void ToggleTransformPaletteItem(TransformPaletteItem item)
    {
        TransformPaletteComposer.Toggle(_transformPaletteItems, _transformPaletteItems.IndexOf(item));
        UpdateTransformPaletteCount();
        _ = RefreshTransformPreviewAsync(); // clavier et souris passent tous deux ici
    }

    private void UpdateTransformPaletteCount()
    {
        var count = _transformPaletteItems.Count(i => i.IsChecked);
        TransformPaletteCountText.Text = count == 1
            ? Strings.QuickSearch_Palette_Status_OneChecked
            : string.Format(AppCulture.Formatting, Strings.QuickSearch_Palette_Status_ManyChecked, count);
    }

    /// <summary>Recalcule l'aperçu du résultat : première entrée
    /// collable, contenu tronqué à <see cref="TransformPreviewMaxChars"/>
    /// caractères AVANT transformation, passé par le même chemin que le collage
    /// (systématiques puis cochées dans l'ordre de rang) — 0 coché montre donc ce
    /// que collerait Alt+Entrée. Le délai de 250 ms absorbe les rafales de
    /// cochage ; la composition part hors thread UI (Jint tourne sur le thread
    /// appelant) et son résultat est jeté si un recalcul plus récent l'a annulée.
    /// Les échecs ne sont pas collectés : l'aperçu ne rapporte rien.</summary>
    private async Task RefreshTransformPreviewAsync()
    {
#pragma warning disable S6966 // Cancel synchrone voulu : pas de point d'attente entre l'annulation et le remplacement du CTS (réentrance UI)
        _transformPreviewCts?.Cancel();
#pragma warning restore S6966
        var cts = new CancellationTokenSource();
        _transformPreviewCts = cts;
        var ct = cts.Token;

        // Snapshot sur le thread UI : la suite ne touche plus ni la liste ni le ViewModel.
        var manualTransforms = TransformPaletteComposer.CheckedInRankOrder(_transformPaletteItems).ToList();
        var entries = GetMultiPasteEntries();
        if (entries.Count == 0)
        {
            SetTransformPreview(Strings.QuickSearch_Palette_Preview_Empty, string.Empty);
            return;
        }

        var first = entries[0];
        await _clipboardService.EnsureContentAsync([first], ct: CancellationToken.None);
        var truncated = EntryForScripts(first, TransformPaletteComposer.TruncateForPreview(first.Content, TransformPreviewMaxChars));

        IReadOnlyList<string?> composed;
        try
        {
            await Task.Delay(250, ct);
            composed = await Task.Run(() => ComposeContentsAsync([truncated], manualTransforms, failures: null), ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (ct.IsCancellationRequested) return;

        var note = TransformPaletteComposer.BuildPreviewNote(entries.Count);
        if (first.ContentType == ContentType.Files)
        {
            var filesNote = Strings.QuickSearch_Palette_Note_FilesUntransformed;
            note = note.Length == 0 ? filesNote : string.Concat(note, " ", filesNote);
        }
        SetTransformPreview(composed.Count > 0 ? composed[0] ?? string.Empty : string.Empty, note);
    }

    private void SetTransformPreview(string text, string note)
    {
        TransformPreviewText.Text = text;
        TransformPreviewNoteText.Text = note;
        TransformPreviewNoteText.Visibility = note.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Ouvre la confirmation de la palette : récapitulatif
    /// des transformations cochées dans leur ordre réel d'exécution + décompte
    /// des entrées à coller. Toujours affichée, même sans coche ni entrée. Le
    /// cochage de la palette reste intact derrière. Les échecs éventuels d'un
    /// passage précédent (lignes rouges) sont remisés.</summary>
    private void OpenTransformConfirm()
    {
        _transformConfirmContents = null;
        TransformConfirmFailurePanel.Visibility = Visibility.Collapsed;

        var checkedTransforms = TransformPaletteComposer.CheckedInRankOrder(_transformPaletteItems);
        TransformConfirmRecapList.ItemsSource = TransformPaletteComposer.BuildRecapLines(checkedTransforms);
        TransformConfirmCountText.Text = TransformPaletteComposer.BuildEntryCountText(GetMultiPasteEntries().Count);

        _isTransformConfirmVisible = true;
        TransformConfirmOverlay.Visibility = Visibility.Visible;
        TransformConfirmPasteButton.Focus();
    }

    /// <summary>Ferme la confirmation et revient à la palette : cochage et item
    /// courant intacts, focus rendu à la liste. Les contenus
    /// composés en attente et les lignes d'échec sont remisés :
    /// retourner coller après décochage recomposera from scratch.</summary>
    private void BackFromTransformConfirm()
    {
        if (!_isTransformConfirmVisible) return;
        _isTransformConfirmVisible = false;
        _transformConfirmContents = null;
        TransformConfirmFailurePanel.Visibility = Visibility.Collapsed;
        TransformConfirmOverlay.Visibility = Visibility.Collapsed;
        TransformPaletteList.Focus();
    }

    /// <summary>Colle réellement (bouton Coller / Entrée de la confirmation) :
    /// compose d'abord les contenus pendant que la palette est encore affichée
    /// — seul moment où les échecs des transformations cochées peuvent l'être
    /// avant le collage. Sans échec : ferme confirmation puis
    /// palette et colle, exactement comme avant. Avec échecs : lignes courtes
    /// rouges dans la confirmation et contenus composés mis de côté — un second
    /// Coller les colle tels quels (transformation fautive sautée, autres
    /// appliquées : un échec n'empêche jamais le collage) ; Échap/Retour les
    /// annule et revient à la palette.</summary>
    private async Task PasteFromTransformConfirmAsync()
    {
        if (_transformConfirmComposing) return; // Enter répété pendant la composition : ignorer

        if (_transformConfirmContents is { } contents)
        {
            // Second Coller : échecs déjà montrés, contenus déjà composés.
            _transformConfirmContents = null;
            BackFromTransformConfirm();
            CloseTransformPalette();
            await MarkTransformsUsedSafeAsync(TransformPaletteComposer.CheckedInRankOrder(_transformPaletteItems));
            PasteMultipleSelection(reverseOrder: false, composedContents: contents);
            return;
        }

        var manualTransforms = TransformPaletteComposer.CheckedInRankOrder(_transformPaletteItems);
        var manualFailures = new List<TransformFailure>();
        var entries = GetMultiPasteEntries();

        _transformConfirmComposing = true;
        IReadOnlyList<string?> composed;
        try
        {
            // Hors thread UI : la composition a lieu palette
            // affichée, un script long y gèlerait l'interface (Jint est synchrone).
            composed = await Task.Run(() => ComposeContentsAsync(entries, manualTransforms, manualFailures), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // La méthode était `async void` : une exception ici remontait au
            // SynchronizationContext et tuait le processus. En Task, elle serait
            // sinon avalée par le `_ =` des appelants — on la journalise et on
            // laisse la confirmation ouverte, rien n'est collé.
            ErrorLog.Write("transform-paste", ex, "Failed to compose content before paste.");
            return;
        }
        finally
        {
            _transformConfirmComposing = false;
        }

        // Échap/Retour pendant la composition : la confirmation est fermée, ne
        // rien afficher ni coller.
        if (!_isTransformConfirmVisible) return;

        var failureLines = TransformFailure.BuildPaletteLines(manualFailures);
        if (failureLines.Count > 0)
        {
            _transformConfirmContents = composed;
            TransformConfirmFailureList.ItemsSource = failureLines;
            TransformConfirmFailurePanel.Visibility = Visibility.Visible;
            TransformConfirmPasteButton.Focus();
            return;
        }

        BackFromTransformConfirm();
        CloseTransformPalette();
        await MarkTransformsUsedSafeAsync(manualTransforms);
        PasteMultipleSelection(reverseOrder: false, composedContents: composed);
    }

    /// <summary>Marque les transformations collées comme récemment utilisées :
    /// pose <see cref="DateTime.Now"/> sur chaque règle/script
    /// sous-jacent puis persiste — un seul UPDATE ciblé par service,
    /// et seulement si au moins un item du type a été touché. Appelé juste avant
    /// le collage ; une écriture ratée est journalée et avalée, elle ne doit
    /// jamais empêcher un collage.</summary>
    private async Task MarkTransformsUsedSafeAsync(IReadOnlyList<TransformPaletteItem> transforms)
    {
        try
        {
            var now = DateTime.Now;
            var ruleIds = new List<Guid>();
            var scriptIds = new List<Guid>();
            foreach (var transform in transforms)
            {
                if (transform.Rule is { } rule)
                {
                    rule.LastUsedAt = now;
                    ruleIds.Add(rule.Id);
                }
                if (transform.Script is { } script)
                {
                    script.LastUsedAt = now;
                    scriptIds.Add(script.Id);
                }
            }

            if (ruleIds.Count > 0) await _transformService.TouchLastUsedAsync(ruleIds, now, ct: CancellationToken.None);
            if (scriptIds.Count > 0) await _scriptingService.TouchLastUsedAsync(scriptIds, now, ct: CancellationToken.None);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("transform-usage", ex, "Failed to mark transforms as recently used.");
        }
    }

    /// <summary>Clavier de la confirmation ouverte : Entrée colle (bouton par
    /// défaut — sans IsDefault, géré ici pour un déclenchement unique), Échap
    /// revient à la palette sans perdre le cochage. Retourne false pour laisser
    /// le routage natif opérer (Tab : Coller ↔ Retour ; Entrée/Espace : activation
    /// du bouton focalisé) ; toute autre touche est absorbée.</summary>
    private bool HandleTransformConfirmKey(KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return false;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space)
            return false;

        switch (e.Key)
        {
            case Key.Escape:
                BackFromTransformConfirm();
                break;
            case Key.Enter:
                _ = PasteFromTransformConfirmAsync();
                break;
        }
        e.Handled = true;
        return true;
    }

    private void OnTransformConfirmPasteClick(object sender, RoutedEventArgs e) => _ = PasteFromTransformConfirmAsync();

    private void OnTransformConfirmBackClick(object sender, RoutedEventArgs e) => BackFromTransformConfirm();

    private void OnTransformPalettePasteClick(object sender, RoutedEventArgs e) => OpenTransformConfirm();

    /// <summary>Clic sur une ligne : la rend courante et coche/décoche.</summary>
    private void OnTransformPaletteListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<ListBoxItem>(source) is { DataContext: TransformPaletteItem item })
        {
            TransformPaletteList.SelectedItem = item;
            TransformPaletteList.Focus();
            ToggleTransformPaletteItem(item);
            e.Handled = true;
        }
    }

    private void OnTransformPaletteCancelClick(object sender, RoutedEventArgs e) => CloseTransformPalette();

    // --- Palette de filtres (Ctrl+Shift+L, Ctrl+G/T/E/R) ---

    /// <summary>Ouvre la palette : au niveau dimensions, ou directement au niveau
    /// valeurs de la dimension donnée. Ne modifie ni la sélection ni la recherche ;
    /// le focus est mémorisé pour être restitué à la fermeture. L'aide et la popup
    /// de tags sont refermées au passage (la palette passe devant et capte tout le
    /// clavier).</summary>
    private void OpenFiltersPalette(FiltersPaletteDimensionKind? kind = null)
    {
        if (_isFiltersPaletteVisible) return;

        _filtersPalettePreviousFocus = Keyboard.FocusedElement;
        ViewModel.CloseTagSuggestions();
        if (_isHelpOverlayVisible)
        {
            _isHelpOverlayVisible = false;
            HelpOverlay.Visibility = Visibility.Collapsed;
        }

        ViewModel.FiltersPalette.Open(kind);
        _isFiltersPaletteVisible = true;
        FiltersPaletteOverlay.Visibility = Visibility.Visible;
        FiltersPaletteList.Focus();
    }

    /// <summary>Ferme la palette et restitue le focus là où il était à l'ouverture
    /// (liste ou recherche) ; repli sur la liste si l'élément mémorisé n'est plus
    /// focusable.</summary>
    private void CloseFiltersPalette()
    {
        if (!_isFiltersPaletteVisible) return;
        // La palette ne doit jamais se refermer en laissant son sous-overlay à l'écran.
        ClosePeriodCustom();
        _isFiltersPaletteVisible = false;
        FiltersPaletteOverlay.Visibility = Visibility.Collapsed;
        if (_filtersPalettePreviousFocus?.Focus() != true)
        {
            EntriesList.Focus();
        }
    }

    /// <summary>Clavier de la palette ouverte : ↑/↓ naviguent, Entrée/→ descendent
    /// au niveau valeurs ou appliquent la valeur (et referment), ← et Échap remontent
    /// au niveau dimensions (Échap le referme) ; Retour arrière efface un caractère
    /// de la frappe, et ne remonte que si elle est vide. Retourne false
    /// pour laisser le routage natif opérer (Tab : circulation liste ↔ boutons ;
    /// Entrée/Espace : activation d'un bouton focalisé) et pour les touches
    /// productrices de texte, filtrées par OnPreviewTextInput ; toute autre touche
    /// est absorbée — la fenêtre derrière l'overlay ne doit pas réagir (y compris
    /// F1, Suppr, Ctrl+D et les raccourcis à modificateurs).</summary>
    private bool HandleFiltersPaletteKey(KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return false;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space)
            return false;

        switch (e.Key)
        {
            case Key.Up:
                ViewModel.FiltersPalette.MoveSelection(-1);
                e.Handled = true;
                return true;
            case Key.Down:
                ViewModel.FiltersPalette.MoveSelection(+1);
                e.Handled = true;
                return true;
            case Key.Enter:
            case Key.Right:
                if (ViewModel.FiltersPalette.ActivateCurrent())
                {
                    CloseFiltersPalette();
                }
                e.Handled = true;
                return true;
            case Key.Left:
                ViewModel.FiltersPalette.Back();
                e.Handled = true;
                return true;
            case Key.Back:
                if (!ViewModel.FiltersPalette.Erase())
                {
                    ViewModel.FiltersPalette.Back();
                }
                e.Handled = true;
                return true;
            case Key.Escape:
                if (!ViewModel.FiltersPalette.Back())
                {
                    CloseFiltersPalette();
                }
                e.Handled = true;
                return true;
        }

        // Alt seul (touche System non traitée = mode menu WPF + bip) : absorbé.
        // AltGr (Ctrl+Alt) produit un caractère imprimable : laisse filer vers
        // TextInput comme les touches nues.
        if (e.Key == Key.System && Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Alt))
        {
            e.Handled = true;
            return true;
        }

        if (ProducesTextInput(e)) return false;

        e.Handled = true;
        return true;
    }

    /// <summary>Vrai si la touche peut produire une saisie de texte (caractère
    /// imprimable sans modificateur, ou AltGr) : la palette la laisse alors filer
    /// vers OnPreviewTextInput, qui alimente le filtrage par la frappe. Tout le
    /// reste — F1..F24, Suppr, navigation, touches à modificateurs — n'en produit
    /// pas.</summary>
    private static bool ProducesTextInput(KeyEventArgs e) =>
        (Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift
            && e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down
                or Key.PageUp or Key.PageDown or Key.Home or Key.End
                or Key.Insert or Key.Delete or Key.Back or Key.Enter or Key.Escape or Key.Tab
                or Key.PrintScreen or Key.Print or Key.Pause
                or Key.CapsLock or Key.NumLock or Key.Scroll or Key.Clear
                or Key.Sleep or Key.Zoom or Key.Apps
                or Key.LWin or Key.RWin
                or (>= Key.F1 and <= Key.F24)))
        || (e.Key == Key.System && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt));

    /// <summary>La sélection a bougé (clavier via binding, ou clic) : garder la
    /// ligne courante visible.</summary>
    private void OnFiltersPaletteSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0)
        {
            FiltersPaletteList.ScrollIntoView(e.AddedItems[0]);
        }
    }

    /// <summary>Clic sur une ligne : la rend courante et l'active — descend au
    /// niveau valeurs depuis une dimension, applique (et referme) depuis une
    /// valeur.</summary>
    private void OnFiltersPaletteListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<ListBoxItem>(source) is { } item)
        {
            if (ViewModel.FiltersPalette.ActivateItem(item.DataContext))
            {
                CloseFiltersPalette();
            }
            else
            {
                FiltersPaletteList.Focus();
            }
            e.Handled = true;
        }
    }

    private void OnFiltersPaletteBackClick(object sender, RoutedEventArgs e)
    {
        ViewModel.FiltersPalette.Back();
        FiltersPaletteList.Focus();
    }

    private void OnFiltersPaletteCancelClick(object sender, RoutedEventArgs e) => CloseFiltersPalette();

    // --- Palette de commandes (Ctrl+Shift+P) ---

    /// <summary>Ouvre la palette de commandes. Ne modifie ni la sélection ni la
    /// recherche ; le focus est mémorisé pour être restitué à la fermeture. L'aide et
    /// la popup de tags sont refermées au passage. Avec <paramref name="choicesOf"/>, la
    /// palette s'ouvre directement au second niveau de cette commande ; rien n'est
    /// montré si elle est indisponible ou sans choix.</summary>
    private void OpenCommandPalette(PaletteCommandId? choicesOf = null)
    {
        if (_isCommandPaletteVisible) return;

        // Ouverture refusée : aucun effet de bord, pas d'overlay refermé pour rien.
        if (choicesOf is { } commandId && !_commandPalette.OpenChoices(commandId)) return;

        _commandPalettePreviousFocus = Keyboard.FocusedElement;
        ViewModel.CloseTagSuggestions();
        if (_isHelpOverlayVisible)
        {
            _isHelpOverlayVisible = false;
            HelpOverlay.Visibility = Visibility.Collapsed;
        }

        if (choicesOf is null) _commandPalette.Open();
        _isCommandPaletteVisible = true;
        CommandPaletteOverlay.Visibility = Visibility.Visible;
        CommandPaletteList.Focus();
    }

    /// <summary>Ferme la palette et restitue le focus là où il était à l'ouverture ;
    /// repli sur la liste si l'élément mémorisé n'est plus focusable.</summary>
    private void CloseCommandPalette()
    {
        if (!_isCommandPaletteVisible) return;
        _isCommandPaletteVisible = false;
        CommandPaletteOverlay.Visibility = Visibility.Collapsed;
        if (_commandPalettePreviousFocus?.Focus() != true)
        {
            EntriesList.Focus();
        }
    }

    /// <summary>Referme la palette puis exécute la commande : celles qui ouvrent une
    /// autre palette ou une fenêtre doivent trouver le focus déjà restitué.</summary>
    private void RunPaletteCommand(PaletteCommandId id)
    {
        CloseCommandPalette();
        PaletteAction(id)();
    }

    /// <summary>Entrée ou clic sur une ligne : un choix du second niveau s'applique, une
    /// commande à choix ouvre le second niveau, toute autre commande s'exécute. Une
    /// commande exécutée, ou dont un choix est appliqué, rejoint les récentes.</summary>
    private void ActivatePaletteItem(PaletteCommandItem item)
    {
        if (item.ChoiceId is { } choice)
        {
            RememberPaletteCommand(item.Id);
            CloseCommandPalette();
            ApplyPaletteChoice(item.Id, choice);
        }
        else if (!_commandPalette.EnterChoices(item))
        {
            RememberPaletteCommand(item.Id);
            RunPaletteCommand(item.Id);
        }
    }

    /// <summary>Clavier de la palette ouverte : ↑/↓ naviguent, Entrée exécute, Retour
    /// arrière efface un caractère de la frappe (sur une frappe vide, revient du second
    /// niveau), Échap revient du second niveau ou referme, Ctrl+Shift+P referme. Même
    /// contrat que HandleFiltersPaletteKey pour le reste : Tab et un bouton focalisé
    /// suivent le routage natif, les touches productrices de texte filent vers
    /// OnPreviewTextInput, tout le reste est absorbé.</summary>
    private bool HandleCommandPaletteKey(KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return false;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space)
            return false;

        if (e.Key == Key.P && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            CloseCommandPalette();
            e.Handled = true;
            return true;
        }
        if (HandleCommandPaletteNavigationKey(e.Key))
        {
            e.Handled = true;
            return true;
        }

        // Alt seul (touche System non traitée = mode menu WPF + bip) : absorbé.
        // AltGr (Ctrl+Alt) produit un caractère imprimable : laisse filer vers
        // TextInput comme les touches nues.
        if (e.Key == Key.System && Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Alt))
        {
            e.Handled = true;
            return true;
        }

        if (ProducesTextInput(e)) return false;

        e.Handled = true;
        return true;
    }

    private bool HandleCommandPaletteNavigationKey(Key key)
    {
        switch (key)
        {
            case Key.Up:
                _commandPalette.MoveSelection(-1);
                return true;
            case Key.Down:
                _commandPalette.MoveSelection(+1);
                return true;
            case Key.Enter:
                if (_commandPalette.CurrentItem is { } item) ActivatePaletteItem(item);
                return true;
            case Key.Back:
                if (!_commandPalette.Erase()) _commandPalette.LeaveChoices();
                return true;
            case Key.Escape:
                if (!_commandPalette.LeaveChoices()) CloseCommandPalette();
                return true;
            default:
                return false;
        }
    }

    /// <summary>La sélection a bougé : garder la ligne courante visible.</summary>
    private void OnCommandPaletteSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0)
        {
            CommandPaletteList.ScrollIntoView(e.AddedItems[0]);
        }
    }

    /// <summary>Clic sur une ligne : l'active comme Entrée.</summary>
    private void OnCommandPaletteListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindAncestor<ListBoxItem>(source) is { DataContext: PaletteCommandItem item })
        {
            ActivatePaletteItem(item);
            e.Handled = true;
        }
    }

    private void OnCommandPaletteCloseClick(object sender, RoutedEventArgs e) => CloseCommandPalette();

    // Pas de bras « _ » dans les deux switch ci-dessous : oublier un PaletteCommandId
    // y devient une erreur de compilation (CS8509, promue par -warnaserror). CS8524,
    // neutralisé, ne signale que les valeurs d'enum hors des membres nommés.
#pragma warning disable CS8524
    /// <summary>Vrai si la commande a un sens dans l'état courant ; une commande
    /// indisponible n'apparaît pas dans la palette.</summary>
    private bool IsPaletteCommandAvailable(PaletteCommandId id) => id switch
    {
        PaletteCommandId.Paste => ViewModel.SelectedEntry is not null,
        PaletteCommandId.PastePlainText => ViewModel.SelectedEntry is not null,
        PaletteCommandId.PasteAll => ViewModel.EffectiveSelection.Count > 0,
        PaletteCommandId.PasteAllReversed => ViewModel.EffectiveSelection.Count > 0,
        PaletteCommandId.PasteWithTransforms => true,
        PaletteCommandId.TogglePin => ViewModel.EffectiveSelection.Count > 0,
        PaletteCommandId.ManageTags => ViewModel.SelectedEntry is not null,
        PaletteCommandId.EditOrPreview => ViewModel.SelectedEntry is { ContentType: ContentType.Text or ContentType.Image },
        PaletteCommandId.Delete => ViewModel.EffectiveSelection.Count > 0,
        PaletteCommandId.ForceDelete => ViewModel.EffectiveSelection.Count > 0,
        PaletteCommandId.Restore => ViewModel.EffectiveSelection.Any(entry => entry.DeletedAt is not null),
        PaletteCommandId.UndoDelete => true,
        PaletteCommandId.EmptyTrash => ViewModel.HasTrash,
        PaletteCommandId.SelectAll => ViewModel.Results.Count > 0,
        PaletteCommandId.AddToGroup => ViewModel.HasGroups
            && ViewModel.EffectiveSelection.Select(entry => entry.GroupId).Distinct().Count() == 1,
        PaletteCommandId.MoveToWorkspace => ViewModel.EffectiveSelection.Count > 0
            && ViewModel.HasSeveralWorkspaces,
        PaletteCommandId.RemoveFromGroup => ViewModel.EffectiveSelection.Any(entry => entry.GroupId.HasValue),
        PaletteCommandId.FocusSearch => true,
        PaletteCommandId.FilterByTags => true,
        PaletteCommandId.OpenFilters => true,
        PaletteCommandId.FilterByGroup => true,
        PaletteCommandId.FilterByType => true,
        PaletteCommandId.FilterByApp => true,
        PaletteCommandId.FilterByState => true,
        PaletteCommandId.FilterByPeriod => true,
        PaletteCommandId.SortBy => true,
        PaletteCommandId.ToggleSortDirection => true,
        PaletteCommandId.ResetFilters => true,
        PaletteCommandId.ShowHelp => true,
        PaletteCommandId.OpenSettings => true,
        PaletteCommandId.HideWindow => true,
        PaletteCommandId.Quit => true,
        PaletteCommandId.ToggleStartWithWindows => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleCaptureText => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleCaptureImages => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleCaptureFiles => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleRespectExclusion => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleCompactDisplay => !IsSettingsWindowOpen(),
        PaletteCommandId.ToggleImageHoverPreview => !IsSettingsWindowOpen(),
        PaletteCommandId.ChooseTheme => !IsSettingsWindowOpen(),
        PaletteCommandId.ChooseTagSearchMode => !IsSettingsWindowOpen(),
        PaletteCommandId.ChooseWorkspace => true,
        PaletteCommandId.GoToGeneral => true,
        PaletteCommandId.GoToMaxHistorySize => true,
        PaletteCommandId.GoToMaxContentLength => true,
        PaletteCommandId.GoToMultiPasteSeparator => true,
        PaletteCommandId.GoToDeletedEntriesRetention => true,
        PaletteCommandId.GoToCompactDatabase => true,
        PaletteCommandId.GoToHotkey => true,
        PaletteCommandId.GoToExcludedApps => true,
        PaletteCommandId.GoToTransformRules => true,
        PaletteCommandId.GoToScripts => true,
        PaletteCommandId.GoToGroups => true,
        PaletteCommandId.GoToWorkspaces => true,
        PaletteCommandId.GoToTags => true,
        PaletteCommandId.GoToImportExport => true,
        PaletteCommandId.GoToStatistics => true,
        PaletteCommandId.GoToErrors => true,
        PaletteCommandId.OpenSettingsFolder => true,
    };

#pragma warning disable format // the formatter detaches the comma after a block lambda arm
    /// <summary>Action d'une commande de la palette : le même code que son raccourci.</summary>
    private Action PaletteAction(PaletteCommandId id) => id switch
    {
        PaletteCommandId.Paste => () =>
        {
            if (ViewModel.SelectedEntry is { } entry) ViewModel.SelectEntry(entry);
        },
        PaletteCommandId.PastePlainText => () =>
        {
            if (ViewModel.SelectedEntry is { } entry) PasteEntry(entry, plainText: true);
        },
        PaletteCommandId.PasteAll => () => PasteMultipleSelection(reverseOrder: false),
        PaletteCommandId.PasteAllReversed => () => PasteMultipleSelection(reverseOrder: true),
        PaletteCommandId.PasteWithTransforms => OpenTransformPalette,
        PaletteCommandId.TogglePin => TogglePinSelection,
        PaletteCommandId.ManageTags => () =>
        {
            if (ViewModel.SelectedEntry is { } entry) ViewModel.OpenTagsCommand.Execute(entry);
        },
        PaletteCommandId.EditOrPreview => EditOrPreviewSelectedEntry,
        PaletteCommandId.Delete => () =>
        {
            ViewModel.DeleteEntriesCommand.Execute(ViewModel.EffectiveSelection);
            _selectionAnchorIndex = null;
        },
        PaletteCommandId.ForceDelete => () =>
        {
            ViewModel.ForceDeleteEntriesCommand.Execute(ViewModel.EffectiveSelection);
            _selectionAnchorIndex = null;
        },
        PaletteCommandId.Restore => () => ViewModel.RestoreCommand.Execute(ViewModel.EffectiveSelection),
        PaletteCommandId.EmptyTrash => () => ViewModel.EmptyTrashCommand.Execute(null),
        PaletteCommandId.UndoDelete => () =>
        {
            ViewModel.UndoDeleteCommand.Execute(null);
            _selectionAnchorIndex = null;
        },
        PaletteCommandId.SelectAll => SelectAllEntries,
        PaletteCommandId.RemoveFromGroup => () => ViewModel.RemoveGroupCommand.Execute(null),
        PaletteCommandId.FocusSearch => () => SearchBox.Focus(),
        PaletteCommandId.FilterByTags => StartTagSearch,
        PaletteCommandId.OpenFilters => () => OpenFiltersPalette(),
        PaletteCommandId.FilterByGroup => () => OpenFiltersPalette(FiltersPaletteDimensionKind.Group),
        PaletteCommandId.FilterByType => () => OpenFiltersPalette(FiltersPaletteDimensionKind.Type),
        PaletteCommandId.FilterByApp => () => OpenFiltersPalette(FiltersPaletteDimensionKind.App),
        PaletteCommandId.FilterByState => () => OpenFiltersPalette(FiltersPaletteDimensionKind.State),
        PaletteCommandId.FilterByPeriod => () => OpenFiltersPalette(FiltersPaletteDimensionKind.Period),
        PaletteCommandId.SortBy => () => OpenFiltersPalette(FiltersPaletteDimensionKind.Sort),
        PaletteCommandId.ToggleSortDirection => ToggleSortDirection,
        PaletteCommandId.ResetFilters => () => ViewModel.ResetFiltersCommand.Execute(null),
        PaletteCommandId.ShowHelp => ToggleHelpOverlay,
        PaletteCommandId.OpenSettings => () => SettingsRequested?.Invoke(this, EventArgs.Empty),
        PaletteCommandId.HideWindow => Hide,
        PaletteCommandId.Quit => () => ExitRequested?.Invoke(this, EventArgs.Empty),
        PaletteCommandId.ToggleStartWithWindows => () => TogglePreference(PreferenceToggle.StartWithWindows),
        PaletteCommandId.ToggleCaptureText => () => TogglePreference(PreferenceToggle.CaptureText),
        PaletteCommandId.ToggleCaptureImages => () => TogglePreference(PreferenceToggle.CaptureImages),
        PaletteCommandId.ToggleCaptureFiles => () => TogglePreference(PreferenceToggle.CaptureFiles),
        PaletteCommandId.ToggleRespectExclusion => () => TogglePreference(PreferenceToggle.RespectClipboardExclusion),
        PaletteCommandId.ToggleCompactDisplay => () => TogglePreference(PreferenceToggle.CompactDisplay),
        PaletteCommandId.ToggleImageHoverPreview => () => TogglePreference(PreferenceToggle.ImageHoverPreview),
        // Commandes à choix : ActivatePaletteItem ouvre leur second niveau, elles ne
        // passent jamais par ici. Le bras n'existe que pour l'exhaustivité du switch.
        PaletteCommandId.ChooseTheme or PaletteCommandId.AddToGroup or PaletteCommandId.ChooseTagSearchMode or PaletteCommandId.ChooseWorkspace or PaletteCommandId.MoveToWorkspace => () => { },
        PaletteCommandId.GoToGeneral => () => RequestSettings(new(SettingsTab.General)),
        PaletteCommandId.GoToMaxHistorySize => () => RequestSettings(new(SettingsTab.General, SettingsField.MaxHistorySize)),
        PaletteCommandId.GoToMaxContentLength => () => RequestSettings(new(SettingsTab.General, SettingsField.MaxContentLength)),
        PaletteCommandId.GoToMultiPasteSeparator => () => RequestSettings(new(SettingsTab.General, SettingsField.MultiPasteSeparator)),
        PaletteCommandId.GoToDeletedEntriesRetention => () => RequestSettings(new(SettingsTab.General, SettingsField.DeletedEntriesRetentionDays)),
        PaletteCommandId.GoToCompactDatabase => () => RequestSettings(new(SettingsTab.General, SettingsField.Vacuum)),
        PaletteCommandId.GoToHotkey => () => RequestSettings(new(SettingsTab.Hotkey)),
        PaletteCommandId.GoToExcludedApps => () => RequestSettings(new(SettingsTab.ExcludedApps)),
        PaletteCommandId.GoToTransformRules => () => RequestSettings(new(SettingsTab.TransformRules)),
        PaletteCommandId.GoToScripts => () => RequestSettings(new(SettingsTab.Scripts)),
        PaletteCommandId.GoToGroups => () => RequestSettings(new(SettingsTab.Groups)),
        PaletteCommandId.GoToWorkspaces => () => RequestSettings(new(SettingsTab.Workspaces)),
        PaletteCommandId.GoToTags => () => RequestSettings(new(SettingsTab.Tags)),
        PaletteCommandId.GoToImportExport => () => RequestSettings(new(SettingsTab.ImportExport)),
        PaletteCommandId.GoToStatistics => () => RequestSettings(new(SettingsTab.Statistics)),
        PaletteCommandId.GoToErrors => () => RequestSettings(new(SettingsTab.Errors)),
        PaletteCommandId.OpenSettingsFolder => () => FolderOpener.Open(_settingsService.SettingsFolderPath),
    };
#pragma warning restore format
#pragma warning restore CS8524

    /// <summary>État d'une bascule de la palette, null si la commande n'en est pas une.</summary>
    private bool? PaletteToggleState(PaletteCommandId id) =>
        PreferenceToggleOf(id) is { } toggle ? _preferences.IsOn(toggle) : null;

    private static PreferenceToggle? PreferenceToggleOf(PaletteCommandId id) => id switch
    {
        PaletteCommandId.ToggleStartWithWindows => PreferenceToggle.StartWithWindows,
        PaletteCommandId.ToggleCaptureText => PreferenceToggle.CaptureText,
        PaletteCommandId.ToggleCaptureImages => PreferenceToggle.CaptureImages,
        PaletteCommandId.ToggleCaptureFiles => PreferenceToggle.CaptureFiles,
        PaletteCommandId.ToggleRespectExclusion => PreferenceToggle.RespectClipboardExclusion,
        PaletteCommandId.ToggleCompactDisplay => PreferenceToggle.CompactDisplay,
        PaletteCommandId.ToggleImageHoverPreview => PreferenceToggle.ImageHoverPreview,
        _ => null,
    };

    /// <summary>Inverse un réglage depuis la palette ; l'affichage compact et l'aperçu
    /// des images sont relus tout de suite par la liste.</summary>
    private void TogglePreference(PreferenceToggle toggle)
    {
        _preferences.Toggle(toggle);
        if (toggle is PreferenceToggle.CompactDisplay or PreferenceToggle.ImageHoverPreview)
        {
            ViewModel.RefreshDisplaySettings();
        }
    }

    /// <summary>Choix du second niveau d'une commande de la palette, null si elle
    /// s'exécute directement.</summary>
    private IReadOnlyList<PaletteChoice>? PaletteChoicesOf(PaletteCommandId id) => id switch
    {
        PaletteCommandId.ChooseTheme => PaletteChoices.Themes(_preferences.ThemePreference, Strings.Culture),
        PaletteCommandId.ChooseTagSearchMode => PaletteChoices.TagSearchModes(_preferences.TagSearchMode, Strings.Culture),
        PaletteCommandId.AddToGroup => PaletteChoices.Groups(ViewModel.AvailableGroups,
            ViewModel.EffectiveSelection is [{ } premiere, ..] ? premiere.GroupId : null),
        PaletteCommandId.ChooseWorkspace => PaletteChoices.SwitchWorkspace(ViewModel.AvailableWorkspaces,
            _settingsService.Current.ActiveWorkspaceId, Strings.Culture),
        PaletteCommandId.MoveToWorkspace => PaletteChoices.Workspaces(
            ViewModel.AvailableWorkspaces.Where(w => w.Id != _settingsService.Current.ActiveWorkspaceId),
            _settingsService.Current.ActiveWorkspaceId, Strings.Culture),
        _ => null,
    };

    /// <summary>Applique un choix du second niveau : le thème comme son sélecteur des
    /// Paramètres (appliqué puis enregistré), le mode de la recherche par tags
    /// comme celui de l'onglet Tags (enregistré, recherche `/t` relancée), le groupe
    /// comme le menu contextuel.</summary>
    private void ApplyPaletteChoice(PaletteCommandId id, string choice)
    {
        switch (id)
        {
            case PaletteCommandId.ChooseTheme:
                ThemeService.Apply(choice);
                _preferences.SetTheme(choice);
                break;
            case PaletteCommandId.ChooseTagSearchMode:
                _preferences.SetTagSearchMode(choice);
                ViewModel.ReapplyTagSearch();
                break;
            case PaletteCommandId.AddToGroup:
                ViewModel.AssignGroupCommand.Execute(int.Parse(choice, CultureInfo.InvariantCulture));
                break;
            case PaletteCommandId.ChooseWorkspace when choice == PaletteChoices.NewWorkspaceChoiceId:
                RequestSettings(new(SettingsTab.Workspaces, SettingsField.WorkspaceName));
                break;
            case PaletteCommandId.ChooseWorkspace:
                WorkspaceSwitchRequested?.Invoke(this, int.Parse(choice, CultureInfo.InvariantCulture));
                break;
            case PaletteCommandId.MoveToWorkspace:
                ViewModel.MoveToWorkspaceCommand.Execute(int.Parse(choice, CultureInfo.InvariantCulture));
                break;
        }
    }

    private void RequestSettings(SettingsTarget target) => SettingsTargetRequested?.Invoke(this, target);

    // Avant l'exécution : Quitter ferme l'application sans repasser par ici.
    private void RememberPaletteCommand(PaletteCommandId id)
    {
        var settings = _settingsService.Current;
        settings.RecentPaletteCommands = RecentPaletteCommands.Record(settings.RecentPaletteCommands, id);
        _settingsService.Save();
    }

    // « Enregistrer » dans les Paramètres réécrit tous les réglages depuis la copie prise
    // à l'ouverture : une bascule faite entre-temps depuis la palette serait écrasée.
    private static bool IsSettingsWindowOpen() =>
        Application.Current.Windows.OfType<SettingsWindow>().Any();

    /// <summary>F3 de la palette : modifie une entrée texte, prévisualise une image.</summary>
    private void EditOrPreviewSelectedEntry()
    {
        switch (ViewModel.SelectedEntry)
        {
            case { ContentType: ContentType.Text } textEntry:
                ViewModel.EditCommand.Execute(textEntry);
                break;
            case { ContentType: ContentType.Image } imageEntry:
                ViewModel.PreviewImageCommand.Execute(imageEntry);
                break;
        }
    }

    /// <summary>Démarre une recherche par tags : pose le préfixe « /t » dans la zone de
    /// recherche et y place le curseur, en fin de saisie.</summary>
    private void StartTagSearch()
    {
        ViewModel.SearchQuery = QuickSearchViewModel.TagCommandPrefix;
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }

    // --- Sous-overlay de période personnalisée ---

    private void OnCustomPeriodRequested(object? sender, EventArgs e) => OpenPeriodCustom();

    /// <summary>Ouvre le sous-overlay par-dessus la palette, qui reste ouverte dessous.
    /// Les deux champs sont amorcés depuis les bornes courantes du ViewModel (vides hors
    /// mode personnalisé) ; aucun binding, ils sont relus à « Appliquer ».</summary>
    private void OpenPeriodCustom()
    {
        PeriodFromPicker.SelectedDate = ViewModel.PeriodFrom;
        PeriodToPicker.SelectedDate = ViewModel.PeriodTo;
        UpdatePeriodCustomApplyState();

        _isPeriodCustomVisible = true;
        PeriodCustomOverlay.Visibility = Visibility.Visible;
        PeriodFromPicker.Focus();
    }

    /// <summary>Ferme le sous-overlay et rend le focus à la liste de la palette, toujours
    /// ouverte dessous.</summary>
    private void ClosePeriodCustom()
    {
        if (!_isPeriodCustomVisible) return;
        _isPeriodCustomVisible = false;
        PeriodCustomOverlay.Visibility = Visibility.Collapsed;
        FiltersPaletteList.Focus();
    }

    /// <summary>Plage invalide = bouton grisé : c'est le seul retour d'erreur du
    /// sous-overlay (pas de message).</summary>
    private void UpdatePeriodCustomApplyState() =>
        PeriodCustomApplyButton.IsEnabled =
            PeriodRange.IsValidCustomRange(PeriodFromPicker.SelectedDate, PeriodToPicker.SelectedDate);

    private void OnPeriodCustomDateChanged(object sender, SelectionChangedEventArgs e)
        => UpdatePeriodCustomApplyState();

    /// <summary>Applique la plage puis referme sous-overlay ET palette : appliquer une
    /// valeur referme la palette, comme partout ailleurs.</summary>
    private void OnPeriodCustomApplyClick(object sender, RoutedEventArgs e)
    {
        var from = PeriodFromPicker.SelectedDate;
        var to = PeriodToPicker.SelectedDate;
        if (!PeriodRange.IsValidCustomRange(from, to)) return;

        ViewModel.ApplyCustomPeriod(from!.Value, to!.Value);
        ClosePeriodCustom();
        CloseFiltersPalette();
    }

    private void OnPeriodCustomCancelClick(object sender, RoutedEventArgs e) => ClosePeriodCustom();

    /// <summary>Clavier du sous-overlay de période personnalisée. À la différence de
    /// HandleTransformConfirmKey, il ne peut PAS tout absorber : les deux DatePicker ont
    /// besoin des chiffres, des séparateurs, des flèches, de Retour arrière et de Suppr.
    /// Seuls Échap (retour à la palette) et Entrée (Appliquer) sont interceptés ; le reste
    /// des touches d'édition file vers le champ focalisé, et seuls les raccourcis à
    /// modificateur et les touches de fonction sont absorbés — sans quoi Ctrl+D, Suppr ou
    /// F1 piloteraient la fenêtre derrière deux overlays.</summary>
    private bool HandlePeriodCustomKey(KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return false;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && e.Key is Key.Enter or Key.Space)
            return false;

        switch (e.Key)
        {
            case Key.Escape:
                ClosePeriodCustom();
                e.Handled = true;
                return true;
            case Key.Enter:
                OnPeriodCustomApplyClick(this, new RoutedEventArgs());
                e.Handled = true;
                return true;
        }

        // Touches d'édition du champ de date : laisser filer au DatePicker focalisé.
        if (Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift
            && e.Key is Key.Left or Key.Right or Key.Up or Key.Down
                or Key.Home or Key.End or Key.Back or Key.Delete)
        {
            return false;
        }

        if (ProducesTextInput(e)) return false;

        e.Handled = true;
        return true;
    }

    /// <summary>Consomme l'appui sur une chip pour qu'il n'atteigne pas OnDragMove, sur la
    /// grille racine : DragMove() entre dans une boucle modale de déplacement de fenêtre qui
    /// avale le MouseLeftButtonUp suivant, et OnChipClick ne serait jamais appelé. Les autres
    /// surfaces cliquables de la fenêtre sont des Button ou des ListBoxItem, qui traitent
    /// l'appui eux-mêmes ; la chip est la seule à devoir le faire à la main.
    /// En phase de bouclage (pas Preview) : la croix, enfant du Border, traite déjà son propre
    /// appui, donc ce handler ne s'exécute pas quand c'est elle qu'on vise.</summary>
    private void OnChipPress(object sender, MouseButtonEventArgs e) => e.Handled = true;

    /// <summary>Corps d'une chip : rouvre la palette au niveau valeurs de sa dimension.</summary>
    private void OnChipClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ActiveFilterChip chip })
        {
            OpenFiltersPalette(chip.Kind);
        }
    }

    /// <summary>Croix d'une chip : retire le filtre. e.Handled est obligatoire —
    /// sans lui, le MouseLeftButtonUp du Border parent rouvrirait la palette sur la
    /// dimension qu'on vient justement de retirer.</summary>
    private void OnChipRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ActiveFilterChip chip })
        {
            ViewModel.FiltersPalette.ClearFilter(chip.Kind);
        }
        e.Handled = true;
    }

    /// <summary>Libellé de l'affichage permanent du tri : ouvre la palette sur la
    /// dimension Tri. La flèche voisine passe par OnSortDirectionToggleClick.</summary>
    private void OnSortFieldClick(object sender, RoutedEventArgs e) =>
        OpenFiltersPalette(FiltersPaletteDimensionKind.Sort);

    private void TogglePinSelection()
    {
        // Sélection effective : les items sélectionnés, ou à défaut l'entrée courante.
        var selected = ViewModel.EffectiveSelection;
        if (selected.Count == 0) return;

        // Le ViewModel bascule l'état et repositionne les entrées sans recharger la liste
        // ni réinitialiser la sélection.
        ViewModel.TogglePinCommand.Execute(selected);
    }
}
