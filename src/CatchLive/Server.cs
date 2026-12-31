using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CatchLive.Stable;
using osu.Game.Scoring.Legacy;

namespace CatchLive;

/// <summary>A map as the window shows it. <paramref name="Mods"/> is like "+HDHR", or empty.</summary>
internal sealed record MapLine(string Artist, string Title, string Version, string Mods, double Stars);

/// <summary>
/// Serves the overlay page on http://localhost:{port}/ and pushes game state to it over a WebSocket at /ws:
/// a "map" message when the map or mods change (with the difficulty graph), and "live" messages while playing.
/// </summary>
internal sealed class Server(Settings settings)
{
    /// <summary>Raised when anything the window shows about the connection changes: the properties below.</summary>
    public event Action? Changed;
    /// <summary>The pp window's numbers changed: <see cref="Now"/>.</summary>
    public event Action? NowChanged;
    /// <summary>Null without a map to show pp for.</summary>
    public PpNow? Now { get; private set; }
    /// <summary>osu!'s window while it's in a fullscreen that covers the pp window, or 0.</summary>
    public nint FullscreenOsu { get; private set; }
    /// <summary>The layout editor moved something: the new layout, and which parts show.</summary>
    public event Action<LayoutMessage>? LayoutEdited;
    private volatile string? osuFile; // the selected map
    public bool OsuFound { get; private set; }
    public bool MapLoaded { get; private set; }
    /// <summary>The map last loaded, for the window's status line.</summary>
    public MapLine? Map { get; private set; }
    /// <summary>What's wrong with the server itself (the port is taken), and with the current map. Null when fine.</summary>
    public string? Problem { get; private set; }
    public string? MapProblem { get; private set; }
    /// <summary>Overlays open in OBS (or Streamlabs), told apart from a normal browser by their user agent.</summary>
    public int ObsOverlays => obsClients.Count;
    /// <summary>Whether the pp card, or the leaderboard layout, is open in OBS.</summary>
    public bool InObs(bool leaderboard) => obsClients.Values.Contains(leaderboard ? "?leaderboard" : "");
    public int BrowserOverlays => clients.Count - obsClients.Count;
    public int Port => settings.Port;
    public LeaderboardFeed Leaderboard { get; } = new();

    private static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly ConcurrentDictionary<WebSocket, SemaphoreSlim> clients = new();
    private readonly ConcurrentDictionary<WebSocket, string> obsClients = new();
    private readonly ConcurrentDictionary<WebSocket, bool> boardClients = new();
    private volatile string? lastMap, lastLive, lastSettings, lastBoard;
    private volatile ReworkCalculator? rework;
    private volatile bool reload;

    /// <summary>Switches PP mode: a rework's calculator, or null for live pp. The current map is recalculated.</summary>
    public void SetRework(ReworkCalculator? calculator)
    {
        rework = calculator;
        reload = true;
    }


    public async Task Run()
    {
        HttpListener listener;
        int port = settings.Port;
        // Right after an update the old instance may hold the port for a moment, so try a few times.
        for (int attempt = 1; ; attempt++)
        {
            // A new one each time: a listener that failed to start can't be started again.
            listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try { listener.Start(); break; }
            catch (HttpListenerException e)
            {
                if (attempt < 10) { await Task.Delay(500); continue; }
                setProblem($"Can't use port {port}: another program has it. Pick another one under Settings, then restart this app. ({e.Message})");
                return;
            }
        }
        PublishSettings();

        _ = Task.Run(gameLoop);
        while (true)
        {
            var context = await listener.GetContextAsync();
            _ = Task.Run(() => handle(context));
        }
    }

    private async Task handle(HttpListenerContext context)
    {
        try
        {
            if (context.Request.IsWebSocketRequest && context.Request.Url?.AbsolutePath == "/ws")
            {
                var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                var gate = new SemaphoreSlim(1);
                clients[socket] = gate;
                string agent = context.Request.UserAgent ?? "";
                if (agent.Contains("OBS", StringComparison.OrdinalIgnoreCase) || agent.Contains("Streamlabs", StringComparison.OrdinalIgnoreCase))
                    obsClients[socket] = context.Request.Url.Query; // which page: "", "?leaderboard", or "?corner" for the pp card inside that one
                if (context.Request.Url.Query == "?leaderboard") boardClients[socket] = true;
                Changed?.Invoke();
                if (lastSettings != null) await send(socket, gate, lastSettings);
                if (lastMap != null) await send(socket, gate, lastMap);
                if (lastBoard != null) await send(socket, gate, lastBoard);
                if (lastLive != null) await send(socket, gate, lastLive);
                // Any website can open a local WebSocket, so only this app's own page gets to change something.
                bool own = context.Request.Headers["Origin"] == $"http://{context.Request.UserHostName}";
                var buffer = new byte[16384];
                while (socket.State == WebSocketState.Open)
                {
                    var r = await socket.ReceiveAsync(buffer, CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (own && r.EndOfMessage) readLayout(buffer.AsSpan(0, r.Count));
                }
                removeClient(socket);
                return;
            }

            string path = context.Request.Url!.AbsolutePath switch { "/" => "index.html", "/leaderboard" => "leaderboard.html", var p => p.TrimStart('/') };
            if (path == "fonts.json") // for the layout editor's list
            {
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(Fonts.Installed()));
                context.Response.Close();
                return;
            }
            if (path == "background") // the selected map's picture, for the results screen
            {
                if (background() is { } picture)
                {
                    context.Response.ContentType = Path.GetExtension(picture).Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
                    context.Response.Headers["Cache-Control"] = "no-store";
                    await using var image = File.OpenRead(picture);
                    await image.CopyToAsync(context.Response.OutputStream);
                }
                else context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }
            if (Regex.IsMatch(path, "^flag/[A-Z]{2}$"))
            {
                if (await LeaderboardFeed.Flag(path[5..]) is { } flag)
                {
                    context.Response.ContentType = "image/svg+xml";
                    context.Response.Headers["Cache-Control"] = "max-age=86400";
                    context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'";
                    await context.Response.OutputStream.WriteAsync(flag);
                }
                else context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("CatchLive.wwwroot." + path.Replace('/', '.'));
            if (resource == null) { context.Response.StatusCode = 404; context.Response.Close(); return; }
            context.Response.ContentType = path.EndsWith(".html") ? "text/html; charset=utf-8" : path.EndsWith(".css") ? "text/css; charset=utf-8" : path.EndsWith(".js") ? "text/javascript; charset=utf-8" : path.EndsWith(".png") ? "image/png" : "application/octet-stream";
            context.Response.Headers["Cache-Control"] = "no-store";
            await resource.CopyToAsync(context.Response.OutputStream);
            context.Response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or WebSocketException or ObjectDisposedException) { }
    }

    /// <summary>The map's own background picture. Only a picture inside the map's folder: the name comes from a file anyone can make.</summary>
    private string? background()
    {
        try
        {
            if (osuFile is not { } file) return null;
            foreach (string line in File.ReadLines(file).SkipWhile(l => l.Trim() != "[Events]").Skip(1).TakeWhile(l => !l.StartsWith('[')))
            {
                var m = Regex.Match(line, "^\\s*0\\s*,[^,]*,\\s*\"?([^\",]+)");
                if (!m.Success) continue;
                string folder = Path.GetDirectoryName(Path.GetFullPath(file))! + Path.DirectorySeparatorChar, picture = Path.GetFullPath(Path.Combine(folder, m.Groups[1].Value.Trim()));
                bool fine = picture.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (Path.GetExtension(picture).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png");
                return fine && File.Exists(picture) ? picture : null;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }

    private void readLayout(ReadOnlySpan<byte> message)
    {
        try
        {
            if (JsonSerializer.Deserialize<LayoutMessage>(message, json) is not { Type: "layout" } m) return;
            static bool fine(Place p) => p is { X: >= 0 and <= 1920, Y: >= 0 and <= 1080, Scale: >= 0.1 and <= 5, Width: null or (>= 100 and <= 5000), Height: null or (>= 0 and <= 3000) } && (p.Look == null || fineLook(p.Look))
                && (p.Hide == null || p.Hide.Length <= 8 && p.Hide.All(h => h is "title" or "graph" or "pp" or "fc" or "stars" or "acc" or "misses" or "combo"));
            static bool fineLook(Look l) => l is { BackgroundOpacity: null or (>= 0 and <= 100), Opacity: null or (>= 0 and <= 100), Font: null or { Length: <= 64 }, Outline: null or (>= 0 and <= 5), Align: null or "center" or "right" }
                && new[] { l.Accent, l.Text, l.Number, l.Background, l.OutlineColor }.All(c => c == null || Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$"));
            if (m.Layout != null && !(m.Layout.Keys.All(k => k is "player" or "board" or "card" or "combo" or "time" or "counter" or "score" or "info") && m.Layout.Values.All(fine))) return;
            if (m.TimeStyle is not ("ring" or "bar") || m.CounterStyle is not ("pp" or "fc") || m.Sort is not ("pp" or "score")) return;
            LayoutEdited?.Invoke(m);
        }
        catch (JsonException) { }
    }

    public sealed record LayoutMessage(string? Type, Dictionary<string, Place>? Layout, bool ShowPlayer, bool ShowCombo, bool ShowTime, bool ShowCounter, bool ShowScore, bool ShowInfo, string? TimeStyle, string? CounterStyle, string? Sort);

    private void removeClient(WebSocket socket)
    {
        clients.TryRemove(socket, out _);
        obsClients.TryRemove(socket, out _);
        boardClients.TryRemove(socket, out _);
        Changed?.Invoke();
    }

    private void setSetup(bool osuFound, bool mapLoaded)
    {
        if (osuFound == OsuFound && mapLoaded == MapLoaded) return;
        OsuFound = osuFound;
        MapLoaded = mapLoaded;
        Changed?.Invoke();
    }

    private void setNow(PpNow? now)
    {
        if (now == Now) return;
        Now = now;
        NowChanged?.Invoke();
    }

    private void setProblem(string? problem)
    {
        if (problem == Problem) return;
        Problem = problem;
        Changed?.Invoke();
    }

    private void broadcast(string message)
    {
        foreach (var (socket, gate) in clients)
            _ = send(socket, gate, message);
    }

    private async Task send(WebSocket socket, SemaphoreSlim gate, string message)
    {
        await gate.WaitAsync();
        try
        {
            if (socket.State == WebSocketState.Open)
                await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch { removeClient(socket); }
        finally { gate.Release(); }
    }

    private async Task gameLoop()
    {
        using var reader = new OsuReader();
        string? mapKey = null;
        Task<(MapPp Live, ReworkMap? Rework, string? ReworkError, string Content)>? loading = null;
        MapPp? map = null;
        ReworkMap? reworkMap = null;
        bool? wasConnected = null;
        bool played = false, replay = false, unknownMods = false, reworkFailed = false;
        PpMap? card = null; // the map, for the pp window
        string content = ""; // the loaded map's .osu file
        int mapId = 0;
        // The rows get the same pp as everything else. Which scores and calculator the board was last made for, and the work going on.
        (Board? Scores, ReworkCalculator? Calculator) boardFor = default;
        (string Content, ReworkCalculator? Calculator, RowPp Pp)? prices = null;
        Task<BoardScore[]>? pricing = null;
        publishBoard(null);

        while (true)
        {
            await Task.Delay(100);
            try { step(); setProblem(null); }
            catch (Exception e) { setProblem($"Error: {e.Message}"); }
        }

        void step()
        {
            GameState? state;
            try { state = reader.Read(); }
            catch { reader.Dispose(); state = null; }

            nint fullscreen = state == null ? 0 : reader.FullscreenWindow;
            if (fullscreen != FullscreenOsu)
            {
                FullscreenOsu = fullscreen;
                Changed?.Invoke();
            }

            if (state == null)
            {
                if (wasConnected != false) publishLive(new { type = "live", connected = false });
                wasConnected = false;
                setNow(null);
                setSetup(false, false);
                return;
            }
            wasConnected = true;
            setSetup(true, map != null);
            // The results screen's own counts are the real result: a replay can play back a droplet or two
            // differently from the score it belongs to. Opening someone's score from song select isn't a play.
            bool results = state.Status == OsuStatus.Results;
            var mods = ScoreMod.ForPp(state.Mods);
            string modKey = ScoreMod.Key(mods), key = $"{state.Md5}|{string.Join(' ', mods.Select(m => m.Acronym + m.Settings))}";
            if (results && !played) return;
            if (results && (map == null || state.Hits?.JudgedComboObjects != map.Full.MaxCombo || key != mapKey))
            {
                // Not readable (yet): keep the last numbers from the play.
                if (lastLive?.Replace("\"ended\":false", "\"ended\":true") is { } final && final != lastLive)
                {
                    lastLive = final;
                    broadcast(final);
                }
                return;
            }
            bool boardOpen = !boardClients.IsEmpty;
            if (!results) Leaderboard.Step(state, boardOpen, settings.LeaderboardMods switch
            {
                // osu! leaves Mirror out when it compares mods, so a play with it belongs with the ones without.
                "play" => only(mods.Select(m => m.Acronym).Where(m => m != "MR")),
                "chosen" => only(settings.ChosenMods),
                _ => null,
            });

            if ((key != mapKey || reload) && state.OsuFile != null && File.Exists(state.OsuFile))
            {
                mapKey = key;
                reload = false;
                string file = osuFile = state.OsuFile;
                var calculator = rework;
                // New mods in lazer that aren't known here give no pp, so the numbers are the map's without them.
                var known = mods.Where(ScoreMod.IsKnown).ToArray();
                unknownMods = known.Length < mods.Length;
                loading = Task.Run(() =>
                {
                    string text = File.ReadAllText(file);
                    var live = ScoreMod.ArePlain(known) ? new MapPp(text, MapPp.ParseMods(ScoreMod.Key(known))) : (MapPp)RowPp.Load(typeof(MapPp), text, known);
                    if (calculator == null) return (live, (ReworkMap?)null, (string?)null, text);
                    // A rework that can't calculate this map falls back to live pp, with a note.
                    try { return (live, calculator.Load(text, known), null, text); }
                    catch (Exception e) { return (live, null, e.Message, text); }
                });
            }
            if (loading is { IsCompleted: true })
            {
                if (loading.IsCompletedSuccessfully)
                {
                    (map, reworkMap, string? reworkError, content) = loading.Result;
                    mapId = state.BeatmapId;
                    reworkFailed = reworkError != null;
                    // Lazer lets players choose the speed; it's shown when it isn't the mod's usual one.
                    double rate = osu.Game.Utils.ModUtils.CalculateRateWithMods(map.Mods), usual = modKey.Contains("DT") ? 1.5 : modKey.Contains("HT") ? 0.75 : 1;
                    card = new PpMap($"{map.Artist} - {map.Title} ", $"[{map.Version}]", (modKey == "NM" ? "" : modKey) + (Math.Abs(rate - usual) > 0.001 ? $" {rate:0.##}x" : ""),
                        map.Strains, map.FirstObjectTime, map.SectionMs);
                    publishMap(map, reworkMap, reworkFailed, mods, state.BeatmapId);
                    Map = new MapLine(map.Artist, map.Title, map.Version, modKey == "NM" ? "" : "+" + modKey, reworkMap?.Stars ?? map.Full.StarRating);
                    MapProblem = reworkError != null ? $"The rework can't calculate this map ({reworkError}); showing live pp." : null;
                }
                else
                {
                    MapProblem = $"Can't calculate this map: {loading.Exception?.InnerException?.Message}";
                    map = null;
                    reworkMap = null;
                    setNow(null);
                }
                loading = null;
                Changed?.Invoke();
            }
            setSetup(true, map != null);
            if (map == null) return;
            if (loading == null) stepBoard();
            // Only ranked maps give pp, and lazer has mods and settings that never do.
            bool noPp = state.NoPp || unknownMods || map.Mods.Any(m => !m.Ranked);

            var hits = state.Hits;
            bool playing = (results || state.Status == OsuStatus.Playing) && hits != null;
            played = playing;
            if (!results) replay = state.Replay; // the results screen keeps what the play was
            var live = playing ? (reworkMap != null ? reworkMap.Update(hits!.Value) : map.Update(hits!.Value)) : null;
            // The same labels as on the pp card, so these numbers can't pass for real pp either.
            string label = reworkMap?.Calculator.Rework is { } r ? $"{r.Kind}: {r.ShortName}" : reworkFailed ? "rework failed, live pp" : "";
            if (noPp) label = label == "" ? "if ranked" : $"if ranked, {label}";
            setNow(new PpNow(playing, rounded(live?.Pp ?? 0), rounded(live?.FcPp ?? reworkMap?.SsPp ?? map.SsPp), label, card!, state.PlayTime,
                $"{(live is { Stars: > 0 } ? live.Stars : reworkMap?.Stars ?? map.Full.StarRating):F2}", $"{(live?.Accuracy ?? 1) * 100:F2}",
                playing ? hits!.Value.Misses : 0, results ? hits!.Value.MaxCombo : playing ? state.Combo : 0));
            // Compare mode: live pp next to the rework's, so the overlay can show the difference.
            bool compare = reworkMap != null && settings.CompareLive;
            // The results screen's top plays are osu!'s own pp, so the play goes among them with that.
            var livePp = (compare || (reworkMap != null && results)) && playing ? map.Update(hits!.Value) : null;
            publishLive(new
            {
                type = "live",
                connected = true,
                // A finished play still counts as playing: a page OBS loaded before an update only knows that.
                status = (results ? OsuStatus.Playing : state.Status).ToString(),
                ended = results,
                time = state.PlayTime,
                pp = live?.Pp ?? 0,
                fcPp = live?.FcPp ?? reworkMap?.SsPp ?? map.SsPp,
                stars = live?.Stars ?? 0,
                accuracy = (live?.Accuracy ?? 1) * 100,
                tinyMisses = playing ? hits!.Value.TinyMisses : 0,
                misses = playing ? hits!.Value.Misses : 0,
                combo = results ? hits!.Value.MaxCombo : playing ? state.Combo : 0,
                maxCombo = playing ? hits!.Value.MaxCombo : 0,
                livePp = compare ? livePp?.Pp ?? 0 : (double?)null,
                liveFcPp = compare ? livePp?.FcPp ?? map.SsPp : (double?)null,
                player = playing ? state.Player : null,
                localPlayer = reader.LocalPlayer,
                replay,
                avatar = playing && boardOpen ? Leaderboard.Avatar(state.Player) : null,
                playerInfo = boardOpen && (settings.ShowPlayer || settings.ShowResults) ? Leaderboard.Player(playing ? state.Player : reader.LocalPlayer) : null,
                score = playing ? state.Lazer ? classic(state.Score, map) : state.Score : 0,
                topPlays = results && boardOpen && settings.ShowResults && Leaderboard.Player(state.Player) is { } info
                    ? TopPlays.For(info.Plays, state.BeatmapId, (livePp ?? live)?.Pp ?? 0, noPp) : null,
                silver = state.Mods.Any(m => m.Acronym is "HD" or "FL"),
                noPp, // the overlays say so
                mapNoPp = state.NoPp, // nobody gets pp here; otherwise it's only this play's mods
                rankPp = live?.Pp ?? 0, // what the leaderboard places the play by
            });
        }

        static int rounded(double pp) => (int)Math.Round(pp, MidpointRounding.AwayFromZero);

        // Lazer counts score up to about a million. The leaderboard has osu!'s classic scores, so this is osu!'s own conversion to those.
        static long classic(int score, MapPp map) => new osu.Game.Scoring.ScoreInfo(ruleset: new osu.Game.Rulesets.Catch.CatchRuleset().RulesetInfo)
        {
            TotalScore = score,
            MaximumStatistics = { [osu.Game.Rulesets.Scoring.HitResult.Great] = map.TotalFruits },
        }.GetDisplayScore(osu.Game.Rulesets.Scoring.ScoringMode.Classic);

        static string[] only(IEnumerable<string> mods) => mods.Any() ? [.. mods] : ["NM"];

        void stepBoard()
        {
            var calculator = reworkMap?.Calculator;
            var scores = Leaderboard.Current is { } current && current.BeatmapId == mapId ? current : null;
            if (!ReferenceEquals(scores, boardFor.Scores) || calculator != boardFor.Calculator)
            {
                // A newer copy of the same map's scores takes the old one's place when it's ready. Otherwise there's nothing to
                // show until then, so rows with different kinds of pp never stand together.
                if (scores?.BeatmapId != boardFor.Scores?.BeatmapId || scores?.Mods != boardFor.Scores?.Mods || calculator != boardFor.Calculator) publishBoard(null);
                boardFor = (scores, calculator);
                pricing = null;
                if (scores != null && (calculator != null || scores.Scores.Any(s => s.Pp == null && !s.Processed)))
                {
                    if (prices?.Content != content || prices?.Calculator != calculator) prices = (content, calculator, new RowPp(content, calculator));
                    var pp = prices!.Value.Pp;
                    pricing = Task.Run(() =>
                    {
                        // Never in the way of osu! or the live pp.
                        Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                        try { return pp.Price(scores.Scores, calculator != null); }
                        finally { Thread.CurrentThread.Priority = ThreadPriority.Normal; }
                    });
                }
                else if (scores != null) publishBoard(scores);
            }
            if (pricing is { IsCompleted: true } done)
            {
                pricing = null;
                publishBoard(boardFor.Scores! with { Scores = done.Result });
            }
        }
    }

    private void publishBoard(Board? board)
    {
        lastBoard = JsonSerializer.Serialize(new { type = "leaderboard", beatmapId = board?.BeatmapId ?? 0, mods = board?.Mods ?? "", scores = board?.Scores ?? [] }, json);
        broadcast(lastBoard);
    }

    private void publishMap(MapPp map, ReworkMap? reworkMap, bool reworkFailed, ScoreMod[] mods, int beatmapId)
    {
        lastMap = JsonSerializer.Serialize(new
        {
            type = "map",
            beatmapId,
            map.Artist,
            map.Title,
            map.Version,
            map.Creator,
            mods = ScoreMod.Key(mods),
            modList = mods.Select(m => m.Acronym),
            rate = osu.Game.Utils.ModUtils.CalculateRateWithMods(map.Mods), // how fast the song plays: 1.5 with DT
            stars = reworkMap?.Stars ?? map.Full.StarRating,
            ssPp = reworkMap?.SsPp ?? map.SsPp,
            // Shown on the overlay whenever the numbers aren't live pp, so nobody mistakes them for it.
            rework = reworkMap?.Calculator.Rework.ShortName,
            reworkKind = reworkMap?.Calculator.Rework.Kind,
            reworkFailed,
            maxCombo = map.Full.MaxCombo,
            map.FirstObjectTime,
            map.LastObjectTime,
            map.SectionMs,
            strains = map.Strains.Select(s => Math.Round(s, 4)),
        }, json);
        broadcast(lastMap);
    }

    public void PublishSettings()
    {
        lastSettings = JsonSerializer.Serialize(new
        {
            type = "settings",
            settings.Theme,
            settings.ShowTitle,
            settings.ShowGraph,
            settings.ShowPp,
            settings.ShowFcPp,
            settings.ShowStats,
            settings.Accent,
            settings.ScalePercent,
            settings.BackgroundOpacity,
            settings.LeaderboardSort,
            settings.LeaderboardFade,
            settings.HideReplayRow,
            settings.ShowPlayer,
            settings.ShowCombo,
            settings.ShowTime,
            settings.TimeStyle,
            settings.ShowCounter,
            settings.ShowScore,
            settings.ShowInfo,
            settings.CounterStyle,
            settings.ShowResults,
            settings.Layout,
            settings.Font,
            version = Reworks.AppVersion,
        }, json);
        broadcast(lastSettings);
    }

    private void publishLive(object message)
    {
        string text = JsonSerializer.Serialize(message, json);
        if (text == lastLive) return;
        lastLive = text;
        broadcast(text);
    }
}
