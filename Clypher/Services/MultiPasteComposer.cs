namespace Clypher.Services;

/// <summary>Composition du texte collé lors d'un collage multiple
/// (Alt+Entrée / Alt+Shift+Entrée pour l'ordre inversé).</summary>
internal static class MultiPasteComposer
{
    /// <summary>
    /// Joint les contenus déjà transformés, dans l'ordre reçu (ou inversé si
    /// <paramref name="reverseOrder"/>, pour Alt+Shift+Entrée), par le séparateur
    /// donné (déjà décodé). Ignore les contenus null ou vides — pas de séparateur
    /// orphelin en tête, en queue ou en double ; les vides sont filtrés avant
    /// l'inversion. 0 contenu retenu → null (rien à coller) ; 1 seul → ce contenu,
    /// sans séparateur. Ne fait aucune transformation lui-même : il reçoit du
    /// texte déjà prêt.
    /// </summary>
    public static string? Compose(IReadOnlyList<string?> contents, string separator, bool reverseOrder = false)
    {
        var retained = contents.Where(c => !string.IsNullOrEmpty(c)).ToList();
        if (reverseOrder) retained.Reverse();
        return retained.Count == 0 ? null : string.Join(separator, retained);
    }
}
