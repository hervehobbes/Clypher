using System.Runtime.InteropServices;
using System.Windows;

namespace Clypher.Services;

/// <summary>Implémentation WPF de <see cref="IClipboardTextWriter"/>.</summary>
internal sealed class WpfClipboardTextWriter : IClipboardTextWriter
{
    public void SetText(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException ex)
        {
            // Presse-papiers verrouillé par une autre application (CLIPBRD_E_CANT_OPEN).
            ErrorLog.Write("clipboard-copy", ex);
        }
    }
}
