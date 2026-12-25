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
    int Combo,
    string Player,
    int Score,
    bool NoPp,
    bool Replay);

/// <summary>
/// Reads osu!stable's game state from its memory. Read-only: nothing in osu! is written or hooked.
/// Code spots are found by byte pattern once per osu! launch, then followed as pointers each read.
/// </summary>
public sealed class StableReader : IDisposable
{
    private ProcessMemory? memory;
    private long baseSig, statusSig, playTimeSig, menuModsSig, rulesetsSig, replaySig;
    private long lastSearch;
    private string? songsFolder;

    /// <summary>The name osu! is signed in with, from its settings file.</summary>
    public string LocalPlayer { get; private set; } = "";

    public bool Connected => memory is { HasExited: false } && baseSig != 0;

    /// <summary>Attaches to a running osu! if not attached yet. Returns false while osu! isn't running.</summary>
    public bool TryAttach()
    {
        if (Connected) { findLate(); return true; }
        Dispose();
        var process = Process.GetProcessesByName("osu!").FirstOrDefault();
        if (process == null) return false;

        memory = new ProcessMemory(process);
        baseSig = memory.Scan("F8 01 74 04 83 65");
        statusSig = memory.Scan("48 83 F8 04 73 1E");
        playTimeSig = menuModsSig = replaySig = lastSearch = 0;
        findLate();
        rulesetsSig = memory.Scan("7D 15 A1 ?? ?? ?? ?? 85 C0");
        songsFolder = findSongsFolder(process);
        // osu! fills these in a few seconds after starting; try again on the next call until then.
        if (baseSig == 0 || statusSig == 0 || rulesetsSig == 0) { Dispose(); return false; }
        return true;
    }

    /// <summary>The clock, song select's mods and the replay switch can turn up later than the rest: look again every 5 seconds until they're all there.</summary>
    private void findLate()
    {
        if (playTimeSig != 0 && menuModsSig != 0 && replaySig != 0 || lastSearch != 0 && Environment.TickCount64 - lastSearch < 5000) return;
        if (playTimeSig == 0) playTimeSig = memory!.Scan("5E 5F 5D C3 A1 ?? ?? ?? ?? 89 ?? 04");
        if (menuModsSig == 0) menuModsSig = memory!.Scan("C8 FF ?? ?? ?? ?? ?? 81 0D ?? ?? ?? ?? 00 08 00 00");
        // Where osu! turns replay mode on or off.
        if (replaySig == 0) replaySig = memory!.Scan("C6 05 ?? ?? ?? ?? ?? 80 3D ?? ?? ?? ?? 00 75 0E 33 D2 89 15");
        lastSearch = Environment.TickCount64;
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

        // osu!'s ranked status: 1 not submitted, 2 pending or graveyard, 4 ranked, 5 approved, 6 qualified, 7 loved. 0 is not known yet.
        bool noPp = beatmap != 0 && m.Int(beatmap + 0x12C) is 1 or 2 or 6 or 7;

        int mods = menuModsSig != 0 ? m.Int(m.Ptr(menuModsSig + 0x9)) ?? 0 : 0;
        Hits? hits = null;
        int combo = 0, points = 0;
        string player = "";

        if (status is OsuStatus.Playing or OsuStatus.Results)
        {
            uint ruleset = m.Ptr(m.Ptr(rulesetsSig - 0xB) + 0x4);
            // The results screen holds its score directly; a play keeps it on the gameplay object.
            uint holder = status == OsuStatus.Results || ruleset == 0 ? ruleset : m.Ptr(ruleset + 0x64);
            uint score = holder != 0 ? m.Ptr(holder + 0x38) : 0;
            if (score != 0)
            {
                // Catch's hit counts in stable's slots: 300 fruits, 100 droplets, 50 tiny droplets,
                // katu tiny droplets missed, miss fruits and droplets missed.
                int n100 = m.UShort(score + 0x88) ?? 0, n300 = m.UShort(score + 0x8A) ?? 0, n50 = m.UShort(score + 0x8C) ?? 0;
                int katu = m.UShort(score + 0x90) ?? 0, miss = m.UShort(score + 0x92) ?? 0;
                combo = m.UShort(score + 0x94) ?? 0;
                int maxCombo = m.UShort(score + 0x68) ?? 0;
                // Whose play this is: the replay's player while watching one.
                player = m.String(score + 0x28) ?? "";
                points = m.Int(score + 0x78) ?? 0;
                hits = new Hits(n300, n100, n50, katu, miss, maxCombo);

                // The score's mods are stored xor-ed with a key next to them.
                uint modsObj = m.Ptr(score + 0x1C);
                if (modsObj != 0 && m.Int(modsObj + 0xC) is { } a && m.Int(modsObj + 0x8) is { } b) mods = a ^ b;
            }
        }

        bool replay = replaySig != 0 && m.Read(m.Ptr(replaySig + 0x9), 1) is [1];

        return new GameState(status, playTime, id, md5, osuFile, mods, hits, combo, player, points, noPp, replay);
    }

    /// <summary>osu!'s Songs folder: BeatmapDirectory from the user's osu!.*.cfg, else Songs next to osu!.exe.</summary>
    private string? findSongsFolder(Process process)
    {
        string? exe = null;
        try { exe = process.MainModule?.FileName; } catch { }
        string? dir = exe != null ? Path.GetDirectoryName(exe) : null;
        if (dir == null) return null;
        string? songs = null;

        foreach (var cfg in Directory.GetFiles(dir, "osu!.*.cfg"))
        {
            foreach (var line in File.ReadLines(cfg))
            {
                if (LocalPlayer == "" && line.StartsWith("Username", StringComparison.Ordinal)) LocalPlayer = line[(line.IndexOf('=') + 1)..].Trim();
                if (!line.StartsWith("BeatmapDirectory", StringComparison.Ordinal)) continue;
                string value = line[(line.IndexOf('=') + 1)..].Trim();
                if (value.Length > 0) songs ??= Path.IsPathRooted(value) ? value : Path.Combine(dir, value);
            }
        }
        return songs ?? Path.Combine(dir, "Songs");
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
