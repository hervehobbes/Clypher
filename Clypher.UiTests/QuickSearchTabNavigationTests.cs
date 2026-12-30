using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace Clypher.UiTests;

[Collection(nameof(ClypherUiCollection))]
public sealed class QuickSearchTabNavigationTests(ClypherUiFixture fixture)
{
    // Timeout : si l'automatisation se bloque vraiment, le test échoue au bout
    // de 20s au lieu de bloquer dotnet test indéfiniment (même rationale que
    // QuickSearchSelectionTests).
    private const int TimeoutMs = 20_000;

    [Fact(Timeout = TimeoutMs)]
    public async Task TabCycle_NeverFocusesIndividualListBoxItem()
    {
        await Task.Run(() =>
        {
            var seededIds = fixture.SeededEntries.Select(e => e.Id.ToString()).ToHashSet();

            var searchBox = fixture.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("SearchBox"))
                ?? throw new InvalidOperationException("SearchBox introuvable.");
            searchBox.Focus();
#pragma warning disable S2925 // Test FlaUI : laisse l'UI réelle traiter le focus, aucun événement à attendre
            Thread.Sleep(100);

            var visitedAutomationIds = new List<string>();

            // 16 appuis : couvre largement plus d'un cycle complet, que la liste
            // compte comme un seul arrêt (2 contrôles/cycle : SearchBox et EntriesList)
            // ou que chaque ListBoxItem en soit un (5 entrées + SearchBox = 6/cycle).
            for (var i = 0; i < 16; i++)
            {
                Keyboard.Press(VirtualKeyShort.TAB);
                Keyboard.Release(VirtualKeyShort.TAB);
                Thread.Sleep(100);
#pragma warning restore S2925

                var focused = fixture.Automation.FocusedElement();
                var automationId = focused?.Properties.AutomationId.ValueOrDefault ?? string.Empty;
                visitedAutomationIds.Add(automationId);

                Assert.False(seededIds.Contains(automationId),
                    $"Le Tab #{i + 1} a placé le focus clavier sur le ListBoxItem {automationId} individuellement au lieu de traiter EntriesList comme un seul arrêt.");
            }

            // Garde-fou : si SearchBox/EntriesList n'apparaissent jamais,
            // le test ci-dessus passerait vide de sens (focus resté bloqué).
            Assert.Contains("SearchBox", visitedAutomationIds);
            Assert.Contains("EntriesList", visitedAutomationIds);
        });
    }
}
