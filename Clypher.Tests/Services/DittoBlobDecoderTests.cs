using System.Text;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class DittoBlobDecoderTests
{
    [Fact]
    public void DecodeUnicodeText_TexteAvecTerminateur_RetourneLeTexte()
    {
        Assert.Equal("Bonjour", DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("Bonjour\0")));
    }

    [Fact]
    public void DecodeUnicodeText_TexteSansTerminateur_RetourneLeTexte()
    {
        Assert.Equal("Bonjour", DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("Bonjour")));
    }

    [Fact]
    public void DecodeUnicodeText_BlobVide_RetourneNull()
    {
        Assert.Null(DittoBlobDecoder.DecodeUnicodeText([]));
    }

    [Fact]
    public void DecodeUnicodeText_BlobDUnOctet_RetourneNull()
    {
        // Longueur impaire : l'octet traînant est ignoré, il ne reste rien.
        Assert.Null(DittoBlobDecoder.DecodeUnicodeText([0x41]));
    }

    [Fact]
    public void DecodeUnicodeText_BlobReduitAuTerminateur_RetourneNull()
    {
        Assert.Null(DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("\0")));
    }

    [Fact]
    public void DecodeUnicodeText_PlusieursTerminateursDeFin_TousRetires()
    {
        Assert.Equal("Bonjour", DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("Bonjour\0\0\0")));
    }

    [Fact]
    public void DecodeUnicodeText_TexteAccentue_PreserveLesAccents()
    {
        Assert.Equal("Éàïœ", DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("Éàïœ\0")));
    }

    [Fact]
    public void DecodeUnicodeText_TexteMultiligne_PreserveLesSautsDeLigne()
    {
        Assert.Equal("ligne 1\r\nligne 2\nligne 3", DittoBlobDecoder.DecodeUnicodeText(
            Encoding.Unicode.GetBytes("ligne 1\r\nligne 2\nligne 3\0")));
    }

    [Fact]
    public void DecodeHtml_Utf8AvecTerminateur_RetourneLeFragment()
    {
        // Ditto range le HGLOBAL brut du presse-papiers : de l'UTF-8 terminé par un nul.
        Assert.Equal("<b>Été</b>", DittoBlobDecoder.DecodeHtml(
            Encoding.UTF8.GetBytes("<b>Été</b>\0")));
    }

    [Fact]
    public void DecodeHtml_BlobVide_RetourneNull()
    {
        Assert.Null(DittoBlobDecoder.DecodeHtml([]));
    }

    [Fact]
    public void DecodeFileDrop_UnFichierWide_RetourneLeChemin()
    {
        var blob = ConstruireFileDrop(wide: true, @"C:\Temp\rapport.pdf");
        Assert.Equal(@"C:\Temp\rapport.pdf", DittoBlobDecoder.DecodeFileDrop(blob));
    }

    [Fact]
    public void DecodeFileDrop_TroisFichiersWide_RetourneLesCheminsJoints()
    {
        // Un clip CF_HDROP porte souvent plusieurs fichiers (5 et 2 dans la
        // base réelle) : la boucle doit parcourir toute la liste.
        var blob = ConstruireFileDrop(wide: true,
            @"C:\Temp\a.txt", @"C:\Temp\b.txt", @"C:\Temp\c.txt");
        Assert.Equal("C:\\Temp\\a.txt\nC:\\Temp\\b.txt\nC:\\Temp\\c.txt",
            DittoBlobDecoder.DecodeFileDrop(blob));
    }

    [Fact]
    public void DecodeFileDrop_UnFichierAnsi_RetourneLeChemin()
    {
        // fWide = 0 : filet de sécurité, jamais rencontré dans la base réelle.
        var blob = ConstruireFileDrop(wide: false, @"C:\Temp\a.txt");
        Assert.Equal(@"C:\Temp\a.txt", DittoBlobDecoder.DecodeFileDrop(blob));
    }

    [Fact]
    public void DecodeFileDrop_ListeVide_RetourneNull()
    {
        var blob = ConstruireFileDrop(wide: true);
        Assert.Null(DittoBlobDecoder.DecodeFileDrop(blob));
    }

    [Fact]
    public void DecodeFileDrop_BlobTropCourt_RetourneNull()
    {
        // Moins de 20 octets : pas même la place de la struct DROPFILES.
        var blob = new byte[10];
        Assert.Null(DittoBlobDecoder.DecodeFileDrop(blob));
    }

    [Fact]
    public void DecodeFileDrop_PFilesAberrant_RetourneNull()
    {
        var blob = ConstruireFileDrop(wide: true, @"C:\Temp\a.txt");
        BitConverter.GetBytes(9999).CopyTo(blob, 0);
        Assert.Null(DittoBlobDecoder.DecodeFileDrop(blob));
    }

    /// <summary>
    /// Construit un blob CF_HDROP : struct DROPFILES de 20 octets suivie des
    /// chemins, chacun terminé par un nul, puis le terminateur de liste.
    /// </summary>
    private static byte[] ConstruireFileDrop(bool wide, params string[] chemins)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(20);                 // pFiles
        writer.Write(0);                  // pt.X (ignoré)
        writer.Write(0);                  // pt.Y (ignoré)
        writer.Write(0);                  // fNC (ignoré)
        writer.Write(wide ? 1 : 0);       // fWide

        var encodage = wide ? Encoding.Unicode : Encoding.Latin1;
        foreach (var chemin in chemins)
            writer.Write(encodage.GetBytes(chemin + "\0"));
        writer.Write(encodage.GetBytes("\0")); // terminateur de liste (double nul)

        writer.Flush();
        return stream.ToArray();
    }
}
