using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Onglet Paramètres « Workspaces » : liste active (défaut en tête) et corbeille,
/// création, renommage et recoloration, suppression avec confirmation, restauration.</summary>
public sealed class WorkspacesViewModel : BaseViewModel
{
    private readonly IWorkspaceRepository _repository;
    private readonly WorkspaceService _workspaceService;
    private readonly IConfirmationDialogService _confirmation;
    private readonly Random _random;

    // Tous les workspaces, supprimés compris : le nom reste réservé en corbeille (unicité du CanSave).
    private IReadOnlyList<Workspace> _allWorkspaces = [];
    private WorkspaceItem? _selectedWorkspace;
    private string _editName = string.Empty;
    private string? _editColor;
    private WorkspaceItem? _selectedDeletedWorkspace;

    /// <summary>Une ligne des listes de l'onglet : le libellé du défaut vient des ressources.</summary>
    public sealed record WorkspaceItem(int Id, string DisplayName, string? Color, bool IsDefault);

    public ObservableCollection<WorkspaceItem> Workspaces { get; } = [];

    public ObservableCollection<WorkspaceItem> DeletedWorkspaces { get; } = [];

    public WorkspaceItem? SelectedWorkspace
    {
        get => _selectedWorkspace;
        set
        {
            if (!SetProperty(ref _selectedWorkspace, value)) return;
            if (value is not null)
            {
                EditName = value.DisplayName;
                EditColor = value.Color;
            }
            OnPropertyChanged(nameof(IsEditable));
            OnPropertyChanged(nameof(SaveButtonLabel));
            RaiseCommandStates();
        }
    }

    public WorkspaceItem? SelectedDeletedWorkspace
    {
        get => _selectedDeletedWorkspace;
        set
        {
            if (SetProperty(ref _selectedDeletedWorkspace, value))
            {
                (RestoreWorkspaceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value))
            {
                (SaveWorkspaceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Couleur choisie dans la palette ; null à la création = tirage à l'enregistrement.</summary>
    public string? EditColor
    {
        get => _editColor;
        set => SetProperty(ref _editColor, value);
    }

    /// <summary>Le défaut se sélectionne mais ne se modifie pas (formulaire figé dessus).</summary>
    public bool IsEditable => SelectedWorkspace is not { IsDefault: true };

    /// <summary>« Ajouter » en mode création (aucune sélection), « Modifier » sur un workspace existant.</summary>
    public string SaveButtonLabel => SelectedWorkspace is null
        ? Strings.Workspaces_Btn_Save_Add
        : Strings.Workspaces_Btn_Save_Edit;

    public ICommand SaveWorkspaceCommand { get; }
    public ICommand NewWorkspaceCommand { get; }
    public ICommand DeleteWorkspaceCommand { get; }
    public ICommand RestoreWorkspaceCommand { get; }

    public WorkspacesViewModel(
        IWorkspaceRepository repository,
        WorkspaceService workspaceService,
        IConfirmationDialogService confirmation,
        Random? random = null)
    {
        _repository = repository;
        _workspaceService = workspaceService;
        _confirmation = confirmation;
        _random = random ?? Random.Shared;

        SaveWorkspaceCommand = new AsyncRelayCommand(SaveWorkspaceAsync, CanSaveWorkspace);
        NewWorkspaceCommand = new RelayCommand(NewWorkspace);
        DeleteWorkspaceCommand = new AsyncRelayCommand(DeleteWorkspaceAsync, CanDeleteWorkspace);
        RestoreWorkspaceCommand = new AsyncRelayCommand(RestoreWorkspaceAsync, CanRestoreWorkspace);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var active = await _repository.GetActiveAsync(ct);
        var deleted = await _repository.GetDeletedAsync(ct);
        _allWorkspaces = [.. active, .. deleted];

        Workspaces.Clear();
        foreach (var workspace in active)
        {
            Workspaces.Add(ToItem(workspace));
        }

        DeletedWorkspaces.Clear();
        foreach (var workspace in deleted)
        {
            DeletedWorkspaces.Add(ToItem(workspace));
        }

        SelectedDeletedWorkspace = null;
        RaiseCommandStates();
    }

    private static WorkspaceItem ToItem(Workspace workspace) => new(
        workspace.Id,
        WorkspaceService.DisplayName(workspace, Strings.Culture),
        workspace.Color,
        workspace.IsDefault);

    private bool CanSaveWorkspace()
    {
        var name = EditName.Trim();
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (SelectedWorkspace is { IsDefault: true }) return false;

        var defaultDisplayName = WorkspaceService.DisplayName(new Workspace { Id = Workspace.DefaultId }, Strings.Culture);
        if (string.Equals(name, defaultDisplayName, StringComparison.OrdinalIgnoreCase)) return false;

        return !_allWorkspaces.Any(ws =>
            (SelectedWorkspace is null || ws.Id != SelectedWorkspace.Id)
            && string.Equals(ws.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private async Task SaveWorkspaceAsync()
    {
        var name = EditName.Trim();

        if (SelectedWorkspace is null)
        {
            var workspace = new Workspace { Name = name, Color = EditColor ?? WorkspaceColors.PickRandom(_random) };
            await _repository.AddAsync(workspace);
            await LoadAsync();
            SelectedWorkspace = Workspaces.FirstOrDefault(w => w.Id == workspace.Id);
        }
        else
        {
            var id = SelectedWorkspace.Id;
            await _repository.UpdateAsync(new Workspace { Id = id, Name = name, Color = EditColor });
            await LoadAsync();
            SelectedWorkspace = Workspaces.FirstOrDefault(w => w.Id == id);
        }
    }

    private void NewWorkspace()
    {
        SelectedWorkspace = null;
        EditName = string.Empty;
        EditColor = null;
    }

    private bool CanDeleteWorkspace() => SelectedWorkspace is { IsDefault: false };

    private async Task DeleteWorkspaceAsync()
    {
        if (SelectedWorkspace is not { IsDefault: false } selected) return;

        var count = await _repository.CountActiveEntriesAsync(selected.Id);
        var template = count switch
        {
            0 => Strings.Workspaces_Confirm_Delete_Empty,
            1 => Strings.Workspaces_Confirm_Delete_One,
            _ => Strings.Workspaces_Confirm_Delete_Many,
        };
        var message = string.Format(AppCulture.Formatting, template, selected.DisplayName, count);
        if (!_confirmation.Confirm(message, Strings.Common_Confirm_Title_Delete)) return;

        await _workspaceService.DeleteAsync(selected.Id);
        await LoadAsync();
        NewWorkspace();
    }

    private bool CanRestoreWorkspace() => SelectedDeletedWorkspace is not null;

    private async Task RestoreWorkspaceAsync()
    {
        if (SelectedDeletedWorkspace is not { } selected) return;

        await _repository.RestoreAsync(selected.Id);
        await LoadAsync();
    }

    private void RaiseCommandStates()
    {
        (SaveWorkspaceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteWorkspaceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (RestoreWorkspaceCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
