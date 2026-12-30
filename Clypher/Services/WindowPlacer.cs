using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Clypher.Interop;
using Clypher.Models;

namespace Clypher.Services;

/// <summary>
/// Le placement WPF natif est mono-écran : <c>SystemParameters.WorkArea</c> ne
/// connaît que l'écran principal, et <c>WindowStartupLocation="CenterOwner"</c>
/// sans <c>Owner</c> (fenêtres utilitaires ouvertes depuis la tray) retombe
/// dessus — la fenêtre s'ouvrait donc toujours sur le mauvais écran en
/// multi-écrans. Reprend la démarche de Ditto (src/Misc.cpp, CenterRect +
/// EnsureWindowVisible) : point de référence de l'utilisateur (fenêtre de
/// premier plan, sinon curseur) → moniteur le plus proche → zone de travail →
/// centrage, puis resserrage aux bords. Les rectangles Win32 (pixels) sont
/// convertis en DIP via le DPI effectif du moniteur — les coordonnées Left/Top
/// d'une fenêtre WPF sont des DIP, pas des pixels.
/// </summary>
internal static class WindowPlacer
{
    /// <summary>À appeler après création, AVANT Show() : lit le point de référence
    /// tant que la fenêtre à afficher n'a pas pu devenir elle-même la fenêtre de
    /// premier plan.</summary>
    public static void CenterOnActiveMonitor(Window window)
    {
        if (!TryGetActiveMonitorWorkArea(out var workArea))
        {
            return;
        }

        // Fenêtre à taille de contenu (Width = NaN) : rien de fiable à placer ni à
        // borner avant Show(), on laisse WPF faire. Les fenêtres Clypher passées
        // ici ont Width/Height fixés en XAML.
        if (!IsPositive(window.Width) || !IsPositive(window.Height))
        {
            return;
        }

        // Écran plus petit que la fenêtre (fort facteur d'échelle) : réduire
        // d'abord, sinon le clamp de CenteredRect ne pourrait pas tout rattraper.
        var size = new Size(
            Math.Min(window.Width, workArea.Width),
            Math.Min(window.Height, workArea.Height));
        var rect = CenteredRect(workArea, size);

        window.Left = rect.Left;
        window.Top = rect.Top;
        window.Width = size.Width;
        window.Height = size.Height;
    }

    /// <summary>À appeler avant Show(), comme CenterOnActiveMonitor : rouvre la fenêtre à
    /// sa position mémorisée (en DIP) si un écran la montre encore, ramenée dans sa zone de
    /// travail ; sinon, ou sans position mémorisée, la centre sur l'écran actif.</summary>
    public static void RestoreOrCenter(Window window, double? left, double? top)
    {
        if (left is not { } x || top is not { } y || !IsPositive(window.Width) || !IsPositive(window.Height))
        {
            CenterOnActiveMonitor(window);
            return;
        }

        if (RestoredRect(new Rect(x, y, window.Width, window.Height), GetAllWorkAreas()) is not { } rect)
        {
            CenterOnActiveMonitor(window);
            return;
        }

        window.Left = rect.Left;
        window.Top = rect.Top;
        window.Width = rect.Width;
        window.Height = rect.Height;
    }

    /// <summary>À appeler avant ShowDialog(), Owner posé : place la fenêtre sur l'écran de
    /// son Owner, à sa place mémorisée reportée sur cet écran, sinon centrée à sa taille XAML.</summary>
    public static void PlaceOnOwnerMonitor(Window window, WindowBounds? saved)
    {
        var owner = window.Owner;
        var handle = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        var hMonitor = handle == IntPtr.Zero
            ? IntPtr.Zero
            : NativeMethods.MonitorFromWindow(handle, NativeMethods.MONITOR_DEFAULTTONEAREST);

        if (hMonitor == IntPtr.Zero || !TryGetWorkArea(hMonitor, out var zone))
        {
            CenterOnActiveMonitor(window);
            return;
        }

        // Sans mémoire : même calcul que CenterOnActiveMonitor, sur la zone de l'Owner.
        if (saved is null)
        {
            if (!IsPositive(window.Width) || !IsPositive(window.Height))
            {
                return;
            }

            var size = new Size(Math.Min(window.Width, zone.Width), Math.Min(window.Height, zone.Height));
            var rect = CenteredRect(zone, size);
            window.Left = rect.Left;
            window.Top = rect.Top;
            window.Width = size.Width;
            window.Height = size.Height;
            return;
        }

        var placed = CarriedOverRect(new Rect(saved.Left, saved.Top, saved.Width, saved.Height), GetAllWorkAreas(), zone);
        window.Left = placed.Left;
        window.Top = placed.Top;
        window.Width = placed.Width;
        window.Height = placed.Height;
    }

    /// <summary>Position et taille normales de la fenêtre, même agrandie ou réduite.</summary>
    public static WindowBounds NormalBounds(Window window) =>
        window.WindowState == WindowState.Normal
            ? new WindowBounds(window.Left, window.Top, window.Width, window.Height)
            : new WindowBounds(window.RestoreBounds.Left, window.RestoreBounds.Top,
                window.RestoreBounds.Width, window.RestoreBounds.Height);

    /// <summary>Centre <paramref name="content"/> dans <paramref name="container"/>,
    /// puis resserre aux bords si le contenu est plus grand que le conteneur —
    /// équivalent de CenterRectFromRect + EnsureWindowVisible de Ditto.</summary>
    internal static Rect CenteredRect(Rect container, Size content)
    {
        var left = container.Left + (container.Width - content.Width) / 2;
        var top = container.Top + (container.Height - content.Height) / 2;
        left = Math.Max(container.Left, Math.Min(left, container.Right - content.Width));
        top = Math.Max(container.Top, Math.Min(top, container.Bottom - content.Height));
        return new Rect(left, top, content.Width, content.Height);
    }

    /// <summary>Où rouvrir une fenêtre à sa position mémorisée : dans la zone de travail qui
    /// en montre la plus grande part, resserrée à ses bords (EnsureWindowVisible de Ditto).
    /// Rend null si aucune zone ne la montre (écran débranché) : l'appelant recentre.</summary>
    internal static Rect? RestoredRect(Rect saved, IReadOnlyList<Rect> workAreas)
    {
        if (LargestOverlap(saved, workAreas) is not { } container)
        {
            return null;
        }

        var size = new Size(Math.Min(saved.Width, container.Width), Math.Min(saved.Height, container.Height));
        var left = Math.Max(container.Left, Math.Min(saved.Left, container.Right - size.Width));
        var top = Math.Max(container.Top, Math.Min(saved.Top, container.Bottom - size.Height));
        return new Rect(left, top, size.Width, size.Height);
    }

    /// <summary>Reporte saved sur la zone de travail target : même décalage par rapport au
    /// coin haut-gauche de l'écran qui le montrait, taille réduite à target, ramené dans
    /// target s'il dépasse. Centré sur target si aucun écran ne le montre plus.</summary>
    internal static Rect CarriedOverRect(Rect saved, IReadOnlyList<Rect> workAreas, Rect target)
    {
        var size = new Size(Math.Min(saved.Width, target.Width), Math.Min(saved.Height, target.Height));

        if (LargestOverlap(saved, workAreas) is not { } source)
        {
            return CenteredRect(target, size);
        }

        var left = Math.Max(target.Left, Math.Min(target.Left + (saved.Left - source.Left), target.Right - size.Width));
        var top = Math.Max(target.Top, Math.Min(target.Top + (saved.Top - source.Top), target.Bottom - size.Height));
        return new Rect(left, top, size.Width, size.Height);
    }

    // Zone de travail qui montre la plus grande part de rect ; null si aucune.
    private static Rect? LargestOverlap(Rect rect, IReadOnlyList<Rect> workAreas)
    {
        Rect? target = null;
        var bestOverlap = 0.0;
        foreach (var area in workAreas)
        {
            var overlap = Rect.Intersect(rect, area);
            if (overlap.IsEmpty) continue;

            // Deux rectangles qui ne font que se toucher ont une intersection d'aire nulle.
            var surface = overlap.Width * overlap.Height;
            if (surface > bestOverlap)
            {
                bestOverlap = surface;
                target = area;
            }
        }

        return target;
    }

    private static bool IsPositive(double value) => !double.IsNaN(value) && value > 0;

    /// <summary>Zone de travail (sans barre des tâches) du moniteur « courant »,
    /// en DIP. Référence : fenêtre de premier plan (menu tray, palette QuickSearch,
    /// application active), sinon position du curseur, sinon écran principal.</summary>
    private static bool TryGetActiveMonitorWorkArea(out Rect workArea)
    {
        workArea = default;

        var hMonitor = MonitorOfForegroundWindow();
        if (hMonitor == IntPtr.Zero)
        {
            hMonitor = MonitorOfCursor();
        }

        if (hMonitor == IntPtr.Zero)
        {
            // (0,0) = coin supérieur gauche du moniteur principal.
            hMonitor = NativeMethods.MonitorFromPoint(
                new NativeMethods.POINT { X = 0, Y = 0 }, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
        }

        if (hMonitor == IntPtr.Zero)
        {
            return false;
        }

        return TryGetWorkArea(hMonitor, out workArea);
    }

    /// <summary>Zone de travail d'un moniteur, en DIP (pixels divisés par son échelle).</summary>
    private static bool TryGetWorkArea(IntPtr hMonitor, out Rect workArea)
    {
        workArea = default;
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(hMonitor, ref info))
        {
            return false;
        }

        var scale = GetDpiScale(hMonitor);
        workArea = new Rect(
            info.rcWork.Left / scale,
            info.rcWork.Top / scale,
            (info.rcWork.Right - info.rcWork.Left) / scale,
            (info.rcWork.Bottom - info.rcWork.Top) / scale);
        return true;
    }

    private static IntPtr MonitorOfForegroundWindow()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        return hwnd != IntPtr.Zero
            ? NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST)
            : IntPtr.Zero;
    }

    private static IntPtr MonitorOfCursor()
        => NativeMethods.GetCursorPos(out var point)
            ? NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST)
            : IntPtr.Zero;

    private static List<Rect> GetAllWorkAreas()
    {
        var monitors = new List<IntPtr>();
        var handle = GCHandle.Alloc(monitors);
        try
        {
#pragma warning disable S6640 // LibraryImport ne marshale pas les délégués : callback par pointeur de fonction
            unsafe
            {
                NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, &CollectMonitor, GCHandle.ToIntPtr(handle));
            }
#pragma warning restore S6640
        }
        finally
        {
            handle.Free();
        }

        var areas = new List<Rect>();
        foreach (var monitor in monitors)
        {
            if (TryGetWorkArea(monitor, out var area))
            {
                areas.Add(area);
            }
        }

        return areas;
    }

#pragma warning disable S6640 // Callback d'EnumDisplayMonitors : la signature non managée impose le pointeur RECT*
    [UnmanagedCallersOnly]
    private static unsafe int CollectMonitor(IntPtr hMonitor, IntPtr hdc, NativeMethods.RECT* monitorRect, IntPtr data)
    {
        ((List<IntPtr>)GCHandle.FromIntPtr(data).Target!).Add(hMonitor);
        return 1;
    }
#pragma warning restore S6640

    private static double GetDpiScale(IntPtr hMonitor)
    {
        // GetDpiForMonitor (shcore, Windows 8.1+) : en cas d'échec de l'appel, on
        // suppose un DPI standard — le placement reste centré, simplement calé sur
        // la mauvaise échelle sur un écran secondaire exotique.
        if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out _) != 0
            || dpiX == 0)
        {
            return 1.0;
        }

        return dpiX / 96.0;
    }
}
