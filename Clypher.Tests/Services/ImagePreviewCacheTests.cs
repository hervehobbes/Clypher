using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class ImagePreviewCacheTests
{
    [Fact]
    public void TryGet_IdAbsent_RetourneFaux()
    {
        var cache = new ImagePreviewCache(3);

        Assert.False(cache.TryGet(1, out var image));
        Assert.Null(image);
    }

    [Fact]
    public void TryGet_ApresSet_RendLaMemeInstance()
    {
        var cache = new ImagePreviewCache(3);
        var stored = CreateBitmap();
        cache.Set(1, stored);

        Assert.True(cache.TryGet(1, out var image));
        Assert.Same(stored, image);
    }

    [Fact]
    public void Set_MemeIdDeuxFois_NeGonflePasLeCache()
    {
        var cache = new ImagePreviewCache(3);
        cache.Set(1, CreateBitmap());
        var second = CreateBitmap();
        cache.Set(1, second);

        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGet(1, out var image));
        Assert.Same(second, image);
    }

    [Fact]
    public void Set_AuDelaDeLaCapacite_EvinceLePlusAncien()
    {
        var cache = new ImagePreviewCache(2);
        cache.Set(1, CreateBitmap());
        cache.Set(2, CreateBitmap());
        cache.Set(3, CreateBitmap());

        Assert.Equal(2, cache.Count);
        Assert.False(cache.TryGet(1, out _));
        Assert.True(cache.TryGet(2, out _));
        Assert.True(cache.TryGet(3, out _));
    }

    [Fact]
    public void TryGet_RafraichitLaRecence()
    {
        var cache = new ImagePreviewCache(2);
        cache.Set(1, CreateBitmap());
        cache.Set(2, CreateBitmap());

        cache.TryGet(1, out _);   // 1 redevient le plus récent, 2 le plus ancien
        cache.Set(3, CreateBitmap());

        Assert.True(cache.TryGet(1, out _));
        Assert.False(cache.TryGet(2, out _));
    }

    private static BitmapSource CreateBitmap()
    {
        var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
        bitmap.Freeze();
        return bitmap;
    }
}
