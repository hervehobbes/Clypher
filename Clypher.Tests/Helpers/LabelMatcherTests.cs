using System.Globalization;
using Clypher.Helpers;

namespace Clypher.Tests.Helpers;

/// <summary>
/// Filtrage par la frappe des palettes (filtres, commandes) : sous-chaîne
/// insensible à la casse et aux diacritiques, cultures explicites (règle 9 —
/// jamais la culture ambiante, jamais une comparaison ordinale).
/// </summary>
public class LabelMatcherTests
{
    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void Matches_CasseEtDiacritiques_TrouveMalgresLaForme(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        // Taper « periode » doit trouver « Période » : casse ET accent ignorés.
        Assert.True(LabelMatcher.Matches("Période", "periode", culture));
        Assert.True(LabelMatcher.Matches("Période", "PERIODE", culture));
        Assert.True(LabelMatcher.Matches("PÉRIODE", "periode", culture));
        Assert.True(LabelMatcher.Matches("periode", "PÉRIODE", culture));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void Matches_DiacritiquesCotesQueryEtLibelle_TrouveDansLesDeuxSens(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.Matches("Ecole", "École", culture));
        Assert.True(LabelMatcher.Matches("École", "ecole", culture));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void Matches_SousChaine_TrouveNAimporteQuellePosition(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.Matches("Configuration", "figu", culture));
        Assert.True(LabelMatcher.Matches("Visual Studio Code", "studio", culture));
        Assert.True(LabelMatcher.Matches("Café", "af", culture));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void Matches_RequeteVide_TrouveTout(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.Matches("N'importe quoi", "", culture));
        Assert.True(LabelMatcher.Matches(string.Empty, "", culture));
        Assert.True(LabelMatcher.Matches(null!, "", culture));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void Matches_AucuneCorrespondance_RetourneFaux(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.False(LabelMatcher.Matches("Période", "xyz", culture));
        Assert.False(LabelMatcher.Matches("Text", "texte plus long que le libellé", culture));
        Assert.False(LabelMatcher.Matches(string.Empty, "a", culture));
        Assert.False(LabelMatcher.Matches(null!, "a", culture));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MatchesAllWords_ChaqueMotDoitEtreTrouve(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        // Les mots sont trouvés dans le désordre, chacun devant apparaître.
        Assert.True(LabelMatcher.MatchesAllWords("pref comp", culture, "Préférences : Affichage compact", ""));
        Assert.False(LabelMatcher.MatchesAllWords("pref xyz", culture, "Préférences : Affichage compact", ""));
        Assert.True(LabelMatcher.MatchesAllWords("compact pref", culture, "Préférences : Affichage compact", ""));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MatchesAllWords_MotTrouveDansLeLibelleAlternatif(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.MatchesAllWords("theme", culture, "Apparence", "Theme"));
        Assert.True(LabelMatcher.MatchesAllWords("appar theme", culture, "Apparence", "Theme"));
        Assert.False(LabelMatcher.MatchesAllWords("theme", culture, "Apparence", "Couleur"));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MatchesAllWords_RequeteVideOuBlanche_TrouveTout(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.MatchesAllWords("", culture, "Période", "Period"));
        Assert.True(LabelMatcher.MatchesAllWords("   ", culture, "Période", "Period"));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MatchesAllWords_MotAuMilieuDUnMot_NeCorrespondPas(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.False(LabelMatcher.MatchesAllWords("tri", culture, "Coller toutes les entrées sélectionnées", "Paste all selected entries"));
        Assert.False(LabelMatcher.MatchesAllWords("lection", culture, "Coller l'entrée sélectionnée", "Paste the selected entry"));
        Assert.True(LabelMatcher.MatchesAllWords("tri", culture, "Filtres : Inverser le sens du tri", "Filters: Reverse sort direction"));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MatchesAllWords_DebutDeMotApresPonctuationOuAccent(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.True(LabelMatcher.MatchesAllWords("entree", culture, "Coller l'entrée sélectionnée", ""));
        Assert.True(LabelMatcher.MatchesAllWords("image", culture, "Modifier (texte) / prévisualiser (image)", ""));
        Assert.True(LabelMatcher.MatchesAllWords("epin", culture, "Épingler / désépingler", ""));
        Assert.True(LabelMatcher.MatchesAllWords("filters: rev", culture, "Filtres : Inverser le sens du tri", "Filters: Reverse sort direction"));
    }
}
