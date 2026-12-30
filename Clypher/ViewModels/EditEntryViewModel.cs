using System.Windows.Input;
using Clypher.Models;
using Clypher.Services;

namespace Clypher.ViewModels;

public sealed class EditEntryViewModel : BaseViewModel
{
    private readonly IClipboardService _service;
    private readonly int _entryId;
    private readonly bool _wasDeleted;
    private string _content;
    private bool _restore;

    /// <summary>Entrée éditée — exposée pour le pied de métadonnées partagé (CapturedAt, SourceApp).</summary>
    public ClipboardEntry Entry { get; }

    public string Content
    {
        get => _content;
        set => SetProperty(ref _content, value);
    }

    /// <summary>Vrai si l'entrée éditée était supprimée à l'ouverture (la case « Réactiver » ne s'affiche que dans ce cas).</summary>
    public bool IsDeletedEntry => _wasDeleted;

    /// <summary>Coche « Réactiver cet élément » — passe deleted_at à NULL à l'enregistrement.</summary>
    public bool Restore
    {
        get => _restore;
        set => SetProperty(ref _restore, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public EditEntryViewModel(IClipboardService service, ClipboardEntry entry)
    {
        _service = service;
        Entry = entry;
        _entryId = entry.Id;
        _content = entry.Content;
        _wasDeleted = entry.DeletedAt is not null;

        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(Cancel);
    }

    private async Task SaveAsync()
    {
        await _service.UpdateEntryContentAsync(_entryId, Content);
        if (_wasDeleted && _restore)
        {
            await _service.RestoreEntryAsync(_entryId);
        }
        Saved?.Invoke(this, EventArgs.Empty);
    }

    private void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);
}
