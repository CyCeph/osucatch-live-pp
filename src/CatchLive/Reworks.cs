using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;

namespace CatchLive;

/// <summary>
/// An osu! fork whose catch calculator PP mode can use instead of live pp: a proposed rework, or
/// (<paramref name="Historical"/>) pp as it used to be.
/// </summary>
public sealed record Rework(string Id, string ShortName, string Description, string Repo, string Branch, bool Historical = false)
{
    /// <summary>How the overlay and window mark its numbers: "proposed" or "historical".</summary>
    public string Kind => Historical ? "historical" : "proposed";
}

/// <summary>
/// The reworks PP mode offers (the same list as the Fruitino Discord bot). Each one's calculator is
/// built by GitHub Actions for every release and kept on one separate release, "rework-calculators"
/// (rework-{id}-{version}.zip), so app releases only carry the app. Downloaded the first time a player picks it.
/// </summary>
public static class Reworks
{
    public static readonly Rework[] All =
    [
        new("trig0n-rework", "trig0n rework", "trig0n's catch rework", "https://github.com/vernonlim/osu", "autobalancer/trig0n-rework-dev"),
        new("harmonic-weighting", "Harmonic weighting", "Harmonic weighting (confirmed, live ~January)", "https://github.com/trig0n03/osu", "harmonic-weighting"),
        new("edge-dash", "Edge dash", "trig0n's edge dash rework (unconfirmed)", "https://github.com/trig0n03/osu", "Edge-dash-rework"),
        new("visual-changes", "Visual changes", "trig0n's visual changes rework (unconfirmed)", "https://github.com/trig0n03/osu", "Visual-changes-rework"),
        new("pp-before-may2020", "Pre-May 2020", "osu!catch pp as it was before May 2020", "https://github.com/wulpine/osu", "pp-before-may2020", Historical: true),
    ];

    public static Rework? Find(string id) => All.FirstOrDefault(r => r.Id == id);

    /// <summary>The release this build came from; rework calculators are fetched from the same release.</summary>
    public static string AppVersion => Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";

    public static string Folder(Rework rework) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osucatch-live-pp", "reworks", AppVersion, rework.Id);

    public static bool IsDownloaded(Rework rework) => File.Exists(Path.Combine(Folder(rework), ReworkCalculator.EntryDll));

    private static string url(Rework rework) =>
        $"https://github.com/CyCeph/osucatch-live-pp/releases/download/rework-calculators/rework-{rework.Id}-{AppVersion}.zip";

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
    private readonly MethodInfo create, info, update;

    public ReworkCalculator(Rework rework, string folder)
    {
        Rework = rework;
        var context = new FolderLoadContext(folder);
        var entry = context.LoadFromAssemblyPath(Path.Combine(folder, EntryDll)).GetType("CatchLive.ReworkEntry", true)!;
        create = entry.GetMethod("Create")!;
        info = entry.GetMethod("Info")!;
        update = entry.GetMethod("Update")!;
    }

    public ReworkMap Load(string osuContent, string modKey)
    {
        object map = invoke(create, osuContent, modKey);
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
