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
    public int Port => settings.Port;

    private static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly ConcurrentDictionary<WebSocket, SemaphoreSlim> clients = new();
    private volatile string? lastMap, lastLive, lastSettings;

    public async Task Run()
    {
        var listener = new HttpListener();
        int port = settings.Port;
        listener.Prefixes.Clear();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        try { listener.Start(); }
        catch (HttpListenerException e)
        {
            StatusChanged?.Invoke($"Can't use port {port} ({e.Message}). Pick another port and restart.");
            return;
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
                if (lastSettings != null) await send(socket, gate, lastSettings);
                if (lastMap != null) await send(socket, gate, lastMap);
                if (lastLive != null) await send(socket, gate, lastLive);
                var buffer = new byte[256];
                while (socket.State == WebSocketState.Open)
                {
                    var r = await socket.ReceiveAsync(buffer, CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                }
                clients.TryRemove(socket, out _);
                return;
            }

            string path = context.Request.Url?.AbsolutePath == "/" ? "index.html" : context.Request.Url!.AbsolutePath.TrimStart('/');
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("CatchLive.wwwroot." + path.Replace('/', '.'));
            if (resource == null) { context.Response.StatusCode = 404; context.Response.Close(); return; }
            context.Response.ContentType = path.EndsWith(".html") ? "text/html; charset=utf-8" : "application/octet-stream";
            context.Response.Headers["Cache-Control"] = "no-store";
            await resource.CopyToAsync(context.Response.OutputStream);
            context.Response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or WebSocketException or ObjectDisposedException) { }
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
        catch { clients.TryRemove(socket, out _); }
        finally { gate.Release(); }
    }

    private async Task gameLoop()
    {
        using var reader = new StableReader();
        string? mapKey = null;
        Task<MapPp>? loading = null;
        MapPp? map = null;
        bool? wasConnected = null;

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
                return;
            }
            if (wasConnected != true) StatusChanged?.Invoke("Connected to osu!");
            wasConnected = true;
            // The results screen shows the finished play: keep the last numbers from gameplay
            // rather than reading the score again, which isn't there in the same form anymore.
            if (state.Status == OsuStatus.Results) return;

            string modKey = StableReader.ModKey(state.Mods);
            string key = $"{state.Md5}|{modKey}";
            if (key != mapKey && state.OsuFile != null && File.Exists(state.OsuFile))
            {
                mapKey = key;
                string file = state.OsuFile;
                loading = Task.Run(() => new MapPp(File.ReadAllText(file), MapPp.ParseMods(modKey)));
            }
            if (loading is { IsCompleted: true })
            {
                if (loading.IsCompletedSuccessfully)
                {
                    map = loading.Result;
                    publishMap(map, modKey, state.BeatmapId);
                    MapChanged?.Invoke($"{map.Artist} - {map.Title} [{map.Version}] {(modKey == "NM" ? "" : "+" + modKey)}  {map.Full.StarRating:F2}★  SS {map.SsPp:F0}pp");
                }
                else
                {
                    MapChanged?.Invoke($"Can't calculate this map: {loading.Exception?.InnerException?.Message}");
                    map = null;
                }
                loading = null;
            }
            if (map == null) return;

            var hits = state.Hits;
            bool playing = state.Status == OsuStatus.Playing && hits != null;
            var live = playing ? map.Update(hits!.Value) : null;
            publishLive(new
            {
                type = "live",
                connected = true,
                status = state.Status.ToString(),
                time = state.PlayTime,
                pp = live?.Pp ?? 0,
                fcPp = live?.FcPp ?? map.SsPp,
                stars = live?.Stars ?? 0,
                accuracy = (live?.Accuracy ?? 1) * 100,
                misses = playing ? hits!.Value.Misses : 0,
                combo = playing ? state.Combo : 0,
                maxCombo = playing ? hits!.Value.MaxCombo : 0,
            });
        }
    }

    private void publishMap(MapPp map, string modKey, int beatmapId)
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
            stars = map.Full.StarRating,
            ssPp = map.SsPp,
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
