using System.Globalization;
using Clypher.Resources;
using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

/// <summary>
/// Modèle de la palette de commandes : disponibilité relue à chaque ouverture,
/// filtrage mot à mot sur le titre affiché et le titre anglais neutre, bornage
/// de la sélection. Aucune comparaison de libellé écrit en dur (règle 9) : les
/// valeurs attendues se lisent par Strings.ResourceManager.GetString, ou bien
/// sur les propriétés du ViewModel lui-même.
/// </summary>
public class CommandPaletteViewModelTests
{
    private static CommandPaletteViewModel Creer(Func<PaletteCommandId, bool> estDisponible, string culture = "fr") =>
        new(estDisponible, CultureInfo.GetCultureInfo(culture));

    private static readonly IReadOnlyList<PaletteChoice> ChoixDeTest =
    [
        new("a", "Nord", "Nord", false),
        new("b", "Dracula", "Dracula", true),
        new("c", "Monokai", "Monokai", false),
    ];

    private static CommandPaletteViewModel CreerAvecChoix(string culture = "fr") =>
        new(_ => true, CultureInfo.GetCultureInfo(culture), null,
            id => id == PaletteCommandId.ChooseTheme ? ChoixDeTest : null);

    private static PaletteCommandItem Ligne(CommandPaletteViewModel sut, PaletteCommandId id) =>
        sut.VisibleItems.Single(i => i.Id == id);

    [Fact]
    public void Open_ListeLesCommandesDisponiblesDansLOrdreDuCatalogue()
    {
        var sut = Creer(_ => true);

        sut.Open();

        Assert.Equal(
            ShortcutCatalog.PaletteCommands.Select(c => c.Id),
            sut.VisibleItems.Select(i => i.Id));
        Assert.Equal(0, sut.SelectedIndex);
        Assert.Equal(string.Empty, sut.Query);
    }

    [Fact]
    public void Open_CommandeIndisponible_EstMasquee()
    {
        var sut = Creer(id => id != PaletteCommandId.Delete);

        sut.Open();

        Assert.DoesNotContain(sut.VisibleItems, i => i.Id == PaletteCommandId.Delete);
        Assert.Equal(ShortcutCatalog.PaletteCommands.Count - 1, sut.VisibleItems.Count);
    }

    [Fact]
    public void Open_ReinitialiseLaFrappeEtLaSelection()
    {
        var sut = Creer(_ => true);
        sut.Open();
        sut.MoveSelection(3);
        sut.Type("x");

        sut.Open();

        Assert.Equal(string.Empty, sut.Query);
        Assert.Equal(0, sut.SelectedIndex);
        Assert.Equal(ShortcutCatalog.PaletteCommands.Count, sut.VisibleItems.Count);
    }

    [Fact]
    public void Open_RelitLaDisponibilite()
    {
        var deleteDisponible = false;
        var sut = Creer(id => deleteDisponible || id != PaletteCommandId.Delete);

        sut.Open();
        Assert.DoesNotContain(sut.VisibleItems, i => i.Id == PaletteCommandId.Delete);

        deleteDisponible = true;
        sut.Open();
        Assert.Contains(sut.VisibleItems, i => i.Id == PaletteCommandId.Delete);
    }

    [Fact]
    public void Type_TitreAnglais_TrouveLaCommandeAfficheeEnFrancais()
    {
        var sut = Creer(_ => true);
        sut.Open();
        var item = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.ToggleSortDirection);
        Assert.NotEqual(item.Title, item.NeutralTitle);

        sut.Type(item.NeutralTitle);

        Assert.Contains(sut.VisibleItems, i => i.Id == PaletteCommandId.ToggleSortDirection);
    }

    [Fact]
    public void Type_SansCorrespondance_ListeVideEtAucuneCommandeCourante()
    {
        var sut = Creer(_ => true);
        sut.Open();

        sut.Type("zzqqzz");

        Assert.True(sut.IsEmpty);
        Assert.Equal(-1, sut.SelectedIndex);
        Assert.Null(sut.CurrentCommand);
    }

    [Fact]
    public void Erase_RetireLeDernierCaractere_RendFauxSurFrappeVide()
    {
        var sut = Creer(_ => true);
        sut.Open();
        sut.Type("ab");

        Assert.True(sut.Erase());
        Assert.Equal("a", sut.Query);
        Assert.True(sut.Erase());
        Assert.False(sut.Erase());
        Assert.Equal(string.Empty, sut.Query);
    }

    [Fact]
    public void MoveSelection_BorneAuxExtremites()
    {
        var sut = Creer(_ => true);
        sut.Open();

        sut.MoveSelection(-1);
        Assert.Equal(0, sut.SelectedIndex);

        sut.MoveSelection(1000);
        Assert.Equal(sut.VisibleItems.Count - 1, sut.SelectedIndex);
        Assert.Equal(sut.VisibleItems[^1].Id, sut.CurrentCommand);
    }

    [Theory]
    [InlineData("fr", "en")]
    [InlineData("en", "fr")]
    public void Titre_ResoutCategorieLibelleEtRaccourciDansLaCultureDemandee(string demandee, string temoin)
    {
        var cultureDemandee = CultureInfo.GetCultureInfo(demandee);
        var cultureTemoin = CultureInfo.GetCultureInfo(temoin);
        var sut = Creer(_ => true, demandee);
        sut.Open();
        var item = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.SortBy);

        Assert.Contains(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Cmd_SortBy), cultureDemandee)!, item.Title);
        Assert.Contains(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Category_Filters), cultureDemandee)!, item.Title);
        Assert.DoesNotContain(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Cmd_SortBy), cultureTemoin)!, item.Title);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_Help_Key_CtrlS), cultureDemandee), item.Shortcut);
    }

    [Fact]
    public void Shortcut_VideQuandLaCommandeNEnAPas()
    {
        var sut = Creer(_ => true);
        sut.Open();

        var sansRaccourci = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.FilterByPeriod);
        Assert.Equal(string.Empty, sansRaccourci.Shortcut);
        Assert.False(sansRaccourci.HasShortcut);

        var avecRaccourci = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.SortBy);
        Assert.True(avecRaccourci.HasShortcut);
    }

    [Fact]
    public void HasQuery_SuitLaFrappe()
    {
        var sut = Creer(_ => true);
        sut.Open();
        Assert.True(sut.HasNoQuery);
        Assert.False(sut.HasQuery);

        sut.Type("a");
        Assert.True(sut.HasQuery);
        Assert.False(sut.HasNoQuery);

        sut.Erase();
        Assert.True(sut.HasNoQuery);
        Assert.False(sut.HasQuery);
    }

    [Fact]
    public void Open_Bascule_AfficheSonEtatDansLaCultureDemandee()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var sut = new CommandPaletteViewModel(_ => true, culture,
            id => id == PaletteCommandId.ToggleCompactDisplay ? true : null);

        sut.Open();

        var bascule = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.ToggleCompactDisplay);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_State_On), culture), bascule.State);
        Assert.True(bascule.HasState);
        var autre = Assert.Single(sut.VisibleItems, i => i.Id == PaletteCommandId.FilterByPeriod);
        Assert.Equal(string.Empty, autre.State);
        Assert.False(autre.HasState);
    }

    [Fact]
    public void Open_RelitLEtatDesBascules()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var estActive = true;
        var sut = new CommandPaletteViewModel(_ => true, culture,
            id => id == PaletteCommandId.ToggleCompactDisplay ? estActive : null);
        var etatOn = Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_State_On), culture);
        var etatOff = Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_State_Off), culture);

        sut.Open();
        Assert.Equal(etatOn, sut.VisibleItems.Single(i => i.Id == PaletteCommandId.ToggleCompactDisplay).State);

        estActive = false;
        sut.Open();
        Assert.Equal(etatOff, sut.VisibleItems.Single(i => i.Id == PaletteCommandId.ToggleCompactDisplay).State);
    }

    [Fact]
    public void EnterChoices_CommandeAChoix_PresenteLesChoixValeurEnVigueurSelectionnee()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var sut = CreerAvecChoix();
        sut.Open();
        var titreTheme = Ligne(sut, PaletteCommandId.ChooseTheme).Title;

        var entre = sut.EnterChoices(Ligne(sut, PaletteCommandId.ChooseTheme));

        Assert.True(entre);
        Assert.True(sut.IsChoosing);
        Assert.Equal(["a", "b", "c"], sut.VisibleItems.Select(i => i.ChoiceId));
        Assert.All(sut.VisibleItems, i => Assert.Equal(PaletteCommandId.ChooseTheme, i.Id));
        Assert.Equal("b", sut.CurrentItem!.ChoiceId);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_State_Current), culture), sut.CurrentItem.State);
        Assert.All(sut.VisibleItems.Where(i => i.ChoiceId != "b"), i => Assert.Equal(string.Empty, i.State));
        Assert.Equal(titreTheme, sut.Heading);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_ChoiceHint), culture), sut.Hint);
    }

    [Fact]
    public void EnterChoices_CommandeSansChoix_RetourneFaux()
    {
        var sut = CreerAvecChoix();
        sut.Open();
        var idsAvant = sut.VisibleItems.Select(i => i.Id).ToList();

        var entre = sut.EnterChoices(Ligne(sut, PaletteCommandId.FilterByPeriod));

        Assert.False(entre);
        Assert.False(sut.IsChoosing);
        Assert.Equal(idsAvant, sut.VisibleItems.Select(i => i.Id));
    }

    [Fact]
    public void OpenChoices_OpensSecondLevelOnCurrentChoice()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var sut = CreerAvecChoix();

        var ouvert = sut.OpenChoices(PaletteCommandId.ChooseTheme);

        Assert.True(ouvert);
        Assert.True(sut.IsChoosing);
        Assert.Equal(["a", "b", "c"], sut.VisibleItems.Select(i => i.ChoiceId));
        Assert.All(sut.VisibleItems, i => Assert.Equal(PaletteCommandId.ChooseTheme, i.Id));
        Assert.Equal("b", sut.CurrentItem!.ChoiceId);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_State_Current), culture), sut.CurrentItem.State);
    }

    [Fact]
    public void OpenChoices_UnavailableCommand_ReturnsFalse()
    {
        var sut = new CommandPaletteViewModel(
            id => id != PaletteCommandId.ChooseTheme,
            CultureInfo.GetCultureInfo("fr"),
            null,
            id => id == PaletteCommandId.ChooseTheme ? ChoixDeTest : null);

        var ouvert = sut.OpenChoices(PaletteCommandId.ChooseTheme);

        Assert.False(ouvert);
        Assert.False(sut.IsChoosing);
    }

    [Fact]
    public void Type_AuSecondNiveau_FiltreLesChoix()
    {
        var sut = CreerAvecChoix();
        sut.Open();
        sut.EnterChoices(Ligne(sut, PaletteCommandId.ChooseTheme));

        sut.Type("dra");

        var ligne = Assert.Single(sut.VisibleItems);
        Assert.Equal("b", ligne.ChoiceId);
        Assert.Equal(0, sut.SelectedIndex);
    }

    [Fact]
    public void LeaveChoices_RevientAuxCommandesCommandeQuitteeSelectionnee()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var sut = CreerAvecChoix();
        sut.Open();
        var idsApresOpen = sut.VisibleItems.Select(i => i.Id).ToList();
        sut.EnterChoices(Ligne(sut, PaletteCommandId.ChooseTheme));
        sut.Type("m");

        var sorti = sut.LeaveChoices();

        Assert.True(sorti);
        Assert.False(sut.IsChoosing);
        Assert.Equal(string.Empty, sut.Query);
        Assert.Equal(PaletteCommandId.ChooseTheme, sut.CurrentCommand);
        Assert.Equal(idsApresOpen, sut.VisibleItems.Select(i => i.Id));
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Title), culture), sut.Heading);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_TypeHint), culture), sut.Hint);
        Assert.False(sut.LeaveChoices());
    }

    [Fact]
    public void Open_ApresUnSecondNiveau_RepartDuPremierNiveau()
    {
        var sut = CreerAvecChoix();
        sut.Open();
        sut.EnterChoices(Ligne(sut, PaletteCommandId.ChooseTheme));

        sut.Open();

        Assert.False(sut.IsChoosing);
        Assert.Contains(sut.VisibleItems, i => i.Id == PaletteCommandId.FilterByPeriod);
        Assert.All(sut.VisibleItems, i => Assert.Null(i.ChoiceId));
    }

    [Fact]
    public void Open_CommandesRecentesEnTetePuisOrdreDuCatalogue()
    {
        var sut = new CommandPaletteViewModel(_ => true, CultureInfo.GetCultureInfo("fr"),
            null, null, () => [PaletteCommandId.SortBy, PaletteCommandId.Paste]);

        sut.Open();

        Assert.Equal(PaletteCommandId.SortBy, sut.VisibleItems[0].Id);
        Assert.Equal(PaletteCommandId.Paste, sut.VisibleItems[1].Id);
        Assert.Equal(
            ShortcutCatalog.PaletteCommands.Select(c => c.Id)
                .Where(id => id is not (PaletteCommandId.SortBy or PaletteCommandId.Paste)),
            sut.VisibleItems.Skip(2).Select(i => i.Id));
        Assert.Equal(0, sut.SelectedIndex);
    }

    [Fact]
    public void Open_CommandeRecenteIndisponible_Absente()
    {
        var sut = new CommandPaletteViewModel(id => id != PaletteCommandId.Paste, CultureInfo.GetCultureInfo("fr"),
            null, null, () => [PaletteCommandId.SortBy, PaletteCommandId.Paste]);

        sut.Open();

        Assert.Equal(PaletteCommandId.SortBy, sut.VisibleItems[0].Id);
        Assert.DoesNotContain(sut.VisibleItems, i => i.Id == PaletteCommandId.Paste);
    }

    [Fact]
    public void Type_LesRecentesRestentEnTete()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var sut = new CommandPaletteViewModel(_ => true, culture,
            null, null, () => [PaletteCommandId.ResetFilters]);

        sut.Open();
        sut.Type(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Category_Filters), culture)!);

        Assert.True(sut.VisibleItems.Count > 1);
        Assert.Equal(PaletteCommandId.ResetFilters, sut.VisibleItems[0].Id);
    }
}
