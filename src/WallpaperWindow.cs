using System.Globalization;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LiveWallpaper;

/// <summary>The borderless window that sits behind the icons on one screen and shows a wallpaper page.</summary>
class WallpaperWindow : Form
{
    readonly WebView2 view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    public Screen Screen { get; }
    Wallpaper? wallpaper;
    string settingsJson = "{}";
    bool ready;
    /// <summary>The page has something under the mouse that wants the clicks.</summary>
    public bool WantsMouse { get; private set; }
    public bool Paused { get; private set; }

    public WallpaperWindow(Screen screen)
    {
        Screen = screen;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = screen.Bounds;
        BackColor = Color.Black;
        Controls.Add(view);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x8000000; return p; } // tool window, never activated
    }

    /// <summary>Returns false if the desktop layer could not be found (e.g. Explorer is restarting).</summary>
    public async Task<bool> StartAsync(CoreWebView2Environment env)
    {
        _ = Handle;
        // Invisible until the page has drawn its first picture, so the desktop never goes black while it loads.
        if (!DesktopLayer.Attach(Handle, Screen.Bounds, 0)) return false;
        Show();
        DesktopLayer.Attach(Handle, Screen.Bounds, 0); // showing the form may reset its place in the stack
        Timing.Mark($"window behind the icons on {Screen.DeviceName}");
        await view.EnsureCoreWebView2Async(env);
        Timing.Mark($"browser view ready on {Screen.DeviceName}");

        var core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        WebHost.MapApp(core);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.NavigationStarting += (_, e) =>
        {
            // A wallpaper may not take itself to some other website.
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) ||
                !(u.Host == WebHost.AppHost || u.Host == wallpaper?.Host || e.Uri == "about:blank")) e.Cancel = true;
        };
        core.DOMContentLoaded += (_, _) => PushSettings();
        core.NavigationCompleted += async (_, _) =>
        {
            Timing.Mark($"page loaded on {Screen.DeviceName}");
            await Task.Delay(600); // pictures, videos and web pages do not tell when they are drawn
            Reveal();
        };
        core.WebMessageReceived += (_, e) =>
        {
            if (e.WebMessageAsJson == "{\"drawn\":true}") { Timing.Mark($"first frames drawn on {Screen.DeviceName}"); Reveal(); return; }
            // Only the app's own scenes may take clicks from the desktop, not imported web pages.
            if (!e.Source.StartsWith($"https://{WebHost.AppHost}/scenes/")) return;
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("grab", out var g))
                WantsMouse = g.ValueKind == JsonValueKind.True;
        };
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload();
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(
            File.ReadAllText(Path.Combine(Library.WebDir, "runtime.js")));
        ready = true;
        if (wallpaper is not null) ShowWallpaper(wallpaper);
        return true;
    }

    bool revealed;
    /// <summary>Fades the wallpaper in over the normal one, once.</summary>
    async void Reveal()
    {
        if (revealed || IsDisposed) return;
        revealed = true;
        for (int i = 1; i <= 10; i++)
        {
            if (IsDisposed || !DesktopLayer.SetOpacity(Handle, (byte)(255 * i / 10))) break;
            await Task.Delay(20);
        }
        Timing.Mark($"shown on {Screen.DeviceName}");
    }

    public void ShowWallpaper(Wallpaper w)
    {
        wallpaper = w;
        WantsMouse = false;
        if (!ready) return;
        WebHost.MapItem(view.CoreWebView2, w);
        view.CoreWebView2.Navigate(w.Missing ? "about:blank" : w.PageUrl);
    }

    public void Apply(Settings s, bool paused)
    {
        Paused = paused;
        string json = JsonSerializer.Serialize(new
        {
            s.Speed, s.Brightness, s.Volume, s.Quality, s.Fps, s.Fit, paused, Screens = Screen.AllScreens.Length
        }, Library.Json);
        if (json == settingsJson) return;
        settingsJson = json;
        PushSettings();
    }

    void PushSettings()
    {
        if (ready) _ = view.CoreWebView2.ExecuteScriptAsync($"window.__wp && __wp.apply({settingsJson})");
    }

    /// <summary>As if there were no mouse: nothing held, and the view back in the middle.</summary>
    public void ReleaseMouse()
    {
        if (ready) _ = view.CoreWebView2.ExecuteScriptAsync("window.__wp && __wp.pointer(.5,.5,false,false)");
    }

    public void SendMouse(Point p, bool inside, bool down)
    {
        if (!ready) return;
        var b = Screen.Bounds;
        string x = ((p.X - b.X) / (double)b.Width).ToString("0.####", CultureInfo.InvariantCulture);
        string y = ((p.Y - b.Y) / (double)b.Height).ToString("0.####", CultureInfo.InvariantCulture);
        _ = view.CoreWebView2.ExecuteScriptAsync(
            $"window.__wp && __wp.pointer({x},{y},{(inside ? "true" : "false")},{(down ? "true" : "false")})");
    }
}

/// <summary>Shared browser setup for the wallpaper windows and the picker.</summary>
static class WebHost
{
    public const string AppHost = "app.example";

    public static Task<CoreWebView2Environment> CreateAsync() =>
        CoreWebView2Environment.CreateAsync(null, Path.Combine(Library.DataDir, "WebView2"),
            new CoreWebView2EnvironmentOptions(
                // Behind the icons Chromium may decide it is hidden and stop drawing; we pause it ourselves instead.
                "--disable-features=CalculateNativeWinOcclusion --disable-background-timer-throttling " +
                "--disable-renderer-backgrounding --autoplay-policy=no-user-gesture-required"));

    public static void MapApp(CoreWebView2 core) =>
        core.SetVirtualHostNameToFolderMapping(AppHost, Library.WebDir, CoreWebView2HostResourceAccessKind.DenyCors);

    public static void MapItem(CoreWebView2 core, Wallpaper w)
    {
        if (w.Path is null || w.Missing) return;
        core.SetVirtualHostNameToFolderMapping(w.Host, Path.GetDirectoryName(w.Path!)!,
            CoreWebView2HostResourceAccessKind.DenyCors);
    }
}
