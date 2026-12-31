using System.Text.Json;

namespace CatchLive;

/// <summary>
/// A part's place on the 1920x1080 screen: its left edge, and its top edge from the top or, with
/// <paramref name="Bottom"/>, its bottom edge from the bottom.
/// <paramref name="Width"/> is before scaling, null for the standard one. <paramref name="Height"/> is the pp card's
/// graph height, or the leaderboard's number of rows.
/// </summary>
public sealed record Place(double X, double Y, double Scale, bool Bottom, bool Show, double? Width = null, double? Height = null, Look? Look = null, string[]? Hide = null);

/// <summary>A part's own colours (#rrggbb), opacities (percent), font, text outline (pixels) and text alignment ("center" or "right", null is left). Null follows the settings for both overlays.</summary>
public sealed record Look(string? Accent = null, string? Text = null, string? Number = null, string? Background = null,
    int? BackgroundOpacity = null, int? Opacity = null, string? Font = null,
    int? Outline = null, string? OutlineColor = null, string? Align = null);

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
    /// <summary>Whose scores the leaderboard has: "all" mods, the mods of the "play", or the "chosen" ones in <see cref="ChosenMods"/>. The last two need the player's own osu! key.</summary>
    public string LeaderboardMods { get; set; } = "all";
    /// <summary>Mods like "HR". Empty is scores without mods.</summary>
    public string[] ChosenMods { get; set; } = [];
    /// <summary>In replays and when spectating, the player only once on the leaderboard: the climbing row, without the score they already have there.</summary>
    public bool HideReplayRow { get; set; }
    /// <summary>The player's picture, flag and ranks above the leaderboard.</summary>
    public bool ShowPlayer { get; set; } = true;
    /// <summary>"25/1604 Combo (828)" on the leaderboard layout: the combo, the map's, and the best so far.</summary>
    public bool ShowCombo { get; set; }
    /// <summary>On the leaderboard layout, only the pp in a small box, apart from the pp card.</summary>
    public bool ShowCounter { get; set; }
    /// <summary>"pp", or "fc" for "451pp/480pp": the pp now and if the rest is an FC.</summary>
    public string CounterStyle { get; set; } = "pp";
    /// <summary>On the leaderboard layout, the score in a small box, for playing with osu!'s own hidden.</summary>
    public bool ShowScore { get; set; }
    /// <summary>On the leaderboard layout, the map's title, artist, mapper, difficulty and mods.</summary>
    public bool ShowInfo { get; set; }
    /// <summary>On the leaderboard layout, a ring or bar that fills as the map goes by, with the time played.</summary>
    public bool ShowTime { get; set; }
    /// <summary>"ring" or "bar".</summary>
    public string TimeStyle { get; set; } = "ring";
    /// <summary>A full-screen results screen over osu!'s own, after a play.</summary>
    public bool ShowResults { get; set; }
    /// <summary>Where the layout editor put the leaderboard layout's parts ("player", "board", "card", "combo", "time", "counter", "score", "info"). Null is the standard layout.</summary>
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

    /// <summary>The pp in a small window on top of osu!, on the player's own screen.</summary>
    public bool PpWindow { get; set; }
    /// <summary>Clicks go through the pp window, and it can't be dragged.</summary>
    public bool PpWindowLocked { get; set; }
    public int PpWindowScale { get; set; } = 100;
    /// <summary>Where the pp window was dragged to, in screen pixels.</summary>
    public int? PpWindowX { get; set; }
    public int? PpWindowY { get; set; }

    /// <summary>Theme ids, names shown in the window, and the accent and opacity each starts with.</summary>
    public static readonly (string Id, string Name, string Accent, int Opacity)[] Themes =
    [
        ("default", "Default", "#7fd4ff", 78),
        ("track", "track.cyceph.xyz", "#ffd700", 90),
    ];

    /// <summary>Set by --port: a test copy uses the saved settings but never changes them.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool ReadOnly { get; set; }

    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osucatch-live-pp");
    private static readonly string path = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new(); }
        catch { return new(); }
    }

    public void Save()
    {
        if (ReadOnly) return;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(path, JsonSerializer.Serialize(this, json));
    }
}
