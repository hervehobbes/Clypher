using Clypher.Interop;

namespace Clypher.Services;

/// <summary>
/// SetForegroundWindow peut être différé silencieusement par Windows (verrou
/// anti-vol-de-focus) : l'appel "réussit" sans que le focus bascule réellement
/// avant l'interaction suivante de l'utilisateur. Cette classe désactive
/// temporairement ce verrou et attend la confirmation effective du changement
/// de fenêtre active, au lieu de se fier à un délai fixe.
/// </summary>
internal static class ForegroundActivator
{
    public static bool ActivateAndWait(IntPtr targetWindow, int timeoutMs = 500)
    {
        if (targetWindow == IntPtr.Zero || !NativeMethods.IsWindow(targetWindow))
            return false;

        NativeMethods.SystemParametersInfoGet(NativeMethods.SPI_GETFOREGROUNDLOCKTIMEOUT, 0, out var previousTimeout, 0);
        NativeMethods.SystemParametersInfoSet(NativeMethods.SPI_SETFOREGROUNDLOCKTIMEOUT, 0, IntPtr.Zero, 0);

        uint foregroundThread = 0;
        uint currentThread = 0;
        var attached = false;
        try
        {
            var currentForeground = NativeMethods.GetForegroundWindow();
            foregroundThread = NativeMethods.GetWindowThreadProcessId(currentForeground, IntPtr.Zero);
            currentThread = NativeMethods.GetCurrentThreadId();
            attached = foregroundThread != currentThread
                && NativeMethods.AttachThreadInput(foregroundThread, currentThread, true);

            NativeMethods.BringWindowToTop(targetWindow);
            NativeMethods.SetForegroundWindow(targetWindow);
        }
        finally
        {
            // Détacher avant de restaurer le verrou : ordre inverse de l'acquisition.
            if (attached)
                NativeMethods.AttachThreadInput(foregroundThread, currentThread, false);
            NativeMethods.SystemParametersInfoSet(NativeMethods.SPI_SETFOREGROUNDLOCKTIMEOUT, 0, (IntPtr)previousTimeout, 0);
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (NativeMethods.GetForegroundWindow() == targetWindow)
                return true;
            Thread.Sleep(5);
        }
        return false;
    }
}
