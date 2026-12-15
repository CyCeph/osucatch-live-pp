using System.Globalization;
using System.Net;
using System.Text.Json;
using CatchLive.Stable;

namespace CatchLive;

/// <summary>The player card's contents. Country is a two-letter code; ranks are osu!catch ranks, null for inactive players.</summary>
public record PlayerInfo(string Username, string AvatarUrl, string? Country, int? Rank, int? CountryRank)
{
    /// <summary>Their best plays by pp, best first (osu! gives 200). Left out of what the pages get: only the results screen needs some of them.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public ProfilePlay[] Plays { get; init; } = [];
}

public record ProfilePlay(int BeatmapId, int SetId, string Title, string Version, string Mods, double Pp);

/// <summary>A row of the results screen's top plays. <paramref name="Current"/> is the play that just ended.</summary>
public record TopPlay(int Position, ProfilePlay? Play, double Pp, bool Current);

/// <summary>Some of a player's top plays, and what the play that just ended adds to their total pp.</summary>
public record TopPlays(TopPlay[] Rows, double Gain)
{
    private const int rows = 5;

    /// <summary>Null when there's nothing to show. A play on a map that gives no pp isn't placed.</summary>
    public static TopPlays? For(ProfilePlay[] plays, int beatmapId, double pp, bool noPp)
    {
        if (plays.Length == 0) return null;
        var old = plays.FirstOrDefault(p => p.BeatmapId == beatmapId);
        // osu! counts one play per map. An equal one is this play itself: a replay, or a profile read after it was sent in.
        bool same = !noPp && old != null && Math.Abs(old.Pp - pp) < 0.5, counts = !noPp && !same && pp >= 0.5 && (old == null || pp > old.Pp);
        var list = plays.Where(p => !counts || p != old).Select(p => (Play: (ProfilePlay?)p, p.Pp, Current: same && p == old)).ToList();
        if (counts)
        {
            int at = list.FindIndex(p => p.Pp < pp);
            if (at >= 0 || plays.Length < 200) list.Insert(at < 0 ? list.Count : at, (null, pp, true));
        }
        var all = list.Select((p, i) => new TopPlay(i + 1, p.Play, p.Pp, p.Current)).ToArray();
        var top = all.Take(rows).ToArray();
        if (all.FirstOrDefault(p => p.Current) is { } mine && mine.Position > rows) top[^1] = mine;
        double total(IEnumerable<double> pps) => pps.Select((v, i) => v * Math.Pow(0.95, i)).Sum();
        return new TopPlays(top, counts ? total(all.Select(p => p.Pp)) - total(plays.Select(p => p.Pp)) : 0);
    }
}

public record BoardScore(long Id, string Username, string AvatarUrl, string Grade, long Score, int Combo, int Misses, double Accuracy, string[] Mods, double? Pp, bool Estimated);

public record Board(int BeatmapId, DateTime FetchedAt, BoardScore[] Scores);

/// <summary>
/// Decides when to ask track.cyceph.xyz for a map's top 100: after 2 seconds on a map in song select, at the
/// start of each play or retry when the copy is over 2 minutes old, and on Refresh. <see cref="Step"/> is
/// called from the game loop; only <see cref="Refresh"/> may be called from elsewhere.
/// </summary>
internal sealed class LeaderboardFeed
{
    private static readonly string site = Environment.GetEnvironmentVariable("CATCHLIVE_SITE") ?? "https://track.cyceph.xyz";
    private static readonly TimeSpan settle = TimeSpan.FromSeconds(2), maxAge = TimeSpan.FromMinutes(2);
    private static readonly HttpClient http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    {
        DefaultRequestHeaders = { { "User-Agent", "osucatch-live-pp" } },
        Timeout = TimeSpan.FromSeconds(15),
    };

    /// <summary>The map's scores changed: a new copy, or null when there is nothing to show for this map.</summary>
    public event Action<Board?>? Changed;
    /// <summary>Raised when <see cref="Status"/> changes.</summary>
    public event Action? StatusChanged;
    public Board? Current { get; private set; }
    /// <summary>A line for the window: how old the scores are, or why there are none.</summary>
    public string Status => message ?? (Current == null ? waiting : Current.Scores.Length == 0 ? $"Nobody has a score here yet. {age(Current)}" : age(Current));
    private volatile string? message;
    private volatile bool mapKnown, pageOpen;
    private string waiting => !mapKnown ? "Pick a map in osu! first."
        : pageOpen ? "Scores load by themselves in a few seconds."
        : "Scores load once this is open in OBS.";

    private readonly Dictionary<int, Board> boards = new();
    private int beatmapId;
    private DateTime mapSince, retryAt;
    private bool wasPlaying;
    private int lastTime;
    private (int BeatmapId, Task<Board> Task)? fetch;
    private volatile bool refresh;

    public void Refresh() => refresh = true;

    /// <param name="wanted">Whether a leaderboard page is open; without one, only Refresh reads scores.</param>
    public void Step(GameState state, bool wanted)
    {
        var now = DateTime.UtcNow;
        bool known = state.BeatmapId > 0;
        if (known != mapKnown || wanted != pageOpen)
        {
            (mapKnown, pageOpen) = (known, wanted);
            StatusChanged?.Invoke();
        }
        if (state.BeatmapId != beatmapId)
        {
            beatmapId = state.BeatmapId;
            mapSince = now;
            retryAt = default;
            wasPlaying = false;
            show(boards.GetValueOrDefault(beatmapId));
            say(null);
        }

        bool playing = state.Status == OsuStatus.Playing;
        // A retry stays in the Playing state, but the music jumps back.
        bool started = playing && (!wasPlaying || state.PlayTime < lastTime - 1000);
        wasPlaying = playing;
        lastTime = state.PlayTime;

        if (fetch is { Task.IsCompleted: true } done)
        {
            fetch = null;
            finish(done.BeatmapId, done.Task);
        }
        if (beatmapId <= 0)
        {
            if (refresh) say("This map isn't on osu!'s website, so it has no leaderboard.");
            refresh = false;
            return;
        }
        if (fetch != null) return;

        bool stale = Current == null || now - Current.FetchedAt > maxAge;
        bool settled = state.Status == OsuStatus.SongSelect && now - mapSince >= settle;
        // Without any scores yet, keep trying during the play; with a copy, the rows stay put until the next play.
        bool due = wanted && stale && now >= retryAt && (started || (Current == null && (playing || settled)) || (settled && retryAt == default));
        if (!refresh && !due) return;

        bool skipCopy = refresh;
        refresh = false;
        if (skipCopy) say("Reading scores...");
        int id = beatmapId;
        string? file = state.OsuFile;
        fetch = (id, Task.Run(() => read(id, skipCopy, file)));
    }

    private void finish(int id, Task<Board> task)
    {
        if (task.IsCompletedSuccessfully)
        {
            if (boards.Count >= 50) boards.Clear();
            boards[id] = task.Result;
            if (id != beatmapId) return;
            retryAt = DateTime.UtcNow;
            show(task.Result);
            say(null);
            return;
        }
        if (id != beatmapId) return;
        var error = task.Exception?.InnerException;
        int wait = error is BusyException busy ? busy.RetryAfter : 30;
        // A map osu! doesn't have won't appear by asking again.
        retryAt = error is MissingException ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(wait);
        say(error switch
        {
            BusyException => pageOpen && Current == null ? $"The website is busy. Trying again in {wait} seconds." : $"The website is busy. Click Refresh scores in {wait} seconds.",
            MissingException => "osu! has no leaderboard for this map.",
            _ => "Couldn't read scores from track.cyceph.xyz. Try again in a moment.",
        });
    }

    private void show(Board? board)
    {
        Current = board;
        Changed?.Invoke(board);
    }

    private void say(string? text)
    {
        message = text;
        StatusChanged?.Invoke();
    }

    private static string age(Board board) => (int)(DateTime.UtcNow - board.FetchedAt).TotalMinutes switch
    {
        < 1 => "Updated just now",
        var m and < 60 => $"Updated {m} min ago",
        var m => $"Updated {m / 60} h ago",
    };

    private sealed class BusyException(int retryAfter) : Exception { public int RetryAfter => retryAfter; }
    private sealed class MissingException : Exception;

    private static async Task<Board> read(int id, bool skipCopy, string? osuFile)
    {
        using var response = await http.GetAsync($"{site}/api/leaderboard?beatmapId={id}{(skipCopy ? "&refresh=1" : "")}");
        if (response.StatusCode == HttpStatusCode.NotFound) throw new MissingException();
        if (response.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests)
            throw new BusyException(Math.Clamp((int?)response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 30, 1, 120));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        // The copy's age by the website's own clock, so a wrong clock on this PC doesn't matter.
        var fetchedAt = json.RootElement.GetProperty("fetchedAt").GetDateTime().ToUniversalTime();
        var age = (response.Headers.Date?.UtcDateTime ?? DateTime.UtcNow) - fetchedAt;
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;

        var maps = new Dictionary<string, MapPp>();
        var scores = json.RootElement.GetProperty("scores").EnumerateArray().Select(s => parse(s, osuFile, maps)).ToArray();
        return new Board(id, DateTime.UtcNow - age, scores);
    }

    private static BoardScore parse(JsonElement s, string? osuFile, Dictionary<string, MapPp> maps)
    {
        double? pp = s.GetProperty("pp") is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : null;
        bool estimated = false;
        // osu! hasn't worked this score's pp out yet, so do it here. Null pp on a processed score means it gives none.
        if (pp == null && s.TryGetProperty("statistics", out var statistics) && osuFile != null && ppMods(s.GetProperty("mods")) is { } key)
        {
            try
            {
                if (!maps.TryGetValue(key, out var map))
                    maps[key] = map = new MapPp(File.ReadAllText(osuFile), MapPp.ParseMods(key));
                int count(string name) => statistics.TryGetProperty(name, out var v) ? v.GetInt32() : 0;
                pp = map.Update(new Hits(count("great"), count("large_tick_hit"), count("small_tick_hit"), count("small_tick_miss"),
                    count("miss") + count("large_tick_miss"), s.GetProperty("combo").GetInt32())).Pp;
                estimated = true;
            }
            catch { } // shown without pp until osu! has it
        }
        return new BoardScore(
            s.GetProperty("id").GetInt64(), s.GetProperty("username").GetString()!, s.GetProperty("avatarUrl").GetString()!,
            s.GetProperty("grade").GetString()!, s.GetProperty("score").GetInt64(), s.GetProperty("combo").GetInt32(),
            s.GetProperty("misses").GetInt32(), s.GetProperty("accuracy").GetDouble(),
            [.. s.GetProperty("mods").EnumerateArray().Select(m => m.GetProperty("acronym").GetString()!).Where(m => m != "CL").Select(m => m == "NC" ? "DT" : m)],
            pp, estimated);
    }

    /// <summary>The mod key for the pp calculator, or null when osu! gives no pp for these mods (custom speeds, fun mods).</summary>
    private static string? ppMods(JsonElement mods)
    {
        var names = new HashSet<string>();
        foreach (var mod in mods.EnumerateArray())
        {
            string name = mod.GetProperty("acronym").GetString()!;
            if (name is "CL" or "SD" or "PF" or "NF") continue;
            if (name is not ("HD" or "HR" or "EZ" or "DT" or "NC" or "HT" or "DC" or "FL") || mod.TryGetProperty("settings", out _)) return null;
            names.Add(name switch { "NC" => "DT", "DC" => "HT", _ => name });
        }
        string key = string.Concat(new[] { "HD", "EZ", "HR", "DT", "HT", "FL" }.Where(names.Contains));
        return key == "" ? "NM" : key;
    }

    private sealed class Lookup { public PlayerInfo? Info; public DateTime Due; public Task<PlayerInfo>? Task; }
    private readonly Dictionary<string, Lookup> players = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A player's profile, or null until it's known. The website keeps its copy 30 minutes, so asking again sooner gives nothing new.</summary>
    public PlayerInfo? Player(string username)
    {
        if (username == "") return null;
        if (!players.TryGetValue(username, out var player)) players[username] = player = new Lookup();
        if (player.Task is { IsCompleted: true } done)
        {
            if (done.IsCompletedSuccessfully) player.Info = done.Result;
            else _ = done.Exception;
            player.Due = DateTime.UtcNow.AddMinutes(done.IsCompletedSuccessfully ? 30 : 3);
            player.Task = null;
        }
        if (player.Task == null && DateTime.UtcNow >= player.Due) player.Task = Task.Run(() => readPlayer(username));
        return player.Info;
    }

    /// <summary>A player's avatar: from the map's scores when they're on it, else from their profile. Null until known.</summary>
    public string? Avatar(string username) =>
        Current?.Scores.FirstOrDefault(s => string.Equals(s.Username, username, StringComparison.OrdinalIgnoreCase))?.AvatarUrl ?? Player(username)?.AvatarUrl;

    private static async Task<PlayerInfo> readPlayer(string username)
    {
        using var json = JsonDocument.Parse(await http.GetStringAsync($"{site}/api/player?username={Uri.EscapeDataString(username)}"));
        var p = json.RootElement;
        int? number(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        // The site hasn't always sent titles; without them there's no list.
        var plays = p.TryGetProperty("plays", out var list) && list.EnumerateArray().All(s => s.TryGetProperty("title", out _))
            ? list.EnumerateArray().Select(s => new ProfilePlay(s.GetProperty("beatmapId").GetInt32(), s.GetProperty("beatmapsetId").GetInt32(), s.GetProperty("title").GetString()!,
                s.GetProperty("version").GetString()!, s.GetProperty("modKey").GetString()!, s.GetProperty("pp").GetDouble())).ToArray() : [];
        return new PlayerInfo(p.GetProperty("username").GetString()!, string.Create(CultureInfo.InvariantCulture, $"https://a.ppy.sh/{p.GetProperty("id").GetInt32()}"),
            p.TryGetProperty("country", out var c) ? c.GetString() : null, number("rank"), number("countryRank")) { Plays = plays };
    }
}
