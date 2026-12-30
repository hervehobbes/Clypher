using System.Collections.Specialized;
using System.ComponentModel;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class TransformRulesViewModelTests
{
    private static Mock<ITextTransformService> CreateService(params TransformRule[] rules)
    {
        var mock = new Mock<ITextTransformService>();
        mock.Setup(s => s.Rules).Returns(rules);
        return mock;
    }

    // Les deux surcharges : la 2 paramètres confirme une suppression, la 3 paramètres
    // une garde d'abandon de formulaire — les tests les pilotent séparément.
    private static Mock<IConfirmationDialogService> CreateDialog(bool confirm = true, bool discard = true)
    {
        var dialog = new Mock<IConfirmationDialogService>();
        dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(confirm);
        dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(discard);
        return dialog;
    }

    private static TransformRulesViewModel CreateSut(Mock<ITextTransformService> service, bool confirm = true, bool discard = true)
        => new(service.Object, CreateDialog(confirm, discard).Object);

    [Fact]
    public void TransformRulesViewModel_Ctor_ShouldCloneRules()
    {
        // Arrange
        var original = new TransformRule { Name = "R1", Pattern = "old" };
        var service = CreateService(original);
        var sut = CreateSut(service);

        // Act
        sut.Rules[0].Pattern = "edited";

        // Assert
        Assert.NotSame(original, sut.Rules[0]);
        Assert.Equal("old", original.Pattern);
    }

    [Fact]
    public void TransformRule_DefaultExecutionMode_ShouldBeALaDemande()
    {
        // Arrange + Act
        var rule = new TransformRule();

        // Assert
        Assert.Equal(ExecutionMode.ALaDemande, rule.ExecutionMode);
    }

    [Fact]
    public void TransformRule_Clone_ShouldCarryExecutionMode()
    {
        // Arrange
        var original = new TransformRule { Name = "R1", ExecutionMode = ExecutionMode.Systematique };

        // Act
        var clone = original.Clone();

        // Assert
        Assert.NotSame(original, clone);
        Assert.Equal(ExecutionMode.Systematique, clone.ExecutionMode);
    }

    [Fact]
    public void TransformRulesViewModel_RefreshTestOutput_WithInvalidRegex_ShouldSetPatternError()
    {
        // Arrange
        var service = CreateService(new TransformRule { Pattern = "[invalid(", IsRegex = true });
        var sut = CreateSut(service);

        // Act
        sut.SelectedRule = sut.Rules[0];

        // Assert
        Assert.False(string.IsNullOrEmpty(sut.PatternError));
    }

    [Fact]
    public void TransformRulesViewModel_RefreshTestOutput_WithValidRegex_ShouldClearPatternError()
    {
        // Arrange
        var service = CreateService(new TransformRule { Pattern = @"\d+", IsRegex = true });
        var sut = CreateSut(service);

        // Act
        sut.SelectedRule = sut.Rules[0];

        // Assert
        Assert.Null(sut.PatternError);
    }

    [Fact]
    public void TransformRulesViewModel_TestOutput_ShouldUseEditedRules()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        service.Setup(s => s.Preview(It.IsAny<string>(), It.IsAny<IEnumerable<TransformRule>>()))
            .Returns("out");
        var sut = CreateSut(service);

        // Act
        sut.TestInput = "in";

        // Assert
        Assert.Equal("out", sut.TestOutput);
        service.Verify(s => s.Preview("in", It.IsAny<IEnumerable<TransformRule>>()), Times.AtLeastOnce);
        service.Verify(s => s.Apply(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void TransformRulesViewModel_Reload_ShouldRefillFromService()
    {
        // Arrange : le VM se construit sur une règle, puis le service en rend deux.
        var first = new TransformRule { Name = "R1" };
        var second = new TransformRule { Name = "R2" };
        var service = CreateService(first);
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];

        // Act
        service.Setup(s => s.Rules).Returns(new[] { first, second });
        sut.Reload();

        // Assert : deux clones affichés, service rechargé, sélection remise à zéro.
        Assert.Equal(2, sut.Rules.Count);
        Assert.NotSame(first, sut.Rules[0]);
        Assert.NotSame(second, sut.Rules[1]);
        service.Verify(s => s.Reload(), Times.Once);
        Assert.Null(sut.SelectedRule);
    }

    // --- Régression : boutons -, ↑, ↓ de l'onglet Règles de transformation ---

    [Fact]
    public void TransformRulesViewModel_DeleteRuleCommand_WithoutSelection_CannotExecute()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act
        var canExecute = sut.DeleteRuleCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void TransformRulesViewModel_DeleteRuleCommand_AfterSelectingRule_CanExecute()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" });
        var sut = CreateSut(service);
        var canExecuteChangedRaised = false;
        sut.DeleteRuleCommand.CanExecuteChanged += (_, _) => canExecuteChangedRaised = true;

        // Act
        sut.SelectedRule = sut.Rules[0];

        // Assert
        Assert.True(sut.DeleteRuleCommand.CanExecute(null));
        Assert.True(canExecuteChangedRaised);
    }

    [Fact]
    public void TransformRulesViewModel_MoveUpCommand_WhenAtTop_CannotExecute()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];

        // Act
        var canExecute = sut.MoveUpCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void TransformRulesViewModel_MoveUpCommand_WhenNotAtTop_CanExecute()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[1];

        // Act
        var canExecute = sut.MoveUpCommand.CanExecute(null);

        // Assert
        Assert.True(canExecute);
    }

    [Fact]
    public void TransformRulesViewModel_MoveDownCommand_WhenAtBottom_CannotExecute()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[1];

        // Act
        var canExecute = sut.MoveDownCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void TransformRulesViewModel_MoveDownCommand_WhenNotAtBottom_CanExecute()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];

        // Act
        var canExecute = sut.MoveDownCommand.CanExecute(null);

        // Assert
        Assert.True(canExecute);
    }

    [Fact]
    public void TransformRulesViewModel_MoveUp_RaisesCanExecuteChangedForMoveCommands()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[1];
        var moveDownChangedCount = 0;
        sut.MoveDownCommand.CanExecuteChanged += (_, _) => moveDownChangedCount++;

        // Act : ↑ est asynchrone et lève CanExecuteChanged en début et fin d'exécution ;
        // la régression historique (↓ ne se réactivait pas après ↑) reste couverte par
        // le compte de ↓ et l'index final.
        sut.MoveUpCommand.Execute(null);

        // Assert
        Assert.True(moveDownChangedCount >= 1);
        Assert.Equal(0, sut.Rules.IndexOf(sut.SelectedRule!));
    }

    // --- Formulaire tampon et enregistrement immédiat ---

    [Fact]
    public void SaveRule_WithoutSelection_AddsRuleAndPersists()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);
        List<TransformRule>? pushed = null;
        service.Setup(s => s.ReorderRules(It.IsAny<IEnumerable<TransformRule>>()))
            .Callback<IEnumerable<TransformRule>>(r => pushed = r.ToList());

        // Act
        sut.EditName = "R";
        sut.EditPattern = "a";
        sut.SaveRuleCommand.Execute(null);

        // Assert : une règle de plus, sélectionnée, et la liste poussée la contient.
        Assert.Single(sut.Rules);
        Assert.Equal("R", sut.Rules[0].Name);
        Assert.Same(sut.Rules[0], sut.SelectedRule);
        Assert.Contains(pushed!, r => r.Name == "R");
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void SaveRule_WithSelection_UpdatesRuleAndPersists()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];
        var idBefore = sut.Rules[0].Id;

        // Act
        sut.EditPattern = "new";
        sut.SaveRuleCommand.Execute(null);

        // Assert : la règle en place est remplacée, même Id, base écrite.
        Assert.Equal("new", sut.Rules[0].Pattern);
        Assert.Equal(idBefore, sut.Rules[0].Id);
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void EditingForm_DoesNotTouchRuleUntilSaved()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];

        // Act
        sut.EditPattern = "x";

        // Assert : le tampon ne touche ni la liste ni la base.
        Assert.Equal("p", sut.Rules[0].Pattern);
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SaveRuleCommand_WithEmptyNameOrPattern_CannotExecute()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act + Assert
        Assert.False(sut.SaveRuleCommand.CanExecute(null));
        sut.EditName = "R";
        Assert.False(sut.SaveRuleCommand.CanExecute(null));
        sut.EditPattern = "a";
        Assert.True(sut.SaveRuleCommand.CanExecute(null));
    }

    [Fact]
    public void SaveRuleCommand_WithInvalidRegex_CannotExecute()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act
        sut.EditName = "R";
        sut.EditIsRegex = true;
        sut.EditPattern = "[invalid(";

        // Assert
        Assert.False(sut.SaveRuleCommand.CanExecute(null));
    }

    [Fact]
    public void DeleteRule_WhenConfirmed_RemovesAndPersists()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];

        // Act
        sut.DeleteRuleCommand.Execute(null);

        // Assert
        Assert.Empty(sut.Rules);
        Assert.Null(sut.SelectedRule);
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void DeleteRule_WhenDeclined_KeepsRule()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" });
        var sut = CreateSut(service, confirm: false);
        sut.SelectedRule = sut.Rules[0];

        // Act
        sut.DeleteRuleCommand.Execute(null);

        // Assert
        Assert.Single(sut.Rules);
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void MoveDown_PersistsNewOrder()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" }, new TransformRule { Name = "R2" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];
        List<TransformRule>? pushed = null;
        service.Setup(s => s.ReorderRules(It.IsAny<IEnumerable<TransformRule>>()))
            .Callback<IEnumerable<TransformRule>>(r => pushed = r.ToList());

        // Act
        sut.MoveDownCommand.Execute(null);

        // Assert
        Assert.Equal(["R2", "R1"], pushed!.Select(r => r.Name));
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void ToggleEnabled_PersistsImmediately()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1" });
        var sut = CreateSut(service);
        List<TransformRule>? pushed = null;
        service.Setup(s => s.ReorderRules(It.IsAny<IEnumerable<TransformRule>>()))
            .Callback<IEnumerable<TransformRule>>(r => pushed = r.ToList());

        // Act : la liaison TwoWay de la case a déjà basculé IsEnabled sur la règle.
        sut.Rules[0].IsEnabled = false;
        sut.ToggleEnabledCommand.Execute(sut.Rules[0]);

        // Assert
        Assert.Contains(pushed!, r => r.Name == "R1" && !r.IsEnabled);
        service.Verify(s => s.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void SelectingRule_LoadsForm()
    {
        // Arrange
        var service = CreateService(new TransformRule
        {
            Name = "N",
            Pattern = "p",
            Replacement = "r",
            IsRegex = true,
            IgnoreCase = false,
            Multiline = true,
            Singleline = true,
            IsEnabled = false,
            ExecutionMode = ExecutionMode.Systematique,
        });
        var sut = CreateSut(service);

        // Act
        sut.SelectedRule = sut.Rules[0];

        // Assert : les neuf champs tampons reflètent la règle ; le bouton passe à
        // « Modifier ». Comparaison aux ressources, jamais à un libellé en dur.
        Assert.Equal("N", sut.EditName);
        Assert.Equal("p", sut.EditPattern);
        Assert.Equal("r", sut.EditReplacement);
        Assert.True(sut.EditIsRegex);
        Assert.False(sut.EditIgnoreCase);
        Assert.True(sut.EditMultiline);
        Assert.True(sut.EditSingleline);
        Assert.False(sut.EditIsEnabled);
        Assert.Equal(ExecutionMode.Systematique, sut.EditExecutionMode);
        Assert.Equal(Strings.TransformRules_Btn_Save_Edit, sut.SaveButtonLabel);

        // Act : « Nouvelle règle » vide la sélection et le formulaire.
        sut.NewRuleCommand.Execute(null);

        // Assert
        Assert.Null(sut.SelectedRule);
        Assert.Equal(string.Empty, sut.EditName);
        Assert.Equal(Strings.TransformRules_Btn_Save_Add, sut.SaveButtonLabel);
    }

    [Fact]
    public void TestOutput_UsesFormInsteadOfSavedRule()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];
        var id = sut.Rules[0].Id;
        List<TransformRule>? previewed = null;
        service.Setup(s => s.Preview(It.IsAny<string>(), It.IsAny<IEnumerable<TransformRule>>(), It.IsAny<ICollection<TransformFailure>?>()))
            .Callback<string, IEnumerable<TransformRule>, ICollection<TransformFailure>?>((_, r, _) => previewed = r.ToList())
            .Returns("out");

        // Act
        sut.EditPattern = "q";
        sut.TestInput = "in";

        // Assert : l'aperçu voit la version du formulaire, pas celle enregistrée.
        Assert.Contains(previewed!, r => r.Id == id && r.Pattern == "q");
    }

    // --- Garde d'abandon du formulaire ---

    [Fact]
    public void SelectingAnotherRule_WithUnsavedForm_WhenDeclined_KeepsSelectionAndForm()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" }, new TransformRule { Name = "R2", Pattern = "q" });
        var sut = CreateSut(service, discard: false);
        var r1 = sut.Rules[0];
        sut.SelectedRule = r1;
        sut.EditPattern = "x";
        var selectedNotifications = 0;
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TransformRulesViewModel.SelectedRule)) selectedNotifications++; };

        // Act : la ListBox pousse la règle 2.
        sut.SelectedRule = sut.Rules[1];

        // Assert : refus — sélection et formulaire inchangés, et la notification
        // ramène la liste sur la règle éditée.
        Assert.Same(r1, sut.SelectedRule);
        Assert.Equal("x", sut.EditPattern);
        Assert.True(selectedNotifications >= 1);
    }

    [Fact]
    public void SelectingAnotherRule_WithUnsavedForm_WhenAccepted_LoadsNewRule()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" }, new TransformRule { Name = "R2", Pattern = "q" });
        var sut = CreateSut(service);
        sut.SelectedRule = sut.Rules[0];
        sut.EditPattern = "x";

        // Act
        sut.SelectedRule = sut.Rules[1];

        // Assert : abandon — la règle 2 est chargée dans le formulaire.
        Assert.Same(sut.Rules[1], sut.SelectedRule);
        Assert.Equal("q", sut.EditPattern);
    }

    [Fact]
    public void SelectingAnotherRule_WithCleanForm_DoesNotAsk()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" }, new TransformRule { Name = "R2", Pattern = "q" });
        var dialog = CreateDialog();
        var sut = new TransformRulesViewModel(service.Object, dialog.Object);
        sut.SelectedRule = sut.Rules[0];

        // Act
        sut.SelectedRule = sut.Rules[1];

        // Assert
        dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void SaveRule_WhileListDropsSelection_DoesNotAsk()
    {
        // Arrange : simulation de la ListBox — remplacer ou retirer l'élément
        // sélectionné repousse une sélection nulle pendant l'opération.
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        var dialog = CreateDialog();
        var sut = new TransformRulesViewModel(service.Object, dialog.Object);
        sut.Rules.CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Remove)
                sut.SelectedRule = null;
        };
        sut.SelectedRule = sut.Rules[0];
        sut.EditPattern = "new";

        // Act
        sut.SaveRuleCommand.Execute(null);

        // Assert : opération interne — aucune question, la sauvegarde resélectionne
        // la règle remplacée.
        dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.Equal("new", sut.SelectedRule!.Pattern);
    }

    [Fact]
    public void NewRule_WithUnsavedForm_WhenDeclined_KeepsForm()
    {
        // Arrange
        var service = CreateService(new TransformRule { Name = "R1", Pattern = "p" });
        var sut = CreateSut(service, discard: false);
        var r1 = sut.Rules[0];
        sut.SelectedRule = r1;
        sut.EditPattern = "x";

        // Act
        sut.NewRuleCommand.Execute(null);

        // Assert : refus — sélection et formulaire inchangés.
        Assert.Same(r1, sut.SelectedRule);
        Assert.Equal("x", sut.EditPattern);
    }
}
