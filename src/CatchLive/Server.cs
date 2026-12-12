using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CatchLive.Stable;

namespace CatchLive;

/// <summary>
/// Serves the overlay page on http://localhost:{port}/ and pushes game state to it over a WebSocket at /ws:
/// a "map" message when the map or mods change (with the difficulty graph), and "live" messages while playing.
/// </summary>
internal sealed class Server(Settings settings)
{
    /// <summary>A line for the window's status area: connection state and the current map.</summary>
    public event Action<string>? StatusChanged;
    public event Action<string>? MapChanged;
    /// <summary>Raised when one of the window's setup steps changes: osu! found, a map loaded, the overlay open in OBS.</summary>
    public event Action? SetupChanged;
    public bool OsuFound { get; private set; }
    public bool MapLoaded { get; private set; }
    /// <summary>Overlays open in OBS (or Streamlabs), told apart from a normal browser by their user agent.</summary>
    public int ObsOverlays => obsClients.Count;
    public int BrowserOverlays => clients.Count - obsClients.Count;
    public int Port => settings.Port;
    public LeaderboardFeed Leaderboard { get; } = new();

    private static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly ConcurrentDictionary<WebSocket, SemaphoreSlim> clients = new();
    private readonly ConcurrentDictionary<WebSocket, bool> obsClients = new();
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
        var listener = new HttpListener();
        int port = settings.Port;
        listener.Prefixes.Clear();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        // Right after an update the old instance may hold the port for a moment, so try a few times.
        for (int attempt = 1; ; attempt++)
        {
            try { listener.Start(); break; }
            catch (HttpListenerException e)
            {
                if (attempt < 10) { await Task.Delay(500); continue; }
                StatusChanged?.Invoke($"Can't use port {port} ({e.Message}). Pick another port and restart.");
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
                    obsClients[socket] = true;
                if (context.Request.Url.Query == "?leaderboard") boardClients[socket] = true;
                SetupChanged?.Invoke();
                if (lastSettings != null) await send(socket, gate, lastSettings);
                if (lastMap != null) await send(socket, gate, lastMap);
                if (lastBoard != null) await send(socket, gate, lastBoard);
                if (lastLive != null) await send(socket, gate, lastLive);
                var buffer = new byte[256];
                while (socket.State == WebSocketState.Open)
                {
                    var r = await socket.ReceiveAsync(buffer, CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                }
                removeClient(socket);
                return;
            }

            string path = context.Request.Url!.AbsolutePath switch { "/" => "index.html", "/leaderboard" => "leaderboard.html", var p => p.TrimStart('/') };
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("CatchLive.wwwroot." + path.Replace('/', '.'));
            if (resource == null) { context.Response.StatusCode = 404; context.Response.Close(); return; }
            context.Response.ContentType = path.EndsWith(".html") ? "text/html; charset=utf-8" : path.EndsWith(".png") ? "image/png" : "application/octet-stream";
            context.Response.Headers["Cache-Control"] = "no-store";
            await resource.CopyToAsync(context.Response.OutputStream);
            context.Response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or WebSocketException or ObjectDisposedException) { }
    }

    private void removeClient(WebSocket socket)
    {
        clients.TryRemove(socket, out _);
        obsClients.TryRemove(socket, out _);
        boardClients.TryRemove(socket, out _);
        SetupChanged?.Invoke();
    }

    private void setSetup(bool osuFound, bool mapLoaded)
    {
        if (osuFound == OsuFound && mapLoaded == MapLoaded) return;
        OsuFound = osuFound;
        MapLoaded = mapLoaded;
        SetupChanged?.Invoke();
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
        using var reader = new StableReader();
        string? mapKey = null;
        Task<(MapPp Live, ReworkMap? Rework, string? ReworkError)>? loading = null;
        MapPp? map = null;
        ReworkMap? reworkMap = null;
        bool? wasConnected = null;
        bool played = false;
        Leaderboard.Changed += publishBoard;

        while (true)
        {
            await Task.Delay(100);
            try { step(); }
            catch (Exception e) { StatusChanged?.Invoke($"Error: {e.Message}"); }
        }

        void step()
        {
            GameState? state;
            try { state = reader.Read(); }
            catch { reader.Dispose(); state = null; }

            if (state == null)
            {
                if (wasConnected != false) { StatusChanged?.Invoke("Waiting for osu!..."); publishLive(new { type = "live", connected = false }); }
                wasConnected = false;
                setSetup(false, false);
                return;
            }
            if (wasConnected != true) StatusChanged?.Invoke("Connected to osu!");
            wasConnected = true;
            setSetup(true, map != null);
            // The results screen's own counts are the real result: a replay can play back a droplet or two
            // differently from the score it belongs to. Opening someone's score from song select isn't a play.
            bool results = state.Status == OsuStatus.Results;
            if (results && !played) return;
            if (results && (map == null || state.Hits?.JudgedComboObjects != map.Full.MaxCombo || $"{state.Md5}|{StableReader.ModKey(state.Mods)}" != mapKey))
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
            if (!results) Leaderboard.Step(state, boardOpen);

            string modKey = StableReader.ModKey(state.Mods);
            string key = $"{state.Md5}|{modKey}";
            if ((key != mapKey || reload) && state.OsuFile != null && File.Exists(state.OsuFile))
            {
                mapKey = key;
                reload = false;
                string file = state.OsuFile;
                var calculator = rework;
                loading = Task.Run(() =>
                {
                    string content = File.ReadAllText(file);
                    var live = new MapPp(content, MapPp.ParseMods(modKey));
                    if (calculator == null) return (live, (ReworkMap?)null, (string?)null);
                    // A rework that can't calculate this map falls back to live pp, with a note.
                    try { return (live, calculator.Load(content, modKey), null); }
                    catch (Exception e) { return (live, null, e.Message); }
                });
            }
            if (loading is { IsCompleted: true })
            {
                if (loading.IsCompletedSuccessfully)
                {
                    (map, reworkMap, string? reworkError) = loading.Result;
                    publishMap(map, reworkMap, reworkError != null, modKey, state.BeatmapId);
                    double stars = reworkMap?.Stars ?? map.Full.StarRating, ss = reworkMap?.SsPp ?? map.SsPp;
                    MapChanged?.Invoke($"{map.Artist} - {map.Title} [{map.Version}] {(modKey == "NM" ? "" : "+" + modKey)}  {stars:F2}★  SS {ss:F0}pp"
                        + (reworkMap != null ? $"  ({reworkMap.Calculator.Rework.Kind} pp)" : "")
                        + (reworkError != null ? $"\nThe rework can't calculate this map ({reworkError}); showing live pp." : ""));
                }
                else
                {
                    MapChanged?.Invoke($"Can't calculate this map: {loading.Exception?.InnerException?.Message}");
                    map = null;
                    reworkMap = null;
                }
                loading = null;
            }
            setSetup(true, map != null);
            if (map == null) return;

            var hits = state.Hits;
            bool playing = (results || state.Status == OsuStatus.Playing) && hits != null;
            played = playing;
            var live = playing ? (reworkMap != null ? reworkMap.Update(hits!.Value) : map.Update(hits!.Value)) : null;
            // Compare mode: live pp next to the rework's, so the overlay can show the difference.
            bool compare = reworkMap != null && settings.CompareLive;
            // The leaderboard always ranks by osu!'s own pp, whatever the pp mode.
            var livePp = (compare || (reworkMap != null && boardOpen)) && playing ? map.Update(hits!.Value) : null;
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
                misses = playing ? hits!.Value.Misses : 0,
                combo = results ? hits!.Value.MaxCombo : playing ? state.Combo : 0,
                maxCombo = playing ? hits!.Value.MaxCombo : 0,
                livePp = compare ? livePp?.Pp ?? 0 : (double?)null,
                liveFcPp = compare ? livePp?.FcPp ?? map.SsPp : (double?)null,
                player = playing ? state.Player : null,
                localPlayer = reader.LocalPlayer,
                avatar = playing && boardOpen ? Leaderboard.Avatar(state.Player) : null,
                score = playing ? state.Score : 0,
                silver = (state.Mods & (8 | 1024)) != 0,
                rankPp = (livePp ?? live)?.Pp ?? 0,
            });
        }
    }

    private void publishBoard(Board? board)
    {
        lastBoard = JsonSerializer.Serialize(new { type = "leaderboard", beatmapId = board?.BeatmapId ?? 0, scores = board?.Scores ?? [] }, json);
        broadcast(lastBoard);
    }

    private void publishMap(MapPp map, ReworkMap? reworkMap, bool reworkFailed, string modKey, int beatmapId)
    {
        lastMap = JsonSerializer.Serialize(new
        {
            type = "map",
            beatmapId,
            map.Artist,
            map.Title,
            map.Version,
            map.Creator,
            mods = modKey,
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
