using System.Diagnostics;

namespace CatchLive.Stable;

public enum OsuStatus { Menu = 0, Editor = 1, Playing = 2, SongSelect = 5, Results = 7, Multiplayer = 11, Unknown = -1 }

public record GameState(
    OsuStatus Status,
    int PlayTime,
    int BeatmapId,
    string? Md5,
    string? OsuFile,
    int Mods,
    Hits? Hits,
    int Combo);

/// <summary>
/// Reads osu!stable's game state from its memory. Read-only: nothing in osu! is written or hooked.
/// Code spots are found by byte pattern once per osu! launch, then followed as pointers each read.
/// </summary>
public sealed class StableReader : IDisposable
{
    private ProcessMemory? memory;
    private long baseSig, statusSig, playTimeSig, menuModsSig, rulesetsSig;
    private string? songsFolder;

    public bool Connected => memory is { HasExited: false } && baseSig != 0;

    /// <summary>Attaches to a running osu! if not attached yet. Returns false while osu! isn't running.</summary>
    public bool TryAttach()
    {
        if (Connected) return true;
        Dispose();
        var process = Process.GetProcessesByName("osu!").FirstOrDefault();
        if (process == null) return false;

        memory = new ProcessMemory(process);
        baseSig = memory.Scan("F8 01 74 04 83 65");
        statusSig = memory.Scan("48 83 F8 04 73 1E");
        playTimeSig = memory.Scan("5E 5F 5D C3 A1 ?? ?? ?? ?? 89 ?? 04");
        menuModsSig = memory.Scan("C8 FF ?? ?? ?? ?? ?? 81 0D ?? ?? ?? ?? 00 08 00 00");
        rulesetsSig = memory.Scan("7D 15 A1 ?? ?? ?? ?? 85 C0");
        songsFolder = findSongsFolder(process);
        // osu! fills these in a few seconds after starting; try again on the next call until then.
        if (baseSig == 0 || statusSig == 0 || rulesetsSig == 0) { Dispose(); return false; }
        return true;
    }

    public GameState? Read()
    {
        if (!TryAttach()) return null;
        var m = memory!;

        var status = (OsuStatus)(m.Int(m.Ptr(statusSig - 0x4)) ?? -1);
        int playTime = playTimeSig != 0 ? m.Int(m.Ptr(playTimeSig + 0x5)) ?? 0 : 0;

        uint beatmap = m.Ptr(m.Ptr(baseSig - 0xC));
        int id = beatmap != 0 ? m.Int(beatmap + 0xC8) ?? 0 : 0;
        string? md5 = beatmap != 0 ? m.String(beatmap + 0x6C) : null;
        string? folder = beatmap != 0 ? m.String(beatmap + 0x78) : null;
        string? file = beatmap != 0 ? m.String(beatmap + 0x90) : null;
        string? osuFile = songsFolder != null && folder != null && file != null ? Path.Combine(songsFolder, folder, file) : null;

        int mods = menuModsSig != 0 ? m.Int(m.Ptr(menuModsSig + 0x9)) ?? 0 : 0;
        Hits? hits = null;
        int combo = 0;

        if (status == OsuStatus.Playing)
        {
            uint ruleset = m.Ptr(m.Ptr(rulesetsSig - 0xB) + 0x4);
            uint gameplay = ruleset != 0 ? m.Ptr(ruleset + 0x64) : 0;
            uint score = gameplay != 0 ? m.Ptr(gameplay + 0x38) : 0;
            if (score != 0)
            {
                // Catch's hit counts in stable's slots: 300 fruits, 100 droplets, 50 tiny droplets,
                // katu tiny droplets missed, miss fruits and droplets missed.
                int n100 = m.UShort(score + 0x88) ?? 0, n300 = m.UShort(score + 0x8A) ?? 0, n50 = m.UShort(score + 0x8C) ?? 0;
                int katu = m.UShort(score + 0x90) ?? 0, miss = m.UShort(score + 0x92) ?? 0;
                combo = m.UShort(score + 0x94) ?? 0;
                int maxCombo = m.UShort(score + 0x68) ?? 0;
                hits = new Hits(n300, n100, n50, katu, miss, maxCombo);

                // The score's mods are stored xor-ed with a key next to them.
                uint modsObj = m.Ptr(score + 0x1C);
                if (modsObj != 0 && m.Int(modsObj + 0xC) is { } a && m.Int(modsObj + 0x8) is { } b) mods = a ^ b;
            }
        }

        return new GameState(status, playTime, id, md5, osuFile, mods, hits, combo);
    }

    /// <summary>osu!'s Songs folder: BeatmapDirectory from the user's osu!.*.cfg, else Songs next to osu!.exe.</summary>
    private static string? findSongsFolder(Process process)
    {
        string? exe = null;
        try { exe = process.MainModule?.FileName; } catch { }
        string? dir = exe != null ? Path.GetDirectoryName(exe) : null;
        if (dir == null) return null;

        foreach (var cfg in Directory.GetFiles(dir, "osu!.*.cfg"))
        {
            foreach (var line in File.ReadLines(cfg))
            {
                if (!line.StartsWith("BeatmapDirectory", StringComparison.Ordinal)) continue;
                string value = line[(line.IndexOf('=') + 1)..].Trim();
                if (value.Length > 0) return Path.IsPathRooted(value) ? value : Path.Combine(dir, value);
            }
        }
        return Path.Combine(dir, "Songs");
    }

    /// <summary>osu!stable's mod bits as a mod key (HDHRDT); NC counts as DT, and mods that don't change pp are left out.</summary>
    public static string ModKey(int bits)
    {
        var key = "";
        if ((bits & 8) != 0) key += "HD";
        if ((bits & 2) != 0) key += "EZ";
        if ((bits & 16) != 0) key += "HR";
        if ((bits & (64 | 512)) != 0) key += "DT";
        if ((bits & 256) != 0) key += "HT";
        if ((bits & 1024) != 0) key += "FL";
        return key == "" ? "NM" : key;
    }

    public void Dispose()
    {
        memory?.Dispose();
        memory = null;
        baseSig = 0;
    }
}
