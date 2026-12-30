using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.ViewModels;

/// <summary>Onglet Règles de transformation : liste des règles et formulaire tampon de la
/// règle sélectionnée (ou d'une nouvelle). Chaque opération est enregistrée immédiatement.</summary>
public sealed class TransformRulesViewModel : BaseViewModel
{
    private readonly ITextTransformService _transformService;
    private readonly IConfirmationDialogService _confirmationDialog;
    private TransformRule? _selectedRule;
    private string _testInput = string.Empty;
    private string _testOutput = string.Empty;
    private string? _patternError;

    private string _editName = string.Empty;
    private string _editPattern = string.Empty;
    private string _editReplacement = string.Empty;
    private bool _editIsRegex;
    private bool _editIgnoreCase = true;
    private bool _editMultiline;
    private bool _editSingleline;
    private bool _editIsEnabled = true;
    private ExecutionMode _editExecutionMode = ExecutionMode.ALaDemande;
    private int _discardCheckSuspended;

    public ObservableCollection<TransformRule> Rules { get; } = new();

    /// <summary>Règle éditée ; null = formulaire de création. La changer recharge le formulaire.</summary>
    public TransformRule? SelectedRule
    {
        get => _selectedRule;
        set
        {
            if (ReferenceEquals(value, _selectedRule)) return;
            if (!ConfirmDiscardForm())
            {
                // Refus : la sélection ne change pas, et la notification ramène la liste sur
                // l'élément édité.
                OnPropertyChanged();
                return;
            }
            if (!SetProperty(ref _selectedRule, value)) return;
            if (value is not null)
            {
                LoadForm(value);
            }
            OnPropertyChanged(nameof(SaveButtonLabel));
            RefreshTestOutput();
            RaiseCommandStates();
        }
    }

    public string EditName { get => _editName; set => SetEditField(ref _editName, value); }
    public string EditPattern { get => _editPattern; set => SetEditField(ref _editPattern, value); }
    public string EditReplacement { get => _editReplacement; set => SetEditField(ref _editReplacement, value); }
    public bool EditIsRegex { get => _editIsRegex; set => SetEditField(ref _editIsRegex, value); }
    public bool EditIgnoreCase { get => _editIgnoreCase; set => SetEditField(ref _editIgnoreCase, value); }
    public bool EditMultiline { get => _editMultiline; set => SetEditField(ref _editMultiline, value); }
    public bool EditSingleline { get => _editSingleline; set => SetEditField(ref _editSingleline, value); }
    public bool EditIsEnabled { get => _editIsEnabled; set => SetEditField(ref _editIsEnabled, value); }
    public ExecutionMode EditExecutionMode { get => _editExecutionMode; set => SetEditField(ref _editExecutionMode, value); }

    /// <summary>« Ajouter » en mode création (aucune sélection), « Modifier » sur une règle existante.</summary>
    public string SaveButtonLabel => SelectedRule is null ? Strings.TransformRules_Btn_Save_Add : Strings.TransformRules_Btn_Save_Edit;

    /// <summary>Vrai si le formulaire diffère de la règle sélectionnée (ou, sans sélection, d'une
    /// règle neuve).</summary>
    public bool HasUnsavedForm
    {
        get
        {
            var reference = SelectedRule ?? new TransformRule();
            return EditName != reference.Name
                || EditPattern != reference.Pattern
                || EditReplacement != reference.Replacement
                || EditIsRegex != reference.IsRegex
                || EditIgnoreCase != reference.IgnoreCase
                || EditMultiline != reference.Multiline
                || EditSingleline != reference.Singleline
                || EditIsEnabled != reference.IsEnabled
                || EditExecutionMode != reference.ExecutionMode;
        }
    }

    public string? PatternError
    {
        get => _patternError;
        private set => SetProperty(ref _patternError, value);
    }

    public string TestInput
    {
        get => _testInput;
        set { if (SetProperty(ref _testInput, value)) UpdateTestOutput(); }
    }

    public string TestOutput
    {
        get => _testOutput;
        private set => SetProperty(ref _testOutput, value);
    }

    public ICommand SaveRuleCommand { get; }
    public ICommand NewRuleCommand { get; }
    public ICommand DeleteRuleCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ToggleEnabledCommand { get; }

    public TransformRulesViewModel(ITextTransformService transformService, IConfirmationDialogService confirmationDialog)
    {
        _transformService = transformService;
        _confirmationDialog = confirmationDialog;

        LoadFromService();

        SaveRuleCommand = new AsyncRelayCommand(SaveRuleAsync, CanSaveRule);
        NewRuleCommand = new RelayCommand(NewRuleFromCommand);
        DeleteRuleCommand = new AsyncRelayCommand(DeleteRuleAsync, () => SelectedRule is not null);
        MoveUpCommand = new AsyncRelayCommand(() => MoveAsync(-1), () => CanMove(-1));
        MoveDownCommand = new AsyncRelayCommand(() => MoveAsync(1), () => CanMove(1));
        ToggleEnabledCommand = new AsyncRelayCommand<TransformRule>(ToggleEnabledAsync);
    }

    private void LoadFromService()
    {
        _discardCheckSuspended++;
        try
        {
            Rules.Clear();
            foreach (var rule in _transformService.Rules.OrderBy(r => r.Order))
            {
                Rules.Add(rule.Clone());
            }
            NewRule();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    /// <summary>Recharge la liste depuis la base, en écrasant ce qui est affiché. Appelée
    /// après un import JSON : la copie faite à l'ouverture de la fenêtre ne connaît pas les
    /// règles importées.</summary>
    public void Reload()
    {
        _transformService.Reload();
        LoadFromService();
    }

    private void SetEditField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(ref field, value, propertyName)) return;
        RefreshTestOutput();
        RaiseCommandStates();
    }

    private void LoadForm(TransformRule rule)
    {
        EditName = rule.Name;
        EditPattern = rule.Pattern;
        EditReplacement = rule.Replacement;
        EditIsRegex = rule.IsRegex;
        EditIgnoreCase = rule.IgnoreCase;
        EditMultiline = rule.Multiline;
        EditSingleline = rule.Singleline;
        EditIsEnabled = rule.IsEnabled;
        EditExecutionMode = rule.ExecutionMode;
    }

    /// <summary>La règle telle que le formulaire la décrit, sur la base de <paramref name="basis"/>
    /// (Id, ordre et dernière utilisation conservés).</summary>
    private TransformRule BuildFromForm(TransformRule basis)
    {
        var rule = basis.Clone();
        rule.Name = EditName.Trim();
        rule.Pattern = EditPattern;
        rule.Replacement = EditReplacement;
        rule.IsRegex = EditIsRegex;
        rule.IgnoreCase = EditIgnoreCase;
        rule.Multiline = EditMultiline;
        rule.Singleline = EditSingleline;
        rule.IsEnabled = EditIsEnabled;
        rule.ExecutionMode = EditExecutionMode;
        return rule;
    }

    private void NewRule()
    {
        SelectedRule = null;
        LoadForm(new TransformRule());
    }

    private void NewRuleFromCommand()
    {
        if (!ConfirmDiscardForm()) return;
        _discardCheckSuspended++;
        try { NewRule(); }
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

    private bool CanSaveRule()
        => !string.IsNullOrWhiteSpace(EditName) && !string.IsNullOrEmpty(EditPattern) && PatternError is null;

    private async Task SaveRuleAsync()
    {
        _discardCheckSuspended++;
        try
        {
            if (SelectedRule is null)
            {
                var added = BuildFromForm(new TransformRule());
                Rules.Add(added);
                SelectedRule = added;
            }
            else
            {
                var index = Rules.IndexOf(SelectedRule);
                var updated = BuildFromForm(SelectedRule);
                Rules[index] = updated;
                SelectedRule = updated;
            }

            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private async Task DeleteRuleAsync()
    {
        if (SelectedRule is null) return;

        var message = string.Format(AppCulture.Formatting, Strings.TransformRules_Confirm_DeleteRule, SelectedRule.Name);
        if (!_confirmationDialog.Confirm(message, Strings.Common_Confirm_Title_Delete)) return;

        _discardCheckSuspended++;
        try
        {
            Rules.Remove(SelectedRule);
            NewRule();
            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    private bool CanMove(int delta)
    {
        if (SelectedRule is null) return false;
        var newIndex = Rules.IndexOf(SelectedRule) + delta;
        return newIndex >= 0 && newIndex < Rules.Count;
    }

    private async Task MoveAsync(int delta)
    {
        if (!CanMove(delta)) return;

        _discardCheckSuspended++;
        try
        {
            var index = Rules.IndexOf(SelectedRule!);
            Rules.Move(index, index + delta);
            RaiseCommandStates();
            await PersistAsync();
        }
        finally
        {
            _discardCheckSuspended--;
        }
    }

    // La case de la liste a déjà basculé IsEnabled sur la règle (liaison TwoWay) quand la
    // commande s'exécute : il ne reste qu'à enregistrer, et à recopier l'état dans le
    // formulaire si c'est la règle éditée.
    private async Task ToggleEnabledAsync(TransformRule? rule)
    {
        if (rule is null) return;
        if (ReferenceEquals(rule, SelectedRule))
        {
            EditIsEnabled = rule.IsEnabled;
        }
        await PersistAsync();
    }

    private Task PersistAsync()
    {
        _transformService.ReorderRules(Rules.Select(r => r.Clone()).ToList());
        return _transformService.SaveAsync();
    }

    public void RefreshTestOutput()
    {
        UpdatePatternError();
        UpdateTestOutput();
    }

    private void UpdateTestOutput()
    {
        TestOutput = string.IsNullOrEmpty(TestInput)
            ? string.Empty
            : _transformService.Preview(TestInput, PreviewRules());
    }

    // Ce que donnerait « Ajouter » / « Modifier » : la règle du formulaire remplace sa
    // version enregistrée, ou s'ajoute en fin de liste si elle est nouvelle.
    private List<TransformRule> PreviewRules()
    {
        var draft = BuildFromForm(SelectedRule ?? new TransformRule());
        var rules = Rules.Select(r => ReferenceEquals(r, SelectedRule) ? draft : r).ToList();
        if (SelectedRule is null && !string.IsNullOrEmpty(EditPattern))
        {
            rules.Add(draft);
        }
        return rules;
    }

    private void UpdatePatternError()
    {
        if (!EditIsRegex || string.IsNullOrEmpty(EditPattern))
        {
            PatternError = null;
            return;
        }

        var options = RegexOptions.CultureInvariant;
        if (EditIgnoreCase) options |= RegexOptions.IgnoreCase;
        if (EditMultiline) options |= RegexOptions.Multiline;
        if (EditSingleline) options |= RegexOptions.Singleline;

        try
        {
            _ = new Regex(EditPattern, options, TextTransformService.RegexTimeout);
            PatternError = null;
        }
        catch (ArgumentException ex)
        {
            PatternError = ex.Message;
        }
    }

    private void RaiseCommandStates()
    {
        (SaveRuleCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (DeleteRuleCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (MoveUpCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (MoveDownCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
