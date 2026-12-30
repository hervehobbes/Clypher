using System.Globalization;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;
using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

/// <summary>
/// Choix du second niveau de la palette de commandes : la liste des thèmes, « Suivre
/// le système » en tête, valeur en vigueur marquée. Aucun libellé écrit en dur
/// (règle 9) : les valeurs attendues se lisent par Strings.ResourceManager.GetString.
/// </summary>
public class PaletteChoicesTests
{
    [Fact]
    public void Themes_SuivreLeSystemeEnTetePuisLesThemes()
    {
        var culture = CultureInfo.GetCultureInfo("fr");

        var choix = PaletteChoices.Themes("Nord", culture);

        var systeme = choix[0];
        Assert.Equal("System", systeme.Id);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.Settings_Theme_FollowSystem), culture), systeme.Title);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.Settings_Theme_FollowSystem), CultureInfo.InvariantCulture), systeme.NeutralTitle);
        Assert.Equal(ThemePalette.Themes.Select(t => t.Id), choix.Skip(1).Select(c => c.Id));
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("Nord", enVigueur.Id);
    }

    [Fact]
    public void Themes_PreferenceInconnue_SuivreLeSystemeEnVigueur()
    {
        var choix = PaletteChoices.Themes("ThemeInexistant", CultureInfo.GetCultureInfo("fr"));

        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("System", enVigueur.Id);
    }

    [Fact]
    public void Groups_UnChoixParGroupeLeGroupePartageEnVigueur()
    {
        var groupes = new[]
        {
            new ClipGroup { Id = 3, Name = "Travail" },
            new ClipGroup { Id = 7, Name = "Perso" },
        };

        var choix = PaletteChoices.Groups(groupes, currentGroupId: 7);

        Assert.Equal(["3", "7"], choix.Select(c => c.Id));
        Assert.Equal(["Travail", "Perso"], choix.Select(c => c.Title));
        Assert.Equal(["Travail", "Perso"], choix.Select(c => c.NeutralTitle));
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("7", enVigueur.Id);
    }

    [Fact]
    public void Groups_SelectionSansGroupe_AucunEnVigueur()
    {
        var groupes = new[]
        {
            new ClipGroup { Id = 3, Name = "Travail" },
            new ClipGroup { Id = 7, Name = "Perso" },
        };

        var choix = PaletteChoices.Groups(groupes, currentGroupId: null);

        Assert.DoesNotContain(choix, c => c.IsCurrent);
    }

    [Fact]
    public void Workspaces_MarksActiveAndResolvesDefaultName()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var workspaces = new[]
        {
            new Workspace { Id = Workspace.DefaultId },
            new Workspace { Id = 2, Name = "Tests" },
        };

        var choix = PaletteChoices.Workspaces(workspaces, activeId: 2, uiCulture: culture);

        Assert.Equal(["1", "2"], choix.Select(c => c.Id));
        Assert.Equal(Strings.ResourceManager.GetString("Common_Workspace_Default", culture), choix[0].Title);
        Assert.Equal(Strings.ResourceManager.GetString("Common_Workspace_Default", CultureInfo.InvariantCulture), choix[0].NeutralTitle);
        Assert.Equal("Tests", choix[1].Title);
        Assert.Equal("Tests", choix[1].NeutralTitle);
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("2", enVigueur.Id);
    }

    [Fact]
    public void SwitchWorkspace_EndsWithNewWorkspaceChoice()
    {
        var culture = CultureInfo.GetCultureInfo("fr");
        var workspaces = new[]
        {
            new Workspace { Id = Workspace.DefaultId },
            new Workspace { Id = 2, Name = "Tests" },
        };

        var choix = PaletteChoices.SwitchWorkspace(workspaces, activeId: 2, uiCulture: culture);

        Assert.Equal(["1", "2", PaletteChoices.NewWorkspaceChoiceId], choix.Select(c => c.Id));
        var nouveau = choix[^1];
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Choice_NewWorkspace), culture), nouveau.Title);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_CommandPalette_Choice_NewWorkspace), CultureInfo.InvariantCulture), nouveau.NeutralTitle);
        Assert.False(nouveau.IsCurrent);
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("2", enVigueur.Id);
    }

    [Fact]
    public void SwitchWorkspace_SingleWorkspace_StillOffersNewWorkspace()
    {
        var workspaces = new[] { new Workspace { Id = Workspace.DefaultId } };

        var choix = PaletteChoices.SwitchWorkspace(workspaces, activeId: Workspace.DefaultId, uiCulture: CultureInfo.GetCultureInfo("fr"));

        Assert.Equal(["1", PaletteChoices.NewWorkspaceChoiceId], choix.Select(c => c.Id));
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("1", enVigueur.Id);
    }

    [Fact]
    public void Workspaces_DoesNotOfferNewWorkspace()
    {
        var workspaces = new[]
        {
            new Workspace { Id = Workspace.DefaultId },
            new Workspace { Id = 2, Name = "Tests" },
        };

        var choix = PaletteChoices.Workspaces(workspaces, activeId: 2, uiCulture: CultureInfo.GetCultureInfo("fr"));

        Assert.Equal(["1", "2"], choix.Select(c => c.Id));
        Assert.DoesNotContain(choix, c => c.Id == PaletteChoices.NewWorkspaceChoiceId);
    }

    [Fact]
    public void NewWorkspaceChoiceId_IsNotAWorkspaceId()
    {
        Assert.False(int.TryParse(PaletteChoices.NewWorkspaceChoiceId, out _));
    }

    [Fact]
    public void TagSearchModes_EtPuisOuModeEnVigueurMarque()
    {
        var culture = CultureInfo.GetCultureInfo("fr");

        var choix = PaletteChoices.TagSearchModes("Or", culture);

        Assert.Equal(["And", "Or"], choix.Select(c => c.Id));
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.TagsManagement_ComboItem_TagModeAnd), culture), choix[0].Title);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.TagsManagement_ComboItem_TagModeOr), culture), choix[1].Title);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.TagsManagement_ComboItem_TagModeAnd), CultureInfo.InvariantCulture), choix[0].NeutralTitle);
        Assert.Equal(Strings.ResourceManager.GetString(nameof(Strings.TagsManagement_ComboItem_TagModeOr), CultureInfo.InvariantCulture), choix[1].NeutralTitle);
        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("Or", enVigueur.Id);
    }

    [Fact]
    public void TagSearchModes_CasseIgnoree()
    {
        var choix = PaletteChoices.TagSearchModes("or", CultureInfo.GetCultureInfo("fr"));

        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("Or", enVigueur.Id);
    }

    [Fact]
    public void TagSearchModes_ValeurIllisible_EtEnVigueur()
    {
        var choix = PaletteChoices.TagSearchModes("Inconnu", CultureInfo.GetCultureInfo("fr"));

        var enVigueur = Assert.Single(choix, c => c.IsCurrent);
        Assert.Equal("And", enVigueur.Id);
    }
}
