using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class DittoFormatSelectorTests
{
    private static readonly string[] TexteAvecHtml = ["CF_TEXT", "CF_UNICODETEXT", "HTML Format"];
    private static readonly string[] TexteSeul = ["CF_TEXT", "CF_UNICODETEXT"];
    private static readonly string[] ImageEtTexte = ["CF_DIB", "PNG", "CF_TEXT", "CF_UNICODETEXT", "HTML Format"];
    private static readonly string[] ImageSeule = ["CF_DIB", "PNG"];
    private static readonly string[] FichiersSeuls = ["CF_HDROP"];
    private static readonly string[] ImageEtUnicodeText = ["CF_DIB", "CF_UNICODETEXT"];
    private static readonly string[] BitmapSeul = ["CF_DIB"];
    private static readonly string[] FichiersMinuscules = ["cf_hdrop"];

    [Fact]
    public void Select_TexteAvecHtml_RetourneUnicodeText()
    {
        // Combinaison réelle de la base : 226 clips.
        var result = DittoFormatSelector.Select(
            TexteAvecHtml);
        Assert.Equal(("CF_UNICODETEXT", ContentType.Text), result);
    }

    [Fact]
    public void Select_TexteSeul_RetourneUnicodeText()
    {
        // Combinaison réelle de la base : 178 clips.
        var result = DittoFormatSelector.Select(TexteSeul);
        Assert.Equal(("CF_UNICODETEXT", ContentType.Text), result);
    }

    [Fact]
    public void Select_ImageAvecTexte_RetournePng()
    {
        // Combinaison réelle de la base : 87 clips. L'ordre de la capture
        // Clypher (Files > Image > Text) fait de ces clips des images.
        var result = DittoFormatSelector.Select(
            ImageEtTexte);
        Assert.Equal(("PNG", ContentType.Image), result);
    }

    [Fact]
    public void Select_ImageSeule_RetournePng()
    {
        // Combinaison réelle de la base : 6 clips.
        var result = DittoFormatSelector.Select(ImageSeule);
        Assert.Equal(("PNG", ContentType.Image), result);
    }

    [Fact]
    public void Select_Fichiers_RetourneHdrop()
    {
        // Combinaison réelle de la base : 5 clips.
        var result = DittoFormatSelector.Select(FichiersSeuls);
        Assert.Equal(("CF_HDROP", ContentType.Files), result);
    }

    [Fact]
    public void Select_DibSansPng_RetombeSurLeTexte()
    {
        // CF_DIB n'est jamais lu : pas de PNG, pas d'image — le texte évite
        // de perdre le clip.
        var result = DittoFormatSelector.Select(ImageEtUnicodeText);
        Assert.Equal(("CF_UNICODETEXT", ContentType.Text), result);
    }

    [Fact]
    public void ContainsHtml_CasseIgnoree_Vrai()
    {
        Assert.True(DittoFormatSelector.ContainsHtml(["CF_UNICODETEXT", "html format"]));
    }

    [Fact]
    public void ContainsHtml_SansHtml_Faux()
    {
        Assert.False(DittoFormatSelector.ContainsHtml(TexteSeul));
    }

    [Fact]
    public void Select_DibSeul_RetourneNull()
    {
        Assert.Null(DittoFormatSelector.Select(BitmapSeul));
    }

    [Fact]
    public void Select_AucunFormat_RetourneNull()
    {
        Assert.Null(DittoFormatSelector.Select(Array.Empty<string>()));
    }

    [Fact]
    public void Select_NomEnMinuscules_EstReconnu()
    {
        // L'index Data_ParentId_Format de Ditto est COLLATE NOCASE.
        var result = DittoFormatSelector.Select(FichiersMinuscules);
        Assert.Equal(("CF_HDROP", ContentType.Files), result);
    }
}
