using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LiveWallpaper;

/// <summary>The window where wallpapers are chosen. Its interface is Web\picker.html.</summary>
class PickerForm : Form
{
    readonly Engine engine;
    readonly WebView2 view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(17, 19, 26) };

    public PickerForm(Engine engine)
    {
        this.engine = engine;
        Text = "Live Wallpaper";
        Icon = Engine.AppIcon;
        BackColor = Color.FromArgb(17, 19, 26);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; // the page inside scales itself; only the window size needs help
        ClientSize = LogicalToDeviceUnits(new Size(1080, 680));
        MinimumSize = LogicalToDeviceUnits(new Size(760, 480));
        Controls.Add(view);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        engine.Changed += SendState;
        Load += async (_, _) =>
        {
            try { await StartAsync(); } catch (Exception e) { Log.Write(e); }
        };
    }

    async Task StartAsync()
    {
        await view.EnsureCoreWebView2Async(engine.Env);
        if (IsDisposed) return;
        var core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        WebHost.MapApp(core);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += OnMessage;
        core.Navigate($"https://{WebHost.AppHost}/picker.html");
    }

    void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != $"https://{WebHost.AppHost}/picker.html") return;
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var m = doc.RootElement;
        string Str(string n) => m.GetProperty(n).GetString() ?? "";
        switch (Str("cmd"))
        {
            case "ready": SendState(); break;
            case "select": engine.Select(Str("id")); break;
            case "remove": engine.Remove(Str("id")); break;
            case "save":
                string config = Str("config");
                if (config.Length > 20000) break;
                using (JsonDocument.Parse(config)) { } // refuse anything that is not JSON
                engine.SaveMade(m.TryGetProperty("id", out var id) ? id.GetString() : null, Str("title"), config);
                break;
            case "interactive": engine.SetInteractive(Str("id"), m.GetProperty("value").GetBoolean()); break;
            case "pause": engine.TogglePause(); break;
            case "add": BeginInvoke(AddFiles); break; // a dialog must not open inside the browser's event
            case "autostart": engine.AutoStart = m.GetProperty("value").GetBoolean(); break;
            case "set": Set(Str("name"), m.GetProperty("value")); break;
        }
    }

    void Set(string name, JsonElement v)
    {
        var s = engine.Settings;
        switch (name)
        {
            case "speed": s.Speed = Math.Clamp(v.GetDouble(), 0.1, 3); break;
            case "brightness": s.Brightness = Math.Clamp(v.GetDouble(), 0.1, 1); break;
            case "volume": s.Volume = Math.Clamp(v.GetDouble(), 0, 1); break;
            case "quality": s.Quality = Math.Clamp(v.GetDouble(), 0.25, 1); break;
            case "fps": s.Fps = Math.Clamp(v.GetInt32(), 0, 240); break;
            case "fit": s.Fit = v.GetString() == "contain" ? "contain" : "cover"; break;
            case "mouse": s.Mouse = v.GetBoolean(); break;
            case "pauseFullscreen": s.PauseFullscreen = v.GetBoolean(); break;
            case "pauseMaximized": s.PauseMaximized = v.GetBoolean(); break;
            case "pauseBattery": s.PauseBattery = v.GetBoolean(); break;
            default: return;
        }
        engine.Commit();
    }

    void AddFiles()
    {
        using var d = new OpenFileDialog { Title = "Add wallpapers", Multiselect = true, Filter = Library.DialogFilter };
        if (d.ShowDialog(this) == DialogResult.OK) engine.AddFiles(d.FileNames);
    }

    void SendState()
    {
        if (view.CoreWebView2 is not { } core) return;
        foreach (var w in engine.Settings.Mine) WebHost.MapItem(core, w);
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            items = engine.All.Select(w => new { w.Id, w.Title, w.Type, w.BuiltIn, w.Missing, w.ThumbUrl, w.PageUrl, w.Path, w.Config, w.Mouse }),
            current = engine.Current.Id,
            paused = engine.UserPaused,
            autostart = engine.AutoStart,
            settings = engine.Settings
        }, Library.Json));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) engine.Changed -= SendState;
        base.Dispose(disposing);
    }

    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
