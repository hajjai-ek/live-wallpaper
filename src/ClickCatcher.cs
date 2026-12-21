using System.Runtime.InteropServices;

namespace LiveWallpaper;

/// <summary>
/// Keeps left clicks meant for the wallpaper (e.g. picking up a sheep) from also reaching the desktop.
/// The mouse hook exists only while the mouse is over something grabbable, so the rest of the time it costs nothing.
/// </summary>
class ClickCatcher
{
    const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202;
    readonly HookProc proc; // a field, so the garbage collector does not take the callback away from Windows
    IntPtr hook;

    public ClickCatcher() => proc = OnMouse;

    /// <summary>The left button went down on the wallpaper and has not been released yet.</summary>
    public bool Holding { get; private set; }

    public bool Enabled
    {
        set
        {
            if (value == (hook != IntPtr.Zero)) return;
            if (value) hook = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0);
            else { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; Holding = false; }
        }
    }

    nint OnMouse(int code, nint msg, nint data)
    {
        if (code >= 0)
        {
            if (msg == WM_LBUTTONDOWN && DesktopLayer.IsDesktopAt(Marshal.PtrToStructure<Point>(data)))
            {
                Holding = true;
                return 1;
            }
            if (msg == WM_LBUTTONUP && Holding) { Holding = false; return 1; }
        }
        return CallNextHookEx(hook, code, msg, data);
    }

    delegate nint HookProc(int code, nint msg, nint data);
    [DllImport("user32")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")] static extern nint CallNextHookEx(IntPtr hook, int code, nint msg, nint data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
}