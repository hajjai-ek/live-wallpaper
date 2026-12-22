using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LiveWallpaper;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        if (args is ["--shots", var dir, .. var pages])
        {
            Run(async () => { await TakeShotsAsync(dir, pages); Application.ExitThread(); });
            return;
        }

        if (args.Contains("--remove-autostart")) { StartWithWindows.RemoveThisCopy(); return; } // used by Uninstall.cmd
        if (args is ["--autostart", "on"]) { StartWithWindows.Enable(); return; }
        if (args is ["--autostart", "off"]) { StartWithWindows.Disable(); return; }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "LiveWallpaper.Show", out bool first);
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "LiveWallpaper.Quit");
        if (args.Contains("--exit")) { if (!first) quit.Set(); return; }
        if (!first) { if (!args.Contains("--tray")) show.Set(); return; } // already running: just open its picker

        Application.ThreadException += (_, e) => Log.Write(e.Exception);
        Engine? engine = null;
        Run(async () =>
        {
            Timing.Mark("message loop running");
            try { var env = await WebHost.CreateAsync(); Timing.Mark("browser engine ready"); engine = new Engine(env, show, quit, args.Contains("--tray")); }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show("Live Wallpaper needs the Microsoft Edge WebView2 Runtime, which is missing on this PC.",
                    "Live Wallpaper", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Application.ExitThread();
            }
        });
        GC.KeepAlive(engine);
    }

    /// <summary>Runs the message loop, doing the start-up work inside it. There must only be one loop:
    /// when a WinForms loop ends it destroys every window on the thread.</summary>
    static void Run(Func<Task> startup)
    {
        SynchronizationContext.Current!.Post(async _ =>
        {
            try { await startup(); }
            catch (Exception e)
            {
                Log.Write(e);
                MessageBox.Show(e.Message, "Live Wallpaper", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Application.ExitThread();
            }
        }, null);
        Application.Run();
    }

    /// <summary>Developer mode: renders every built-in scene to a JPG (used for the picker's thumbnails).
    /// Given pages instead, e.g. "day.html?t=2026-06-21T12:00" or "sheep.html|script", it renders those as 1.jpg, 2.jpg…</summary>
    static async Task TakeShotsAsync(string dir, string[] pages)
    {
        // For measuring: LIVEWALL_SHOT_SIZE=2560x1440 and LIVEWALL_SHOT_WAIT=8000 (ms per page).
        var size = Environment.GetEnvironmentVariable("LIVEWALL_SHOT_SIZE")?.Split('x') is [var sw, var sh] ? new Size(int.Parse(sw), int.Parse(sh)) : new Size(960, 540);
        int wait = int.TryParse(Environment.GetEnvironmentVariable("LIVEWALL_SHOT_WAIT"), out int ms) ? ms : 0;
        Directory.CreateDirectory(dir);
        using var form = new Form
        {
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            AutoScaleMode = AutoScaleMode.None, Bounds = new Rectangle(-4000, 0, size.Width, size.Height)
        };
        var view = new WebView2 { Dock = DockStyle.Fill };
        form.Controls.Add(view);
        form.Show();
        await view.EnsureCoreWebView2Async(await WebHost.CreateAsync());
        WebHost.MapApp(view.CoreWebView2);
        var jobs = pages.Length == 0
            ? Library.LoadBuiltIn().Select(w => (Id: w.Id, Url: w.PageUrl, Script: ""))
            : pages.Select((p, i) => (Id: $"{i + 1}", Url: $"https://{WebHost.AppHost}/scenes/{p.Split('|')[0]}",
                                      Script: p.Contains('|') ? p[(p.IndexOf('|') + 1)..] : ""));
        foreach (var w in jobs)
        {
            view.CoreWebView2.Navigate(w.Url);
            await Task.Delay(wait > 0 ? wait : w.Script == "" && pages.Length == 0 ? 4000 : 2500);
            if (w.Script != "")
            {
                string result = await view.CoreWebView2.ExecuteScriptAsync(w.Script);
                File.WriteAllText(Path.Combine(dir, w.Id + ".result.txt"), result);
                await Task.Delay(1000);
            }
            string err = await view.CoreWebView2.ExecuteScriptAsync("window.__shaderError || ''");
            if (err != "\"\"") File.WriteAllText(Path.Combine(dir, w.Id + ".error.txt"), err);
            using var f = File.Create(Path.Combine(dir, w.Id + ".jpg"));
            await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, f);
        }
    }
}
