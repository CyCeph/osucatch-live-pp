using System.Text.Json;

namespace CatchLive;

/// <summary>Overlay settings, saved in %APPDATA%\osucatch-live-pp\settings.json and pushed to every open overlay when changed.</summary>
public sealed class Settings
{
    public int Port { get; set; } = 24051;
    /// <summary>"default", or "track": the look of track.cyceph.xyz's own stream overlay.</summary>
    public string Theme { get; set; } = "default";
    /// <summary>"live", or a rework id from <see cref="Reworks.All"/>.</summary>
    public string PpMode { get; set; } = "live";
    /// <summary>With a rework selected, also show live pp and the difference.</summary>
    public bool CompareLive { get; set; }
    public bool ShowTitle { get; set; } = true;
    public bool ShowGraph { get; set; } = true;
    public bool ShowPp { get; set; } = true;
    public bool ShowFcPp { get; set; } = true;
    public bool ShowStats { get; set; } = true;
    public string Accent { get; set; } = "#7fd4ff";
    public int ScalePercent { get; set; } = 100;
    public int BackgroundOpacity { get; set; } = 78;

    /// <summary>Theme ids, names shown in the window, and the accent and opacity each starts with.</summary>
    public static readonly (string Id, string Name, string Accent, int Opacity)[] Themes =
    [
        ("default", "Default", "#7fd4ff", 78),
        ("track", "track.cyceph.xyz", "#ffd700", 90),
    ];

    private static readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osucatch-live-pp", "settings.json");
    private static readonly JsonSerializerOptions json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new(); }
        catch { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, json));
    }
}
