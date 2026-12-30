using System.Windows;
using System.Windows.Interop;

namespace Clypher.Services;

/// <summary>
/// Show()/Activate() ne garantit pas toujours une activation OS réelle quand
/// l'appelant est un menu de tray icon (cas connu de Hardcodet.NotifyIcon.Wpf) —
/// d'où des mnémoniques inopérants sur les fenêtres utilitaires. Centralise
/// aussi le suivi singleton pour éviter les ouvertures multiples.
/// </summary>
internal static class WindowActivator
{
    public static void ShowOrActivate<TWindow>(TWindow? existing, Action<TWindow?> setExisting, Func<TWindow> factory)
        where TWindow : Window
    {
        if (existing is { IsLoaded: true })
        {
            if (existing.WindowState == WindowState.Minimized)
                existing.WindowState = WindowState.Normal;
            ForceActivate(existing);
            return;
        }

        var window = factory();
        window.Closed += (_, _) => setExisting(null);
        setExisting(window);
        window.Show();
        ForceActivate(window);
    }

    private static void ForceActivate(Window window)
    {
        window.Activate();
        var handle = new WindowInteropHelper(window).Handle;
        ForegroundActivator.ActivateAndWait(handle, timeoutMs: 200);
    }
}
