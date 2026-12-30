using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Clypher.UiTests;

internal static partial class NativeMethods
{
    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint RegisterWindowMessage(string lpString);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static partial IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint MK_LBUTTON = 0x0001;

    // SetCursorPos + mouse_event ne délivre pas le clic à Clypher (vérifié :
    // ni la sélection, ni même le handler de drag-fenêtre niveau racine ne le
    // voient), alors que le même mécanisme ouvre le menu Démarrer de Windows
    // sans problème. Hypothèse : la file d'input globale de cet environnement
    // a une particularité propre aux fenêtres applicatives "normales". On
    // poste donc directement WM_LBUTTONDOWN/UP sur le HWND cible, en
    // coordonnées client — WPF fait son propre hit-testing interne à partir
    // de ces coordonnées, donc ça reproduit fidèlement un vrai clic sans
    // dépendre de la file d'input globale.
    internal static void ClickAtWindow(IntPtr hwnd, int screenX, int screenY)
    {
        var pt = new POINT { X = screenX, Y = screenY };
        ScreenToClient(hwnd, ref pt);
        var lParam = (IntPtr)((pt.Y << 16) | (pt.X & 0xFFFF));
        SendMessage(hwnd, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, lParam);
        Thread.Sleep(30);
        SendMessage(hwnd, WM_LBUTTONUP, IntPtr.Zero, lParam);
    }
}
