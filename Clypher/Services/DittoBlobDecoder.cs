using System.Text;
using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Décode les blobs de la table <c>Data</c> d'une base Ditto : une méthode
/// par format retourné par <see cref="DittoFormatSelector"/>.
/// </summary>
internal static class DittoBlobDecoder
{
    /// <summary>Taille de la struct DROPFILES (pFiles + pt + fNC + fWide).</summary>
    private const int DropFilesSize = 20;

    /// <summary>
    /// Blob CF_UNICODETEXT : UTF-16LE terminé par un caractère nul. Longueur
    /// impaire → dernier octet ignoré. Retourne null si le blob est vide ou
    /// ne contient que le(s) terminateur(s).
    /// </summary>
    public static string? DecodeUnicodeText(byte[] blob)
    {
        // Longueur paire seulement : un éventuel octet traînant est ignoré.
        var text = Encoding.Unicode.GetString(blob, 0, blob.Length / 2 * 2);
        var trimmed = text.TrimEnd('\0');
        return trimmed.Length > 0 ? trimmed : null;
    }

    /// <summary>
    /// Blob « HTML Format » : le HGLOBAL brut du presse-papiers, en UTF-8 terminé par un
    /// nul. Retourne le fragment CF_HTML tel quel (cf. <see cref="HtmlClipboardContent"/>),
    /// ou null s'il est vide.
    /// </summary>
    public static string? DecodeHtml(byte[] blob) =>
        HtmlClipboardContent.Normalize(Encoding.UTF8.GetString(blob));

    /// <summary>
    /// Blob CF_HDROP : struct DROPFILES (20 octets, little-endian) suivie de
    /// la liste des chemins — chaînes terminées chacune par un nul, la liste
    /// se terminant par un nul supplémentaire (double nul). Retourne les
    /// chemins au format <see cref="FileListContent"/>, ou null si la liste est vide ou illisible.
    /// fWide ≠ 0 ⇒ UTF-16LE, sinon ANSI ; <see cref="Encoding.Latin1"/> et
    /// non <c>Encoding.Default</c>, qui vaut UTF-8 en .NET Core.
    /// </summary>
    public static string? DecodeFileDrop(byte[] blob)
    {
        if (blob.Length < DropFilesSize) return null;

        var pFiles = BitConverter.ToInt32(blob, 0);
        var fWide = BitConverter.ToInt32(blob, 16);
        if (pFiles < DropFilesSize || pFiles > blob.Length) return null;

        var encoding = fWide != 0 ? Encoding.Unicode : Encoding.Latin1;
        var list = encoding.GetString(blob, pFiles, blob.Length - pFiles);
        // Chaînes vides écartées : elles couvrent aussi le double nul final.
        var paths = list.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return paths.Length > 0 ? FileListContent.Join(paths) : null;
    }
}
