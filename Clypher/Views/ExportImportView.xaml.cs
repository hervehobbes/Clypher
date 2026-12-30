using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.Views;

public partial class ExportImportView : UserControl
{
    private readonly IClipboardService _clipboardService;
    private readonly IClipGroupRepository _groupRepository;
    private readonly IImportExportService _importExportService;
    private readonly IDittoImportService _dittoImportService;
    private readonly IDittoExportService _dittoExportService;
    private readonly AppSettingsService _settingsService;

    /// <summary>Levé après un import JSON ayant réellement ajouté des règles ou des scripts.
    /// SettingsWindow s'en sert pour resynchroniser les onglets concernés.</summary>
    public event EventHandler? RulesOrScriptsImported;

    public ExportImportView(
        IClipboardService clipboardService,
        IClipGroupRepository groupRepository,
        IImportExportService importExportService,
        IDittoImportService dittoImportService,
        IDittoExportService dittoExportService,
        AppSettingsService settingsService)
    {
        InitializeComponent();
        _clipboardService = clipboardService;
        _groupRepository = groupRepository;
        _importExportService = importExportService;
        _dittoImportService = dittoImportService;
        _dittoExportService = dittoExportService;
        _settingsService = settingsService;

        // Import à usage unique : une fois fait, le bouton ne revient plus,
        // y compris après redémarrage (DittoImportDone est persisté).
        DittoImportButton.IsEnabled = !_settingsService.Current.DittoImportDone;
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Strings.ExportImport_Dialog_ExportTitle,
            Filter = Strings.ExportImport_FileFilter_Json,
            FileName = $"clypher-export-{DateTime.Now:yyyy-MM-dd}.json"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var entries = (await _clipboardService.GetActiveEntriesForExportAsync()).ToList();
            var groups = await _groupRepository.GetAllAsync();
            await _importExportService.ExportAsync(dialog.FileName, entries, groups);

            MessageBox.Show(
                string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ExportSuccess, entries.Count),
                Strings.ExportImport_Title_Export, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ExportFailed, ex.Message),
                Strings.Common_Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.ExportImport_Dialog_ImportTitle,
            Filter = Strings.ExportImport_FileFilter_Json
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            // A file from someone else may carry active systematic rules or scripts: the
            // import leaves them disabled unless the user agrees here.
            var automaticCount = await _importExportService.CountNewAutomaticTransformationsAsync(dialog.FileName);
            var enableAutomaticTransformations = false;
            if (automaticCount > 0)
            {
                enableAutomaticTransformations = MessageBox.Show(
                    string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ImportAutomaticTransformations, automaticCount),
                    Strings.ExportImport_Title_Import, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            }

            var result = await _importExportService.ImportAsync(dialog.FileName, enableAutomaticTransformations);

            // La condition évite de jeter le travail en cours dans les onglets
            // Règles/Scripts quand le fichier n'en portait pas.
            if (result.ImportedRules > 0 || result.ImportedScripts > 0)
            {
                RulesOrScriptsImported?.Invoke(this, EventArgs.Empty);
            }

            MessageBox.Show(
                string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ImportSummary,
                    result.Imported, result.Skipped, result.Failed,
                    result.ImportedRules, result.ImportedScripts),
                Strings.ExportImport_Title_Import, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ImportUnsupported, ex.Message),
                Strings.Common_Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ImportFailed, ex.Message),
                Strings.Common_Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnDittoExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Strings.ExportImport_Dialog_ExportDittoTitle,
            Filter = Strings.ExportImport_FileFilter_Dto,
            FileName = $"clypher-export-{DateTime.Now:yyyy-MM-dd}.dto"
        };

        if (dialog.ShowDialog() != true) return;

        // Le .dto est du SQLite nu : contrairement à la base Clypher, il échappe
        // au chiffrement — jamais d'écriture sans avertissement explicite.
        var confirmation = MessageBox.Show(
            Strings.ExportImport_Msg_ExportDittoUnencrypted,
            Strings.ExportImport_Title_Export, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;

        try
        {
            // Task.Run, même raison que l'import Ditto : des centaines d'écritures
            // SQLite bloquantes ne doivent pas figer le thread UI.
            var rapport = await Task.Run(() => _dittoExportService.ExportAsync(dialog.FileName));

            MessageBox.Show(
                string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ExportDittoSuccess,
                    rapport.EntreesExportees, rapport.ImagesIgnorees),
                Strings.ExportImport_Title_Export, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(AppCulture.Formatting, Strings.ExportImport_Msg_ExportFailed, ex.Message),
                Strings.Common_Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Import Ditto : libellés en anglais littéral, hors ressources. Décision assumée —
    // import à usage unique, compte rendu de diagnostic, pas de valeur à traduire.
    private async void OnDittoImportClick(object sender, RoutedEventArgs e)
    {
        var chemin = _dittoImportService.TrouverBaseParDefaut();
        if (chemin is null)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select the Ditto database",
                Filter = "Ditto database (Ditto.db)|Ditto.db|SQLite databases (*.db)|*.db",
                FileName = "Ditto.db"
            };
            if (dialog.ShowDialog() != true) return;
            chemin = dialog.FileName;
        }

        // Import long, images et blobs à l'appui : le bouton est mort pendant l'import et le
        // curseur signale l'attente.
        DittoImportButton.IsEnabled = false;
        Cursor = Cursors.Wait;
        try
        {
            // Task.Run obligatoire : un simple await ramènerait chaque continuation
            // sur le thread UI (SynchronizationContext WPF) et le travail — lectures
            // SQLCipher, vignettes, mégaoctets de blobs — est intégralement
            // bloquant. L'application resterait figée plusieurs secondes.
            var rapport = await Task.Run(() => _dittoImportService.ImporterAsync(chemin));

            // L'import a abouti : les entrées sont en base. Un échec d'écriture de
            // settings.json ne doit surtout pas être rapporté comme un échec
            // d'import — le bouton serait réactivé et un second clic réimporterait
            // les entrées une seconde fois, que rien ne déduplique.
            _settingsService.Current.DittoImportDone = true;
            try
            {
                _settingsService.Save();
            }
            catch (Exception ex)
            {
                ErrorLog.Write("ditto-import-settings", ex);
            }

            MessageBox.Show(
                "Import complete.\n\n" +
                $"{rapport.ClipsLus} clip(s) read from the Ditto database.\n\n" +
                $"Imported: {rapport.TotalImporte}\n" +
                $"  • Text     {rapport.TexteImporte}\n" +
                $"  • Images    {rapport.ImagesImportees}\n" +
                $"  • Files  {rapport.FichiersImportes}\n\n" +
                $"Skipped: {rapport.IgnoresPreference + rapport.IgnoresFormat}\n" +
                $"  • type disabled in preferences: {rapport.IgnoresPreference}\n" +
                $"  • unsupported format: {rapport.IgnoresFormat}\n\n" +
                $"Errors: {rapport.Erreurs}",
                "Clypher — Ditto import", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ditto import failed: {ex.Message}",
                "Clypher — Error", MessageBoxButton.OK, MessageBoxImage.Error);
            // Échec : l'import n'est pas consommé, l'utilisateur doit pouvoir réessayer.
            DittoImportButton.IsEnabled = true;
        }
        finally
        {
            Cursor = null;
        }
    }
}
