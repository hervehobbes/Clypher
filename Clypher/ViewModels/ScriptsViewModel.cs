using System.Collections.ObjectModel;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Onglet Scripts : liste des scripts et formulaire tampon du script sélectionné (ou
/// d'un nouveau). Chaque opération est enregistrée immédiatement.</summary>
public sealed class ScriptsViewModel : BaseViewModel
{
    private const int AutoRunDebounceMs = 600;

    private readonly ScriptingService _scriptingService;
    private readonly IConfirmationDialogService _confirmationDialog;
    private ClypherScript? _selectedScript;
    private string _testInput = string.Empty;
    private string _testOutput = string.Empty;
    private string _testError = string.Empty;
    private CancellationTokenSource? _autoRunCts;

    private string _editName = string.Empty;
    private string _editCode = string.Empty;
    private ExecutionMode _editExecutionMode = ExecutionMode.ALaDemande;
    private bool _editIsEnabled = true;
    private int _discardCheckSuspended;

    public ObservableCollection<ClypherScript> Scripts { get; } = new();

    /// <summary>Script édité ; null = formulaire de création. Le changer recharge le formulaire.</summary>
    public ClypherScript? SelectedScript
    {
        get => _selectedScript;
        set
        {
            if (ReferenceEquals(value, _selectedScript)) return;
            if (!ConfirmDiscardForm())
            {
                // Refus : la sélection ne change pas, et la notification ramène la liste sur
                // l'élément édité.
                OnPropertyChanged();
                return;
            }
            if (!SetProperty(ref _selectedScript, value)) return;
            if (value is not null)
            {
                LoadForm(value);
            }
            OnPropertyChanged(nameof(SaveButtonLabel));
            RaiseCommandStates();
            ScheduleAutoRun();
        }
    }

    public string EditName
    {
        get => _editName;
        set { if (SetProperty(ref _editName, value)) RaiseCommandStates(); }
    }

    /// <summary>Code du formulaire : c'est lui que le test et l'aperçu automatique exécutent.</summary>
    public string EditCode
    {
        get => _editCode;
        set
        {
            if (!SetProperty(ref _editCode, value)) return;
            RaiseCommandStates();
            ScheduleAutoRun();
        }
    }

    public ExecutionMode EditExecutionMode
    {
        get => _editExecutionMode;
        set => SetProperty(ref _editExecutionMode, value);
    }

    public bool EditIsEnabled
    {
        get => _editIsEnabled;
        set => SetProperty(ref _editIsEnabled, value);
    }

    /// <summary>« Ajouter » en mode création (aucune sélection), « Modifier » sur un script existant.</summary>
    public string SaveButtonLabel => SelectedScript is null ? Strings.Scripts_Btn_Save_Add : Strings.Scripts_Btn_Save_Edit;

    /// <summary>Vrai si le formulaire diffère du script sélectionné (ou, sans sélection, d'un
    /// script neuf).</summary>
    public bool HasUnsavedForm
    {
        get
        {
            var reference = SelectedScript ?? new ClypherScript();
            return EditName != reference.Name
                || EditCode != reference.Code
                || EditExecutionMode != reference.ExecutionMode
                || EditIsEnabled != reference.IsEnabled;
        }
    }

    public string TestInput
    {
        get => _testInput;
        set
        {
            if (SetProperty(ref _testInput, value))
            {
                ScheduleAutoRun();
            }
        }
    }

    public string TestOutput
    {
        get => _testOutput;
        private set => SetProperty(ref _testOutput, value);
    }

    public string TestError
    {
        get => _testError;
        private set => SetProperty(ref _testError, value);
    }

    public ICommand SaveScriptCommand { get; }
    public ICommand NewScriptCommand { get; }
    public ICommand DeleteScriptCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ToggleEnabledCommand { get; }
    public ICommand RunTestCommand { get; }

    public ScriptsViewModel(ScriptingService scriptingService, IConfirmationDialogService confirmationDialog)
    {
        _scriptingService = scriptingService;
        _confirmationDialog = confirmationDialog;

        LoadFromService();

        SaveScriptCommand = new AsyncRelayCommand(SaveScriptAsync, CanSaveScript);
        NewScriptCommand = new RelayCommand(NewScriptFromCommand);
        DeleteScriptCommand = new AsyncRelayCommand(DeleteScriptAsync, () => SelectedScript is not null);
        MoveUpCommand = new AsyncRelayCommand(() => MoveAsync(-1), () => CanMove(-1));
        MoveDownCommand = new AsyncRelayCommand(() => MoveAsync(1), () => CanMove(1));
        ToggleEnabledCommand = new AsyncRelayCommand<ClypherScript>(ToggleEnabledAsync);
        RunTestCommand = new AsyncRelayCommand(RunTestAsync, () => !string.IsNullOrWhiteSpace(EditCode));
    }

    private void LoadFromService()
    {
        _discardCheckSuspended++;
        try
        {
            Scripts.Clear();
            foreach (var script in _scriptingService.Scripts.OrderBy(s => s.Order))
            {
                Scripts.Add(script.Clone());
            }
            NewScript();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    /// <summary>Recharge la liste depuis la base, en écrasant ce qui est affiché. Appelée
    /// après un import JSON : la copie faite à l'ouverture de la fenêtre ne connaît pas les
    /// scripts importés et les effacerait au prochain enregistrement.</summary>
    public void Reload()
    {
        _scriptingService.Reload();
        LoadFromService();
    }

    private void LoadForm(ClypherScript script)
    {
        EditName = script.Name;
        EditCode = script.Code;
        EditExecutionMode = script.ExecutionMode;
        EditIsEnabled = script.IsEnabled;
    }

    /// <summary>Le script tel que le formulaire le décrit, sur la base de <paramref name="basis"/>
    /// (Id, ordre et dernière utilisation conservés).</summary>
    private ClypherScript BuildFromForm(ClypherScript basis)
    {
        var script = basis.Clone();
        script.Name = EditName.Trim();
        script.Code = EditCode;
        script.ExecutionMode = EditExecutionMode;
        script.IsEnabled = EditIsEnabled;
        return script;
    }

    private void NewScript()
    {
        SelectedScript = null;
        LoadForm(new ClypherScript());
    }

    private void NewScriptFromCommand()
    {
        if (!ConfirmDiscardForm()) return;
        _discardCheckSuspended++;
        try { NewScript(); }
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

    private bool CanSaveScript() => !string.IsNullOrWhiteSpace(EditName) && !string.IsNullOrWhiteSpace(EditCode);

    private async Task SaveScriptAsync()
    {
        _discardCheckSuspended++;
        try
        {
            if (SelectedScript is null)
            {
                var added = BuildFromForm(new ClypherScript());
                Scripts.Add(added);
                SelectedScript = added;
            }
            else
            {
                var index = Scripts.IndexOf(SelectedScript);
                var updated = BuildFromForm(SelectedScript);
                Scripts[index] = updated;
                SelectedScript = updated;
            }

            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private async Task DeleteScriptAsync()
    {
        if (SelectedScript is null) return;

        var message = string.Format(AppCulture.Formatting, Strings.Scripts_Confirm_DeleteScript, SelectedScript.Name);
        if (!_confirmationDialog.Confirm(message, Strings.Common_Confirm_Title_Delete)) return;

        _discardCheckSuspended++;
        try
        {
            Scripts.Remove(SelectedScript);
            NewScript();
            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private bool CanMove(int delta)
    {
        if (SelectedScript is null) return false;
        var newIndex = Scripts.IndexOf(SelectedScript) + delta;
        return newIndex >= 0 && newIndex < Scripts.Count;
    }

    private async Task MoveAsync(int delta)
    {
        if (!CanMove(delta)) return;

        _discardCheckSuspended++;
        try
        {
            var index = Scripts.IndexOf(SelectedScript!);
            Scripts.Move(index, index + delta);
            RaiseCommandStates();
            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    // La case de la liste a déjà basculé IsEnabled sur le script (liaison TwoWay) quand la
    // commande s'exécute : il ne reste qu'à enregistrer, et à recopier l'état dans le
    // formulaire si c'est le script édité.
    private async Task ToggleEnabledAsync(ClypherScript? script)
    {
        if (script is null) return;
        if (ReferenceEquals(script, SelectedScript))
        {
            EditIsEnabled = script.IsEnabled;
        }
        await PersistAsync();
    }

    private Task PersistAsync()
    {
        _scriptingService.ReorderScripts(Scripts.Select(s => s.Clone()).ToList());
        return _scriptingService.SaveAsync(ct: CancellationToken.None);
    }

    private async Task RunTestAsync()
    {
        try
        {
            TestOutput = await _scriptingService.ExecuteAsync(EditCode, TestInput, ct: CancellationToken.None);
            TestError = string.Empty;
        }
        catch (Exception ex)
        {
            TestError = ex.Message;
            TestOutput = string.Empty;
        }
    }

    /// <summary>Relance l'aperçu après une pause de frappe. Annule tout aperçu déjà
    /// programmé : seule la dernière modification (code ou entrée de test) compte.</summary>
    private void ScheduleAutoRun()
    {
        _autoRunCts?.Cancel();
        var cts = new CancellationTokenSource();
        _autoRunCts = cts;
        FireAndForget(() => RunAfterDebounceAsync(cts.Token));
    }

    private async Task RunAfterDebounceAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(AutoRunDebounceMs, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(EditCode))
        {
            await RunTestAsync();
        }
    }

    private void RaiseCommandStates()
    {
        (SaveScriptCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (RunTestCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteScriptCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (MoveUpCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (MoveDownCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
