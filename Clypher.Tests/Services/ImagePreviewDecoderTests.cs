using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class ImagePreviewDecoderTests
{
    // Boîte de décodage réelle du produit (cf. ImagePreviewDecoder).
    private const int MaxWidth = 800;
    private const int MaxHeight = 600;

    [Theory]
    // Tient déjà dans la boîte : pas de sous-échantillonnage.
    [InlineData(400, 300, 0)]
    [InlineData(800, 600, 0)]
    // Paysage : c'est la largeur qui contraint.
    [InlineData(4000, 1000, 800)]
    // Portrait : c'est la hauteur qui contraint (4000 × 0,15 = 600).
    [InlineData(1000, 4000, 150)]
    // Carré : la hauteur contraint (600 / 1600 = 0,375).
    [InlineData(1600, 1600, 600)]
    public void ComputeDecodeWidth_RespecteLaBoite(int pixelWidth, int pixelHeight, int expected)
    {
        var width = ImagePreviewDecoder.ComputeDecodeWidth(pixelWidth, pixelHeight, MaxWidth, MaxHeight);

        Assert.Equal(expected, width);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-5, 100)]
    [InlineData(100, -5)]
    public void ComputeDecodeWidth_DimensionsInexploitables_RetourneZero(int pixelWidth, int pixelHeight)
    {
        var width = ImagePreviewDecoder.ComputeDecodeWidth(pixelWidth, pixelHeight, MaxWidth, MaxHeight);

        Assert.Equal(0, width);
    }

    [Fact]
    public void ComputeDecodeWidth_RatioExtreme_NeSousEchantillonnePas()
    {
        // 10000 × 1 : sous-échantillonner ferait tomber la hauteur à 0 pixel.
        var width = ImagePreviewDecoder.ComputeDecodeWidth(10_000, 1, MaxWidth, MaxHeight);

        Assert.Equal(0, width);
    }

    [Fact]
    public void TryDecode_PetiteImage_DecodeATaillleReelle()
    {
        var image = ImagePreviewDecoder.TryDecode(CreatePngBytes(120, 90));

        Assert.NotNull(image);
        Assert.Equal(120, image.PixelWidth);
        Assert.Equal(90, image.PixelHeight);
    }

    [Fact]
    public void TryDecode_GrandeImage_SousEchantillonneDansLaBoite()
    {
        var image = ImagePreviewDecoder.TryDecode(CreatePngBytes(2000, 1000));

        Assert.NotNull(image);
        Assert.Equal(800, image.PixelWidth);
        Assert.True(image.PixelHeight <= MaxHeight, $"hauteur {image.PixelHeight} hors boîte");
    }

    [Fact]
    public void TryDecode_ResultatGele_PartageableEntreThreads()
    {
        var image = ImagePreviewDecoder.TryDecode(CreatePngBytes(40, 40));

        Assert.NotNull(image);
        Assert.True(image.IsFrozen);
    }

    [Fact]
    public void TryDecode_OctetsInvalides_RetourneNullSansLever()
    {
        var image = ImagePreviewDecoder.TryDecode([1, 2, 3, 4, 5]);

        Assert.Null(image);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new byte[0])]
    public void TryDecode_AucuneDonnee_RetourneNull(byte[]? data)
    {
        Assert.Null(ImagePreviewDecoder.TryDecode(data));
    }

    private static byte[] CreatePngBytes(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
