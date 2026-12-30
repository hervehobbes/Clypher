using Clypher.Models;

namespace Clypher.Tests.Models;

public class HtmlClipboardContentTests
{
    [Fact]
    public void Normalize_Null_RendNull()
    {
        Assert.Null(HtmlClipboardContent.Normalize(null));
    }

    [Fact]
    public void Normalize_ChaineVide_RendNull()
    {
        Assert.Null(HtmlClipboardContent.Normalize(string.Empty));
    }

    [Fact]
    public void Normalize_SansZero_RendLaChaineTelleQuelle()
    {
        var fragment = "Version:0.9\r\nStartHTML:0000000185\r\n<html><body><b>café</b></body></html>";

        Assert.Equal(fragment, HtmlClipboardContent.Normalize(fragment));
    }

    [Fact]
    public void Normalize_ZeroEtRemplissage_CoupeAuPremierZero()
    {
        Assert.Equal("<b>x</b>", HtmlClipboardContent.Normalize("<b>x</b>\0\0garbage"));
    }

    [Fact]
    public void Normalize_ZeroEnTete_RendNull()
    {
        Assert.Null(HtmlClipboardContent.Normalize("\0<b>x</b>"));
    }

    [Fact]
    public void CanPasteWith_TexteInchange_Vrai()
    {
        Assert.True(HtmlClipboardContent.CanPasteWith("hello", "hello", plainText: false));
    }

    [Fact]
    public void CanPasteWith_TexteSeulDemande_Faux()
    {
        Assert.False(HtmlClipboardContent.CanPasteWith("hello", "hello", plainText: true));
    }

    [Fact]
    public void CanPasteWith_TexteTransforme_Faux()
    {
        Assert.False(HtmlClipboardContent.CanPasteWith("hello", "HELLO", plainText: false));
    }

    [Fact]
    public void CanPasteWith_ComparaisonOrdinale_Faux()
    {
        // É précomposé contre e suivi de l'accent combinant : même rendu, code points
        // différents — seul l'ordinal les distingue, une comparaison culturelle les
        // jugerait égaux et collerait un HTML qui ne correspond plus au texte.
        const string original = "\u00E9";
        const string pasted = "e\u0301";

        Assert.False(HtmlClipboardContent.CanPasteWith(original, pasted, plainText: false));
    }
}
