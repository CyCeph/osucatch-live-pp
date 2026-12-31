using System.Diagnostics;
using System.Runtime.InteropServices;
using CatchLive.Lazer;
using CatchLive.Stable;

namespace CatchLive;

/// <summary>Reads whichever osu! is running, stable or lazer. With both open, the one last used counts.</summary>
internal sealed class OsuReader : IDisposable
{
    [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

    private readonly StableReader stable = new();
    private readonly LazerReader lazer = new();
    private int stablePid, lazerPid;
    private long lastLook;
    private bool useLazer;
    private (string File, DateTime Saved, bool Fullscreen) display = ("", default, false);

    /// <summary>osu!stable's window while osu! is set to fullscreen, which covers every other window. Otherwise 0; lazer's fullscreen doesn't.</summary>
    public nint FullscreenWindow { get; private set; }

    public string LocalPlayer => useLazer ? lazer.LocalPlayer : stable.LocalPlayer;

    public GameState? Read()
    {
        look();
        GetWindowThreadProcessId(GetForegroundWindow(), out int front);
        if (lazerPid == 0 || stablePid == 0) useLazer = lazerPid != 0;
        else if (front == lazerPid || front == stablePid) useLazer = front == lazerPid;

        if (useLazer) return lazer.TryAttach(() => process(lazerPid)) ? lazer.Read() : null;
        return stable.Read(() => process(stablePid));
    }

    /// <summary>Which osu!s are running; both are called "osu!". Looked up once a second.</summary>
    private void look()
    {
        if (lastLook != 0 && Environment.TickCount64 - lastLook < 1000) return;
        lastLook = Environment.TickCount64;
        int foundStable = 0, foundLazer = 0;
        foreach (var p in Process.GetProcessesByName("osu!"))
            using (p)
            {
                if (p.Id == stablePid) foundStable = p.Id;
                else if (p.Id == lazerPid) foundLazer = p.Id;
                else if (isLazer(p)) foundLazer = p.Id;
                else foundStable = p.Id;
            }
        (stablePid, lazerPid) = (foundStable, foundLazer);
        FullscreenWindow = findFullscreen();
    }

    /// <summary>From osu!'s settings file, which osu! also saves while it runs. Only read again when it's a new one.</summary>
    private nint findFullscreen()
    {
        try
        {
            using var p = process(stablePid);
            if (p == null) return 0;
            if (display.File == "" || !File.Exists(display.File))
            {
                var folder = new DirectoryInfo(Path.GetDirectoryName(p.MainModule!.FileName)!);
                // One for each Windows user; the last one saved is the one in use.
                display = (folder.GetFiles("osu!.*.cfg").MaxBy(f => f.LastWriteTimeUtc)?.FullName ?? "", default, false);
                if (display.File == "") return 0;
            }
            var saved = File.GetLastWriteTimeUtc(display.File);
            if (saved != display.Saved)
            {
                using var text = new StreamReader(new FileStream(display.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                display = (display.File, saved, IsFullscreen(text.ReadToEnd()));
            }
            return display.Fullscreen ? p.MainWindowHandle : 0;
        }
        catch { return 0; } // osu! is closing, saving the file, or not readable
    }

    internal static bool IsFullscreen(string config) =>
        config.Split('\n').Any(line => line.Split('=', 2) is [var name, var value] && name.Trim() == "Fullscreen" && value.Trim() == "1");

    private static bool isLazer(Process p)
    {
        try { return File.Exists(Path.Combine(Path.GetDirectoryName(p.MainModule!.FileName)!, "osu.Game.dll")); }
        catch { return false; } // not readable: say so the way it always has
    }

    private static Process? process(int pid)
    {
        try { return pid == 0 ? null : Process.GetProcessById(pid); }
        catch (ArgumentException) { return null; }
    }

    public void Dispose()
    {
        stable.Dispose();
        lazer.Dispose();
    }
}
