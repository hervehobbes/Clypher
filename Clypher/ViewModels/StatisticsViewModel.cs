using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Vue-modèle de l'onglet Statistiques : expose trois ventilations (mois, type,
/// application) du nombre d'éléments copiés, chargées de façon asynchrone à l'ouverture
/// de l'onglet (cf. <see cref="LoadAsync"/>), restreignables à un workspace via
/// <see cref="SelectedWorkspaceOption"/>. Dépend directement d'
/// <see cref="IStatisticsRepository"/> (préoccupation de lecture/analytique distincte des
/// opérations presse-papiers de <see cref="IClipboardService"/>) et de
/// <see cref="IWorkspaceRepository"/> pour le sélecteur.</summary>
public sealed class StatisticsViewModel : BaseViewModel
{
    private readonly IStatisticsRepository _repository;
    private readonly IWorkspaceRepository _workspaces;
    private bool _isLoading;
    private bool _suppressReload;
    private WorkspaceOption _selectedWorkspaceOption;

    /// <summary>Une option du sélecteur : <c>Id</c> null = « Tous les workspaces ».</summary>
    public sealed record WorkspaceOption(int? Id, string Label);

    private readonly WorkspaceOption _allOption = new(null, Strings.Statistics_Workspace_All);

    public ObservableCollection<StatBucket> ByMonth { get; } = new();
    public ObservableCollection<StatBucket> ByType { get; } = new();
    public ObservableCollection<StatBucket> ByApp { get; } = new();

    /// <summary>Les options du sélecteur de workspace : « Tous » (sentinelle jamais
    /// retirée, cf. <see cref="LoadAsync"/>), puis chaque workspace actif.</summary>
    public ObservableCollection<WorkspaceOption> WorkspaceOptions { get; }

    /// <summary>Le workspace compté par les trois ventilations ; « Tous » compte la base entière.</summary>
    public WorkspaceOption SelectedWorkspaceOption
    {
        get => _selectedWorkspaceOption;
        set
        {
            if (SetProperty(ref _selectedWorkspaceOption, value) && !_suppressReload)
            {
                FireAndForget(() => LoadCountsAsync());
            }
        }
    }

    /// <summary>Vrai dès qu'un workspace existe en plus du défaut (bind de visibilité du sélecteur).</summary>
    public bool HasWorkspaceChoice => WorkspaceOptions.Count > 2;

    /// <summary>Vrai pendant le (re)chargement des statistiques (bind d'indicateur d'activité).</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>Recharge les options du sélecteur puis les trois ventilations (bouton « Actualiser »).</summary>
    public ICommand RefreshCommand { get; }

    public StatisticsViewModel(IStatisticsRepository repository, IWorkspaceRepository workspaces)
    {
        _repository = repository;
        _workspaces = workspaces;
        _selectedWorkspaceOption = _allOption;
        // Initialisé ici, pas en initialiseur de propriété : CS0236 sinon (référence
        // d'instance interdite dans un initialiseur de champ).
        WorkspaceOptions = [_allOption];
        RefreshCommand = new AsyncRelayCommand(() => LoadAsync());
    }

    /// <summary>Recharge les options du sélecteur puis les trois ventilations depuis la base.
    /// Appelée à l'ouverture de l'onglet par <c>StatisticsView.OnLoaded</c>, et par
    /// <see cref="RefreshCommand"/>. La sélection est conservée par id (repli sur « Tous »).
    /// La sentinelle « Tous » n'est jamais retirée de la collection : un
    /// <c>CollectionChanged.Reset</c> viderait la ComboBox (piège Selector documenté).</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        var activeWorkspaces = await _workspaces.GetActiveAsync(ct);

        // Lu et protégé avant les retraits : la ComboBox réécrit null dans
        // SelectedWorkspaceOption dès que l'option sélectionnée quitte la collection.
        var selectedId = _selectedWorkspaceOption.Id;
        _suppressReload = true;
        try
        {
            while (WorkspaceOptions.Count > 1)
            {
                WorkspaceOptions.RemoveAt(WorkspaceOptions.Count - 1);
            }

            foreach (var workspace in activeWorkspaces)
            {
                WorkspaceOptions.Add(new WorkspaceOption(workspace.Id, WorkspaceService.DisplayName(workspace, Strings.Culture)));
            }

            SelectedWorkspaceOption = WorkspaceOptions.FirstOrDefault(o => o.Id == selectedId) ?? _allOption;
        }
        finally
        {
            _suppressReload = false;
        }

        OnPropertyChanged(nameof(HasWorkspaceChoice));
        await LoadCountsAsync(ct);
    }

    /// <summary>Recharge les trois ventilations pour le workspace sélectionné.</summary>
    private async Task LoadCountsAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        try
        {
            var workspaceId = SelectedWorkspaceOption.Id;

            // Chargement en parallèle : trois requêtes indépendantes en lecture seule.
            var monthsTask = _repository.GetCountByMonthAsync(workspaceId, ct);
            var typesTask = _repository.GetCountByTypeAsync(workspaceId, ct);
            var appsTask = _repository.GetCountByAppAsync(workspaceId, ct);

            await Task.WhenAll(monthsTask, typesTask, appsTask);

            Replace(ByMonth, monthsTask.Result);
            Replace(ByType, typesTask.Result.Select(NameContentType).ToList());
            Replace(ByApp, appsTask.Result.Select(NameUnknownApp).ToList());
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Le seau d'un type arrive avec le nom stocké en base (« Text »…) : il prend
    /// le libellé traduit. Une valeur que l'enum ne connaît pas est rendue telle quelle.</summary>
    private static StatBucket NameContentType(StatBucket bucket) =>
        Enum.TryParse<ContentType>(bucket.Label, ignoreCase: true, out var type)
            ? bucket with { Label = ContentTypeLabels.Of(type) }
            : bucket;

    /// <summary>Le seau des entrées sans application arrive avec un libellé vide :
    /// il prend le libellé traduit. Les autres seaux sont rendus tels quels.</summary>
    private static StatBucket NameUnknownApp(StatBucket bucket) =>
        bucket.Label.Length == 0 ? bucket with { Label = Strings.Statistics_UnknownApp } : bucket;

    private static void Replace(ObservableCollection<StatBucket> target, IReadOnlyList<StatBucket> source)
    {
        target.Clear();
        foreach (var bucket in source)
        {
            target.Add(bucket);
        }
    }
}
