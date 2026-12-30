using System.Globalization;
using Clypher.Resources;
using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

/// <summary>
/// Catalogue des lignes de l'aide F1 (unicité des touches, arguments touche /
/// description dans le bon ordre, résolution par section dans la culture
/// demandée) et des commandes de la palette (couverture des identifiants,
/// raccourcis documentés, préfixes des clés). Aucune comparaison de libellé
/// écrit en dur (règle 9) : les valeurs attendues se lisent par
/// Strings.ResourceManager.GetString.
/// </summary>
public class ShortcutCatalogTests
{
    [Fact]
    public void HelpLines_ChaqueToucheNApparaitQuUneFois()
    {
        var touchesEnDouble = ShortcutCatalog.HelpLines
            .GroupBy(l => l.KeyResource)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Empty(touchesEnDouble);
    }

    [Fact]
    public void HelpLines_ToucheEtDescriptionNeSontPasInversees()
    {
        var inversees = ShortcutCatalog.HelpLines
            .Where(l => !l.KeyResource.StartsWith("QuickSearch_Help_Key_", StringComparison.Ordinal)
                || !l.DescriptionResource.StartsWith("QuickSearch_Help_Desc_", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(inversees);
    }

    [Theory]
    [InlineData("fr", "en")]
    [InlineData("en", "fr")]
    public void Rows_ResoutLaSectionDemandeeDansLaCultureDonnee(string demandee, string temoin)
    {
        var cultureDemandee = CultureInfo.GetCultureInfo(demandee);
        var cultureTemoin = CultureInfo.GetCultureInfo(temoin);

        var descriptions = ShortcutCatalog.Rows(ShortcutHelpSection.Window, cultureDemandee)
            .Select(r => r.Description)
            .ToList();

        Assert.Contains(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_Help_Desc_F1), cultureDemandee), descriptions);
        Assert.DoesNotContain(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_Help_Desc_F1), cultureTemoin), descriptions);
        Assert.DoesNotContain(Strings.ResourceManager.GetString(nameof(Strings.QuickSearch_Help_Desc_CtrlF), cultureDemandee), descriptions);
    }

    [Fact]
    public void PaletteCommands_CouvrentChaqueIdentifiantUneFoisExactement()
    {
        var attendus = Enum.GetValues<PaletteCommandId>().Order().ToList();
        var trouves = ShortcutCatalog.PaletteCommands.Select(c => c.Id).Order().ToList();

        Assert.Equal(attendus, trouves);
    }

    [Fact]
    public void PaletteCommands_RaccourciToujoursDocumenteDansLAideF1()
    {
        var clesAide = ShortcutCatalog.HelpLines.Select(l => l.KeyResource).ToHashSet();

        var nonDocumentes = ShortcutCatalog.PaletteCommands
            .Where(c => c.ShortcutResource is not null && !clesAide.Contains(c.ShortcutResource))
            .Select(c => c.ShortcutResource)
            .ToList();

        Assert.Empty(nonDocumentes);
    }

    [Fact]
    public void PaletteCommands_ClesDuBonPrefixe()
    {
        var mauvaises = ShortcutCatalog.PaletteCommands
            .Where(c => !c.LabelResource.StartsWith("QuickSearch_CommandPalette_Cmd_", StringComparison.Ordinal)
                || (c.ShortcutResource is not null && !c.ShortcutResource.StartsWith("QuickSearch_Help_Key_", StringComparison.Ordinal)))
            .Select(c => c.LabelResource)
            .ToList();

        Assert.Empty(mauvaises);
    }
}
