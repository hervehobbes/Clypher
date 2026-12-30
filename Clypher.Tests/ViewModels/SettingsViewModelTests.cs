using System.IO;
using System.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using Clypher.Models;
using Clypher.Services;
using Clypher.ViewModels;
using Moq;

namespace Clypher.Tests.ViewModels;

public class SettingsViewModelTests
{
    private readonly Mock<IHotkeyService> _hotkeyServiceMock = new();
    private readonly Mock<IClipboardRepository> _clipboardRepositoryMock = new();
    private readonly Mock<IWindowsStartup> _windowsStartupMock = new();
    private readonly Mock<IConfirmationDialogService> _confirmationDialogMock = new();
    private readonly Mock<IUnsavedChangesPrompt> _unsavedPromptMock = new();
    private readonly AppSettings _settings = new();
    private readonly AppSettingsService _settingsService;
    private readonly SettingsViewModel _sut;

    public SettingsViewModelTests()
    {
        _settingsService = new AppSettingsService(_settings);
        _sut = new SettingsViewModel(_settingsService, _hotkeyServiceMock.Object,
            _clipboardRepositoryMock.Object, "test-clypher.db", _windowsStartupMock.Object,
            _confirmationDialogMock.Object, _unsavedPromptMock.Object);
    }

    [Fact]
    public void SettingsViewModel_AddRunningApp_WithValidName_ShouldAddToList()
    {
        // Act
        _sut.SelectedRunningApp = "Notepad";
        _sut.AddRunningAppCommand.Execute(null);

        // Assert
        Assert.Contains("notepad", _sut.ExcludedApps);
    }

    [Fact]
    public void SettingsViewModel_AddRunningApp_WithDotExe_ShouldStripExtension()
    {
        // Act
        _sut.SelectedRunningApp = "notepad.exe";
        _sut.AddRunningAppCommand.Execute(null);

        // Assert
        Assert.Contains("notepad", _sut.ExcludedApps);
        Assert.DoesNotContain("notepad.exe", _sut.ExcludedApps);
    }

    [Fact]
    public void SettingsViewModel_AddRunningApp_WithDuplicate_ShouldNotAddTwice()
    {
        // Arrange
        _sut.SelectedRunningApp = "notepad";
        _sut.AddRunningAppCommand.Execute(null);

        // Act
        _sut.SelectedRunningApp = "Notepad";
        _sut.AddRunningAppCommand.Execute(null);

        // Assert
        Assert.Equal(1, _sut.ExcludedApps.Count(x => x == "notepad"));
    }

    [Fact]
    public void SettingsViewModel_RemoveExcludedApp_WithExistingApp_ShouldRemoveFromList()
    {
        // Arrange
        _sut.SelectedRunningApp = "notepad";
        _sut.AddRunningAppCommand.Execute(null);

        // Act
        _sut.RemoveExcludedAppCommand.Execute("notepad");

        // Assert
        Assert.DoesNotContain("notepad", _sut.ExcludedApps);
    }

    [Fact]
    public void AddRunningApp_PersistsImmediately()
    {
        // Act
        _sut.SelectedRunningApp = "Code";
        _sut.AddRunningAppCommand.Execute(null);

        // Assert : écrit dans Current sans attendre Enregistrer
        Assert.Contains("code", _settings.ExcludedApps);
    }

    [Fact]
    public void RemoveExcludedApp_PersistsImmediately()
    {
        // Arrange : l'ajout passe par la commande, sa persistance immédiate est
        // vérifiée — sinon le retrait serait « vert » sur une liste jamais écrite.
        _sut.SelectedRunningApp = "notepad";
        _sut.AddRunningAppCommand.Execute(null);
        Assert.Contains("notepad", _settings.ExcludedApps);

        // Act
        _sut.RemoveExcludedAppCommand.Execute("notepad");

        // Assert
        Assert.DoesNotContain("notepad", _settings.ExcludedApps);
    }

    [Fact]
    public void SettingsViewModel_SaveCommand_ShouldPersistSettings()
    {
        // Arrange
        _sut.MaxHistorySize = 200;

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert
        Assert.Equal(200, _settingsService.Current.MaxHistorySize);
    }

    [Fact]
    public void SettingsViewModel_SaveCommand_ShouldPersistCaptureHtml()
    {
        // Arrange
        _sut.CaptureHtml = false;

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert
        Assert.False(_settingsService.Current.CaptureHtml);
    }

    [Fact]
    public void SettingsViewModel_SaveCommand_ShouldPersistDetectSensitiveContent()
    {
        // Arrange
        _sut.DetectSensitiveContent = false;

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert
        Assert.False(_settingsService.Current.DetectSensitiveContent);
    }

    /// <summary>Démarre la capture puis envoie <paramref name="keys"/> dans l'ordre, sur
    /// un thread STA (API WPF Keyboard/InputManager).</summary>
    private void CaptureKeysOnSta(params Key[] keys)
    {
        var thread = new Thread(() =>
        {
            using var source = new HwndSource(new HwndSourceParameters("test-hotkey-capture")
            {
                WindowStyle = 0,
                Width = 0,
                Height = 0,
                ParentWindow = new IntPtr(-3),
            });

            _sut.StartHotkeyCaptureCommand.Execute(null);
            foreach (var key in keys)
            {
                _sut.OnHotkeyCapture(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                {
                    RoutedEvent = Keyboard.KeyDownEvent,
                });
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    [Fact]
    public void Save_IgnoresUnvalidatedHotkeyCapture()
    {
        // Arrange : une capture en attente, jamais validée par le bouton « Valider ».
        CaptureKeysOnSta(Key.C);

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert : le raccourci actif ne change pas — une capture non validée ne
        // s'applique plus à l'enregistrement : la capture se valide par un bouton dédié.
        _hotkeyServiceMock.Verify(h => h.Reregister(It.IsAny<uint>(), It.IsAny<uint>()), Times.Never);
    }

    [Fact]
    public void HasPendingChanges_InitiallyFalse()
    {
        Assert.False(_sut.HasPendingChanges);
    }

    [Fact]
    public void HasPendingChanges_AfterChangingAGeneralSetting_IsTrue()
    {
        // Act
        _sut.MaxHistorySize += 1;

        // Assert
        Assert.True(_sut.HasPendingChanges);
    }

    [Fact]
    public void HasPendingChanges_AfterSave_IsFalse()
    {
        // Arrange
        _sut.MaxHistorySize += 1;

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert
        Assert.False(_sut.HasPendingChanges);
    }

    [Fact]
    public void HasPendingChanges_IgnoresImmediateSettings()
    {
        // Act : les applications exclues s'enregistrent tout de suite,
        // elles ne comptent pas comme un réglage Général en attente.
        _sut.SelectedRunningApp = "notepad";
        _sut.AddRunningAppCommand.Execute(null);

        // Assert
        Assert.False(_sut.HasPendingChanges);
    }

    [Fact]
    public void ConfirmClose_WithoutPendingChanges_ClosesWithoutAsking()
    {
        // Act
        var result = _sut.ConfirmClose();

        // Assert
        Assert.True(result);
        _unsavedPromptMock.Verify(p => p.Ask(), Times.Never);
    }

    [Fact]
    public void ConfirmClose_WhenSaveChosen_AppliesAndCloses()
    {
        // Arrange
        _sut.MaxHistorySize += 1;
        _unsavedPromptMock.Setup(p => p.Ask()).Returns(UnsavedChangesChoice.Save);
        var savedRaised = false;
        _sut.Saved += (_, _) => savedRaised = true;

        // Act
        var result = _sut.ConfirmClose();

        // Assert : réglages appliqués, fenêtre fermée, sans lever Saved (son
        // gestionnaire ferme la fenêtre — déjà en cours de fermeture).
        Assert.True(result);
        Assert.Equal(_sut.MaxHistorySize, _settings.MaxHistorySize);
        Assert.False(savedRaised);
    }

    [Fact]
    public void ConfirmClose_WhenDiscardChosen_ClosesWithoutApplying()
    {
        // Arrange
        var original = _settings.MaxHistorySize;
        _sut.MaxHistorySize = original + 1;
        _unsavedPromptMock.Setup(p => p.Ask()).Returns(UnsavedChangesChoice.Discard);

        // Act
        var result = _sut.ConfirmClose();

        // Assert
        Assert.True(result);
        Assert.Equal(original, _settings.MaxHistorySize);
        _unsavedPromptMock.Verify(p => p.Ask(), Times.Once);
    }

    [Fact]
    public void ConfirmClose_WhenCancelChosen_KeepsWindowOpen()
    {
        // Arrange
        var original = _settings.MaxHistorySize;
        _sut.MaxHistorySize = original + 1;
        _unsavedPromptMock.Setup(p => p.Ask()).Returns(UnsavedChangesChoice.Cancel);

        // Act
        var result = _sut.ConfirmClose();

        // Assert
        Assert.False(result);
        Assert.Equal(original, _settings.MaxHistorySize);
    }

    [Fact]
    public void ConfirmDiscardForms_WithoutUnsavedForm_DoesNotAsk()
    {
        // Act
        var result = _sut.ConfirmDiscardForms(false);

        // Assert
        Assert.True(result);
        _confirmationDialogMock.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void ConfirmDiscardForms_WhenDiscardAccepted_ReturnsTrue()
    {
        // Arrange
        _confirmationDialogMock.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        // Act
        var result = _sut.ConfirmDiscardForms(true);

        // Assert
        Assert.True(result);
        _confirmationDialogMock.Verify(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void ConfirmDiscardForms_WhenDeclined_ReturnsFalse()
    {
        // Arrange
        _confirmationDialogMock.Setup(d => d.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        // Act
        var result = _sut.ConfirmDiscardForms(true);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void Constructor_AppIconInconnu_RetombeSurLIconeDOrigine()
    {
        // Arrange : un settings.json bricolé peut porter un identifiant retiré du catalogue.
        // Le setter n'est pas testé ici : il appelle AppIconService.Apply, qui touche
        // Application.Current depuis un thread qui n'en est pas propriétaire.
        var settings = new AppSettings { AppIcon = "Disparue" };
        var sut = new SettingsViewModel(new AppSettingsService(settings), _hotkeyServiceMock.Object,
            _clipboardRepositoryMock.Object, "test-clypher.db", _windowsStartupMock.Object,
            _confirmationDialogMock.Object, _unsavedPromptMock.Object);

        // Assert
        Assert.Equal(AppIconCatalog.DefaultId, sut.AppIcon);
    }

    [Fact]
    public void SettingsViewModel_OnHotkeyCapture_ToucheOrdinaire_RetientLaToucheEnAttente()
    {
        CaptureKeysOnSta(Key.C);

        Assert.True(_sut.IsCapturingHotkey);
        Assert.Equal((uint)KeyInterop.VirtualKeyFromKey(Key.C), _sut.PendingVirtualKey);
    }

    [Fact]
    public void SettingsViewModel_OnHotkeyCapture_ModificateurSeul_NeRetientAucuneTouche()
    {
        CaptureKeysOnSta(Key.LeftCtrl);

        Assert.True(_sut.IsCapturingHotkey);
        Assert.Equal(0u, _sut.PendingVirtualKey);
    }

    [Fact]
    public void SettingsViewModel_OnHotkeyCapture_WinSeul_NeRetientAucuneTouche()
    {
        CaptureKeysOnSta(Key.LWin);

        Assert.True(_sut.IsCapturingHotkey);
        Assert.Equal(0u, _sut.PendingVirtualKey);
    }

    [Fact]
    public void SettingsViewModel_OnHotkeyCapture_Echap_AnnuleLaCapture()
    {
        CaptureKeysOnSta(Key.C, Key.Escape);

        Assert.False(_sut.IsCapturingHotkey);
        Assert.Equal(0u, _sut.PendingVirtualKey);
    }

    [Fact]
    public void SettingsViewModel_SaveCommand_ShouldRaiseSavedEvent()
    {
        // Arrange
        var raised = false;
        _sut.Saved += (_, _) => raised = true;

        // Act
        _sut.SaveCommand.Execute(null);

        // Assert
        Assert.True(raised);
    }

    [Fact]
    public void SettingsViewModel_StartWithWindows_MisAVrai_InscritAuDemarrage()
    {
        // Act
        _sut.StartWithWindows = true;

        // Assert
        _windowsStartupMock.Verify(s => s.SetEnabled(true), Times.Once);
    }

    [Fact]
    public void SettingsViewModel_StartWithWindows_QuandLEcritureEchoue_RevientALEtatReel()
    {
        // Arrange : l'inscription ne prend pas (clé Run verrouillée par stratégie
        // de groupe) — IsEnabled reste faux même après SetEnabled(true)
        _windowsStartupMock.Setup(s => s.IsEnabled()).Returns(false);

        // Act
        _sut.StartWithWindows = true;

        // Assert : la case revient à l'état réel du registre
        Assert.False(_sut.StartWithWindows);
    }

    [Fact]
    public void EmptyTrash_WhenConfirmed_EmptiesThenCompacts()
    {
        // Arrange : SUT sur un fichier temporaire réel — CompactDatabaseAsync lit la
        // taille du fichier avant/après le VACUUM simulé.
        var databasePath = Path.GetTempFileName();
        try
        {
            var calls = new List<string>();
            var counts = new Queue<TrashContents>([new(2, 1), new(0, 0)]);
            _clipboardRepositoryMock.Setup(r => r.CountTrashAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("count"))
                .ReturnsAsync(() => counts.Dequeue());
            _clipboardRepositoryMock.Setup(r => r.EmptyTrashAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("empty"))
                .ReturnsAsync(2);
            _clipboardRepositoryMock.Setup(r => r.VacuumAsync(It.IsAny<CancellationToken>()))
                .Callback(() => calls.Add("vacuum"))
                .Returns(Task.CompletedTask);
            _confirmationDialogMock.Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
            var sut = new SettingsViewModel(_settingsService, _hotkeyServiceMock.Object,
                _clipboardRepositoryMock.Object, databasePath, _windowsStartupMock.Object,
                _confirmationDialogMock.Object, _unsavedPromptMock.Object);

            // Act : les mocks rendent des tâches déjà terminées, la chaîne
            // s'exécute donc en entier au retour d'Execute.
            sut.EmptyTrashCommand.Execute(null);

            // Assert : compte → confirmation → vidage → compaction → recompte.
            Assert.Equal(["count", "empty", "vacuum", "count"], calls);
        }
        finally
        {
            File.Delete(databasePath);
        }
    }

    [Fact]
    public void EmptyTrash_WhenDeclined_DoesNotEmpty()
    {
        // Arrange
        _clipboardRepositoryMock.Setup(r => r.CountTrashAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrashContents(2, 1));
        _confirmationDialogMock.Setup(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        // Act
        _sut.EmptyTrashCommand.Execute(null);

        // Assert
        _clipboardRepositoryMock.Verify(r => r.EmptyTrashAsync(It.IsAny<CancellationToken>()), Times.Never);
        _clipboardRepositoryMock.Verify(r => r.VacuumAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void EmptyTrash_WhenTrashBecameEmpty_DoesNotAsk()
    {
        // Arrange : la corbeille s'est vidée ailleurs depuis l'affichage.
        _clipboardRepositoryMock.Setup(r => r.CountTrashAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrashContents(0, 0));

        // Act
        _sut.EmptyTrashCommand.Execute(null);

        // Assert
        _confirmationDialogMock.Verify(c => c.Confirm(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _clipboardRepositoryMock.Verify(r => r.EmptyTrashAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RefreshTrash_EnablesCommandOnlyWhenTrashHasContent()
    {
        // Arrange + Act + Assert : corbeille vide → bouton grisé.
        _clipboardRepositoryMock.Setup(r => r.CountTrashAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrashContents(0, 0));
        await _sut.RefreshTrashAsync();
        Assert.False(_sut.EmptyTrashCommand.CanExecute(null));

        // Un workspace en corbeille vidable suffit à l'activer.
        _clipboardRepositoryMock.Setup(r => r.CountTrashAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrashContents(0, 1));
        await _sut.RefreshTrashAsync();
        Assert.True(_sut.EmptyTrashCommand.CanExecute(null));
    }
}
