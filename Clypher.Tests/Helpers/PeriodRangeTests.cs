using System.Globalization;
using Clypher.Helpers;
using Clypher.Models;

namespace Clypher.Tests.Helpers;

/// <summary>
/// Bornes de dates du filtre par période. Le jour de référence est passé en
/// paramètre, jamais lu de l'horloge : c'est ce qui rend les bornes vérifiables.
/// Elles sont locales (captured_at est écrit en heure locale) et la borne haute
/// est exclusive.
/// </summary>
public class PeriodRangeTests
{
    [Fact]
    public void Resolve_Toutes_RendDeuxBornesNulles()
    {
        var (from, toExclusive) = PeriodRange.Resolve(EntryPeriodFilter.All, new DateTime(2026, 9, 14, 15, 30, 0));

        Assert.Null(from);
        Assert.Null(toExclusive);
    }

    [Fact]
    public void Resolve_Aujourdhui_BorneSurLeJourCivilLocal()
    {
        // L'heure du jour de référence est ignorée : c'est le .Date qui l'assure.
        var (from, toExclusive) = PeriodRange.Resolve(EntryPeriodFilter.Today, new DateTime(2026, 9, 14, 15, 30, 0));

        Assert.Equal(new DateTime(2026, 9, 14, 0, 0, 0), from);
        Assert.Equal(new DateTime(2026, 9, 15, 0, 0, 0), toExclusive);
    }

    [Fact]
    public void Resolve_SeptDerniersJours_CouvreSeptJoursCivilsDontAujourdhui()
    {
        var today = new DateTime(2026, 9, 14, 15, 30, 0);

        var (from, toExclusive) = PeriodRange.Resolve(EntryPeriodFilter.Last7Days, today);

        Assert.Equal(today.Date.AddDays(-6), from);
        // Sept jours civils, pas huit : un AddDays(-7) donnerait 8.
        Assert.Equal(7, (toExclusive!.Value - from!.Value).TotalDays);
    }

    [Fact]
    public void Resolve_BorneHauteExclusive_IncluLaFinDeJournee()
    {
        var (from, toExclusive) = PeriodRange.Resolve(EntryPeriodFilter.Today, new DateTime(2026, 9, 14, 15, 30, 0));

        var finDeJournee = new DateTime(2026, 9, 14, 23, 59, 59);
        Assert.True(finDeJournee >= from);
        Assert.True(finDeJournee < toExclusive);

        var minuitSuivant = new DateTime(2026, 9, 15, 0, 0, 0);
        Assert.False(minuitSuivant < toExclusive);
    }

    [Fact]
    public void Resolve_Personnalise_BorneHauteAuLendemainDeLaDateDeFin()
    {
        var (from, toExclusive) = PeriodRange.Resolve(
            EntryPeriodFilter.Custom, new DateTime(2026, 9, 20),
            new DateTime(2026, 9, 1), new DateTime(2026, 9, 14));

        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0), from);
        // La date de fin est INCLUSE : toute la journée du 14 entre dans la plage.
        Assert.Equal(new DateTime(2026, 9, 15, 0, 0, 0), toExclusive);
    }

    [Fact]
    public void Resolve_Personnalise_MemeJour_CouvreUnJourEntier()
    {
        var jour = new DateTime(2026, 9, 14);

        var (from, toExclusive) = PeriodRange.Resolve(
            EntryPeriodFilter.Custom, new DateTime(2026, 9, 20), jour, jour);

        Assert.Equal(1, (toExclusive!.Value - from!.Value).TotalDays);
    }

    [Theory]
    // Les deux bornes sont obligatoires : une plage ouverte n'existe pas.
    [InlineData(null, null, false)]
    [InlineData("2026-09-01", null, false)]
    [InlineData(null, "2026-09-14", false)]
    [InlineData("2026-09-15", "2026-09-14", false)]
    [InlineData("2026-09-14", "2026-09-14", true)]
    [InlineData("2026-09-01", "2026-09-14", true)]
    public void IsValidCustomRange_SelonLesBornes(string? debut, string? fin, bool attendu)
    {
        var from = debut is null ? (DateTime?)null : DateTime.Parse(debut, CultureInfo.InvariantCulture);
        var to = fin is null ? (DateTime?)null : DateTime.Parse(fin, CultureInfo.InvariantCulture);

        Assert.Equal(attendu, PeriodRange.IsValidCustomRange(from, to));
    }
}
