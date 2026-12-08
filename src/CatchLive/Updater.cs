using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace CatchLive;

public sealed record UpdateInfo(string Version, string ZipUrl, long Size);

/// <summary>
/// Checks GitHub for a newer release and, when the player clicks Update, swaps the running exe for
/// the new one and restarts. Windows lets a running exe be renamed, so no separate updater is needed.
/// </summary>
public static class Updater
{
    private static readonly HttpClient http = new() { DefaultRequestHeaders = { { "User-Agent", "osucatch-live-pp" } } };

    /// <summary>Only the published single-file exe can replace itself; a build run from source can't.</summary>
    public static bool CanSelfUpdate => string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location) && Environment.ProcessPath != null;

    /// <summary>The newer release, or null when this is the latest (or GitHub can't be reached).</summary>
    public static async Task<UpdateInfo?> Check()
    {
        try
        {
            // "latest" skips pre-releases, so the rework-calculators release never counts.
            using var doc = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/CyCeph/osucatch-live-pp/releases/latest"));
            string tag = doc.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v');
            if (!Version.TryParse(tag, out var latest) || !Version.TryParse(Reworks.AppVersion, out var current) || latest <= current) return null;

            foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() == "osucatch-live-pp.zip")
                    return new UpdateInfo(tag, asset.GetProperty("browser_download_url").GetString()!, asset.GetProperty("size").GetInt64());
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>Downloads the update, puts it in place of the running exe and starts it. The caller then exits.</summary>
    public static async Task Install(UpdateInfo update, IProgress<int> progress)
    {
        string exe = Environment.ProcessPath!;
        string dir = Path.GetDirectoryName(exe)!;
        string zipPath = Path.Combine(dir, "osucatch-live-pp.update.zip");
        string newExe = exe + ".new", oldExe = exe + ".old";

        using (var response = await http.GetAsync(update.ZipUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? update.Size;
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var output = File.Create(zipPath);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                if (total > 0) progress.Report((int)(done * 100 / total));
            }
        }

        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("osucatch-live-pp.exe", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("the update doesn't contain osucatch-live-pp.exe");
            entry.ExtractToFile(newExe, true);
        }
        File.Delete(zipPath);

        if (File.Exists(oldExe)) File.Delete(oldExe);
        File.Move(exe, oldExe);
        File.Move(newExe, exe);
        // --updated: this copy is still running for a moment, so the new one waits for it instead of giving way.
        Process.Start(new ProcessStartInfo(exe, Program.UpdatedArg) { UseShellExecute = true, WorkingDirectory = dir });
    }

    /// <summary>Removes the previous exe a finished update left behind.</summary>
    public static void CleanUp()
    {
        if (!CanSelfUpdate) return;
        try { File.Delete(Environment.ProcessPath! + ".old"); } catch { }
    }
}
