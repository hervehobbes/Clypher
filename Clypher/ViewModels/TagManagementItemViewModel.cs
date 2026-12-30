using Clypher.Models;

namespace Clypher.ViewModels;

public sealed class TagManagementItemViewModel : BaseViewModel
{
    private string _name;
    private int _entryCount;
    private bool _isShared;

    public int Id { get; }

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

    public TagManagementItemViewModel(Tag tag)
    {
        Id = tag.Id;
        _name = tag.Name;
        _isShared = tag.IsShared;
    }
}
