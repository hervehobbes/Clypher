using System.IO;
using System.Windows.Media.Imaging;

namespace Clypher.Services;

/// <summary>
/// Décode les octets d'une entrée image en bitmap gelé destiné à l'aperçu au
/// survol. Le décodage est sous-échantillonné : une capture 4000 × 3000 n'a pas
/// à être décodée en entier pour un aperçu de 400 px de large.
/// </summary>
internal static class ImagePreviewDecoder
{
    /// <summary>Boîte de décodage, en pixels. Le double de la boîte d'affichage
    /// (400 × 300, fixée en XAML) : marge pour un écran à 200 % de mise à l'échelle,
    /// où 400 px logiques valent 800 px physiques.</summary>
    public const int DecodeMaxWidth = 800;
    public const int DecodeMaxHeight = 600;

    /// <summary>
    /// Largeur à passer à <see cref="BitmapImage.DecodePixelWidth"/> pour que l'image
    /// tienne dans la boîte <paramref name="maxWidth"/> × <paramref name="maxHeight"/>
    /// sans déformation (la hauteur suit, WPF conserve le ratio).
    /// Retourne <c>0</c> — « ne pas sous-échantillonner » au sens de WPF — quand
    /// l'image tient déjà dans la boîte ou que ses dimensions sont inexploitables.
    /// </summary>
    public static int ComputeDecodeWidth(int pixelWidth, int pixelHeight, int maxWidth, int maxHeight)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || maxWidth <= 0 || maxHeight <= 0) return 0;

        var scale = Math.Min((double)maxWidth / pixelWidth, (double)maxHeight / pixelHeight);
        if (scale >= 1.0) return 0;

        // Un rapport d'aspect extrême (ex. 10000 × 1) ferait tomber la plus petite
        // dimension sous 1 pixel. On préfère alors ne pas sous-échantillonner du tout
        // plutôt que de demander à WPF une hauteur nulle — même précaution que
        // ThumbnailGenerator.TryGenerate, résolue ici dans l'autre sens :
        // ces images-là sont étroites, donc légères à décoder en entier.
        if (scale < 1.0 / Math.Min(pixelWidth, pixelHeight)) return 0;

        return Math.Max(1, (int)Math.Round(pixelWidth * scale));
    }

    /// <summary>
    /// Décode <paramref name="data"/> en bitmap gelé (partageable entre threads),
    /// sous-échantillonné à la boîte de décodage. Retourne <c>null</c> — après
    /// journalisation — si les octets ne sont pas une image exploitable.
    /// </summary>
    public static BitmapSource? TryDecode(
        byte[]? data, int maxWidth = DecodeMaxWidth, int maxHeight = DecodeMaxHeight)
    {
        if (data is not { Length: > 0 }) return null;

        try
        {
            int decodeWidth;
            using (var probe = new MemoryStream(data))
            {
                // DelayCreation + Cache None : on ne lit que l'en-tête, pas les pixels.
                var frame = BitmapDecoder
                    .Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None)
                    .Frames[0];
                decodeWidth = ComputeDecodeWidth(frame.PixelWidth, frame.PixelHeight, maxWidth, maxHeight);
            }

            using var source = new MemoryStream(data);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
            image.StreamSource = source;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("preview", ex);
            return null;
        }
    }
}
