namespace Clypher.Models;

/// <summary>Fragment CF_HTML tel que rangé dans <see cref="ClipboardEntry.HtmlData"/>.</summary>
public static class HtmlClipboardContent
{
    /// <summary>Normalise un fragment lu sur le presse-papiers : coupé au premier
    /// « \0 », null s'il est absent ou vide.</summary>
    public static string? Normalize(string? raw)
    {
        if (raw is null) return null;
        // WPF décode tout le HGLOBAL, dont GlobalSize peut dépasser ce que
        // l'application a écrit : le terminateur et le remplissage suivent.
        var end = raw.IndexOf('\0');
        var html = end >= 0 ? raw[..end] : raw;
        return html.Length == 0 ? null : html;
    }

    /// <summary>Vrai si le HTML de l'entrée peut accompagner le texte collé : collage
    /// riche demandé, et texte inchangé par les transformations (sinon le HTML ne lui
    /// correspondrait plus).</summary>
    public static bool CanPasteWith(string original, string pasted, bool plainText) =>
        !plainText && string.Equals(original, pasted, StringComparison.Ordinal);
}
