using System.Runtime.InteropServices;
using System.Text;

namespace LiveWallpaper;

/// <summary>Win32 plumbing: putting a window behind the desktop icons, and looking at what covers the desktop.</summary>
static class DesktopLayer
{
    const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    const long WS_CHILD = 0x40000000, WS_POPUP = 0x80000000;
    const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000,
               WS_EX_NOREDIRECTIONBITMAP = 0x200000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;

    /// <summary>Moves the window into the layer between the static wallpaper and the icons.</summary>
    public static bool Attach(IntPtr hwnd, Rectangle screen, byte opacity = 255)
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return false;

        // Undocumented message that makes Explorer create the separate wallpaper layer.
        SendMessageTimeout(progman, 0x052C, 0xD, 0x1, 0, 1000, out _);

        IntPtr icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        bool raised = icons != IntPtr.Zero &&
                      (GetWindowLongPtr(progman, GWL_EXSTYLE) & WS_EX_NOREDIRECTIONBITMAP) != 0;

        IntPtr parent = progman;
        if (!raised)
        {
            // Windows 10 and early 11: icons live in one top-level WorkerW, the wallpaper in the next one.
            EnumWindows((top, _) =>
            {
                if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
                IntPtr worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                if (worker != IntPtr.Zero) parent = worker;
                return false;
            }, 0);
        }

        long style = GetWindowLongPtr(hwnd, GWL_STYLE);
        SetWindowLongPtr(hwnd, GWL_STYLE, (nint)((style & ~WS_POPUP) | WS_CHILD));
        if (raised)
        {
            // Windows 11 24H2+: everything is a child of Progman and must be a layered window to be composed.
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_LAYERED));
            SetLayeredWindowAttributes(hwnd, 0, opacity, 2);
        }
        SetParent(hwnd, parent);
        if (GetParent(hwnd) != parent) return false;

        var origin = new POINT { X = screen.X, Y = screen.Y };
        ScreenToClient(parent, ref origin);
        SetWindowPos(hwnd, raised ? icons : IntPtr.Zero, origin.X, origin.Y, screen.Width, screen.Height,
                     SWP_NOACTIVATE | SWP_FRAMECHANGED);
        if (raised)
        {
            IntPtr worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            if (worker != IntPtr.Zero)
                SetWindowPos(worker, hwnd, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }
        return true;
    }

    /// <summary>How see-through the window is (0 to 255); only layered windows (Windows 11 24H2 and later) can fade.
    /// Returns false where it cannot.</summary>
    public static bool SetOpacity(IntPtr hwnd, byte opacity) =>
        (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_LAYERED) != 0 && SetLayeredWindowAttributes(hwnd, 0, opacity, 2);

    /// <summary>Asks Windows to repaint the normal wallpaper after ours is gone.</summary>
    public static void RestoreStaticWallpaper() => SystemParametersInfo(20, 0, null, 0);

    public static bool IsAlive(IntPtr hwnd) => IsWindow(hwnd);

    /// <summary>Is the given point over bare desktop (or icons) rather than an app window?</summary>
    public static bool IsDesktopAt(Point p)
    {
        IntPtr root = GetAncestor(WindowFromPoint(new POINT { X = p.X, Y = p.Y }), 2);
        return IsShell(ClassOf(root));
    }

    public static bool IsLeftButtonDown() => (GetAsyncKeyState(1) & 0x8000) != 0;

    /// <summary>Finds which screens are covered by a fullscreen or a maximised window.</summary>
    public static void FindCovered(Screen[] screens, HashSet<string> fullscreen, HashSet<string> maximized)
    {
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            long ex = GetWindowLongPtr(h, GWL_EXSTYLE);
            // Overlays and helper windows often span the screen without hiding anything.
            if ((ex & (WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)) != 0) return true;
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (IsShell(ClassOf(h))) return true;
            if (!GetWindowRect(h, out RECT r)) return true;

            var rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            bool zoomed = IsZoomed(h);
            foreach (var s in screens)
            {
                if (zoomed)
                {
                    var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
                    if (s.Bounds.Contains(center)) maximized.Add(s.DeviceName);
                }
                // A maximised window with a title bar also reaches the edges if the taskbar hides itself.
                if (rect.Contains(s.Bounds) && !(zoomed && s.WorkingArea == s.Bounds))
                    fullscreen.Add(s.DeviceName);
            }
            return true;
        }, 0);
    }

    static bool IsShell(string cls) => cls is "Progman" or "WorkerW" or "Shell_TrayWnd"
        or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow";

    static string ClassOf(IntPtr h)
    {
        var sb = new StringBuilder(128);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, nint l);

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint action, uint p, string? v, uint flags);
    [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc cb, nint l);
    [DllImport("user32")] static extern IntPtr SetParent(IntPtr h, IntPtr parent);
    [DllImport("user32")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(IntPtr h, int i, nint v);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
}
