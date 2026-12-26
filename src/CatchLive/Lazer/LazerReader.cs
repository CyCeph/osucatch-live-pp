using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CatchLive.Stable;

namespace CatchLive.Lazer;

/// <summary>Reads osu!lazer's game state from its memory. Read-only: nothing in osu! is written or hooked.</summary>
internal sealed class LazerReader : IDisposable
{
    // Lazer's files take a moment to load, and stay loaded, so they're kept for as long as it's the same version.
    private static (string Version, LazerTypes Types)? loaded;

    private LazerMemory? memory;
    private LazerTypes types = null!;
    private Type gameType = null!;
    private ulong gameRecord, game;
    private ulong[] anchors = [];
    private long lastSearch;
    private readonly Dictionary<ulong, Type?> seen = [];
    private readonly Dictionary<Type, string> acronyms = [];
    private ScoreMod[] playMods = [];

    public string LocalPlayer { get; private set; } = "";

    /// <summary>Attaches to lazer if not attached yet. Returns false while it isn't running, or is still starting.</summary>
    public bool TryAttach(Func<Process?> find)
    {
        if (memory is { HasExited: true }) Dispose();
        if (memory != null && isGame(follow())) return true;
        if (lastSearch != 0 && Environment.TickCount64 - lastSearch < 3000) return false;
        if (memory == null)
        {
            var process = find();
            if (process == null) return false;
            string exe = process.MainModule!.FileName, version = $"{exe}|{process.MainModule.FileVersionInfo.ProductVersion}";
            memory = new LazerMemory(process);
            if (loaded?.Version != version) loaded = (version, new LazerTypes(Path.GetDirectoryName(exe)!));
            types = loaded.Value.Types;
            gameType = types.Get("osu.Desktop.OsuGameDesktop");
        }
        bool found = findGame();
        lastSearch = Environment.TickCount64;
        return found;
    }

    private bool findGame()
    {
        game = 0;
        anchors = [];
        if (gameRecord == 0)
        {
            var key = LazerTypes.Key(gameType);
            var parent = LazerTypes.Key(gameType.BaseType!);
            memory!.Search(false, (ulong address, ReadOnlySpan<ulong> words, in LazerMemory.Region _) =>
            {
                for (int i = 0; i + 3 < words.Length; i++)
                {
                    if (words[i] != key.Item1 || words[i + 1] != key.Item2 || this.key(words[i + 2]) != parent) continue;
                    gameRecord = address + (ulong)i * 8;
                    return true;
                }
                return false;
            });
            if (gameRecord == 0) return false;
        }
        memory!.Search(true, (ulong address, ReadOnlySpan<ulong> words, in LazerMemory.Region _) =>
        {
            for (int i = 0, next; (next = words[i..].IndexOf(gameRecord)) >= 0; i += next + 1)
                if (isGame(address + (ulong)(i + next) * 8)) { game = address + (ulong)(i + next) * 8; return true; }
            return false;
        });
        if (game == 0) return false;

        // .NET can move the game to another place in memory. The threads that run it hold on to it all along, so their stacks
        // (small regions, unlike .NET's heap) say where it went.
        var found = new List<ulong>();
        memory.Search(true, (ulong address, ReadOnlySpan<ulong> words, in LazerMemory.Region region) =>
        {
            if (region.Size <= 1 << 20)
                for (int i = 0, next; (next = words[i..].IndexOf(game)) >= 0; i += next + 1) found.Add(address + (ulong)(i + next) * 8);
            return false;
        });
        anchors = [.. found];
        return true;
    }

    private ulong follow()
    {
        foreach (ulong anchor in anchors)
        {
            ulong now = memory!.Ptr(anchor);
            if (now != game && isGame(now)) return game = now;
        }
        return game;
    }

    private bool isGame(ulong address) => address != 0 && memory!.Ptr(address) == gameRecord && at(address, gameType).String("VersionHash") is { Length: > 0 };

    private LazerObject at(ulong address, Type type) => new(memory!, types, address, type);
    private (ulong, ulong) key(ulong record) => (memory!.Ptr(record), memory.Ptr(record + 8));

    /// <summary>What kind of screen or mod an object is, or null for anything else.</summary>
    private Type? typeOf(ulong address)
    {
        // The lowest bits are the garbage collector's while it's at work.
        ulong record = memory!.Ptr(address) & ~7UL;
        if (record == 0) return null;
        if (seen.TryGetValue(record, out var known)) return known;
        var type = types.Find(key(record));
        // The whole family has to match, as another type could happen to have the same record.
        ulong parent = record;
        for (var t = type?.BaseType; t != null && type != null; t = t.BaseType)
            if (key(parent = memory.Ptr(parent + 16)) != LazerTypes.Key(t)) type = null;
        return seen[record] = type;
    }

    public GameState Read()
    {
        var g = at(game, gameType);
        var info = g["Beatmap.value.BeatmapInfo"];
        string? hash = info.String("Hash");
        string? folder = g["Storage"].As("osu.Game.IO.WrappedStorage")["UnderlyingStorage"].String("BasePath");
        // The main menu's own music is a map too, but not one to play.
        bool menuMusic = info["BeatmapSet"].Value<bool>("Protected");
        string? file = folder != null && !menuMusic && hash is { Length: 64 } ? Path.Combine(folder, "files", hash[..1], hash[..2], hash) : null;
        LocalPlayer = g["API"].As("osu.Game.Online.API.APIAccess")["localUserState.localUser.value"] is { Exists: true } user && user.Value<int>("Id") > 1 ? user.String("Username") ?? "" : "";
        bool catching = g["Ruleset.value"].String("ShortName") == "fruits";

        var stack = g["ScreenStack.stack"];
        int depth = stack.Value<int>("_size");
        ulong top = depth is > 0 and < 100 ? memory!.Ptr(stack["_array"].Address + 16 + (ulong)(depth - 1) * 8) : 0;
        var screen = top != 0 ? typeOf(top) : null;
        bool is_(string name) => screen != null && types.Get(name).IsAssignableFrom(screen);
        var status = is_("osu.Game.Screens.Play.Player") ? OsuStatus.Playing
            : is_("osu.Game.Screens.Ranking.ResultsScreen") ? OsuStatus.Results
            : is_("osu.Game.Screens.Menu.MainMenu") ? OsuStatus.Menu
            : is_("osu.Game.Screens.Edit.Editor") ? OsuStatus.Editor : OsuStatus.SongSelect;

        var mods = this.mods(g["SelectedMods.value"].Address, catching);
        double time = g["beatmapClock.interpolatedTrack"].Value<double>("CurrentTime");
        Hits? hits = null;
        int combo = 0;
        long points = 0;
        string player = "";
        bool replay = false;

        if (status == OsuStatus.Playing && catching)
        {
            var play = at(top, screen!);
            var state = play["GameplayState"];
            if (state.Exists)
            {
                playMods = mods = this.mods(state["Mods"].Address, true);
                time = play["GameplayClockContainer.GameplayClock.interpolatedTrack"].Value<double>("CurrentTime");
                var processor = state["ScoreProcessor"];
                combo = processor["Combo"].Value<int>("value");
                points = processor["TotalScore"].Value<long>("value");
                hits = this.hits(processor["ScoreResultCounts"], processor["HighestCombo"].Value<int>("value"));
                player = playerOf(state["Score.ScoreInfo"]);
                replay = play["DrawableRuleset.ReplayScore"].Exists;
            }
        }
        else if (status == OsuStatus.Results && catching)
        {
            mods = playMods;
            var score = at(top, screen!)["Score"];
            if (score.Exists)
            {
                if (score["mods"] is { Exists: true } used) mods = this.mods(used.Address, true);
                hits = this.hits(score["statistics"], score.Value<int>("MaxCombo"));
                combo = score.Value<int>("Combo");
                points = score.Value<long>("TotalScore");
                player = playerOf(score);
            }
        }

        // osu!'s own numbers: 1 is ranked and 2 approved, the ones that give pp.
        bool noPp = info.Exists && info.Value<int>("StatusInt") is not (1 or 2);
        return new GameState(status, double.IsFinite(time) ? (int)time : 0, Math.Max(0, info.Value<int>("OnlineID")), info.String("MD5Hash"), file, mods,
            hits, combo, player, (int)Math.Min(points, int.MaxValue), noPp, replay, true);
    }

    private static string playerOf(LazerObject score) => score["user"].String("Username") ?? score["RealmUser"].String("Username") ?? "";

    /// <summary>A dictionary of how many there are of each result (fruit caught, droplet missed and so on).</summary>
    private Hits? hits(LazerObject counts, int maxCombo)
    {
        var entries = counts["_entries"];
        int used = counts.Value<int>("_count");
        if (!counts.Exists || used is < 0 or > 64) return null;
        int great = 0, miss = 0, tick = 0, tickMiss = 0, small = 0, smallMiss = 0;
        for (int i = 0; i < used; i++)
        {
            // An entry is hash code, next entry, result, count; an array's entries start after its type and length.
            ulong entry = entries.Address + 16 + (ulong)i * 16;
            if (memory!.Get<int>(entry + 4) < -1) continue; // removed
            int n = memory.Get<int>(entry + 12);
            switch (memory.Get<int>(entry + 8)) // osu!'s HitResult
            {
                case 1: miss = n; break;
                case 5: great = n; break;
                case 7: smallMiss = n; break;
                case 8: small = n; break;
                case 9: tickMiss = n; break;
                case 10: tick = n; break;
            }
        }
        return new Hits(great, tick, small, smallMiss, miss + tickMiss, maxCombo);
    }

    private ScoreMod[] mods(ulong list, bool catching)
    {
        if (list == 0) return [];
        // Either an array or a List, which holds an array and a count. Array types have the top bit of their record set.
        bool isArray(ulong o) => (int)memory!.Ptr(memory.Ptr(o) & ~7UL) < 0;
        ulong items = isArray(list) ? list : memory!.Ptr(list + 8);
        if (items == 0 || !isArray(items)) return [];
        int count = memory!.Get<int>(items == list ? list + 8 : list + 16);
        if (count is < 0 or > 50) return [];

        var mods = new List<ScoreMod>();
        for (int i = 0; i < count; i++)
        {
            ulong address = memory.Ptr(items + 16 + (ulong)i * 8);
            // Other game modes' mods aren't known here, and only matter in those modes.
            if (address == 0 || typeOf(address) is not { } type) continue;
            if (!acronyms.TryGetValue(type, out string? acronym))
                acronyms[type] = acronym = (string)type.GetProperty("Acronym")!.GetValue(Activator.CreateInstance(type))!;
            mods.Add(new ScoreMod(acronym, settings(at(address, type))));
        }
        return [.. mods];
    }

    /// <summary>The mod's settings that aren't at their defaults, as JSON, or null when they all are.</summary>
    private string? settings(LazerObject mod)
    {
        var changed = new Dictionary<string, object>();
        foreach (var property in mod.Type.GetProperties())
        {
            if (property.Name == "AdjustPitch" || property.GetCustomAttributesData().All(a => a.AttributeType.Name != "SettingSourceAttribute")) continue;
            LazerObject setting;
            try { setting = mod[property.Name]; }
            catch (MissingMemberException) { continue; } // worked out from other settings
            if (!setting.Exists) continue;
            var type = types.Field(setting.Type, "value").Type;
            object? value = read(setting, "value", type);
            if (value != null && !value.Equals(read(setting, "defaultValue", type))) changed[property.Name] = value;
        }
        return changed.Count == 0 ? null : JsonSerializer.Serialize(changed);

        static object? read(LazerObject setting, string field, Type type) =>
            type == typeof(double) ? Math.Round(setting.Value<double>(field), 4)
            : type == typeof(float) ? setting.Value<float>(field)
            : type == typeof(bool) ? setting.Value<byte>(field) != 0
            : type == typeof(int) ? setting.Value<int>(field)
            // Whether there is a value, then the value.
            : type == typeof(float?) && setting.Value<ulong>(field) is var raw && (raw & 0xFF) != 0 ? BitConverter.UInt32BitsToSingle((uint)(raw >> 32))
            : null;
    }

    public void Dispose()
    {
        memory?.Dispose();
        memory = null;
        game = gameRecord = 0;
        lastSearch = 0;
        anchors = [];
        seen.Clear();
        LocalPlayer = "";
    }
}
