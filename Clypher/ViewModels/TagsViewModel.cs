using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Models;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class TagsViewModel : BaseViewModel
{
    private readonly IClipboardService _service;
    private readonly int _entryId;
    private string _newTag = string.Empty;
    private bool _isSuggestionsOpen;
    private int _selectedSuggestionIndex = -1;

    public ObservableCollection<Tag> CurrentTags { get; } = new();
    public ObservableCollection<string> Suggestions { get; } = new();

    public string EntryPreview { get; }

    public string NewTag
    {
        get => _newTag;
        set
        {
            if (SetProperty(ref _newTag, value))
                FireAndForget(UpdateSuggestionsAsync);
        }
    }

    public bool IsSuggestionsOpen
    {
        get => _isSuggestionsOpen;
        private set => SetProperty(ref _isSuggestionsOpen, value);
    }

    public int SelectedSuggestionIndex
    {
        get => _selectedSuggestionIndex;
        set => SetProperty(ref _selectedSuggestionIndex, value);
    }

    public ICommand AddTagCommand { get; }
    public ICommand RemoveTagCommand { get; }

    public TagsViewModel(IClipboardService service, ClipboardEntry entry)
    {
        _service = service;
        _entryId = entry.Id;
        EntryPreview = entry.Preview.Length > 80 ? entry.Preview[..80] + "…" : entry.Preview;

        AddTagCommand = new AsyncRelayCommand(AddCurrentTagAsync);
        RemoveTagCommand = new AsyncRelayCommand<Tag>(RemoveTagAsync);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var tags = await _service.GetTagsAsync(_entryId, ct);
        CurrentTags.Clear();
        foreach (var tag in tags)
        {
            CurrentTags.Add(tag);
        }
    }

    private async Task AddCurrentTagAsync()
    {
        var name = NewTag.Trim();
        if (name.Length == 0 || name.Contains(' ')) return;

        await _service.AddTagAsync(_entryId, name);
        NewTag = string.Empty;
        CloseSuggestions();
        await LoadAsync();
    }

    private async Task RemoveTagAsync(Tag? tag)
    {
        if (tag is null) return;

        await _service.RemoveTagAsync(_entryId, tag.Id);
        CurrentTags.Remove(tag);
    }

    /// <summary>Remplace le texte en cours par la suggestion choisie (le code-behind ajoute ensuite).</summary>
    public void AcceptSuggestion(string tagName)
    {
        _newTag = tagName;
        OnPropertyChanged(nameof(NewTag));
        CloseSuggestions();
    }

    public void MoveSuggestionSelection(int delta)
    {
        if (Suggestions.Count == 0) return;
        SelectedSuggestionIndex = Math.Clamp(SelectedSuggestionIndex + delta, 0, Suggestions.Count - 1);
    }

    public void CloseSuggestions()
    {
        Suggestions.Clear();
        IsSuggestionsOpen = false;
        SelectedSuggestionIndex = -1;
    }

    private async Task UpdateSuggestionsAsync()
    {
        var prefix = NewTag.Trim();
        if (prefix.Length == 0)
        {
            CloseSuggestions();
            return;
        }

        var applied = CurrentTags.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var suggestions = (await _service.SuggestTagsAsync(prefix, 8))
            .Where(s => !applied.Contains(s))
            .ToList();

        Suggestions.Clear();
        foreach (var suggestion in suggestions)
        {
            Suggestions.Add(suggestion);
        }
        SelectedSuggestionIndex = Suggestions.Count > 0 ? 0 : -1;
        IsSuggestionsOpen = Suggestions.Count > 0;
    }
}
