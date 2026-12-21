using System.Text.Json;

namespace LiveWallpaper;

/// <summary>One wallpaper. Built-in scenes live in Web\scenes; the user's own point at a file anywhere on disk.</summary>
class Wallpaper
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Type { get; set; } = "scene";   // scene | video | image | web | made
    public string? Path { get; set; }             // null for built-in scenes and for ones made in the app
    public string? Config { get; set; }           // what the wallpaper maker was told (JSON), for "made"

    /// <summary>What it does with the mouse, in words; null if it ignores it.</summary>
    public string? Mouse { get => Type switch { "web" => "This page may react to the mouse.", "made" => "Emojis move out of the way of the mouse.", _ => mouse }; set => mouse = value; }
    string? mouse;

    public bool BuiltIn => Type == "scene";
    public string Host => $"w-{Id}.example";
    public bool Missing => Path is not null && !File.Exists(Path);
    string FileUrl => $"https://{Host}/{Uri.EscapeDataString(System.IO.Path.GetFileName(Path!))}";

    /// <summary>Address of the page that shows this wallpaper.</summary>
    public string PageUrl => Type switch
    {
        "scene" => $"https://app.example/scenes/{Id}.html",
        "web" => FileUrl,
        "made" => $"https://app.example/scenes/made.html?c={Uri.EscapeDataString(Config ?? "{}")}",
        _ => $"https://app.example/media.html?type={Type}&src={Uri.EscapeDataString(FileUrl)}"
    };

    public string? ThumbUrl => Type switch
    {
        "scene" => $"https://app.example/thumbs/{Id}.jpg",
        "web" or "made" => null,
        _ => FileUrl
    };
}

class Settings
{
    public string Current { get; set; } = "saturn";
    public double Speed { get; set; } = 1;
    public double Brightness { get; set; } = 1;
    public double Volume { get; set; } = 0;
    public double Quality { get; set; } = 1;
    public int Fps { get; set; } = 60;
    public string Fit { get; set; } = "cover";
    public bool Mouse { get; set; } = true;
    /// <summary>Wallpapers whose own switch for the mouse is off.</summary>
    public List<string> MouseOff { get; set; } = [];
    public bool PauseFullscreen { get; set; } = true;
    public bool PauseMaximized { get; set; } = true;
    public bool PauseBattery { get; set; } = false;
    public List<Wallpaper> Mine { get; set; } = [];
}

static class Library
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true
    };
    public static readonly string WebDir = System.IO.Path.Combine(AppContext.BaseDirectory, "Web");
    public static readonly string DataDir = System.IO.Path.Combine(AppContext.BaseDirectory, "Data");
    static readonly string SettingsFile = System.IO.Path.Combine(DataDir, "settings.json");

    static readonly string[] Video = [".mp4", ".webm", ".m4v", ".mov", ".mkv"];
    static readonly string[] Image = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".bmp", ".svg"];
    static readonly string[] Web = [".html", ".htm"];

    public static string DialogFilter
    {
        get
        {
            static string P(string[] e) => string.Join(";", e.Select(x => "*" + x));
            return $"Wallpapers|{P([.. Video, .. Image, .. Web])}|Videos|{P(Video)}|Images|{P(Image)}|Web pages|{P(Web)}";
        }
    }

    /// <summary>The scenes in scenes.json, and those in scenes.personal.json if there is one (never packaged or published).</summary>
    public static List<Wallpaper> LoadBuiltIn() =>
        [.. new[] { "scenes.json", "scenes.personal.json" }.Select(f => System.IO.Path.Combine(WebDir, f)).Where(File.Exists)
            .SelectMany(f => JsonSerializer.Deserialize<List<Wallpaper>>(File.ReadAllText(f), Json) ?? [])];

    public static Settings LoadSettings()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile), Json) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
        catch (JsonException)
        {
            // Keep the damaged file so the user's library list can still be recovered by hand.
            File.Copy(SettingsFile, SettingsFile + ".broken", true);
            return new();
        }
    }

    public static void Save(Settings s)
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(SettingsFile + ".tmp", JsonSerializer.Serialize(s, Json));
        File.Move(SettingsFile + ".tmp", SettingsFile, true);
    }

    public static Wallpaper? FromFile(string path)
    {
        string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        string? type = Video.Contains(ext) ? "video" : Image.Contains(ext) ? "image" : Web.Contains(ext) ? "web" : null;
        if (type is null) return null;
        string title = System.IO.Path.GetFileNameWithoutExtension(path);
        if (type == "web" && title.Equals("index", StringComparison.OrdinalIgnoreCase))
            title = new DirectoryInfo(System.IO.Path.GetDirectoryName(path)!).Name;
        return new Wallpaper { Id = Guid.NewGuid().ToString("N")[..10], Title = title, Type = type, Path = path };
    }
}
