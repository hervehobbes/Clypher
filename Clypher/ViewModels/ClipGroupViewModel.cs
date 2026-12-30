using Clypher.Models;

namespace Clypher.ViewModels;

public sealed class ClipGroupViewModel : BaseViewModel
{
    private string _name;
    private int _entryCount;
    private bool _isDeletable;
    private bool _isShared;

    public int Id { get; }

    public bool IsDeletable
    {
        get => _isDeletable;
        set => SetProperty(ref _isDeletable, value);
    }

    public bool IsShared
    {
        get => _isShared;
        set => SetProperty(ref _isShared, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public int EntryCount
    {
        get => _entryCount;
        set => SetProperty(ref _entryCount, value);
    }

    public ClipGroupViewModel(ClipGroup group)
    {
        Id = group.Id;
        _name = group.Name;
        _isDeletable = group.IsDeletable;
        _isShared = group.IsShared;
    }
}
