using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace Clypher.UiTests;

[CollectionDefinition(nameof(ClypherUiCollection))]
public sealed class ClypherUiCollection : ICollectionFixture<ClypherUiFixture>;

[Collection(nameof(ClypherUiCollection))]
public sealed class QuickSearchSelectionTests(ClypherUiFixture fixture)
{
    // Timeout : si une interaction UI Automation/SendInput bloque vraiment
    // (ex. handle de fenêtre périmé), le test échoue au bout de 20s au lieu
    // de bloquer dotnet test indéfiniment. Nécessite Task pour que le
    // mécanisme de timeout xUnit s'applique réellement (ignoré sur void).
    private const int TimeoutMs = 20_000;

    [Fact(Timeout = TimeoutMs)]
    public async Task ActivatedWindow_ShowsAllFiveSeededEntries()
    {
        await Task.Run(() =>
        {
            var entriesList = GetEntriesList();
            var items = entriesList.FindAllChildren();

            Assert.Equal(5, items.Length);
        });
    }

    [Fact(Timeout = TimeoutMs)]
    public async Task SingleClick_SelectsOnlyClickedEntry()
    {
        await Task.Run(() =>
        {
            var a = fixture.SeededEntries[0];
            var b = fixture.SeededEntries[1];

            ClickItem(a);

            Assert.True(IsSelected(a));
            Assert.False(IsSelected(b));
        });
    }

    [Fact(Timeout = TimeoutMs)]
    public async Task CtrlClick_AddsNonAdjacentEntryWithoutReplacingSelection()
    {
        await Task.Run(() =>
        {
            var a = fixture.SeededEntries[0];
            var b = fixture.SeededEntries[1];
            var c = fixture.SeededEntries[2];

            ClickItem(a);
            CtrlClickItem(c);

            Assert.True(IsSelected(a));
            Assert.False(IsSelected(b));
            Assert.True(IsSelected(c));
        });
    }

    [Fact(Timeout = TimeoutMs)]
    public async Task ShiftClick_SelectsContiguousRangeFromAnchor()
    {
        await Task.Run(() =>
        {
            var a = fixture.SeededEntries[0];
            var b = fixture.SeededEntries[1];
            var c = fixture.SeededEntries[2];
            var d = fixture.SeededEntries[3];
            var e = fixture.SeededEntries[4];

            ClickItem(a);
            ShiftClickItem(d);

            Assert.True(IsSelected(a));
            Assert.True(IsSelected(b));
            Assert.True(IsSelected(c));
            Assert.True(IsSelected(d));
            Assert.False(IsSelected(e));
        });
    }

    [Fact(Timeout = TimeoutMs)]
    public async Task CtrlShiftClick_ExtendsSelectionAdditively()
    {
        await Task.Run(() =>
        {
            var a = fixture.SeededEntries[0];
            var b = fixture.SeededEntries[1];
            var c = fixture.SeededEntries[2];
            var d = fixture.SeededEntries[3];
            var e = fixture.SeededEntries[4];

            CtrlClickItem(a);
            CtrlShiftClickItem(d);

            Assert.True(IsSelected(a));
            Assert.True(IsSelected(b));
            Assert.True(IsSelected(c));
            Assert.True(IsSelected(d));
            Assert.False(IsSelected(e));
        });
    }

    private AutomationElement GetEntriesList() =>
        fixture.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("EntriesList"))
            ?? throw new InvalidOperationException("EntriesList introuvable.");

    private AutomationElement GetItem(Clypher.Models.ClipboardEntry entry) =>
        GetEntriesList().FindFirstDescendant(cf => cf.ByAutomationId(entry.Id.ToString()))
            ?? throw new InvalidOperationException($"Élément {entry.Id} introuvable dans EntriesList.");

    private bool IsSelected(Clypher.Models.ClipboardEntry entry) =>
        GetItem(entry).Patterns.SelectionItem.Pattern.IsSelected.Value;

    // FlaUI.Core.Input.Mouse.Click() ne délivre fiablement le clic à aucune
    // fenêtre dans cet environnement (vérifié : ni la sélection WPF, ni même
    // le handler de drag-fenêtre niveau racine ne le voient jamais, alors
    // qu'un mouse_event brut au même point — et même sur le menu Démarrer de
    // Windows — fonctionne). On pilote donc le clic nous-mêmes via
    // NativeMethods.ClickAt une fois le point récupéré par FlaUI.
    private void ClickPoint(FlaUI.Core.AutomationElements.AutomationElement element)
    {
        var point = element.GetClickablePoint();
        var hwnd = (IntPtr)fixture.MainWindow.Properties.NativeWindowHandle.Value;
        NativeMethods.ClickAtWindow(hwnd, (int)point.X, (int)point.Y);
        // Laisse WPF traiter le clic (dispatcher + mise à jour du pattern
        // SelectionItem) avant que le test ne relise IsSelected.
        Thread.Sleep(200);
    }

    private void ClickItem(Clypher.Models.ClipboardEntry entry) => ClickPoint(GetItem(entry));

    private void CtrlClickItem(Clypher.Models.ClipboardEntry entry)
    {
        Keyboard.Press(VirtualKeyShort.CONTROL);
        try
        {
            ClickPoint(GetItem(entry));
        }
        finally
        {
            Keyboard.Release(VirtualKeyShort.CONTROL);
        }
    }

    private void ShiftClickItem(Clypher.Models.ClipboardEntry entry)
    {
        Keyboard.Press(VirtualKeyShort.SHIFT);
        try
        {
            ClickPoint(GetItem(entry));
        }
        finally
        {
            Keyboard.Release(VirtualKeyShort.SHIFT);
        }
    }

    private void CtrlShiftClickItem(Clypher.Models.ClipboardEntry entry)
    {
        Keyboard.Press(VirtualKeyShort.CONTROL);
        Keyboard.Press(VirtualKeyShort.SHIFT);
        try
        {
            ClickPoint(GetItem(entry));
        }
        finally
        {
            Keyboard.Release(VirtualKeyShort.SHIFT);
            Keyboard.Release(VirtualKeyShort.CONTROL);
        }
    }
}
