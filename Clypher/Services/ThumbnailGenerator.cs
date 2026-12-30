using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clypher.Services;

/// <summary>
/// Réduit les octets d'une image en vignette PNG pour la liste. Même chaîne pour
/// la capture et pour les imports (Ditto, JSON) : une vignette produite ici est
/// indiscernable de celle d'une entrée capturée. Rend <c>null</c> — après
/// journalisation — sur des octets qui ne sont pas une image exploitable.
/// </summary>
internal static class ThumbnailGenerator
{
    /// <summary>
    /// Génère une vignette PNG de l'image, cadrée sur <paramref name="maxDimension"/>
    /// (garantie d'au moins 1 pixel par axe, même en rapport d'aspect extrême).
    /// Retourne <c>null</c> — après journalisation — si les octets ne sont pas
    /// une image exploitable.
    /// </summary>
    public static byte[]? TryGenerate(byte[] imageData, int maxDimension = 48)
    {
        try
        {
            using var input = new MemoryStream(imageData);
            var frame = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

            if (converted.PixelWidth <= 0 || converted.PixelHeight <= 0)
            {
                return null;
            }

            var scale = Math.Min(1.0, Math.Min(
                (double)maxDimension / converted.PixelWidth,
                (double)maxDimension / converted.PixelHeight));

            // Un rapport d'aspect extrême (> maxDimension:1, ex. 2000x40) ferait tomber
            // la plus petite dimension sous 1 pixel. On relève l'échelle pour garantir
            // au moins 1 pixel sur chaque axe, quitte à dépasser légèrement maxDimension
            // sur l'axe long : mieux vaut une vignette un peu large qu'aucune vignette.
            var minScale = 1.0 / Math.Min(converted.PixelWidth, converted.PixelHeight);
            scale = Math.Max(scale, minScale);

            var thumbnail = new TransformedBitmap(converted, new ScaleTransform(scale, scale));

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(thumbnail));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("thumbnail", ex);
            return null;
        }
    }
}
