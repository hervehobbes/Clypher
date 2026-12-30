using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

/// <summary>
/// Commandes récentes de la palette : enregistrement (passage en tête sans doublon,
/// troncation à cinq) et lecture depuis settings.json (noms de valeurs de
/// PaletteCommandId, un nom inconnu est ignoré).
/// </summary>
public class RecentPaletteCommandsTests
{
    [Fact]
    public void Record_CommandeNouvelle_PasseEnTete()
    {
        var enregistrees = RecentPaletteCommands.Record(
            [nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.Delete)],
            PaletteCommandId.SortBy);

        Assert.Equal(
            [nameof(PaletteCommandId.SortBy), nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.Delete)],
            enregistrees);
    }

    [Fact]
    public void Record_CommandeDejaPresente_RemonteSansDoublon()
    {
        var enregistrees = RecentPaletteCommands.Record(
            [nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.SortBy), nameof(PaletteCommandId.Delete)],
            PaletteCommandId.SortBy);

        Assert.Equal(
            [nameof(PaletteCommandId.SortBy), nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.Delete)],
            enregistrees);
    }

    [Fact]
    public void Record_ListePleine_GardeLesPlusRecentes()
    {
        var enregistrees = RecentPaletteCommands.Record(
            [nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.Delete), nameof(PaletteCommandId.SortBy),
             nameof(PaletteCommandId.ResetFilters), nameof(PaletteCommandId.ShowHelp)],
            PaletteCommandId.Quit);

        Assert.Equal(
            [nameof(PaletteCommandId.Quit), nameof(PaletteCommandId.Paste), nameof(PaletteCommandId.Delete),
             nameof(PaletteCommandId.SortBy), nameof(PaletteCommandId.ResetFilters)],
            enregistrees);
        Assert.Equal(RecentPaletteCommands.Capacity, enregistrees.Count);
    }

    [Fact]
    public void Parse_NomInconnu_Ignore()
    {
        var lues = RecentPaletteCommands.Parse(
            [nameof(PaletteCommandId.Paste), "CommandeRetiree", "9999", nameof(PaletteCommandId.SortBy)]);

        Assert.Equal([PaletteCommandId.Paste, PaletteCommandId.SortBy], lues);
    }
}
