using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class GroupsViewModel : BaseViewModel
{
    private readonly IClipGroupRepository _groupRepository;
    private readonly IConfirmationDialogService _confirmationDialog;
    private ClipGroupViewModel? _selectedGroup;
    private string _editName = string.Empty;
    private bool _editIsProtected;
    private bool _editIsShared;
    private int _discardCheckSuspended;

    public ObservableCollection<ClipGroupViewModel> Groups { get; } = new();

    public ClipGroupViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (ReferenceEquals(value, _selectedGroup)) return;
            if (!ConfirmDiscardForm())
            {
                // Refus : la sélection ne change pas, et la notification ramène la liste sur
                // l'élément édité.
                OnPropertyChanged();
                return;
            }
            if (!SetProperty(ref _selectedGroup, value)) return;
            if (value is not null)
            {
                EditName = value.Name;
                EditIsProtected = !value.IsDeletable;
                EditIsShared = value.IsShared;
            }
            OnPropertyChanged(nameof(SaveButtonLabel));
            RaiseCommandStates();
        }
    }

    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value))
            {
                (SaveGroupCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Coché = les entrées de ce groupe sont protégées (non supprimables sans confirmation).</summary>
    public bool EditIsProtected
    {
        get => _editIsProtected;
        set => SetProperty(ref _editIsProtected, value);
    }

    /// <summary>Coché = les entrées de ce groupe sont visibles depuis tous les workspaces.</summary>
    public bool EditIsShared
    {
        get => _editIsShared;
        set => SetProperty(ref _editIsShared, value);
    }

    /// <summary>« Ajouter » en mode création (aucune sélection), « Modifier » sur un groupe existant.</summary>
    public string SaveButtonLabel => SelectedGroup is null ? Strings.Groups_Btn_Save_Add : Strings.Groups_Btn_Save_Edit;

    /// <summary>Vrai si le formulaire diffère du groupe sélectionné (ou, sans sélection, d'un
    /// groupe neuf).</summary>
    public bool HasUnsavedForm => SelectedGroup is { } group
        ? EditName != group.Name || EditIsProtected != !group.IsDeletable || EditIsShared != group.IsShared
        : EditName.Length > 0 || EditIsProtected || EditIsShared;

    public ICommand SaveGroupCommand { get; }
    public ICommand NewGroupCommand { get; }
    public ICommand DeleteGroupCommand { get; }

    public GroupsViewModel(IClipGroupRepository groupRepository, IConfirmationDialogService confirmationDialog)
    {
        _groupRepository = groupRepository;
        _confirmationDialog = confirmationDialog;

        SaveGroupCommand = new AsyncRelayCommand(SaveGroupAsync, CanSaveGroup);
        NewGroupCommand = new RelayCommand(NewGroupFromCommand);
        DeleteGroupCommand = new AsyncRelayCommand(DeleteGroupAsync, CanDeleteGroup);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        _discardCheckSuspended++;
        try
        {
            var groups = await _groupRepository.GetAllAsync(ct);
            var counts = await _groupRepository.GetEntryCountsByGroupAsync(ct);
            Groups.Clear();
            foreach (var group in groups)
            {
                Groups.Add(new ClipGroupViewModel(group)
                {
                    EntryCount = counts.TryGetValue(group.Id, out var count) ? count : 0,
                });
            }
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private bool CanSaveGroup()
    {
        var name = EditName.Trim();
        if (string.IsNullOrWhiteSpace(name)) return false;

        return !Groups.Any(g =>
            (SelectedGroup is null || g.Id != SelectedGroup.Id)
            && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private async Task SaveGroupAsync()
    {
        var name = EditName.Trim();

        _discardCheckSuspended++;
        try
        {
            if (SelectedGroup is null)
            {
                var group = new ClipGroup { Name = name, IsDeletable = !EditIsProtected, IsShared = EditIsShared };
                await _groupRepository.AddAsync(group);
                await LoadAsync();
                SelectedGroup = Groups.FirstOrDefault(g => g.Id == group.Id);
            }
            else
            {
                var id = SelectedGroup.Id;
                await _groupRepository.UpdateAsync(new ClipGroup
                {
                    Id = id,
                    Name = name,
                    IsDeletable = !EditIsProtected,
                    IsShared = EditIsShared,
                });
                await LoadAsync();
                SelectedGroup = Groups.FirstOrDefault(g => g.Id == id);
            }
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private void NewGroup()
    {
        SelectedGroup = null;
        EditName = string.Empty;
        EditIsProtected = false;
        EditIsShared = false;
    }

    private void NewGroupFromCommand()
    {
        if (!ConfirmDiscardForm()) return;
        _discardCheckSuspended++;
        try { NewGroup(); }
        finally { _discardCheckSuspended--; }
    }

    // Garde suspendue pendant les opérations internes : la ListBox y repousse une sélection
    // nulle alors que le formulaire diffère encore de l'ancien élément.
    private bool ConfirmDiscardForm() =>
        _discardCheckSuspended > 0
        || !HasUnsavedForm
        || _confirmationDialog.Confirm(
            Strings.Common_Confirm_DiscardChanges,
            Strings.Settings_Confirm_UnsavedChanges_Title,
            Strings.ConfirmDialog_Btn_Discard);

    private bool CanDeleteGroup() => SelectedGroup is not null;

    private async Task DeleteGroupAsync()
    {
        if (SelectedGroup is null) return;

        var confirmation = MessageBox.Show(
            string.Format(AppCulture.Formatting, Strings.Groups_Confirm_DeleteGroup, SelectedGroup.Name),
            Strings.Common_Confirm_Title_Delete,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        if (confirmation != MessageBoxResult.OK) return;

        _discardCheckSuspended++;
        try
        {
            try
            {
                await _groupRepository.DeleteAsync(SelectedGroup.Id);
                await LoadAsync();
                NewGroup();
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private void RaiseCommandStates()
    {
        (SaveGroupCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteGroupCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
