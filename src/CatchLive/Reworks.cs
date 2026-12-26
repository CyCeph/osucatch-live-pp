using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;

namespace CatchLive;

/// <summary>
/// An osu! fork whose catch calculator PP mode can use instead of live pp: a proposed rework, or
/// (<paramref name="Historical"/>) pp as it used to be, or (<paramref name="Confirmed"/>) as it will be.
/// <paramref name="Branch"/> is a branch name, or a full ref for anything else (refs/tags/...).
/// </summary>
public sealed record Rework(string Id, string ShortName, string Description, string Repo, string Branch, bool Historical = false, bool Confirmed = false)
{
    /// <summary>How the overlay and window mark its numbers: "proposed" or "historical", or just "pp" for confirmed changes.</summary>
    public string Kind => Historical ? "historical" : Confirmed ? "pp" : "proposed";
}

/// <summary>
/// The reworks PP mode offers (the same list as the Fruitino Discord bot). Each one's calculator is
/// built by GitHub Actions and kept on one separate release, "rework-calculators" (rework-{id}-{key}.zip), so
/// app releases only carry the app. The key only changes when the rework's code does (.github/rework-keys.py),
/// so a calculator stays in use across app updates. Downloaded the first time a player picks it.
/// </summary>
public static class Reworks
{
    public static readonly Rework[] All =
    [
        new("pp-dev", "Confirmed changes", "Confirmed changes (osu!'s next pp update, so far)", "https://github.com/ppy/osu", "pp-dev", Confirmed: true),
        new("trig0n-rework", "trig0n rework", "trig0n's catch rework", "https://github.com/vernonlim/osu", "autobalancer/trig0n-rework-dev"),
        new("harmonic-weighting", "Harmonic weighting", "Harmonic weighting (part of the confirmed changes)", "https://github.com/trig0n03/osu", "harmonic-weighting"),
        new("edge-dash", "Edge dash", "trig0n's edge dash rework (unconfirmed)", "https://github.com/trig0n03/osu", "Edge-dash-rework"),
        new("visual-changes", "Visual changes", "trig0n's visual changes rework (unconfirmed)", "https://github.com/trig0n03/osu", "Visual-changes-rework"),
        new("pp-before-may2020", "Pre-May 2020", "osu!catch pp as it was before May 2020", "https://github.com/wulpine/osu", "pp-before-may2020", Historical: true),
        new("pp-2020-2025", "2020-2025", "osu!catch pp as it was from May 2020 to late 2025", "https://github.com/ppy/osu", "refs/tags/2025.304.0", Historical: true),
        new("pp-2025-2026", "2025-2026", "osu!catch pp as it was from late 2025 to July 2026", "https://github.com/ppy/osu", "refs/tags/2025.1029.0", Historical: true),
    ];

    public static Rework? Find(string id) => All.FirstOrDefault(r => r.Id == id);

    /// <summary>The release this build came from.</summary>
    public static string AppVersion => Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";

    private static readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osucatch-live-pp", "reworks");
    private static readonly Dictionary<string, string> keys = readKeys();

    private static Dictionary<string, string> readKeys()
    {
        // Missing in a build from source, unless the script was run first.
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("rework-keys.txt");
        if (stream == null) return [];
        return new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ')).ToDictionary(p => p[0], p => p[1]);
    }

    private static string key(Rework rework) => keys.GetValueOrDefault(rework.Id, "source");

    public static string Folder(Rework rework) => Path.Combine(root, rework.Id, key(rework));

    /// <summary>Removes calculators this version doesn't use: older ones, and the folder per app version that versions before 0.7.3 made.</summary>
    public static void CleanUp()
    {
        if (keys.Count == 0 || !Directory.Exists(root)) return;
        var used = All.Select(Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in Directory.GetDirectories(root))
        {
            var unused = Find(Path.GetFileName(folder)) == null ? [folder] : Directory.GetDirectories(folder).Where(f => !used.Contains(f));
            foreach (string f in unused)
                try { Directory.Delete(f, true); } catch { } // still open somewhere: next time
        }
    }

    public static bool IsDownloaded(Rework rework) => File.Exists(Path.Combine(Folder(rework), ReworkCalculator.EntryDll));

    private static string url(Rework rework) =>
        $"https://github.com/CyCeph/osucatch-live-pp/releases/download/rework-calculators/rework-{rework.Id}-{key(rework)}.zip";

    private static readonly HttpClient http = new() { DefaultRequestHeaders = { { "User-Agent", "osucatch-live-pp" } } };

    /// <summary>Download size in bytes, or null when it can't be found out (offline, or not on the release).</summary>
    public static async Task<long?> DownloadSize(Rework rework)
    {
        try
        {
            using var response = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url(rework)));
            return response.IsSuccessStatusCode ? response.Content.Headers.ContentLength : null;
        }
        catch { return null; }
    }

    public static async Task Download(Rework rework)
    {
        string folder = Folder(rework);
        string temp = folder + ".download";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);

        using (var response = await http.GetAsync(url(rework), HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var zip = await response.Content.ReadAsStreamAsync();
            ZipFile.ExtractToDirectory(zip, temp);
        }
        if (!File.Exists(Path.Combine(temp, ReworkCalculator.EntryDll)))
            throw new InvalidDataException("the download doesn't contain a rework calculator");

        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.Move(temp, folder);
    }
}

/// <summary>
/// One rework's calculator, loaded into its own assembly context so its copy of osu!'s code sits
/// next to the app's live one. Assemblies the rework doesn't ship come from the app.
/// </summary>
public sealed class ReworkCalculator
{
    public const string EntryDll = "osucatch-live-pp-rework.dll";

    public Rework Rework { get; }
    /// <summary>This build's own copy of <see cref="MapPp"/>.</summary>
    internal Type MapType { get; }
    private readonly MethodInfo create, info, update;

    public ReworkCalculator(Rework rework, string folder)
    {
        Rework = rework;
        var context = new FolderLoadContext(folder);
        var entry = context.LoadFromAssemblyPath(Path.Combine(folder, EntryDll)).GetType("CatchLive.ReworkEntry", true)!;
        MapType = entry.Assembly.GetType("CatchLive.MapPp", true)!;
        create = entry.GetMethod("Create")!;
        info = entry.GetMethod("Info")!;
        update = entry.GetMethod("Update")!;
    }

    public ReworkMap Load(string osuContent, string modKey) => load(invoke(create, osuContent, modKey));

    /// <summary>With lazer's mods and settings too.</summary>
    public ReworkMap Load(string osuContent, ScoreMod[] mods) =>
        ScoreMod.ArePlain(mods) ? Load(osuContent, ScoreMod.Key(mods)) : load(RowPp.Load(MapType, osuContent, mods));

    private ReworkMap load(object map)
    {
        var i = (double[])invoke(info, map);
        return new ReworkMap(this, map, i[0], i[1]);
    }

    internal LivePp Update(object map, Hits h)
    {
        var r = (double[])invoke(update, map, h.Fruits, h.Droplets, h.TinyDroplets, h.TinyMisses, h.Misses, h.MaxCombo);
        return new LivePp(r[0], r[1], r[2], r[3]);
    }

    private static object invoke(MethodInfo method, params object[] args)
    {
        try { return method.Invoke(null, args)!; }
        catch (TargetInvocationException e) when (e.InnerException != null) { throw e.InnerException; }
    }

    private sealed class FolderLoadContext(string folder) : AssemblyLoadContext(isCollectible: false)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}

public sealed record ReworkMap(ReworkCalculator Calculator, object Map, double Stars, double SsPp)
{
    public LivePp Update(Hits hits) => Calculator.Update(Map, hits);
}
