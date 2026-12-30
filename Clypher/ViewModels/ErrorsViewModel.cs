using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Vue-modèle de l'onglet Erreurs : liste les fichiers de journal d'erreur/crash
/// (cf. <see cref="IErrorLogReader"/>), affiche le contenu brut du fichier sélectionné,
/// permet de le copier dans le presse-papiers (<c>Ctrl+C</c>), et permet de supprimer le
/// journal sélectionné (<c>Suppr</c>) ou tous. Calqué sur
/// <see cref="StatisticsViewModel"/> (chargement
/// <c>OnLoaded</c>, <c>IsLoading</c>, <c>RefreshCommand</c>).</summary>
public sealed class ErrorsViewModel : BaseViewModel
{
    private readonly IErrorLogReader _reader;
    private readonly IConfirmationDialogService _confirmationDialogService;
    private readonly IClipboardTextWriter _clipboardTextWriter;
    private bool _isLoading;
    private ErrorLogEntry? _selectedEntry;
    private string _selectedContent = string.Empty;

    public ObservableCollection<ErrorLogEntry> Entries { get; } = new();

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public ErrorLogEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                FireAndForget(() => LoadSelectedContentAsync(value));
            }
        }
    }

    public string SelectedContent
    {
        get => _selectedContent;
        private set => SetProperty(ref _selectedContent, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand DeleteAllCommand { get; }
    public ICommand DeleteSelectedCommand { get; }
    public ICommand CopySelectedCommand { get; }

    public ErrorsViewModel(
        IErrorLogReader reader,
        IConfirmationDialogService confirmationDialogService,
        IClipboardTextWriter clipboardTextWriter)
    {
        _reader = reader;
        _confirmationDialogService = confirmationDialogService;
        _clipboardTextWriter = clipboardTextWriter;
        RefreshCommand = new AsyncRelayCommand(() => LoadAsync());
        OpenFolderCommand = new RelayCommand(OpenFolder);
        DeleteAllCommand = new AsyncRelayCommand(DeleteAllAsync);
        DeleteSelectedCommand = new AsyncRelayCommand(DeleteSelectedAsync);
        CopySelectedCommand = new RelayCommand(CopySelected);
    }

    /// <summary>Charge (ou recharge) la liste des journaux. Appelée à l'ouverture de
    /// l'onglet par <c>ErrorsView.OnLoaded</c>, et par <see cref="RefreshCommand"/>.</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        try
        {
            var entries = await _reader.ListAsync(ct);
            Entries.Clear();
            foreach (var entry in entries)
            {
                Entries.Add(entry);
            }
            SelectedEntry = Entries.Count > 0 ? Entries[0] : null;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadSelectedContentAsync(ErrorLogEntry? entry)
    {
        SelectedContent = entry is null ? string.Empty : await _reader.ReadTextAsync(entry.FilePath);
    }

    private static void OpenFolder() => FolderOpener.Open(AppPaths.LogsDirectory);

    private void CopySelected()
    {
        if (SelectedEntry is null || string.IsNullOrEmpty(SelectedContent)) return;
        _clipboardTextWriter.SetText(SelectedContent);
    }

    private async Task DeleteAllAsync()
    {
        if (Entries.Count == 0) return;
        if (!_confirmationDialogService.Confirm(
                Strings.Errors_Confirm_DeleteAll, Strings.Errors_Confirm_Title_DeleteAll))
        {
            return;
        }

        await _reader.DeleteAllAsync(Entries);
        await LoadAsync();
    }

    /// <summary>Supprime le fichier du journal sélectionné, sans confirmation, puis
    /// sélectionne l'entrée qui occupait la même position (la dernière si l'entrée
    /// effacée l'était). Sans rechargement : <see cref="LoadAsync"/> resélectionnerait
    /// la première entrée.</summary>
    private async Task DeleteSelectedAsync()
    {
        if (SelectedEntry is not { } entry) return;

        var index = Entries.IndexOf(entry);
        await _reader.DeleteAllAsync([entry]);
        Entries.RemoveAt(index);
        SelectedEntry = Entries.Count == 0 ? null : Entries[Math.Min(index, Entries.Count - 1)];
    }
}
