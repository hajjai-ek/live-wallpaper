# Developer check: lists the desktop layer's windows and captures what the desktop and the picker show,
# even if other windows are on top.
param([string]$Out)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Text; using System.Runtime.InteropServices;
public static class Desk {
  [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string a, IntPtr b);
  [DllImport("user32", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(IntPtr a, string b);
  [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint c);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  struct R { public int L, T, Rt, B; }
  public static void Init() { SetProcessDpiAwarenessContext((IntPtr)(-4)); }
  public static string Children(IntPtr p) {
    var o = new StringBuilder();
    for (IntPtr c = GetWindow(p, 5); c != IntPtr.Zero; c = GetWindow(c, 2)) {
      var s = new StringBuilder(128); GetClassName(c, s, 128); R r; GetWindowRect(c, out r);
      o.AppendLine(s + "  " + r.L + "," + r.T + " " + (r.Rt - r.L) + "x" + (r.B - r.T));
    }
    return o.ToString();
  }
  public static void Shot(IntPtr h, string file) {
    R r; GetWindowRect(h, out r);
    using (var b = new Bitmap(r.Rt - r.L, r.B - r.T)) {
      using (var g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
      using (var small = new Bitmap(b, 1280, 1280 * b.Height / b.Width)) small.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }
  }
}
'@
[Desk]::Init()
$progman = [Desk]::FindWindow('Progman', [IntPtr]::Zero)
"Desktop layer, top to bottom:"; [Desk]::Children($progman)
[Desk]::Shot($progman, "$Out\desktop.png")
$picker = [Desk]::FindWindow([IntPtr]::Zero, 'Live Wallpaper')
if ($picker -ne [IntPtr]::Zero) { [Desk]::Shot($picker, "$Out\picker.png") }
