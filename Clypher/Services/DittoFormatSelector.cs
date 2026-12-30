using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Choisit, parmi les formats de presse-papiers d'un clip Ditto (valeurs de
/// <c>Data.strClipBoardFormat</c>), celui que l'import doit décoder, avec le
/// <see cref="ContentType"/> Clypher correspondant.
/// </summary>
internal static class DittoFormatSelector
{
    /// <summary>Nom du format HTML du presse-papiers, tel que Ditto le range.</summary>
    public const string HtmlFormat = "HTML Format";

    /// <summary>
    /// Retourne le format à lire et le ContentType Clypher correspondant, ou
    /// null si le clip n'a aucun format exploitable. Priorité identique à la
    /// capture Clypher (<c>App.xaml.cs</c>, Files &gt; Image &gt; Text) : les
    /// clips Ditto « image + texte » deviennent des images comme s'ils
    /// avaient été copiés dans Clypher. <c>CF_DIB</c> n'est jamais retenu —
    /// <c>PNG</c> l'accompagne systématiquement dans les bases Ditto réelles,
    /// et un clip <c>CF_DIB</c> sans PNG retombe sur son texte plutôt que
    /// d'être perdu. Comparaison insensible à la casse (l'index Ditto
    /// <c>Data_ParentId_Format</c> est déclaré COLLATE NOCASE).
    /// </summary>
    public static (string Format, ContentType Type)? Select(IReadOnlyCollection<string> formats)
    {
        if (Contains(formats, "CF_HDROP")) return ("CF_HDROP", ContentType.Files);
        if (Contains(formats, "PNG")) return ("PNG", ContentType.Image);
        if (Contains(formats, "CF_UNICODETEXT")) return ("CF_UNICODETEXT", ContentType.Text);
        return null;
    }

    /// <summary>Vrai si le clip porte aussi un fragment HTML (casse ignorée, comme
    /// <see cref="Select"/>).</summary>
    public static bool ContainsHtml(IReadOnlyCollection<string> formats) => Contains(formats, HtmlFormat);

    private static bool Contains(IReadOnlyCollection<string> formats, string name) =>
        formats.Any(format => string.Equals(format, name, StringComparison.OrdinalIgnoreCase));
}
