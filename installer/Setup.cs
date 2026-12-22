using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiveWallpaperSetup;

/// <summary>
/// Installs Live Wallpaper for the current user (no admin needed):
/// unpacks the app into %LOCALAPPDATA%\Programs\LiveWallpaper, adds Start menu (and optionally desktop) shortcuts,
/// registers it under Settings › Apps so it can be uninstalled, and starts it.
/// Installing over an older copy keeps the user's wallpapers and settings (the Data folder).
/// Command line: --dir "path" installs elsewhere; --quiet installs without the window (for testing).
/// </summary>
static class Program
{
    public const string Name = "Live Wallpaper", Exe = "LiveWallpaper.exe";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LiveWallpaper";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [STAThread]
    static int Main(string[] args)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LiveWallpaper");
        int i = Array.IndexOf(args, "--dir");
        if (i >= 0 && i + 1 < args.Length) dir = Path.GetFullPath(args[i + 1]);
        if (args.Contains("--quiet"))
        {
            try { Install(dir, desktop: false, start: false, register: !args.Contains("--no-register"), _ => { }); return 0; }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupForm(dir));
        return 0;
    }

    public static void Install(string dir, bool desktop, bool start, bool register, Action<string> say)
    {
        string exe = Path.Combine(dir, Exe);
        if (File.Exists(exe))
        {
            say("Closing the running copy…");
            try { using var p = Process.Start(new ProcessStartInfo(exe, "--exit") { UseShellExecute = false }); p?.WaitForExit(15000); } catch { }
            foreach (var p in Process.GetProcessesByName("LiveWallpaper"))
                try { if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) p.WaitForExit(10000); } catch { }
            say("Removing the old version (your wallpapers and settings stay)…");
            foreach (var entry in Directory.GetFileSystemEntries(dir))
            {
                if (string.Equals(Path.GetFileName(entry), "Data", StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
            }
        }
        Directory.CreateDirectory(dir);

        say("Unpacking…");
        using (var zip = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("package.zip")!))
        {
            string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            foreach (var e in zip.Entries)
            {
                string target = Path.GetFullPath(Path.Combine(dir, e.FullName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // never write outside the install folder
                if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, true);
            }
        }

        say("Writing the uninstaller…");
        string uninstall = Path.Combine(dir, "Uninstall.cmd");
        string startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        string desk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");
        File.WriteAllText(uninstall,
$@"@echo off
chcp 65001 >nul
rem Removes Live Wallpaper: closes it, puts the normal wallpaper back, deletes its shortcuts, registry entries and this folder.
echo Removing Live Wallpaper...
""%~dp0{Exe}"" --exit
rem Start with Windows is only switched off if it starts this copy.
""%~dp0{Exe}"" --remove-autostart
ping -n 3 127.0.0.1 >nul
{(register ? $@"reg delete ""HKCU\{UninstallKey}"" /f >nul 2>&1
rem (versions before 1.0.3 started with Windows through the Run key)
reg query ""HKCU\{RunKey}"" /v LiveWallpaper 2>nul | find /i ""%~dp0{Exe}"" >nul && reg delete ""HKCU\{RunKey}"" /v LiveWallpaper /f >nul 2>&1
del ""{startMenu}"" >nul 2>&1
del ""{desk}"" >nul 2>&1
" : "")}cd /d ""%TEMP%""
rem Files can stay locked for a moment after the app has closed, so try for a while.
set ""LWDIR={dir}""
start """" /b cmd /c ""for /l %%i in (1,1,20) do @if exist ""%%LWDIR%%"" (ping -n 2 127.0.0.1 >nul & rmdir /s /q ""%%LWDIR%%"" 2>nul)""
".Replace("\r", "").Replace("\n", "\r\n")); // cmd misreads files with bare line feeds

        if (register)
        {
            say("Adding shortcuts…");
            Shortcut(startMenu, exe, dir);
            if (desktop) Shortcut(desk, exe, dir);
            using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
            var v = typeof(Program).Assembly.GetName().Version!;
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", $"{v.Major}.{v.Minor}.{v.Build}");
            k.SetValue("Publisher", "Emil");
            k.SetValue("DisplayIcon", exe);
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", $"cmd.exe /c \"\"{uninstall}\"\"");
            k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            k.SetValue("EstimatedSize", (int)(new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024));
        }
        if (start)
        {
            say("Starting…");
            // Only one copy runs at a time: another one (say, a portable copy) would answer instead of the new one.
            var others = Process.GetProcessesByName("LiveWallpaper");
            if (others.Length > 0)
            {
                try { using var p = Process.Start(new ProcessStartInfo(exe, "--exit") { UseShellExecute = false }); p?.WaitForExit(15000); } catch { }
                foreach (var p in others) try { p.WaitForExit(10000); } catch { }
            }
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
        }
        say("Done.");
    }

    static void Shortcut(string lnk, string target, string dir)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic s = shell.CreateShortcut(lnk);
        s.TargetPath = target; s.WorkingDirectory = dir; s.IconLocation = target + ",0"; s.Description = "Animated desktop wallpapers";
        s.Save();
    }

    /// <summary>WebView2 comes with Windows 11 and up-to-date Windows 10; check anyway so a missing runtime is explained.</summary>
    public static bool HasWebView2()
    {
        const string id = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        foreach (var path in new[] { $@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{id}", $@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{id}" })
        {
            using var a = Registry.LocalMachine.OpenSubKey(path); using var b = Registry.CurrentUser.OpenSubKey(path);
            foreach (var k in new[] { a, b }) if (k?.GetValue("pv") is string pv && pv != "" && pv != "0.0.0.0") return true;
        }
        return false;
    }
}

sealed class SetupForm : Form
{
    readonly string dir;
    readonly Label status = new() { AutoSize = false, Height = 40, Dock = DockStyle.Bottom, ForeColor = Color.FromArgb(170, 176, 196) };
    readonly CheckBox desktop = new() { Text = "Put a shortcut on the desktop", Checked = true, AutoSize = true, ForeColor = Color.Gainsboro };
    readonly Button install = new() { Text = "Install", Width = 140, Height = 40, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(240, 192, 110), ForeColor = Color.Black };
    readonly ProgressBar bar = new() { Style = ProgressBarStyle.Marquee, Visible = false, Height = 6, Dock = DockStyle.Bottom };

    public SetupForm(string dir)
    {
        this.dir = dir;
        Text = Program.Name + " Setup";
        Icon = new Icon(typeof(Program).Assembly.GetManifestResourceStream("app.ico")!);
        BackColor = Color.FromArgb(22, 24, 33); ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(520, 330);

        var pic = new PictureBox { Image = new Icon(Icon, 64, 64).ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(64, 64), Location = new Point(28, 28) };
        var title = new Label { Text = Program.Name, Font = new Font("Segoe UI Semibold", 18f), AutoSize = true, Location = new Point(108, 30) };
        var sub = new Label
        {
            Text = "Animated wallpapers behind your desktop icons: flying Emil, sheep you can throw into a pond, the real solar system, and wallpapers you make yourself.",
            ForeColor = Color.FromArgb(170, 176, 196), Location = new Point(110, 72), Size = new Size(380, 70)
        };
        var where = new Label { Text = "Installs to " + dir, ForeColor = Color.FromArgb(130, 136, 156), Location = new Point(30, 160), Size = new Size(460, 40), Font = new Font("Segoe UI", 8.5f) };
        desktop.Location = new Point(30, 205);
        install.Location = new Point(350, 240); install.FlatAppearance.BorderSize = 0;
        status.Padding = new Padding(30, 0, 30, 0);
        if (!Program.HasWebView2())
            status.Text = "Note: Microsoft Edge WebView2 Runtime was not found. Install it from microsoft.com/edge/webview2 if the wallpaper stays blank.";
        else if (File.Exists(Path.Combine(dir, Program.Exe)))
        { install.Text = "Update"; status.Text = "Live Wallpaper is already installed. Updating keeps your wallpapers and settings."; }

        bool done = false;
        install.Click += async (_, _) =>
        {
            if (done) { Close(); return; }
            install.Enabled = false; desktop.Enabled = false; bar.Visible = true;
            bool ok = desktop.Checked;
            try
            {
                await Task.Run(() => Program.Install(dir, ok, start: true, register: true, s => BeginInvoke(new Action(() => status.Text = s))));
                status.Text = "Installed. Live Wallpaper is running: find it in the tray (next to the clock) and in the Start menu.";
                install.Text = "Close"; install.Enabled = true; done = true;
            }
            catch (Exception e)
            {
                status.Text = "Install failed: " + e.Message;
                install.Enabled = true; desktop.Enabled = true;
            }
            bar.Visible = false;
        };
        Controls.AddRange(new Control[] { pic, title, sub, where, desktop, install, status, bar });
    }
}
