using System.Text.Json;

namespace CatchLive;

/// <summary>Overlay settings, saved in %APPDATA%\osucatch-live-pp\settings.json and pushed to every open overlay when changed.</summary>
public sealed class Settings
{
    public int Port { get; set; } = 24051;
    public bool ShowTitle { get; set; } = true;
    public bool ShowGraph { get; set; } = true;
    public bool ShowPp { get; set; } = true;
    public bool ShowFcPp { get; set; } = true;
    public bool ShowStats { get; set; } = true;
    public string Accent { get; set; } = "#7fd4ff";
    public int ScalePercent { get; set; } = 100;
    public int BackgroundOpacity { get; set; } = 78;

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
