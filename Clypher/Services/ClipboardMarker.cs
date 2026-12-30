namespace Clypher.Services;

/// <summary>
/// Format de presse-papier personnalisé posé par Clypher lui-même lors d'un
/// collage interne (Clipboard.SetText pour le Ctrl+V synthétique), afin que
/// l'écouteur WM_CLIPBOARDUPDATE distingue ça d'une vraie copie utilisateur.
/// Technique reprise de Ditto (theApp.m_cfIgnoreClipboard).
/// </summary>
internal static class ClipboardMarker
{
    internal const string InternalPasteFormat = "Clypher.InternalPaste";
}
