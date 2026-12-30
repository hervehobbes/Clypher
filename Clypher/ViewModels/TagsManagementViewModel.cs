using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class TagsManagementViewModel : BaseViewModel
{
    private readonly ITagRepository _tagRepository;
    private readonly IClipboardService _clipboardService;
    private readonly AppSettingsService _settingsService;

    public ObservableCollection<TagManagementItemViewModel> Tags { get; } = new();
    public ObservableCollection<ClipboardEntry> SelectedTagEntries { get; } = new();

    private TagManagementItemViewModel? _selectedTag;
    public TagManagementItemViewModel? SelectedTag
    {
        get => _selectedTag;
        set
        {
            if (!SetProperty(ref _selectedTag, value)) return;
            EditName = value?.Name ?? string.Empty;
            ErrorMessage = string.Empty;
            IsShowingEntries = false;
            SelectedTagEntries.Clear();
            RaiseCommandStates();
        }
    }

    private bool _isShowingEntries;
    public bool IsShowingEntries
    {
        get => _isShowingEntries;
        set => SetProperty(ref _isShowingEntries, value);
    }

    private string _editName = string.Empty;
    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value))
            {
                (RenameTagCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    private string _errorMessage = string.Empty;
    public string ErrorMessage { get => _errorMessage; set => SetProperty(ref _errorMessage, value); }

    private string _tagSearchMode;
    /// <summary>Mode de correspondance de la recherche par tags ("And" / "Or"). Persisté immédiatement à la sélection.</summary>
    public string TagSearchMode
    {
        get => _tagSearchMode;
        set
        {
            if (SetProperty(ref _tagSearchMode, value))
            {
                _settingsService.Current.TagSearchMode = value;
                _settingsService.Save();
            }
        }
    }

    public ICommand RenameTagCommand { get; }
    public ICommand DeleteTagCommand { get; }
    public ICommand ToggleShowEntriesCommand { get; }
    public ICommand ToggleSharedCommand { get; }

    public TagsManagementViewModel(ITagRepository tagRepository, IClipboardService clipboardService, AppSettingsService settingsService)
    {
        _tagRepository = tagRepository;
        _clipboardService = clipboardService;
        _settingsService = settingsService;
        _tagSearchMode = settingsService.Current.TagSearchMode;

        RenameTagCommand = new AsyncRelayCommand(RenameTagAsync, CanRenameTag);
        DeleteTagCommand = new AsyncRelayCommand(DeleteTagAsync, () => SelectedTag is not null);
        ToggleShowEntriesCommand = new AsyncRelayCommand(ToggleShowEntriesAsync, () => SelectedTag is not null);
        ToggleSharedCommand = new AsyncRelayCommand(ToggleSharedAsync, () => SelectedTag is not null);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var tags = await _tagRepository.GetAllAsync(ct);
        var counts = await _tagRepository.GetEntryCountsAsync(ct);
        var previousId = SelectedTag?.Id;

        Tags.Clear();
        foreach (var tag in tags)
        {
            Tags.Add(new TagManagementItemViewModel(tag)
            {
                EntryCount = counts.TryGetValue(tag.Id, out var count) ? count : 0,
            });
        }
        SelectedTag = previousId is int id ? Tags.FirstOrDefault(t => t.Id == id) : null;
    }

    private bool CanRenameTag()
        => SelectedTag is not null && !string.IsNullOrWhiteSpace(EditName)
           && !EditName.Contains(' ')
           && !string.Equals(EditName.Trim(), SelectedTag.Name, StringComparison.Ordinal);

    private async Task RenameTagAsync()
    {
        if (SelectedTag is null) return;
        ErrorMessage = string.Empty;
        try
        {
            await _tagRepository.RenameAsync(SelectedTag.Id, EditName.Trim());
            await LoadAsync();
        }
        catch (Exception ex) when (ex is ArgumentException or Microsoft.Data.Sqlite.SqliteException)
        {
            ErrorMessage = Strings.TagsManagement_Error_DuplicateName;
        }
    }

    private async Task ToggleSharedAsync()
    {
        if (SelectedTag is not { } tag) return;

        var isShared = !tag.IsShared;
        await _tagRepository.SetSharedAsync(tag.Id, isShared);
        tag.IsShared = isShared;
    }

    private async Task DeleteTagAsync()
    {
        if (SelectedTag is null) return;

        var message = SelectedTag.EntryCount > 0
            ? string.Format(AppCulture.Formatting, Strings.TagsManagement_Confirm_DeleteTagWithEntries,
                SelectedTag.Name, SelectedTag.EntryCount)
            : string.Format(AppCulture.Formatting, Strings.TagsManagement_Confirm_DeleteTag, SelectedTag.Name);

        var confirmation = MessageBox.Show(message, Strings.Common_Confirm_Title_Delete,
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (confirmation != MessageBoxResult.OK) return;

        await _tagRepository.DeleteAsync(SelectedTag.Id);
        SelectedTag = null;
        await LoadAsync();
    }

    private async Task ToggleShowEntriesAsync()
    {
        if (SelectedTag is null) return;

        if (IsShowingEntries)
        {
            IsShowingEntries = false;
            return;
        }

        var entries = await _clipboardService.GetByCriteriaAsync(new EntryCriteria
        {
            TagNames = [SelectedTag.Name],
            TagMatchMode = TagMatchMode.Or,
        });

        SelectedTagEntries.Clear();
        foreach (var entry in entries) SelectedTagEntries.Add(entry);
        IsShowingEntries = true;
    }

    private void RaiseCommandStates()
    {
        (RenameTagCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteTagCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ToggleShowEntriesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ToggleSharedCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
