using System.Diagnostics;
using System.Windows.Interop;
using Clypher.Interop;
using Clypher.Models;

namespace Clypher.Services;

public sealed class HotkeyService : IHotkeyService, IDisposable
{
    private const int HotkeyId = 9000;

    private readonly HwndSource _hwndSource;
    private uint _modifiers;
    private uint _virtualKey;
    private bool _registered;

    public event EventHandler? HotkeyPressed;

    public HotkeyService(HwndSource hwndSource, AppSettings settings)
    {
        _hwndSource = hwndSource;
        _modifiers = settings.HotkeyModifiers;
        _virtualKey = settings.HotkeyVirtualKey;
        _hwndSource.AddHook(WndProc);
    }

    public bool Register()
    {
        _registered = NativeMethods.RegisterHotKey(
            _hwndSource.Handle, HotkeyId, _modifiers, _virtualKey);

        if (!_registered)
        {
            Debug.WriteLine("Clypher: failed to register the global hotkey.");
        }

        return _registered;
    }

    public void Unregister()
    {
        if (!_registered) return;

        NativeMethods.UnregisterHotKey(_hwndSource.Handle, HotkeyId);
        _registered = false;
    }

    public bool Reregister(uint modifiers, uint virtualKey)
    {
        Unregister();
        _modifiers = modifiers;
        _virtualKey = virtualKey;
        return Register();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            handled = true;
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _hwndSource.RemoveHook(WndProc);
    }
}
