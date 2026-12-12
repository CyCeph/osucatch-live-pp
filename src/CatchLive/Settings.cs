using System.Text.Json;

namespace CatchLive;

/// <summary>
/// A part's place on the 1920x1080 screen: its left edge, and its top edge from the top or, with
/// <paramref name="Bottom"/>, its bottom edge from the bottom.
/// <paramref name="Width"/> is before scaling, null for the standard one. <paramref name="Height"/> is the pp card's
/// graph height, or the leaderboard's number of rows.
/// </summary>
public sealed record Place(double X, double Y, double Scale, bool Bottom, bool Show, double? Width = null, double? Height = null, Look? Look = null);

/// <summary>A part's own colours (#rrggbb), opacities (percent) and font. Null follows the settings for both overlays.</summary>
public sealed record Look(string? Accent = null, string? Text = null, string? Number = null, string? Background = null,
    int? BackgroundOpacity = null, int? Opacity = null, string? Font = null);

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
    /// <summary>What the leaderboard layout ranks by: "pp" or "score".</summary>
    public string LeaderboardSort { get; set; } = "pp";
    /// <summary>Fade the leaderboard layout out between plays, instead of keeping it up in song select and the menu.</summary>
    public bool LeaderboardFade { get; set; } = true;
    /// <summary>The player's picture, flag and ranks above the leaderboard.</summary>
    public bool ShowPlayer { get; set; } = true;
    /// <summary>A full-screen results screen over osu!'s own, after a play.</summary>
    public bool ShowResults { get; set; }
    /// <summary>Where the layout editor put the leaderboard layout's parts ("player", "board", "card"). Null is the standard layout.</summary>
    public Dictionary<string, Place>? Layout { get; set; }
    /// <summary>An installed font for both overlays, or empty for the theme's own.</summary>
    public string Font { get; set; } = "";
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

    /// <summary>Set by --port: a test copy uses the saved settings but never changes them.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool ReadOnly { get; set; }

    private static readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osucatch-live-pp", "settings.json");
    private static readonly JsonSerializerOptions json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new(); }
        catch { return new(); }
    }

    public void Save()
    {
        if (ReadOnly) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, json));
    }
}
