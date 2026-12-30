using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Clypher.Interop;

namespace Clypher.Services;

/// <summary>
/// Implémentation WPF de la sonde. Vérifié le 2026-08-20 par sonde jetable :
/// Clipboard.GetData lit un HGLOBAL posé par une application native comme un
/// byte[], et un aller-retour .NET comme un MemoryStream — d'où les deux formes
/// acceptées dans GetDwordData.
/// Presence is tested through IsClipboardFormatAvailable (Win32), never
/// Clipboard.ContainsData: on a non-text format the latter opens the clipboard,
/// and while another application holds it WPF retries for a second, then throws.
/// The Win32 call never opens it, so it cannot be blocked.
/// </summary>
internal sealed class WpfClipboardFormatProbe : IClipboardFormatProbe
{
    public bool IsFormatAvailable(string formatName)
    {
        var formatId = NativeMethods.RegisterClipboardFormat(formatName);
        if (formatId == 0)
        {
            ErrorLog.Write("clipboard-exclusion", new Win32Exception(Marshal.GetLastPInvokeError()), formatName);
            return true; // in doubt, the format counts as present
        }

        return NativeMethods.IsClipboardFormatAvailable(formatId);
    }

    public uint? GetDwordData(string formatName)
    {
        try
        {
            return Clipboard.GetData(formatName) switch
            {
                byte[] bytes when bytes.Length >= 4 => BitConverter.ToUInt32(bytes, 0),
                MemoryStream stream when stream.Length >= 4 => BitConverter.ToUInt32(stream.ToArray(), 0),
                _ => null,
            };
        }
        catch (Exception ex)
        {
            ErrorLog.Write("clipboard-exclusion", ex);
            return null;
        }
    }
}
