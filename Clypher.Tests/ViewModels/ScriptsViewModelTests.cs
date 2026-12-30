using System.Collections.Specialized;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class ScriptsViewModelTests
{
    // ScriptingService est scellé et le VM prend le type concret : on utilise le
    // constructeur interne de test (comme ScriptingServiceTests), pas un mock.
    private static ScriptingService CreateService(params ClypherScript[] scripts) =>
        new(scripts.ToList());

    // Les deux surcharges : la 2 paramètres confirme une suppression, la 3 paramètres
    // une garde d'abandon de formulaire — les tests les pilotent séparément.
    private static Mock<IConfirmationDialogService> CreateDialog(bool confirm = true, bool discard = true)
    {
        var dialog = new Mock<IConfirmationDialogService>();
        dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(confirm);
        dialog.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(discard);
        return dialog;
    }

    private static ScriptsViewModel CreateSut(ScriptingService service, bool confirm = true, bool discard = true)
        => new(service, CreateDialog(confirm, discard).Object);

    [Fact]
    public void ScriptsViewModel_Ctor_ShouldCloneScripts()
    {
        // Arrange
        var original = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(original);
        var sut = CreateSut(service);

        // Act
        sut.Scripts[0].Code = "edited";

        // Assert
        Assert.NotSame(original, sut.Scripts[0]);
        Assert.Equal("return input;", original.Code);
    }

    [Fact]
    public void ClypherScript_Clone_ShouldCopyAllProperties()
    {
        // Arrange
        var original = new ClypherScript
        {
            Name = "N",
            Code = "return input.trim();",
            ExecutionMode = ExecutionMode.Systematique,
            IsEnabled = false,
            Order = 5,
        };

        // Act
        var clone = original.Clone();

        // Assert
        Assert.NotSame(original, clone);
        Assert.Equal(original.Id, clone.Id);
        Assert.Equal(original.Name, clone.Name);
        Assert.Equal(original.Code, clone.Code);
        Assert.Equal(original.ExecutionMode, clone.ExecutionMode);
        Assert.Equal(original.IsEnabled, clone.IsEnabled);
        Assert.Equal(original.Order, clone.Order);
    }

    [Fact]
    public void ClypherScript_DefaultExecutionMode_ShouldBeALaDemande()
    {
        // Arrange + Act
        var script = new ClypherScript();

        // Assert
        Assert.Equal(ExecutionMode.ALaDemande, script.ExecutionMode);
    }

    [Fact]
    public void ScriptsViewModel_Reload_ShouldRefillFromService()
    {
        // Arrange : le constructeur interne de test du service ne porte pas de dépôt —
        // Reload() dessus est un no-op ; on ajoute un script après construction du VM.
        var service = CreateService();
        var sut = CreateSut(service);
        Assert.Empty(sut.Scripts);

        // Act
        service.AddScript(new ClypherScript { Name = "S1", Code = "return input;" });
        sut.Reload();

        // Assert : le VM voit le script ajouté côté service (cloné).
        Assert.Single(sut.Scripts);
        Assert.Equal("S1", sut.Scripts[0].Name);
    }

    [Fact]
    public void ScriptsViewModel_RunTestCommand_WithoutSelection_CannotExecute()
    {
        // Arrange : sans sélection, le formulaire est vide — pas de code à exécuter.
        var service = CreateService();
        var sut = CreateSut(service);

        // Act
        var canExecute = sut.RunTestCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_RunTestCommand_AfterSelectingScript_CanExecute()
    {
        // Arrange
        var script = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(script);
        var sut = CreateSut(service);
        var canExecuteChangedRaised = false;
        sut.RunTestCommand.CanExecuteChanged += (_, _) => canExecuteChangedRaised = true;

        // Act
        sut.SelectedScript = sut.Scripts[0];

        // Assert
        Assert.True(sut.RunTestCommand.CanExecute(null));
        Assert.True(canExecuteChangedRaised);
    }

    [Fact]
    public void ScriptsViewModel_DeleteScriptCommand_WithoutSelection_CannotExecute()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act
        var canExecute = sut.DeleteScriptCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_DeleteScriptCommand_AfterSelectingScript_CanExecute()
    {
        // Arrange
        var script = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(script);
        var sut = CreateSut(service);

        // Act
        sut.SelectedScript = sut.Scripts[0];

        // Assert
        Assert.True(sut.DeleteScriptCommand.CanExecute(null));
    }

    [Fact]
    public void ScriptsViewModel_MoveUpCommand_WhenAtTop_CannotExecute()
    {
        // Arrange
        var s1 = new ClypherScript { Name = "S1", Code = "return input;" };
        var s2 = new ClypherScript { Name = "S2", Code = "return input;" };
        var service = CreateService(s1, s2);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        var canExecute = sut.MoveUpCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_MoveUpCommand_WhenNotAtTop_CanExecute()
    {
        // Arrange
        var s1 = new ClypherScript { Name = "S1", Code = "return input;" };
        var s2 = new ClypherScript { Name = "S2", Code = "return input;" };
        var service = CreateService(s1, s2);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[1];

        // Act
        var canExecute = sut.MoveUpCommand.CanExecute(null);

        // Assert
        Assert.True(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_MoveDownCommand_WhenAtBottom_CannotExecute()
    {
        // Arrange
        var s1 = new ClypherScript { Name = "S1", Code = "return input;" };
        var s2 = new ClypherScript { Name = "S2", Code = "return input;" };
        var service = CreateService(s1, s2);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[1];

        // Act
        var canExecute = sut.MoveDownCommand.CanExecute(null);

        // Assert
        Assert.False(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_MoveDownCommand_WhenNotAtBottom_CanExecute()
    {
        // Arrange
        var s1 = new ClypherScript { Name = "S1", Code = "return input;" };
        var s2 = new ClypherScript { Name = "S2", Code = "return input;" };
        var service = CreateService(s1, s2);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        var canExecute = sut.MoveDownCommand.CanExecute(null);

        // Assert
        Assert.True(canExecute);
    }

    [Fact]
    public void ScriptsViewModel_MoveUp_RaisesCanExecuteChangedForMoveCommands()
    {
        // Arrange
        var s1 = new ClypherScript { Name = "S1", Code = "return input;" };
        var s2 = new ClypherScript { Name = "S2", Code = "return input;" };
        var service = CreateService(s1, s2);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[1];
        var moveDownChangedCount = 0;
        sut.MoveDownCommand.CanExecuteChanged += (_, _) => moveDownChangedCount++;

        // Act : ↑ est asynchrone et lève CanExecuteChanged en début et fin d'exécution ;
        // la régression historique (↓ ne se réactivait pas après ↑) reste couverte par
        // le compte de ↓ et l'index final.
        sut.MoveUpCommand.Execute(null);

        // Assert
        Assert.True(moveDownChangedCount >= 1);
        Assert.Equal(0, sut.Scripts.IndexOf(sut.SelectedScript));
    }

    // Le débounce de l'aperçu automatique est de 600 ms (ScriptsViewModel.AutoRunDebounceMs) :
    // ces tests attendent au-delà pour laisser l'aperçu se déclencher.
    private const int DebounceWaitMs = 750;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task ScriptsViewModel_ScriptCodeChanged_AutoRunsAfterDebounce()
    {
        // Arrange
        var script = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(script);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];
        sut.TestInput = "hello";

        // Act : édition du code sans jamais appeler RunTestCommand.
        sut.EditCode = "return input.toUpperCase();";
        await WaitUntilAsync(() => sut.TestOutput == "HELLO");

        // Assert
        Assert.Equal("HELLO", sut.TestOutput);
        Assert.Equal(string.Empty, sut.TestError);
    }

    [Fact]
    public async Task ScriptsViewModel_TestInputChanged_AutoRunsAfterDebounce()
    {
        // Arrange
        var script = new ClypherScript { Name = "S1", Code = "return input.toUpperCase();" };
        var service = CreateService(script);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        sut.TestInput = "world";
        await WaitUntilAsync(() => sut.TestOutput == "WORLD");

        // Assert
        Assert.Equal("WORLD", sut.TestOutput);
    }

    [Fact]
    public async Task ScriptsViewModel_RapidScriptCodeEdits_OnlyLatestValueIsAutoRun()
    {
        // Arrange : chaque frappe doit annuler l'aperçu précédent, pas en empiler
        // plusieurs qui écriraient le résultat dans le désordre.
        var script = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(script);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];
        sut.TestInput = "x";

        // Act
        sut.EditCode = "return 'first';";
        sut.EditCode = "return 'second';";
        await WaitUntilAsync(() => sut.TestOutput == "second");

        // Assert
        Assert.Equal("second", sut.TestOutput);
    }

    [Fact]
    public async Task ScriptsViewModel_ScriptError_AutoRunsWithoutThrowing()
    {
        // Arrange : ScriptingService.ExecuteAsync avale les erreurs de script (cf.
        // ScriptingServiceTests) — ni TestOutput ni TestError ne bougent.
        // L'aperçu automatique ne doit donc ni planter ni régresser sur ce point.
        var script = new ClypherScript { Name = "S1", Code = "return input;" };
        var service = CreateService(script);
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];
        sut.TestInput = "hello";

        // Act
        sut.EditCode = "throw new Error('boom');";
        await Task.Delay(DebounceWaitMs);

        // Assert
        Assert.Equal("hello", sut.TestOutput);
        Assert.Equal(string.Empty, sut.TestError);
    }

    // --- Formulaire tampon et enregistrement immédiat ---

    [Fact]
    public void SaveScript_WithoutSelection_AddsScriptAndPersists()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act
        sut.EditName = "S";
        sut.EditCode = "return input;";
        sut.SaveScriptCommand.Execute(null);

        // Assert : un script de plus, sélectionné, et le service l'a reçu.
        Assert.Single(sut.Scripts);
        Assert.Same(sut.Scripts[0], sut.SelectedScript);
        Assert.Contains(service.Scripts, s => s.Name == "S");
    }

    [Fact]
    public void SaveScript_WithSelection_UpdatesScriptAndPersists()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];
        var idBefore = sut.Scripts[0].Id;

        // Act
        sut.EditCode = "return 'x';";
        sut.SaveScriptCommand.Execute(null);

        // Assert : le script en place est remplacé, même Id, base écrite.
        Assert.Equal("return 'x';", service.Scripts[0].Code);
        Assert.Equal(idBefore, service.Scripts[0].Id);
    }

    [Fact]
    public void EditingForm_DoesNotTouchScriptUntilSaved()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        sut.EditCode = "return 'other';";

        // Assert : le tampon ne touche ni la liste du VM ni le service.
        Assert.Equal("return input;", sut.Scripts[0].Code);
        Assert.Equal("return input;", service.Scripts[0].Code);
    }

    [Fact]
    public void SaveScriptCommand_WithEmptyNameOrCode_CannotExecute()
    {
        // Arrange
        var service = CreateService();
        var sut = CreateSut(service);

        // Act + Assert
        Assert.False(sut.SaveScriptCommand.CanExecute(null));
        sut.EditName = "S";
        Assert.False(sut.SaveScriptCommand.CanExecute(null));
        sut.EditCode = "return input;";
        Assert.True(sut.SaveScriptCommand.CanExecute(null));
    }

    [Fact]
    public void DeleteScript_WhenConfirmed_RemovesAndPersists()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        sut.DeleteScriptCommand.Execute(null);

        // Assert
        Assert.Empty(sut.Scripts);
        Assert.Empty(service.Scripts);
        Assert.Null(sut.SelectedScript);
    }

    [Fact]
    public void DeleteScript_WhenDeclined_KeepsScript()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service, confirm: false);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        sut.DeleteScriptCommand.Execute(null);

        // Assert
        Assert.Single(sut.Scripts);
        Assert.Single(service.Scripts);
    }

    [Fact]
    public void MoveDown_PersistsNewOrder()
    {
        // Arrange
        var service = CreateService(
            new ClypherScript { Name = "S1", Code = "return input;" },
            new ClypherScript { Name = "S2", Code = "return input;" });
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];

        // Act
        sut.MoveDownCommand.Execute(null);

        // Assert
        Assert.Equal(["S2", "S1"], service.Scripts.Select(s => s.Name));
    }

    [Fact]
    public void ToggleEnabled_PersistsImmediately()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service);

        // Act : la liaison TwoWay de la case a déjà basculé IsEnabled sur le script.
        sut.Scripts[0].IsEnabled = false;
        sut.ToggleEnabledCommand.Execute(sut.Scripts[0]);

        // Assert
        Assert.False(service.Scripts[0].IsEnabled);
    }

    [Fact]
    public void SelectingScript_LoadsForm()
    {
        // Arrange
        var service = CreateService(new ClypherScript
        {
            Name = "N",
            Code = "return input;",
            ExecutionMode = ExecutionMode.Systematique,
            IsEnabled = false,
        });
        var sut = CreateSut(service);

        // Act
        sut.SelectedScript = sut.Scripts[0];

        // Assert : les quatre champs tampons reflètent le script ; le bouton passe à
        // « Modifier ». Comparaison aux ressources, jamais à un libellé en dur.
        Assert.Equal("N", sut.EditName);
        Assert.Equal("return input;", sut.EditCode);
        Assert.Equal(ExecutionMode.Systematique, sut.EditExecutionMode);
        Assert.False(sut.EditIsEnabled);
        Assert.Equal(Strings.Scripts_Btn_Save_Edit, sut.SaveButtonLabel);

        // Act : « Nouveau script » vide la sélection et le formulaire.
        sut.NewScriptCommand.Execute(null);

        // Assert
        Assert.Null(sut.SelectedScript);
        Assert.Equal(string.Empty, sut.EditName);
        Assert.Equal(string.Empty, sut.EditCode);
        Assert.Equal(Strings.Scripts_Btn_Save_Add, sut.SaveButtonLabel);
    }

    [Fact]
    public async Task AutoRun_UsesFormCode_WithoutSelection()
    {
        // Arrange : aucun script sélectionné — le formulaire est celui d'une création,
        // et son code doit déjà s'exécuter.
        var service = CreateService();
        var sut = CreateSut(service);
        sut.TestInput = "abc";

        // Act
        sut.EditCode = "return input.toUpperCase();";
        await WaitUntilAsync(() => sut.TestOutput == "ABC");

        // Assert
        Assert.Equal("ABC", sut.TestOutput);
    }

    // --- Garde d'abandon du formulaire ---

    [Fact]
    public void SelectingAnotherScript_WithUnsavedForm_WhenDeclined_KeepsSelectionAndForm()
    {
        // Arrange
        var service = CreateService(
            new ClypherScript { Name = "S1", Code = "return input;" },
            new ClypherScript { Name = "S2", Code = "return 'y';" });
        var sut = CreateSut(service, discard: false);
        var s1 = sut.Scripts[0];
        sut.SelectedScript = s1;
        sut.EditCode = "return 'x';";
        var selectedNotifications = 0;
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ScriptsViewModel.SelectedScript)) selectedNotifications++; };

        // Act : la ListBox pousse le script 2.
        sut.SelectedScript = sut.Scripts[1];

        // Assert : refus — sélection et formulaire inchangés.
        Assert.Same(s1, sut.SelectedScript);
        Assert.Equal("return 'x';", sut.EditCode);
        Assert.True(selectedNotifications >= 1);
    }

    [Fact]
    public void SelectingAnotherScript_WithUnsavedForm_WhenAccepted_LoadsNewScript()
    {
        // Arrange
        var service = CreateService(
            new ClypherScript { Name = "S1", Code = "return input;" },
            new ClypherScript { Name = "S2", Code = "return 'y';" });
        var sut = CreateSut(service);
        sut.SelectedScript = sut.Scripts[0];
        sut.EditCode = "return 'x';";

        // Act
        sut.SelectedScript = sut.Scripts[1];

        // Assert : abandon — le script 2 est chargé dans le formulaire.
        Assert.Same(sut.Scripts[1], sut.SelectedScript);
        Assert.Equal("return 'y';", sut.EditCode);
    }

    [Fact]
    public void SaveScript_WhileListDropsSelection_DoesNotAsk()
    {
        // Arrange : simulation de la ListBox — remplacer ou retirer l'élément
        // sélectionné repousse une sélection nulle pendant l'opération.
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var dialog = CreateDialog();
        var sut = new ScriptsViewModel(service, dialog.Object);
        sut.Scripts.CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Remove)
                sut.SelectedScript = null;
        };
        sut.SelectedScript = sut.Scripts[0];
        sut.EditCode = "return 'x';";

        // Act
        sut.SaveScriptCommand.Execute(null);

        // Assert : opération interne — aucune question, la sauvegarde resélectionne
        // le script remplacé.
        dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        dialog.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        Assert.Equal("return 'x';", sut.SelectedScript!.Code);
    }

    [Fact]
    public void NewScript_WithUnsavedForm_WhenDeclined_KeepsForm()
    {
        // Arrange
        var service = CreateService(new ClypherScript { Name = "S1", Code = "return input;" });
        var sut = CreateSut(service, discard: false);
        var s1 = sut.Scripts[0];
        sut.SelectedScript = s1;
        sut.EditCode = "return 'x';";

        // Act
        sut.NewScriptCommand.Execute(null);

        // Assert : refus — sélection et formulaire inchangés.
        Assert.Same(s1, sut.SelectedScript);
        Assert.Equal("return 'x';", sut.EditCode);
    }
}
