using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace LiveWallpaper;

/// <summary>Owns the wallpaper windows, the tray icon, and the decision of when to pause.</summary>
class Engine
{
    public Settings Settings { get; } = Library.LoadSettings();
    public List<Wallpaper> BuiltIn { get; } = Library.LoadBuiltIn();
    public IEnumerable<Wallpaper> All => BuiltIn.Concat(Settings.Mine);
    public CoreWebView2Environment Env { get; }
    public bool UserPaused { get; private set; }
    public event Action? Changed;

    readonly List<WallpaperWindow> windows = [];
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem pauseItem = new("Pause");
    readonly System.Windows.Forms.Timer watch = new() { Interval = 500 };
    readonly System.Windows.Forms.Timer pointer = new() { Interval = 16 };
    readonly Listener listener;
    readonly ClickCatcher catcher = new();
    readonly RegisteredWaitHandle showWait, quitWait;
    readonly SynchronizationContext ui;
    PickerForm? picker;
    bool rebuilding, rebuildAgain, locked, exiting, autoStartChecked;
    Point lastPoint;
    bool lastDown, lastInside, mouseWasOn;

    public Engine(CoreWebView2Environment env, EventWaitHandle showSignal, EventWaitHandle quitSignal, bool startInTray)
    {
        Env = env;
        ui = SynchronizationContext.Current!;
        listener = new Listener(RequestRebuild);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Choose wallpaper…", null, (_, _) => ShowPicker());
        menu.Items.Add("Next wallpaper", null, (_, _) => Next());
        menu.Items.Add(pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Quit());
        pauseItem.Click += (_, _) => TogglePause();
        tray = new NotifyIcon { Icon = AppIcon, Text = "Live Wallpaper", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowPicker(); };

        showWait = ThreadPool.RegisterWaitForSingleObject(showSignal,
            (_, _) => ui.Post(_ => ShowPicker(), null), null, Timeout.Infinite, false);

        quitWait = ThreadPool.RegisterWaitForSingleObject(quitSignal,
            (_, _) => ui.Post(_ => Quit(), null), null, Timeout.Infinite, true);

        watch.Tick += (_, _) => Watch();
        pointer.Tick += (_, _) => TrackPointer();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        RequestRebuild();
        watch.Start();
        pointer.Start();
        if (!startInTray) ShowPicker();
    }

    public static Icon AppIcon { get; } =
        new(typeof(Engine).Assembly.GetManifestResourceStream("app.ico")!);

    public Wallpaper Current => All.FirstOrDefault(w => w.Id == Settings.Current) ?? BuiltIn[0];

    // ---- windows ----

    void OnDisplayChanged(object? s, EventArgs e) => ui.Post(_ => RequestRebuild(), null);

    void OnSessionSwitch(object? s, SessionSwitchEventArgs e) => ui.Post(_ =>
    {
        if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
        if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
        Watch();
    }, null);

    async void RequestRebuild()
    {
        if (rebuilding) { rebuildAgain = true; return; }
        rebuilding = true;
        try
        {
            do
            {
                rebuildAgain = false;
                foreach (var w in windows) w.Dispose();
                windows.Clear();
                // All screens start at the same time.
                var wins = Screen.AllScreens.Select(s => { var w = new WallpaperWindow(s); w.ShowWallpaper(Current); w.Apply(Settings, false); return w; }).ToList();
                bool[] ok = await Task.WhenAll(wins.Select(async w =>
                {
                    try { return await w.StartAsync(Env); }
                    catch (Exception e) when (!exiting) { Log.Write(e); return false; }
                }));
                if (exiting) { foreach (var w in wins) w.Dispose(); return; }
                for (int i = 0; i < wins.Count; i++) if (ok[i]) windows.Add(wins[i]); else wins[i].Dispose();
                // Right after sign-in the desktop may not be there yet: look again soon.
                if (ok.Contains(false)) { await Task.Delay(300); rebuildAgain = true; }
            } while (rebuildAgain && !exiting);
        }
        finally { rebuilding = false; }
        Watch();
        if (!autoStartChecked) { autoStartChecked = true; UpgradeAutoStart(); }
    }

    /// <summary>Twice a second: recover lost windows and pause on screens nobody can see.</summary>
    void Watch()
    {
        if (exiting || rebuilding) return;
        if (windows.Any(w => w.IsDisposed || !DesktopLayer.IsAlive(w.Handle))) { RequestRebuild(); return; }

        HashSet<string> full = [], max = [];
        DesktopLayer.FindCovered(windows.Select(w => w.Screen).ToArray(), full, max);
        bool battery = Settings.PauseBattery &&
                       SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        foreach (var w in windows)
        {
            string name = w.Screen.DeviceName;
            w.Apply(Settings, UserPaused || locked || battery ||
                (Settings.PauseFullscreen && full.Contains(name)) ||
                (Settings.PauseMaximized && max.Contains(name)));
        }
    }

    void TrackPointer()
    {
        if (!Settings.Mouse || Settings.MouseOff.Contains(Current.Id) || locked || rebuilding)
        {
            catcher.Enabled = false;
            // Let go of whatever was held and forget where the mouse was.
            if (mouseWasOn) foreach (var w in windows) w.ReleaseMouse();
            (mouseWasOn, lastPoint, lastInside, lastDown) = (false, new Point(int.MinValue, 0), false, false);
            return;
        }
        mouseWasOn = true;
        var p = Cursor.Position;
        // Keep the catcher through a whole drag, even if the mouse leaves the thing being dragged.
        catcher.Enabled = catcher.Holding ||
            (p == lastPoint ? lastInside : DesktopLayer.IsDesktopAt(p)) &&
            windows.Any(w => w.WantsMouse && !w.Paused && w.Screen.Bounds.Contains(p));
        bool down = catcher.Holding || DesktopLayer.IsLeftButtonDown();
        if (p == lastPoint && down == lastDown) return;
        bool inside = catcher.Holding || DesktopLayer.IsDesktopAt(p);
        bool wasInside = lastInside;
        (lastPoint, lastDown, lastInside) = (p, down, inside);
        if (!inside && !wasInside) return;
        foreach (var w in windows)
            w.SendMouse(p, inside && w.Screen.Bounds.Contains(p), down && inside);
    }

    // ---- actions used by the tray and the picker ----

    public void Select(string id)
    {
        if (All.All(w => w.Id != id)) return;
        Settings.Current = id;
        foreach (var w in windows) w.ShowWallpaper(Current);
        Commit();
    }

    /// <summary>The switch on a wallpaper's card: may this one react to the mouse?</summary>
    public void SetInteractive(string id, bool on)
    {
        if (All.All(w => w.Id != id)) return;
        Settings.MouseOff.Remove(id);
        if (!on) Settings.MouseOff.Add(id);
        Commit();
    }

    void Next()
    {
        var all = All.Where(w => !w.Missing).ToList();
        Select(all[(all.FindIndex(w => w.Id == Current.Id) + 1) % all.Count].Id);
    }

    public void TogglePause()
    {
        UserPaused = !UserPaused;
        pauseItem.Checked = UserPaused;
        Watch();
        Changed?.Invoke();
    }

    public void AddFiles(IEnumerable<string> files)
    {
        Wallpaper? last = null;
        foreach (string f in files)
        {
            var existing = Settings.Mine.FirstOrDefault(m => string.Equals(m.Path, f, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) { last = existing; continue; }
            if (Library.FromFile(f) is not { } w) continue;
            Settings.Mine.Add(w);
            last = w;
        }
        if (last is not null) Select(last.Id);
    }

    /// <summary>Saves a wallpaper from the wallpaper maker (a new one, or changes to one made before) and shows it.</summary>
    public void SaveMade(string? id, string title, string config)
    {
        var w = Settings.Mine.FirstOrDefault(m => m.Id == id && m.Type == "made");
        if (w is null) Settings.Mine.Add(w = new Wallpaper { Id = Guid.NewGuid().ToString("N")[..10], Type = "made" });
        w.Title = string.IsNullOrWhiteSpace(title) ? "My wallpaper" : title.Trim()[..Math.Min(title.Trim().Length, 60)];
        w.Config = config;
        if (Current.Id == w.Id) foreach (var win in windows) win.ShowWallpaper(w);
        Select(w.Id);
    }

    /// <summary>Takes a wallpaper off the list. The file itself is never touched.</summary>
    public void Remove(string id)
    {
        bool current = Current.Id == id;
        if (Settings.Mine.RemoveAll(w => w.Id == id) == 0) return;
        Settings.MouseOff.Remove(id);
        if (current) Select(BuiltIn[0].Id); else Commit();
    }

    public void Commit()
    {
        try { Library.Save(Settings); } catch (Exception e) { Log.Write(e); }
        Watch();
        Changed?.Invoke();
    }

    bool? autoStart; // asking Task Scheduler takes a moment, so the answer is kept
    public bool AutoStart
    {
        get => autoStart ??= StartWithWindows.Target() is not null;
        set
        {
            if (value) StartWithWindows.Enable(); else StartWithWindows.Disable();
            autoStart = StartWithWindows.Target() is not null;
            Changed?.Invoke();
        }
    }

    /// <summary>After start-up, off the UI thread: moves an old Run-key entry for this copy to the faster task.</summary>
    void UpgradeAutoStart() => Task.Run(() =>
    {
        try { StartWithWindows.Upgrade(); bool on = StartWithWindows.Target() is not null; ui.Post(_ => { autoStart = on; Changed?.Invoke(); }, null); }
        catch (Exception e) { Log.Write(e); }
    });

    public void ShowPicker()
    {
        if (picker is null || picker.IsDisposed) picker = new PickerForm(this);
        picker.Show();
        if (picker.WindowState == FormWindowState.Minimized) picker.WindowState = FormWindowState.Normal;
        picker.Activate();
    }

    void Quit()
    {
        exiting = true;
        watch.Stop();
        pointer.Stop();
        catcher.Enabled = false;
        showWait.Unregister(null);
        quitWait.Unregister(null);
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        tray.Visible = false;
        picker?.Dispose();
        foreach (var w in windows) w.Dispose();
        listener.DestroyHandle();
        DesktopLayer.RestoreStaticWallpaper();
        Application.ExitThread();
    }

    /// <summary>Hidden top-level window that hears when Explorer has restarted.</summary>
    class Listener : NativeWindow
    {
        readonly int taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        readonly Action onRestart;
        public Listener(Action onRestart) { this.onRestart = onRestart; CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == taskbarCreated) onRestart();
            base.WndProc(ref m);
        }
        [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int RegisterWindowMessage(string s);
    }
}

static class Log
{
    public static void Write(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Library.DataDir);
            File.AppendAllText(Path.Combine(Library.DataDir, "log.txt"), $"{DateTime.Now:s} {e}\n\n");
        }
        catch (IOException) { }
    }
}
