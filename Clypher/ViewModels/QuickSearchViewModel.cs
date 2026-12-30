using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class QuickSearchViewModel : BaseViewModel
{
    private const int PageSize = 10;

    private readonly IClipboardService _service;
    private readonly IConfirmationDialogService _confirmationDialogService;
    private readonly IClipGroupRepository? _groupRepository;
    private readonly AppSettingsService _settingsService;
    private readonly INotificationService _notificationService;
    // Filtre « afficher tout » : entrée sentinelle de l'UI, pas un groupe en base.
    private static readonly ClipGroup AllGroupsFilter = new() { Id = 0, Name = Strings.QuickSearch_GroupFilter_All };

    /// <summary>Sentinelle UI : aucun filtre par application.</summary>
    public static readonly string AllAppsFilter = Strings.QuickSearch_AppFilter_All;

    private string _searchQuery = string.Empty;
    private ClipboardEntry? _selectedEntry;
    private int _selectedIndex = -1;
    private ClipGroup? _selectedGroup = AllGroupsFilter;
    private bool _suppressGroupSearch; // vrai pendant RefreshAvailableGroups : évite un rechargement parasite
    private string _selectedApp = AllAppsFilter;
    private bool _suppressAppSearch; // même rôle que _suppressGroupSearch
    private bool _isFuzzyResult;
    private bool _isTagSearchResult;
    private bool _isRegexInvalid;
    private int? _sharedGroupId; // Groupe partagé par tous les éléments sélectionnés (null si aucun ou plusieurs)

    // Ids du dernier lot supprimé en douceur, pour Ctrl+Z. Un seul niveau : le lot
    // suivant écrase le précédent, et l'annulation vide la mémoire.
    private IReadOnlyList<int> _lastSoftDeletedIds = Array.Empty<int>();

    private TrashContents _trash;

    // Critères de tri/filtre
    private EntrySortField _sortField = EntrySortField.Date;
    private SortDirection _sortDirection = SortDirection.Desc;
    private ContentType? _contentTypeFilter = null;
    private EntryDeletionFilter _deletionFilter = EntryDeletionFilter.Active;
    private EntryPeriodFilter _periodFilter = EntryPeriodFilter.All;
    private DateTime? _periodFrom;
    private DateTime? _periodTo;
    private bool _isCompactDisplay;
    private bool _isImageHoverPreviewEnabled;
    private string? _workspaceBannerName;
    private string? _workspaceBannerColor;

    public ObservableCollection<ClipboardEntry> Results { get; } = new();

    /// <summary>Modèle de la palette de filtres (Ctrl+Shift+L) : lit et écrit les
    /// propriétés de filtre ci-dessous — aucun état parallèle, la barre de filtres
    /// et la palette restent synchronisées.</summary>
    public FiltersPaletteViewModel FiltersPalette { get; }

    private IReadOnlyList<ClipboardEntry> _selectedEntries = Array.Empty<ClipboardEntry>();

    /// <summary>
    /// Éléments réellement sélectionnés dans la liste. Poussée par le code-behind à chaque
    /// changement de sélection (SelectionChanged) — ne jamais la renseigner ailleurs.
    /// </summary>
    public IReadOnlyList<ClipboardEntry> SelectedEntries => _selectedEntries;

    /// <summary>
    /// Sélection sur laquelle agissent toutes les commandes : les éléments sélectionnés,
    /// ou à défaut l'entrée courante seule (la ListBox peut avoir zéro item sélectionné
    /// alors qu'une entrée reste « courante », typiquement après une suppression).
    /// </summary>
    public IReadOnlyList<ClipboardEntry> EffectiveSelection
    {
        get
        {
            if (_selectedEntries.Count > 0) return _selectedEntries;
            return _selectedEntry is { } entry ? new[] { entry } : Array.Empty<ClipboardEntry>();
        }
    }

    /// <summary>Vrais groupes uniquement (menu « Assigner à un groupe »).</summary>
    public ObservableCollection<ClipGroup> AvailableGroups { get; } = new();

    /// <summary>Sentinelle « Tous » + vrais groupes (sélecteur de filtre).</summary>
    public ObservableCollection<ClipGroup> FilterGroups { get; } = new();

    /// <summary>Applications disponibles pour le filtre. La sentinelle « Toutes » est présente
    /// dès la construction et n'est JAMAIS retirée (cf. RefreshAvailableAppsAsync).</summary>
    public ObservableCollection<string> FilterApps { get; } = new() { AllAppsFilter };

    /// <summary>Suggestions de tags pour la recherche « /t » (autosuggestion sur le token en cours).</summary>
    public ObservableCollection<string> TagSuggestions { get; } = new();

    private bool _isTagSuggestionsOpen;
    public bool IsTagSuggestionsOpen
    {
        get => _isTagSuggestionsOpen;
        private set => SetProperty(ref _isTagSuggestionsOpen, value);
    }

    private int _selectedSuggestionIndex = -1;
    public int SelectedSuggestionIndex
    {
        get => _selectedSuggestionIndex;
        set => SetProperty(ref _selectedSuggestionIndex, value);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                if (IsTagSuggestionsOpen)
                {
                    FireAndForget(UpdateTagSuggestionsAsync);
                }
                FireAndForget(SearchAsync);
            }
        }
    }

    public ClipboardEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                // La sélection effective change avec l'entrée courante (repli quand la
                // sélection ListBox est vide), sans que SelectedEntries ne bouge.
                OnPropertyChanged(nameof(EffectiveSelection));
                OnPropertyChanged(nameof(CanRestoreSelection));
                (EditCommand as RelayCommand<ClipboardEntry>)?.RaiseCanExecuteChanged();
                (PreviewImageCommand as RelayCommand<ClipboardEntry>)?.RaiseCanExecuteChanged();
            }
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (SetProperty(ref _selectedIndex, value))
            {
                SelectedEntry = value >= 0 && value < Results.Count ? Results[value] : null;
            }
        }
    }

    /// <summary>
    /// Pousse la sélection réelle de la liste (appelée par le code-behind à chaque
    /// changement de sélection) et recalcule l'état des groupes. Idempotente : une
    /// sélection identique à la précédente ne notifie rien.
    /// </summary>
    public void SetSelection(IReadOnlyList<ClipboardEntry> selectedItems)
    {
        // Idempotence : appelée à chaque flèche Haut/Bas, mêmes références dans le même
        // ordre → ne rien refaire, ne pas inonder le binding.
        if (IsSameSelection(selectedItems)) return;

        _selectedEntries = selectedItems;

        if (selectedItems.Count == 0)
        {
            _sharedGroupId = null;
            AnySelectedHasGroup = false;
            AreGroupItemsEnabled = false;
        }
        else if (selectedItems.Count == 1)
        {
            _sharedGroupId = selectedItems[0].GroupId;
            AnySelectedHasGroup = _sharedGroupId.HasValue;
            AreGroupItemsEnabled = true; // Toujours activé pour une seule sélection
        }
        else
        {
            // Vérifier si tous les éléments sélectionnés partagent le même groupe
            var firstGroupId = selectedItems[0].GroupId;
            var allSame = selectedItems.All(e => e.GroupId == firstGroupId);
            _sharedGroupId = allSame ? firstGroupId : (int?)null;
            AnySelectedHasGroup = selectedItems.Any(e => e.GroupId.HasValue);
            // Activé si tous partagent le même groupe OU si tous n'ont pas de groupe
            AreGroupItemsEnabled = allSame;
        }

        // Mettre à jour la coche sur chaque groupe
        foreach (var group in AvailableGroups)
        {
            group.IsChecked = (group.Id == _sharedGroupId);
        }

        OnPropertyChanged(nameof(SelectedEntries));
        OnPropertyChanged(nameof(EffectiveSelection));
        OnPropertyChanged(nameof(AllSelectedShareSameGroup));
        OnPropertyChanged(nameof(AnySelectedHasGroup));
        OnPropertyChanged(nameof(AreGroupItemsEnabled));
        OnPropertyChanged(nameof(CanRestoreSelection));
        (EditCommand as RelayCommand<ClipboardEntry>)?.RaiseCanExecuteChanged();
        (PreviewImageCommand as RelayCommand<ClipboardEntry>)?.RaiseCanExecuteChanged();
    }

    /// <summary>Vrai si la sélection est identique à la sélection courante (même count, mêmes références dans le même ordre).</summary>
    private bool IsSameSelection(IReadOnlyList<ClipboardEntry> selection)
    {
        if (selection.Count != _selectedEntries.Count) return false;
        for (var i = 0; i < selection.Count; i++)
        {
            if (!ReferenceEquals(selection[i], _selectedEntries[i])) return false;
        }
        return true;
    }

    public ClipGroup? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            // Pendant RefreshAvailableGroups, FilterGroups.Clear() fait écrire null par le
            // binding TwoWay de la ComboBox : ne pas relancer de recherche (rechargerait la
            // liste et remettrait la sélection en tête — visible après une suppression multiple,
            // dont le dialogue de confirmation réactive la fenêtre → RefreshAvailableGroups).
            if (SetProperty(ref _selectedGroup, value) && !_suppressGroupSearch)
            {
                FireAndForget(SearchAsync);
            }
        }
    }

    /// <summary>Filtre par application source. Non persisté : repart sur « Toutes » à chaque démarrage.</summary>
    public string SelectedApp
    {
        get => _selectedApp;
        set
        {
            // Même piège que SelectedGroup : FilterApps.Clear() fait écrire null par le
            // binding TwoWay de la ComboBox. Sans _suppressAppSearch, chaque rafraîchissement
            // relance une recherche parasite qui remet la sélection en tête de liste.
            if (SetProperty(ref _selectedApp, value ?? AllAppsFilter) && !_suppressAppSearch)
            {
                FireAndForget(SearchAsync);
            }
        }
    }

    /// <summary>Affichage compact des entrées (masque la 2e ligne application/heure). Lu
    /// à la construction puis rejoué à chaque affichage par <see cref="PrepareForShowAsync"/>
    /// (la fenêtre est réutilisée toute la session, cf. App.OnHotkeyPressed).</summary>
    public bool IsCompactDisplay => _isCompactDisplay;

    /// <summary>Aperçu de l'image au survol d'une entrée de type image. Lu à la
    /// construction puis rejoué à chaque affichage par <see cref="PrepareForShowAsync"/>
    /// (la fenêtre est réutilisée toute la session, cf. App.OnHotkeyPressed).</summary>
    public bool IsImageHoverPreviewEnabled => _isImageHoverPreviewEnabled;

    public bool IsFuzzyResult
    {
        get => _isFuzzyResult;
        private set => SetProperty(ref _isFuzzyResult, value);
    }

    /// <summary>Vrai quand la liste affichée résulte d'une recherche par tags (« /t … ») :
    /// la 2e ligne de chaque entrée montre alors les tags au lieu de app/heure.</summary>
    public bool IsTagSearchResult
    {
        get => _isTagSearchResult;
        private set => SetProperty(ref _isTagSearchResult, value);
    }

    /// <summary>True when the "/r" pattern being typed is invalid or unsupported: the list
    /// stays empty and the status line says so.</summary>
    public bool IsRegexInvalid
    {
        get => _isRegexInvalid;
        private set => SetProperty(ref _isRegexInvalid, value);
    }

    public string FuzzyStatusText
    {
        get
        {
            if (!IsFuzzyResult) return string.Empty;
            var format = Results.Count > 1 ? Strings.QuickSearch_Status_FuzzyMany : Strings.QuickSearch_Status_FuzzyOne;
            return string.Format(AppCulture.Formatting, format, Results.Count);
        }
    }

    /// <summary>Vrai si les éléments sélectionnés partagent tous le même groupe.</summary>
    public bool AllSelectedShareSameGroup => _sharedGroupId.HasValue;

    /// <summary>Le groupe partagé par tous les éléments sélectionnés (null si aucun ou plusieurs).</summary>
    public int? SharedGroupId => _sharedGroupId;

    /// <summary>Vrai si au moins un élément sélectionné a un groupe (pour "Supprimer du groupe").</summary>
    public bool AnySelectedHasGroup { get; private set; }

    /// <summary>Vrai si les items de groupes sont activés (faux si multi-sélection avec groupes différents).</summary>
    public bool AreGroupItemsEnabled { get; private set; }

    /// <summary>Vrai si des groupes existent (pour l'affichage du menu).</summary>
    public bool HasGroups => AvailableGroups.Count > 0;

    /// <summary>Champ de tri actuel.</summary>
    public EntrySortField SortField
    {
        get => _sortField;
        set
        {
            if (SetProperty(ref _sortField, value))
            {
                SaveFilterSettings();
                OnPropertyChanged(nameof(SortFieldDisplay));
                FireAndForget(RefreshAsync);
            }
        }
    }

    /// <summary>Direction du tri (Asc/Desc).</summary>
    public SortDirection SortDirection
    {
        get => _sortDirection;
        set
        {
            if (SetProperty(ref _sortDirection, value))
            {
                SaveFilterSettings();
                FireAndForget(RefreshAsync);
            }
        }
    }

    /// <summary>Libellé du champ de tri courant, pour l'affichage permanent à droite
    /// de la recherche. Le sens est rendu par un glyphe piloté en XAML.</summary>
    public string SortFieldDisplay => SortFieldLabel(_sortField);

    /// <summary>Filtre par type de contenu (null = tous).</summary>
    public ContentType? ContentTypeFilter
    {
        get => _contentTypeFilter;
        set
        {
            if (SetProperty(ref _contentTypeFilter, value))
            {
                SaveFilterSettings();
                FireAndForget(RefreshAsync);
            }
        }
    }

    /// <summary>Filtre Actifs / Supprimés / Tous. Non persisté : repart sur Active
    /// à chaque ouverture de QuickSearchWindow, pour éviter de rouvrir l'app sur la corbeille.</summary>
    public EntryDeletionFilter DeletionFilter
    {
        get => _deletionFilter;
        set
        {
            if (SetProperty(ref _deletionFilter, value))
            {
                FireAndForget(LoadEntriesAsync);
            }
        }
    }

    /// <summary>Filtre par période de capture. Non persisté : repart sur All à chaque
    /// ouverture de la fenêtre, comme DeletionFilter.</summary>
    public EntryPeriodFilter PeriodFilter
    {
        get => _periodFilter;
        set
        {
            if (SetProperty(ref _periodFilter, value))
            {
                FireAndForget(LoadEntriesAsync);
            }
        }
    }

    /// <summary>Borne basse de la période personnalisée (null hors de ce mode). Écrite
    /// par <see cref="ApplyCustomPeriod"/> seulement : le sous-overlay de saisie la lit
    /// pour se réamorcer.</summary>
    public DateTime? PeriodFrom => _periodFrom;

    /// <summary>Borne haute INCLUSE de la période personnalisée (null hors de ce mode).
    /// Écrite par <see cref="ApplyCustomPeriod"/> seulement.</summary>
    public DateTime? PeriodTo => _periodTo;

    /// <summary>Applique une période personnalisée : les deux bornes et le filtre en un
    /// seul rechargement. Les champs privés sont écrits directement, comme ResetFilters.</summary>
    public void ApplyCustomPeriod(DateTime from, DateTime to)
    {
        _periodFrom = from;
        _periodTo = to;
        _periodFilter = EntryPeriodFilter.Custom;
        OnPropertyChanged(nameof(PeriodFrom));
        OnPropertyChanged(nameof(PeriodTo));
        OnPropertyChanged(nameof(PeriodFilter));
        FireAndForget(LoadEntriesAsync);
    }

    /// <summary>Libellé de la période courante, dates comprises en mode personnalisé.
    /// C'est lui que lisent la palette et la chip.</summary>
    internal string CurrentPeriodLabel => _periodFilter == EntryPeriodFilter.Custom
        ? string.Format(AppCulture.Formatting, Strings.QuickSearch_Period_CustomRange,
            _periodFrom?.ToString("d", AppCulture.Formatting), _periodTo?.ToString("d", AppCulture.Formatting))
        : PeriodLabel(_periodFilter);

    /// <summary>Libellé traduit d'une période de capture. Interne : la palette de filtres
    /// l'emploie pour ses valeurs de la dimension Période.</summary>
    internal static string PeriodLabel(EntryPeriodFilter filter) => filter switch
    {
        EntryPeriodFilter.Today => Strings.QuickSearch_Period_Today,
        EntryPeriodFilter.Last7Days => Strings.QuickSearch_Period_Last7Days,
        _ => Strings.QuickSearch_Period_All,
    };

    /// <summary>Libellé traduit d'un champ de tri. Interne : la palette de filtres
    /// l'emploie pour ses valeurs de la dimension Tri.</summary>
    internal static string SortFieldLabel(EntrySortField field) => field switch
    {
        EntrySortField.Date => Strings.QuickSearch_Sort_Date,
        EntrySortField.Content => Strings.QuickSearch_Sort_Content,
        EntrySortField.SourceApp => Strings.QuickSearch_Sort_SourceApp,
        EntrySortField.ContentType => Strings.QuickSearch_Sort_ContentType,
        EntrySortField.PasteCount => Strings.QuickSearch_Sort_PasteCount,
        EntrySortField.LastPastedAt => Strings.QuickSearch_Sort_LastPastedAt,
        _ => field.ToString()
    };

    public event EventHandler<ClipboardEntry>? EntrySelected;
    public event EventHandler<ClipboardEntry>? OpenTagsRequested;
    public event EventHandler<ClipboardEntry>? EditRequested;
    public event EventHandler<ClipboardEntry>? PreviewImageRequested;
    public event EventHandler? CreateGroupRequested;

    public ICommand PinCommand { get; }
    public ICommand TogglePinCommand { get; }
    public ICommand AssignGroupCommand { get; }
    public ICommand OpenTagsCommand { get; }
    public ICommand DeleteEntryCommand { get; }
    public ICommand DeleteEntriesCommand { get; }
    public ICommand ForceDeleteEntriesCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand PreviewImageCommand { get; }
    public ICommand RemoveGroupCommand { get; }
    public ICommand CreateGroupCommand { get; }
    public ICommand ResetFiltersCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand UndoDeleteCommand { get; }
    public ICommand EmptyTrashCommand { get; }
    public ICommand MoveToWorkspaceCommand { get; }

    public QuickSearchViewModel(
        IClipboardService service,
        IConfirmationDialogService confirmationDialogService,
        IClipGroupRepository? groupRepository,
        AppSettingsService settingsService,
        INotificationService notificationService)
    {
        _service = service;
        _confirmationDialogService = confirmationDialogService;
        _groupRepository = groupRepository;
        _settingsService = settingsService;
        _notificationService = notificationService;

        // Charger les settings de filtre/tri
        LoadFilterSettings();

        PinCommand = new AsyncRelayCommand(PinSelectedAsync);
        TogglePinCommand = new AsyncRelayCommand<IReadOnlyList<ClipboardEntry>>(TogglePinEntriesAsync);
        AssignGroupCommand = new AsyncRelayCommand<int?>(AssignGroupAsync);
        OpenTagsCommand = new RelayCommand(OpenTags);
        DeleteEntryCommand = new AsyncRelayCommand(DeleteSelectedAsync);
        DeleteEntriesCommand = new AsyncRelayCommand<IReadOnlyList<ClipboardEntry>>(
            e => DeleteEntriesAsync(e, skipConfirmation: false));
        ForceDeleteEntriesCommand = new AsyncRelayCommand<IReadOnlyList<ClipboardEntry>>(
            e => DeleteEntriesAsync(e, skipConfirmation: true));
        EditCommand = new RelayCommand<ClipboardEntry>(RequestEdit, CanEdit);
        PreviewImageCommand = new RelayCommand<ClipboardEntry>(RequestPreviewImage, CanPreviewImage);
        RemoveGroupCommand = new AsyncRelayCommand(RemoveGroupAsync);
        CreateGroupCommand = new RelayCommand(RequestCreateGroup);
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        RestoreCommand = new AsyncRelayCommand<IReadOnlyList<ClipboardEntry>>(RestoreEntriesAsync);
        UndoDeleteCommand = new AsyncRelayCommand(UndoLastDeleteAsync);
        EmptyTrashCommand = new AsyncRelayCommand(EmptyTrashAsync);
        MoveToWorkspaceCommand = new AsyncRelayCommand<int>(MoveEntriesToWorkspaceAsync);

        // En fin de constructeur : la palette s'abonne aux changements des
        // propriétés de filtre et lit les collections ci-dessus.
        FiltersPalette = new FiltersPaletteViewModel(this);
    }

    private void LoadFilterSettings()
    {
        var settings = _settingsService.Current;
        _sortField = Enum.TryParse<EntrySortField>(settings.SortField, ignoreCase: true, out var sortField)
            ? sortField
            : EntrySortField.Date;
        _sortDirection = Enum.TryParse<SortDirection>(settings.SortDirection, ignoreCase: true, out var sortDir)
            ? sortDir
            : SortDirection.Desc;
        _contentTypeFilter = Enum.TryParse<ContentType>(settings.ContentTypeFilter, ignoreCase: true, out var contentType)
            ? contentType
            : null;
        _isCompactDisplay = settings.CompactEntryDisplay;
        _isImageHoverPreviewEnabled = settings.ImageHoverPreview;
    }

    /// <summary>Relit l'affichage compact et l'aperçu des images depuis les réglages,
    /// sans attendre le prochain affichage (bascule depuis la palette de commandes).</summary>
    public void RefreshDisplaySettings()
    {
        var settings = _settingsService.Current;
        _isCompactDisplay = settings.CompactEntryDisplay;
        _isImageHoverPreviewEnabled = settings.ImageHoverPreview;
        OnPropertyChanged(nameof(IsCompactDisplay));
        OnPropertyChanged(nameof(IsImageHoverPreviewEnabled));
    }

    /// <summary>Relance la recherche par tags affichée, après un changement du mode ET/OU
    /// depuis la palette de commandes ; sans effet sur une recherche ordinaire.</summary>
    public void ReapplyTagSearch()
    {
        if (IsTagSearchResult) FireAndForget(SearchAsync);
    }

    /// <summary>Remet groupe/type/tri à leurs valeurs par défaut, sans toucher à la recherche
    /// en cours. Modifie les champs privés directement (un seul rechargement de liste à la fin)
    /// plutôt que d'enchaîner les setters publics, qui rechargeraient chacun séparément.</summary>
    private void ResetFilters()
    {
        _selectedGroup = AllGroupsFilter;
        _selectedApp = AllAppsFilter;
        _contentTypeFilter = null;
        _sortField = EntrySortField.Date;
        _sortDirection = SortDirection.Desc;
        _deletionFilter = EntryDeletionFilter.Active;
        _periodFilter = EntryPeriodFilter.All;
        _periodFrom = null;
        _periodTo = null;
        SaveFilterSettings();
        OnPropertyChanged(nameof(SelectedGroup));
        OnPropertyChanged(nameof(SelectedApp));
        OnPropertyChanged(nameof(ContentTypeFilter));
        OnPropertyChanged(nameof(SortField));
        OnPropertyChanged(nameof(SortFieldDisplay));
        OnPropertyChanged(nameof(SortDirection));
        OnPropertyChanged(nameof(DeletionFilter));
        OnPropertyChanged(nameof(PeriodFilter));
        OnPropertyChanged(nameof(PeriodFrom));
        OnPropertyChanged(nameof(PeriodTo));
        FireAndForget(SearchAsync);
    }

    private void SaveFilterSettings()
    {
        var settings = _settingsService.Current;
        settings.SortField = _sortField.ToString();
        settings.SortDirection = _sortDirection.ToString();
        settings.ContentTypeFilter = _contentTypeFilter?.ToString();
        _settingsService.Save();
    }

    public void SelectNext() => SelectedIndex = Math.Min(SelectedIndex + 1, Results.Count - 1);

    public void SelectPrevious() => SelectedIndex = Math.Max(SelectedIndex - 1, 0);

    public void SelectPageDown() => SelectedIndex = Math.Min(SelectedIndex + PageSize, Results.Count - 1);

    public void SelectPageUp() => SelectedIndex = Math.Max(SelectedIndex - PageSize, 0);

    /// <summary>Remet le ViewModel en état de première ouverture puis recharge la
    /// liste récente : recherche vide, filtres non persistés remis à leurs
    /// sentinelles, filtres persistés relus de settings.json (ils ont pu changer
    /// via la fenêtre Paramètres pendant que celle-ci était masquée). Appelée par
    /// QuickSearchWindow.PrepareForShow à chaque affichage — la fenêtre est
    /// réutilisée toute la session, sans cette remise à zéro la réouverture
    /// hériterait de l'état de la fermeture précédente.</summary>
    public async Task PrepareForShowAsync()
    {
        // Recherche vidée sans passer par le setter : le rechargement passe par
        // LoadRecentAsync ci-dessous, un SearchAsync intermédiaire ne ferait que
        // doubler la requête.
        _searchQuery = string.Empty;
        OnPropertyChanged(nameof(SearchQuery));

        // Filtres non persistés : repartent sur les sentinelles d'une première
        // ouverture, comme un ViewModel neuf.
        _selectedGroup = AllGroupsFilter;
        OnPropertyChanged(nameof(SelectedGroup));
        _selectedApp = AllAppsFilter;
        OnPropertyChanged(nameof(SelectedApp));
        _deletionFilter = EntryDeletionFilter.Active;
        OnPropertyChanged(nameof(DeletionFilter));
        _periodFilter = EntryPeriodFilter.All;
        _periodFrom = null;
        _periodTo = null;
        OnPropertyChanged(nameof(PeriodFilter));
        OnPropertyChanged(nameof(PeriodFrom));
        OnPropertyChanged(nameof(PeriodTo));

        CloseTagSuggestions();
        _lastSoftDeletedIds = Array.Empty<int>();

        // LoadFilterSettings écrit les champs privés : notifier chaque propriété
        // pour rafraîchir l'UI de la fenêtre réutilisée.
        LoadFilterSettings();
        OnPropertyChanged(nameof(SortField));
        OnPropertyChanged(nameof(SortFieldDisplay));
        OnPropertyChanged(nameof(SortDirection));
        OnPropertyChanged(nameof(ContentTypeFilter));
        OnPropertyChanged(nameof(IsCompactDisplay));
        OnPropertyChanged(nameof(IsImageHoverPreviewEnabled));

        await LoadRecentAsync();
    }

    /// <summary>Recharge la liste et les applications après un changement de workspace
    /// actif, en gardant la requête et les filtres (les groupes sont partagés). Vide la
    /// mémoire de Ctrl+Z : annuler ne doit rien restaurer dans un autre workspace.</summary>
    public async Task ReloadForWorkspaceAsync()
    {
        _lastSoftDeletedIds = Array.Empty<int>();
        await RefreshAvailableAppsAsync();
        await RefreshAsync();
        RefreshMoveTargetWorkspaces();
    }

    public void ReloadForWorkspace() => FireAndForget(ReloadForWorkspaceAsync);

    /// <summary>Nom affiché dans le bandeau du workspace actif ; null sur le défaut (pas de bandeau).</summary>
    public string? WorkspaceBannerName
    {
        get => _workspaceBannerName;
        private set => SetProperty(ref _workspaceBannerName, value);
    }

    /// <summary>Couleur #RRGGBB du bandeau du workspace actif ; null sur le défaut.</summary>
    public string? WorkspaceBannerColor
    {
        get => _workspaceBannerColor;
        private set => SetProperty(ref _workspaceBannerColor, value);
    }

    /// <summary>Affecte l'indicateur du workspace actif au bandeau de la fenêtre de recherche.</summary>
    public void SetWorkspaceIndicator(WorkspaceIndicator indicator)
    {
        WorkspaceBannerName = indicator.BannerName;
        WorkspaceBannerColor = indicator.BannerColor;
    }

    private IReadOnlyList<Workspace> _availableWorkspaces = Array.Empty<Workspace>();

    /// <summary>Workspaces actifs poussés par App avec l'indicateur, le défaut en tête ;
    /// jamais lus en base ici.</summary>
    public IReadOnlyList<Workspace> AvailableWorkspaces
    {
        get => _availableWorkspaces;
        private set
        {
            if (SetProperty(ref _availableWorkspaces, value))
            {
                OnPropertyChanged(nameof(HasSeveralWorkspaces));
                RefreshMoveTargetWorkspaces();
            }
        }
    }

    /// <summary>Vrai dès qu'un workspace existe en plus du défaut : la palette et
    /// Ctrl+W ont alors un objet.</summary>
    public bool HasSeveralWorkspaces => AvailableWorkspaces.Count > 1;

    /// <summary>Vrai si vider la corbeille supprimerait quelque chose, d'après le dernier
    /// compte : relu à chaque ouverture de la fenêtre et après chaque suppression,
    /// restauration ou annulation.</summary>
    public bool HasTrash => !_trash.IsEmpty;

    /// <summary>Une cible du « Déplacer vers le workspace ».</summary>
    public sealed record WorkspaceTarget(int Id, string DisplayName);

    private IReadOnlyList<WorkspaceTarget> _moveTargetWorkspaces = Array.Empty<WorkspaceTarget>();

    /// <summary>Cibles du déplacement : les workspaces actifs sauf l'actif, le défaut
    /// en tête. Le libellé du défaut vient des ressources, les autres noms sont des
    /// données.</summary>
    public IReadOnlyList<WorkspaceTarget> MoveTargetWorkspaces
    {
        get => _moveTargetWorkspaces;
        private set => SetProperty(ref _moveTargetWorkspaces, value);
    }

    private void RefreshMoveTargetWorkspaces() => MoveTargetWorkspaces = _availableWorkspaces
        .Where(ws => ws.Id != _settingsService.Current.ActiveWorkspaceId)
        .Select(ws => new WorkspaceTarget(ws.Id, WorkspaceService.DisplayName(ws, Strings.Culture)))
        .ToList();

    /// <summary>Reçoit d'App la liste des workspaces actifs (même cache que l'indicateur).</summary>
    public void SetAvailableWorkspaces(IReadOnlyList<Workspace> workspaces) => AvailableWorkspaces = workspaces;

    public async Task LoadRecentAsync()
    {
        await RefreshAvailableGroupsAsync();
        await RefreshAvailableAppsAsync();
        await PopulateResultsAsync(string.Empty, SearchMode.Exact);
        await RefreshTrashAsync();
    }

    public async Task RefreshAvailableGroupsAsync()
    {
        if (_groupRepository is null) return;

        var previousId = SelectedGroup?.Id ?? 0;

        var groups = await _groupRepository.GetAllAsync();
        _suppressGroupSearch = true;
        try
        {
            AvailableGroups.Clear();
            FilterGroups.Clear();
            FilterGroups.Add(AllGroupsFilter);
            foreach (var group in groups)
            {
                AvailableGroups.Add(group);
                FilterGroups.Add(group);
            }

            // Restaurer la sélection de filtre par id (sans relancer de recherche) :
            // retomber sur « Tous » si le groupe a disparu.
            _selectedGroup = FilterGroups.FirstOrDefault(g => g.Id == previousId) ?? AllGroupsFilter;
            OnPropertyChanged(nameof(SelectedGroup));
        }
        finally
        {
            _suppressGroupSearch = false;
        }
    }

    public void RefreshAvailableGroups() => FireAndForget(RefreshAvailableGroupsAsync);

    public async Task RefreshAvailableAppsAsync()
    {
        var previous = _selectedApp;
        var apps = await _service.GetSourceAppsAsync(_settingsService.Current.ActiveWorkspaceId);

        _suppressAppSearch = true;
        try
        {
            // La sentinelle « Toutes » (index 0) n'est jamais retirée : la ComboBox ne se retrouve
            // donc jamais avec une collection où SelectedApp est introuvable, et ne réécrit jamais
            // null dans la source. Un Clear() lèverait un CollectionChanged.Reset qui invalide la
            // sélection du Selector — c'est exactement le bug corrigé ici.
            while (FilterApps.Count > 1)
            {
                FilterApps.RemoveAt(FilterApps.Count - 1);
            }
            foreach (var app in apps)
            {
                FilterApps.Add(app);
            }

            // Restaurer la sélection si l'app existe toujours, sinon retomber sur « Toutes ».
            _selectedApp = FilterApps.Contains(previous) ? previous : AllAppsFilter;
            OnPropertyChanged(nameof(SelectedApp));
        }
        finally
        {
            _suppressAppSearch = false;
        }
    }

    public void RefreshAvailableApps() => FireAndForget(RefreshAvailableAppsAsync);

    private Task SearchAsync() => PopulateResultsAsync(SearchQuery, SearchMode.Auto);

    public Task RefreshAsync() => PopulateResultsAsync(SearchQuery, SearchMode.Auto);

    /// <summary>Recharge la liste avec la requête courante (changement de filtre de suppression).</summary>
    private Task LoadEntriesAsync() => PopulateResultsAsync(SearchQuery, SearchMode.Auto);

    private async Task PopulateResultsAsync(string query, SearchMode mode)
    {
        IsRegexInvalid = false;

        var groupId = SelectedGroup is { Id: > 0 } selected ? selected.Id : (int?)null;

        // Mode « /g <groupe> [texte] » : le groupe tapé remplace celui de la palette, le
        // reste est cherché comme une saisie ordinaire. Groupe introuvable → liste vide.
        if (TryParseGroupCommand(query, out var groupRest))
        {
            var (group, text) = GroupCommandParser.Parse(groupRest, RealGroups);
            if (group is null && text.Length > 0)
            {
                IsTagSearchResult = false;
                ReplaceResults([], isFuzzy: false);
                return;
            }
            if (group is not null) groupId = group.Id;
            query = text;
        }

        // captured_at est écrit en heure locale : les bornes se calculent sur DateTime.Today,
        // jamais en UTC (le décalage ne se verrait qu'aux entrées de fin de journée).
        var (capturedFrom, capturedToExclusive) = PeriodRange.Resolve(_periodFilter, DateTime.Today, _periodFrom, _periodTo);

        // Construire l'EntryCriteria avec tous les filtres/tris
        var criteria = new EntryCriteria
        {
            GroupId = groupId,
            WorkspaceId = _settingsService.Current.ActiveWorkspaceId,
            ContentType = _contentTypeFilter,
            SourceApp = _selectedApp == AllAppsFilter ? null : _selectedApp,
            CapturedFrom = capturedFrom,
            CapturedToExclusive = capturedToExclusive,
            DeletionFilter = _deletionFilter,
            SortField = _sortField,
            SortDirection = _sortDirection
        };

        // Mode « /r <motif> » : recherche par expression régulière, exclusive des autres modes.
        if (TryParseRegexCommand(query, out var pattern))
        {
            IsTagSearchResult = false;
            if (string.IsNullOrWhiteSpace(pattern))
            {
                ReplaceResults(await _service.GetByCriteriaAsync(criteria), isFuzzy: false);
                return;
            }
            if (!SearchRegex.IsValid(pattern))
            {
                IsRegexInvalid = true;
                ReplaceResults([], isFuzzy: false);
                return;
            }
            ReplaceResults(await _service.GetByCriteriaAsync(criteria with { RegexPattern = pattern }), isFuzzy: false);
            return;
        }

        // Mode « /t <tag> [tag2...] » : recherche par tags, exclusive du full-text.
        if (TryParseTagCommand(query, out var rest))
        {
            var tagCriteria = criteria with
            {
                TagNames = await ResolveTagFilterAsync(rest),
                TagMatchMode = ParseTagMatchMode()
            };
            IsTagSearchResult = true;
            ReplaceResults(await _service.GetByCriteriaAsync(tagCriteria), isFuzzy: false);
            return;
        }

        IsTagSearchResult = false;
        // SmartSearchAsync fusionnera criteria avec query
        var resultSet = await _service.SmartSearchAsync(query, mode, groupId: groupId, criteria: criteria);
        ReplaceResults(resultSet.Entries, resultSet.IsFuzzyResult);
    }

    private void ReplaceResults(IEnumerable<ClipboardEntry> entries, bool isFuzzy)
    {
        Results.Clear();
        foreach (var entry in entries)
        {
            Results.Add(entry);
        }
        IsFuzzyResult = isFuzzy;
        OnPropertyChanged(nameof(FuzzyStatusText));

        // Force re-evaluation of SelectedEntry even if the index value is unchanged but Results was replaced.
        _selectedIndex = -1;
        SelectedIndex = Results.Count > 0 ? 0 : -1;
    }

    // --- Recherche par tags (« /t ») + autosuggestion ---

    /// <summary>Préfixe qui fait d'une saisie de recherche une recherche par tags.</summary>
    public const string TagCommandPrefix = "/t ";

    private static bool TryParseTagCommand(string query, out string rest)
    {
        if (query.StartsWith(TagCommandPrefix, StringComparison.OrdinalIgnoreCase))
        {
            rest = query[TagCommandPrefix.Length..];
            return true;
        }
        rest = string.Empty;
        return false;
    }

    /// <summary>Préfixe qui fait d'une saisie de recherche une recherche dans un groupe.</summary>
    public const string GroupCommandPrefix = "/g ";

    private static bool TryParseGroupCommand(string query, out string rest)
    {
        if (query.StartsWith(GroupCommandPrefix, StringComparison.OrdinalIgnoreCase))
        {
            rest = query[GroupCommandPrefix.Length..];
            return true;
        }
        rest = string.Empty;
        return false;
    }

    /// <summary>Préfixe qui fait d'une saisie de recherche une recherche par expression régulière.</summary>
    public const string RegexCommandPrefix = "/r ";

    private static bool TryParseRegexCommand(string query, out string pattern)
    {
        if (query.StartsWith(RegexCommandPrefix, StringComparison.OrdinalIgnoreCase))
        {
            pattern = query[RegexCommandPrefix.Length..];
            return true;
        }
        pattern = string.Empty;
        return false;
    }

    /// <summary>Groupes de <see cref="FilterGroups"/> sans la sentinelle « Tous » (Id 0).</summary>
    private IEnumerable<ClipGroup> RealGroups => FilterGroups.Where(g => g.Id > 0);

    private TagMatchMode ParseTagMatchMode() =>
        Enum.TryParse<TagMatchMode>(_settingsService.Current.TagSearchMode, ignoreCase: true, out var mode)
            ? mode
            : TagMatchMode.And;

    /// <summary>Tokens « complets » : tous si l'utilisateur a fini par un espace, sinon tous sauf le dernier (en cours de frappe).</summary>
    private static string[] GetCompleteTokens(string rest)
    {
        var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (rest.Length == 0 || rest.EndsWith(' ')) return parts;
        return parts.Length <= 1 ? [] : parts[..^1];
    }

    /// <summary>Token en cours de frappe (vide juste après un espace).</summary>
    private static string GetCurrentTypingToken(string rest)
    {
        if (rest.Length == 0 || rest.EndsWith(' ')) return string.Empty;
        var lastSpace = rest.LastIndexOf(' ');
        return lastSpace < 0 ? rest : rest[(lastSpace + 1)..];
    }

    private async Task<IReadOnlyList<string>> ResolveTagFilterAsync(string rest)
    {
        var resolved = new List<string>();
        foreach (var token in rest.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = await _service.ResolveTagNameAsync(token);
            if (name is not null) resolved.Add(name); // token non résolu → ignoré silencieusement
        }
        return resolved;
    }

    private async Task UpdateTagSuggestionsAsync()
    {
        if (TryParseGroupCommand(SearchQuery, out var groupRest))
        {
            ShowSuggestions(GroupCommandParser.Suggest(groupRest, RealGroups, 8));
            return;
        }

        if (!TryParseTagCommand(SearchQuery, out var rest))
        {
            CloseTagSuggestions();
            return;
        }

        var suggestions = (await _service.SuggestTagsAsync(GetCurrentTypingToken(rest), 8)).ToList();
        ShowSuggestions(suggestions);
    }

    /// <summary>Remplit la popup de suggestions (tags ou noms de groupes) : collection,
    /// index de sélection et ouverture.</summary>
    private void ShowSuggestions(IEnumerable<string> suggestions)
    {
        TagSuggestions.Clear();
        foreach (var suggestion in suggestions)
        {
            TagSuggestions.Add(suggestion);
        }
        SelectedSuggestionIndex = TagSuggestions.Count > 0 ? 0 : -1;
        IsTagSuggestionsOpen = TagSuggestions.Count > 0;
    }

    /// <summary>Déclenchée par Ctrl+Espace. No-op si on n'est pas en modes « /t » et « /g ».</summary>
    public void RequestTagSuggestions() => FireAndForget(UpdateTagSuggestionsAsync);

    public void MoveSuggestionSelection(int delta)
    {
        if (TagSuggestions.Count == 0) return;
        SelectedSuggestionIndex = Math.Clamp(SelectedSuggestionIndex + delta, 0, TagSuggestions.Count - 1);
    }

    public void CloseTagSuggestions()
    {
        TagSuggestions.Clear();
        IsTagSuggestionsOpen = false;
        SelectedSuggestionIndex = -1;
    }

    /// <summary>Remplace le token en cours par le tag choisi (+ espace pour enchaîner) et relance recherche/suggestions.</summary>
    public void AcceptSuggestion(string tagName)
    {
        // Mode « /g » : la suggestion est un nom de groupe, la saisie devient
        // « /g <nom> ». Fermer AVANT de réécrire SearchQuery (même piège que « /t »).
        if (TryParseGroupCommand(SearchQuery, out _))
        {
            CloseTagSuggestions();
            SearchQuery = GroupCommandPrefix + tagName + " ";
            return;
        }

        if (!TryParseTagCommand(SearchQuery, out var rest)) return;

        var completed = GetCompleteTokens(rest);
        var newRest = completed.Length > 0
            ? string.Join(' ', completed) + " " + tagName + " "
            : tagName + " ";
        // Fermer AVANT de réécrire SearchQuery : sinon le setter (IsTagSuggestionsOpen
        // encore true) relance UpdateTagSuggestionsAsync qui, une fois le vrai I/O SQLite
        // résolu, rouvrirait la popup après ce CloseTagSuggestions().
        CloseTagSuggestions();
        SearchQuery = TagCommandPrefix + newRest;
    }

    public void SelectEntry(ClipboardEntry entry) =>
        EntrySelected?.Invoke(this, entry);

    private Task PinSelectedAsync() =>
        SelectedEntry is { } entry ? TogglePinEntriesAsync(new[] { entry }) : Task.CompletedTask;

    /// <summary>
    /// Bascule l'épinglage d'un ensemble d'entrées et repositionne chacune selon l'ordre
    /// épinglé, sans recharger la liste ni réinitialiser la sélection. Si au moins une entrée
    /// n'est pas épinglée → tout épingler ; sinon (toutes épinglées) → tout désépingler.
    /// </summary>
#pragma warning disable CA1859 // Type d'interface voulu : dépendre du contrat, pas de l'implémentation
    private async Task TogglePinEntriesAsync(IReadOnlyList<ClipboardEntry>? entries)
#pragma warning restore CA1859
    {
        if (entries is null || entries.Count == 0) return;

        var pinned = entries.Any(e => !e.IsPinned);

        foreach (var entry in entries)
        {
            if (entry.IsPinned == pinned) continue;
            await _service.PinEntryAsync(entry.Id, pinned);
            entry.IsPinned = pinned;
            RepositionByPinOrder(entry);
        }
    }

    private void RepositionByPinOrder(ClipboardEntry entry)
    {
        var oldIndex = Results.IndexOf(entry);
        if (oldIndex < 0) return;

        var newIndex = Results.Count(e => !ReferenceEquals(e, entry) && CompareOrder(e, entry) < 0);

        if (newIndex != oldIndex)
        {
            Results.Move(oldIndex, newIndex);
        }
    }

    private static int CompareOrder(ClipboardEntry a, ClipboardEntry b)
    {
        var pinnedComparison = (b.IsPinned ? 1 : 0) - (a.IsPinned ? 1 : 0);
        return pinnedComparison != 0 ? pinnedComparison : b.CapturedAt.CompareTo(a.CapturedAt);
    }

    private async Task AssignGroupAsync(int? groupId)
    {
        // Sélection effective : éléments sélectionnés, sinon entrée courante seule.
        var entriesToUpdate = EffectiveSelection;

        foreach (var entry in entriesToUpdate)
        {
            await _service.AssignGroupAsync(entry.Id, groupId);
            entry.GroupId = groupId;
        }

        // Mettre à jour les coches après l'assignation
        foreach (var group in AvailableGroups)
        {
            group.IsChecked = (group.Id == groupId);
        }
    }

    private async Task RemoveGroupAsync()
    {
        var selectedEntries = EffectiveSelection;
        if (selectedEntries is null || selectedEntries.Count == 0) return;

        foreach (var entry in selectedEntries.Where(e => e.GroupId.HasValue))
        {
            await _service.AssignGroupAsync(entry.Id, null);
            entry.GroupId = null;
        }
    }

    /// <summary>Déplace la sélection effective vers le workspace donné (sans fusion
    /// ni dédup), puis recharge la liste : les entrées déplacées la quittent. Pas
    /// d'annulation Ctrl+Z.</summary>
    private async Task MoveEntriesToWorkspaceAsync(int workspaceId)
    {
        var ids = EffectiveSelection.Select(e => e.Id).ToList();
        if (ids.Count == 0) return;

        await _service.MoveToWorkspaceAsync(ids, workspaceId);
        await RefreshAsync();
    }

    private void OpenTags()
    {
        if (SelectedEntry is null) return;

        OpenTagsRequested?.Invoke(this, SelectedEntry);
    }

    /// <summary>
    /// Une entrée est protégée si elle appartient à un groupe marqué non supprimable.
    /// Les entrées protégées sont totalement immunisées : ni soft delete, ni hard delete,
    /// ni purge, ni trim ne les concernent tant que le groupe reste protégé.
    /// </summary>
    private bool IsEntryProtected(ClipboardEntry entry) =>
        entry.GroupId is int groupId
        && AvailableGroups.Any(g => g.Id == groupId && !g.IsDeletable);

    /// <summary>Vrai si la sélection effective ne contient que des entrées supprimées (menu « Restaurer »).</summary>
    public bool CanRestoreSelection =>
        EffectiveSelection.Count > 0 && EffectiveSelection.All(e => e.DeletedAt is not null);

    /// <summary>
    /// Demande confirmation pour le soft delete uniquement (multi-sélection ou entrée
    /// épinglée). Le hard delete d'une entrée déjà supprimée n'est jamais confirmé.
    /// </summary>
#pragma warning disable CA1859 // Type d'interface voulu : dépendre du contrat, pas de l'implémentation
    private bool ConfirmSoftDeletionIfNeeded(IReadOnlyList<ClipboardEntry> entries)
#pragma warning restore CA1859
    {
        var hasPinned = entries.Any(e => e.IsPinned);
        var requiresConfirmation = entries.Count > 1 || hasPinned;
        if (!requiresConfirmation) return true;

        var message = hasPinned
            ? Strings.QuickSearch_Confirm_DeletePinned
            : Strings.QuickSearch_Confirm_DeleteSelected;

        return _confirmationDialogService.Confirm(message, Strings.Common_Confirm_Title_Delete);
    }

    private Task DeleteSelectedAsync() =>
        SelectedEntry is { } entry
            ? DeleteEntriesAsync(new[] { entry }, skipConfirmation: false)
            : Task.CompletedTask;

    private async Task DeleteEntriesAsync(IReadOnlyList<ClipboardEntry>? entries, bool skipConfirmation)
    {
        if (entries is null || entries.Count == 0) return;

        // Les entrées de groupes protégés sont totalement immunisées : retirées sans
        // confirmation ni message.
        var actionable = entries.Where(e => !IsEntryProtected(e)).ToList();
        if (actionable.Count == 0) return;

        // Sur une entrée déjà supprimée, hard delete direct, sans confirmation.
        var alreadyDeleted = actionable.Where(e => e.DeletedAt is not null).ToList();
        var toSoftDelete = actionable.Where(e => e.DeletedAt is null).ToList();

        // Confirmation uniquement pour le soft delete de multi-sélection / épinglé.
        if (!skipConfirmation && toSoftDelete.Count > 0 && !ConfirmSoftDeletionIfNeeded(toSoftDelete)) return;

        var minIndex = actionable.Select(e => Results.IndexOf(e)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();

        foreach (var entry in alreadyDeleted)
        {
            await _service.HardDeleteEntryAsync(entry.Id);
            Results.Remove(entry);
        }
        foreach (var entry in toSoftDelete)
        {
            await _service.SoftDeleteEntryAsync(entry.Id);
            // Retirer de la vue seulement si le filtre courant les exclut ; sinon refléter l'état côté UI.
            if (_deletionFilter == EntryDeletionFilter.Active)
            {
                Results.Remove(entry);
            }
            else
            {
                entry.DeletedAt = DateTime.Now;
            }
        }

        // Mémoriser le lot pour Ctrl+Z — seulement s'il est non vide : une suppression
        // définitive pure (alreadyDeleted seul) ne doit pas effacer la mémoire d'un lot
        // encore annulable.
        if (toSoftDelete.Count > 0)
        {
            _lastSoftDeletedIds = toSoftDelete.Select(e => e.Id).ToList();
        }

        // Force re-evaluation of SelectedEntry even if the clamped index is numerically unchanged.
        _selectedIndex = -1;
        SelectedIndex = Results.Count == 0 ? -1 : Math.Min(Math.Max(minIndex, 0), Results.Count - 1);

        await RefreshTrashAsync();
    }

    private async Task RestoreEntriesAsync(IReadOnlyList<ClipboardEntry>? entries)
    {
        if (entries is null || entries.Count == 0) return;
        foreach (var entry in entries.Where(e => e.DeletedAt is not null))
        {
            await _service.RestoreEntryAsync(entry.Id);
            entry.DeletedAt = null;
            // En vue « Supprimés », une entrée restaurée n'y a plus sa place.
            if (_deletionFilter == EntryDeletionFilter.Deleted)
            {
                Results.Remove(entry);
            }
        }

        await RefreshTrashAsync();
    }

    /// <summary>
    /// Annule la dernière suppression douce (Ctrl+Z). Un seul niveau : la mémoire est vidée
    /// après usage, un second Ctrl+Z est sans effet. Les suppressions définitives ne sont
    /// jamais annulables.
    /// </summary>
    private async Task UndoLastDeleteAsync()
    {
        if (_lastSoftDeletedIds.Count == 0) return;

        var ids = _lastSoftDeletedIds;
        _lastSoftDeletedIds = Array.Empty<int>();
        foreach (var id in ids)
        {
            await _service.RestoreEntryAsync(id);
        }

        await RefreshAsync();
        await RefreshTrashAsync();
    }

    private async Task RefreshTrashAsync()
    {
        try
        {
            _trash = await _service.CountTrashAsync();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("trash", ex);
            _trash = default;
        }
    }

    // Recompte d'abord : le compte en cache peut être trop haut (purge automatique), et
    // la confirmation doit dire le vrai contenu. Mémoire de Ctrl+Z vidée : elle viserait
    // des entrées qui n'existent plus.
    private async Task EmptyTrashAsync()
    {
        await RefreshTrashAsync();
        if (_trash.IsEmpty) return;

        var message = string.Format(AppCulture.Formatting, Strings.Common_Confirm_EmptyTrash,
            TrashContents.Describe(_trash, Strings.Culture));
        if (!_confirmationDialogService.Confirm(message, Strings.Common_Confirm_Title_Delete)) return;

        await EmptyAndCompactAsync();

        _lastSoftDeletedIds = Array.Empty<int>();
        await RefreshAsync();
        await RefreshTrashAsync();
    }

    // Measured before emptying: deleting rows alone does not shrink the database,
    // only VACUUM gives the free pages back.
    private async Task EmptyAndCompactAsync()
    {
        long before;
        try
        {
            before = await _service.GetDatabaseSizeAsync();
            await _service.EmptyTrashAsync();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("trash", ex);
            _notificationService.ShowError(Strings.Tray_Notification_EmptyTrashFailedTitle,
                Strings.Tray_Notification_EmptyTrashFailed);
            return;
        }

        try
        {
            await _service.VacuumAsync();
            var after = await _service.GetDatabaseSizeAsync();
            _notificationService.ShowInfo(Strings.Tray_Notification_EmptyTrashTitle,
                string.Format(AppCulture.Formatting, Strings.Tray_Notification_EmptyTrashResult,
                    FileSizeFormatter.Format(before), FileSizeFormatter.Format(after),
                    FileSizeFormatter.Format(Math.Max(0, before - after))));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("vacuum", ex);
            _notificationService.ShowError(Strings.Tray_Notification_EmptyTrashTitle,
                Strings.Tray_Notification_VacuumFailed);
        }
    }

    private void RequestEdit(ClipboardEntry? entry)
    {
        if (!CanEdit(entry)) return;

        EditRequested?.Invoke(this, entry!);
    }

    private bool CanEdit(ClipboardEntry? entry) =>
        entry is { ContentType: ContentType.Text } && EffectiveSelection.Count <= 1;

    private void RequestPreviewImage(ClipboardEntry? entry)
    {
        if (!CanPreviewImage(entry)) return;

        PreviewImageRequested?.Invoke(this, entry!);
    }

    private bool CanPreviewImage(ClipboardEntry? entry) =>
        entry is { ContentType: ContentType.Image } && EffectiveSelection.Count <= 1;

    private void RequestCreateGroup()
    {
        CreateGroupRequested?.Invoke(this, EventArgs.Empty);
    }
}
