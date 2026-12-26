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
    }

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
