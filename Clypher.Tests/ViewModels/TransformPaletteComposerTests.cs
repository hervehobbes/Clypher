using System.Globalization;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

public class TransformPaletteComposerTests
{
    private static List<TransformPaletteItem> Items(params string[] names) =>
        names.Select(n => TransformPaletteItem.FromRule(new TransformRule { Name = n })).ToList();

    private static TransformPaletteItem ScriptItem(string name) =>
        TransformPaletteItem.FromScript(new ClypherScript { Name = name });

    private static ClipboardEntry TextEntry(string content) =>
        new() { Content = content, ContentType = ContentType.Text };

    private static ClipboardEntry ImageEntry() =>
        new() { ContentType = ContentType.Image };

    private static ClipboardEntry FilesEntry(string content) =>
        new() { Content = content, ContentType = ContentType.Files };

    // --- Rangs de cochage ---

    [Fact]
    public void Toggle_CheckingAssignsRanksInCheckOrder()
    {
        var items = Items("A", "B", "C");

        TransformPaletteComposer.Toggle(items, 2); // C d'abord
        TransformPaletteComposer.Toggle(items, 0); // puis A
        TransformPaletteComposer.Toggle(items, 1); // puis B

        Assert.True(items[0].IsChecked);
        Assert.Equal(2, items[0].Rank);
        Assert.Equal(3, items[1].Rank);
        Assert.Equal(1, items[2].Rank);
        Assert.Equal(["C", "A", "B"], TransformPaletteComposer.CheckedInRankOrder(items).Select(i => i.Name));
    }

    [Fact]
    public void Toggle_UncheckingMiddle_RenumbersFollowingRanks()
    {
        var items = Items("A", "B", "C");
        TransformPaletteComposer.Toggle(items, 0);
        TransformPaletteComposer.Toggle(items, 1);
        TransformPaletteComposer.Toggle(items, 2);

        TransformPaletteComposer.Toggle(items, 1); // décoche B (rang 2)

        Assert.True(items[0].IsChecked);
        Assert.Equal(1, items[0].Rank);
        Assert.False(items[1].IsChecked);
        Assert.Equal(0, items[1].Rank);
        Assert.True(items[2].IsChecked);
        Assert.Equal(2, items[2].Rank);
    }

    [Fact]
    public void Toggle_UncheckingFirstRank_ShiftsAllRanksDown()
    {
        var items = Items("A", "B", "C");
        TransformPaletteComposer.Toggle(items, 0);
        TransformPaletteComposer.Toggle(items, 1);
        TransformPaletteComposer.Toggle(items, 2);

        TransformPaletteComposer.Toggle(items, 0); // décoche A (rang 1)

        Assert.Equal(1, items[1].Rank);
        Assert.Equal(2, items[2].Rank);
    }

    [Fact]
    public void Toggle_Rechecking_GetsNextRankNotTheFreedOne()
    {
        var items = Items("A", "B", "C");
        foreach (var index in new[] { 0, 1, 2 }) TransformPaletteComposer.Toggle(items, index);
        TransformPaletteComposer.Toggle(items, 1); // B décoché (rang 2 libéré)

        TransformPaletteComposer.Toggle(items, 1); // B recoché

        Assert.Equal(3, items[1].Rank); // repart en fin d'ordre, pas sur le rang libéré
        Assert.Equal(["A", "C", "B"], TransformPaletteComposer.CheckedInRankOrder(items).Select(i => i.Name));
    }

    // --- Composition du collage ---

    [Fact]
    public async Task Compose_SystematicRunsBeforeManualInRankOrder()
    {
        var items = Items("A", "B");
        TransformPaletteComposer.Toggle(items, 1); // B rang 1
        TransformPaletteComposer.Toggle(items, 0); // A rang 2
        var log = new List<string>();

        var contents = await TransformPaletteComposer.ComposeContentsAsync(
            [TextEntry("x")],
            TransformPaletteComposer.CheckedInRankOrder(items),
            applySystematic: (_, content) => { log.Add("SYS"); return Task.FromResult(content + "|sys"); },
            applyManual: (_, current, item) => { log.Add(item.Name); return Task.FromResult(current + "|" + item.Name); });

        Assert.Equal("x|sys|B|A", contents.Single());
        Assert.Equal(["SYS", "B", "A"], log);
    }

    [Fact]
    public async Task Compose_NoCheckedTransforms_ManualNeverCalled_SameShapeAsMultiPaste()
    {
        var manualCalled = false;

        var contents = await TransformPaletteComposer.ComposeContentsAsync(
            [TextEntry("x")],
            [],
            applySystematic: (_, content) => Task.FromResult(content + "|sys"),
            applyManual: (_, _, _) => { manualCalled = true; return Task.FromResult(string.Empty); });

        Assert.Equal("x|sys", contents.Single());
        Assert.False(manualCalled);
    }

    [Fact]
    public async Task Compose_ImageEntriesIgnored_FilesPassedThroughUntouched()
    {
        var systematicCalls = 0;

        var contents = await TransformPaletteComposer.ComposeContentsAsync(
            [TextEntry("t"), ImageEntry(), FilesEntry("C:\\a\nC:\\b")],
            [ScriptItem("S")],
            applySystematic: (_, content) => { systematicCalls++; return Task.FromResult(content + "|sys"); },
            applyManual: (_, current, _) => Task.FromResult(current + "|S"));

        // L'image est ignorée (aucun contenu), le fichier est repris tel quel.
        Assert.Equal(["t|sys|S", "C:\\a\nC:\\b"], contents);
        Assert.Equal(1, systematicCalls);
    }

    [Fact]
    public async Task Compose_MultipleTextEntries_EachPassesPipelineInListOrder()
    {
        var log = new List<string>();

        var contents = await TransformPaletteComposer.ComposeContentsAsync(
            [TextEntry("a"), TextEntry("b")],
            [ScriptItem("S")],
            applySystematic: (entry, content) => { log.Add("sys:" + entry.Content); return Task.FromResult(content.ToUpperInvariant()); },
            applyManual: (_, current, _) => Task.FromResult(current + "!"));

        Assert.Equal(["A!", "B!"], contents);
        Assert.Equal(["sys:a", "sys:b"], log);
    }

    // --- Récapitulatif de confirmation ---

    [Fact]
    public void BuildRecapLines_NumbersTransformsInExecutionOrder()
    {
        var items = Items("A", "B", "C");
        TransformPaletteComposer.Toggle(items, 1); // B rang 1
        TransformPaletteComposer.Toggle(items, 2); // C rang 2
        TransformPaletteComposer.Toggle(items, 0); // A rang 3

        var lines = TransformPaletteComposer.BuildRecapLines(
            TransformPaletteComposer.CheckedInRankOrder(items));

        // Numérotation continue, ordre de rang (ordre d'exécution), pas celui de l'affichage.
        Assert.Equal(["1. B", "2. C", "3. A"], lines);
    }

    [Fact]
    public void BuildRecapLines_NoTransforms_ReturnsEmpty()
    {
        var items = Items("A", "B"); // rien coché

        var lines = TransformPaletteComposer.BuildRecapLines(
            TransformPaletteComposer.CheckedInRankOrder(items));

        Assert.Empty(lines);
    }

    // La discrimination singulier/pluriel attendue passe dans l'attribut sous forme de nom
    // de clé : recalculer la condition du SUT dans le test rejouerait sa logique et ne
    // détecterait plus une inversion des clés.
    [Theory]
    [InlineData(1, "QuickSearch_Palette_Status_OneEntry")]
    [InlineData(2, "QuickSearch_Palette_Status_ManyEntries")]
    [InlineData(4, "QuickSearch_Palette_Status_ManyEntries")]
    [InlineData(0, "QuickSearch_Palette_Status_ManyEntries")]
    public void BuildEntryCountText_AgreesInNumber(int count, string resourceKey)
    {
        var format = Strings.ResourceManager.GetString(resourceKey, Strings.Culture)!;
        var expected = string.Format(AppCulture.Formatting, format, count);

        Assert.Equal(expected, TransformPaletteComposer.BuildEntryCountText(count));
    }

    // --- Aperçu ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void TruncateForPreview_NullOrEmpty_ReturnsEmpty(string? content)
    {
        Assert.Equal(string.Empty, TransformPaletteComposer.TruncateForPreview(content, 10));
    }

    [Fact]
    public void TruncateForPreview_BelowLimit_ReturnsContentUnchanged()
    {
        Assert.Equal("abcd", TransformPaletteComposer.TruncateForPreview("abcd", 10));
    }

    [Fact]
    public void TruncateForPreview_ExactlyAtLimit_ReturnsContentUnchanged()
    {
        Assert.Equal("abcde", TransformPaletteComposer.TruncateForPreview("abcde", 5));
    }

    [Fact]
    public void TruncateForPreview_AboveLimit_KeepsFirstCharsAndAppendsEllipsis()
    {
        Assert.Equal("abcde…", TransformPaletteComposer.TruncateForPreview("abcdefgh", 5));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "")]
    [InlineData(3, "QuickSearch_Palette_Status_PreviewFirst")]
    public void BuildPreviewNote_OnlyWhenSeveralEntries(int entryCount, string resourceKey)
    {
        var expected = resourceKey.Length == 0
            ? string.Empty
            : string.Format(AppCulture.Formatting,
                Strings.ResourceManager.GetString(resourceKey, Strings.Culture)!, entryCount);

        Assert.Equal(expected, TransformPaletteComposer.BuildPreviewNote(entryCount));
    }

    // --- Tri par récence ---

    private static TransformPaletteItem RuleItem(string name, int order, DateTime? lastUsed = null) =>
        TransformPaletteItem.FromRule(new TransformRule { Name = name, Order = order, LastUsedAt = lastUsed });

    [Fact]
    public void SortByRecency_TwoUsed_MostRecentFirst_EvenWithHigherOrder()
    {
        var older = RuleItem("A", 1, new DateTime(2026, 8, 20));
        var newer = RuleItem("B", 2, new DateTime(2026, 8, 21));

        var sorted = TransformPaletteComposer.SortByRecency([older, newer]);

        // B plus récente en tête, bien que déclarée après A.
        Assert.Equal(["B", "A"], sorted.Select(i => i.Name));
    }

    [Fact]
    public void SortByRecency_UsedBeforeNeverUsed()
    {
        var never = RuleItem("A", 1);
        var used = RuleItem("B", 2, new DateTime(2026, 1, 1));

        var sorted = TransformPaletteComposer.SortByRecency([never, used]);

        Assert.Equal(["B", "A"], sorted.Select(i => i.Name));
    }

    [Fact]
    public void SortByRecency_AllNeverUsed_FollowsDeclarationOrder()
    {
        var sorted = TransformPaletteComposer.SortByRecency(
            [RuleItem("B", 2), RuleItem("A", 1), RuleItem("C", 3)]);

        Assert.Equal(["A", "B", "C"], sorted.Select(i => i.Name));
    }

    [Fact]
    public void SortByRecency_EqualLastUsedAt_TieBreakByOrder()
    {
        var same = new DateTime(2026, 8, 21, 12, 0, 0);
        var sorted = TransformPaletteComposer.SortByRecency(
            [RuleItem("B", 2, same), RuleItem("A", 1, same)]);

        Assert.Equal(["A", "B"], sorted.Select(i => i.Name));
    }

    [Fact]
    public void SortByRecency_Empty_ReturnsEmpty()
    {
        Assert.Empty(TransformPaletteComposer.SortByRecency([]));
    }

    // --- Filtre par la frappe ---

    [Fact]
    public void FilterByName_EmptyQuery_KeepsAllInOrder()
    {
        var items = Items("B", "A", "C");

        var filtered = TransformPaletteComposer.FilterByName(
            items, "", CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(["B", "A", "C"], filtered.Select(i => i.Name));
    }

    [Fact]
    public void FilterByName_MatchesStartOfAnyWord_NotMiddleOfWord()
    {
        var items = Items("Majuscules", "Tout en majuscules", "Remajuster", "Minuscules");

        var filtered = TransformPaletteComposer.FilterByName(
            items, "maj", CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(["Majuscules", "Tout en majuscules"], filtered.Select(i => i.Name));
    }

    [Fact]
    public void FilterByName_IgnoresCaseAndDiacritics()
    {
        var items = Items("Équilibrer", "Supprimer");

        var filtered = TransformPaletteComposer.FilterByName(
            items, "EQUI", CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(["Équilibrer"], filtered.Select(i => i.Name));
    }

    [Fact]
    public void FilterByName_KeepsOrderAcrossRulesAndScripts()
    {
        List<TransformPaletteItem> items =
        [
            .. Items("Slug A"),
            ScriptItem("Trim"),
            ScriptItem("Slug B"),
            .. Items("Upper"),
        ];

        var filtered = TransformPaletteComposer.FilterByName(
            items, "slug", CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(["Slug A", "Slug B"], filtered.Select(i => i.Name));
        Assert.Equal([TransformKind.Rule, TransformKind.Script], filtered.Select(i => i.Kind));
    }

    [Fact]
    public void FilterByName_DoesNotChangeCheckState()
    {
        var items = Items("Alpha", "Beta");
        TransformPaletteComposer.Toggle(items, 1); // Beta cochée, rang 1

        var filtered = TransformPaletteComposer.FilterByName(
            items, "alp", CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(["Alpha"], filtered.Select(i => i.Name));
        var checkedItems = TransformPaletteComposer.CheckedInRankOrder(items);
        Assert.Single(checkedItems);
        Assert.Equal("Beta", checkedItems[0].Name);
        Assert.Equal(1, checkedItems[0].Rank);
    }

    // --- Mapping des items ---

    [Fact]
    public void Items_FromRuleAndFromScript_MapKindNameAndGlyph()
    {
        var rule = TransformPaletteItem.FromRule(new TransformRule { Name = "Trim", IsEnabled = true });
        var script = TransformPaletteItem.FromScript(new ClypherScript { Name = "Slugify" });

        Assert.Equal(TransformKind.Rule, rule.Kind);
        Assert.Equal("", rule.Glyph);
        Assert.Equal("Trim", rule.Name);
        Assert.Equal(TransformKind.Script, script.Kind);
        Assert.Equal("", script.Glyph);
        Assert.Equal("Slugify", script.Name);
        // État initial : décoché, rang 0, case vide.
        Assert.False(rule.IsChecked);
        Assert.Equal(0, rule.Rank);
        Assert.Equal(string.Empty, rule.RankText);
    }

    [Fact]
    public void Items_FromRuleAndFromScript_MapLastUsedAtAndOrder()
    {
        var used = new DateTime(2026, 8, 21, 12, 0, 0);
        var rule = TransformPaletteItem.FromRule(new TransformRule { Name = "Trim", Order = 3, LastUsedAt = used });
        var script = TransformPaletteItem.FromScript(new ClypherScript { Name = "Slugify", Order = 1 });

        Assert.Equal(used, rule.LastUsedAt);
        Assert.Equal(3, rule.Order);
        Assert.Null(script.LastUsedAt);
        Assert.Equal(1, script.Order);
    }
}
