using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace CatchLive;

/// <summary>
/// The player's own osu! API key. With it, leaderboards come straight from osu! instead of by way of track.cyceph.xyz,
/// and can be for chosen mods. Kept in its own file, encrypted for this Windows user, and only ever sent to osu!.
/// </summary>
internal sealed class OsuKey(string id, string secret)
{
    /// <summary>osu! doesn't know this ID and secret.</summary>
    public sealed class RejectedException : Exception;

    public string Id => id;

    private static readonly string path = Path.Combine(Settings.Folder, "osu-key.dat");
    private static readonly HttpClient http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    {
        BaseAddress = new Uri("https://osu.ppy.sh/"),
        // The version decides the shape of osu!'s answers.
        DefaultRequestHeaders = { { "User-Agent", "osucatch-live-pp" }, { "Accept", "application/json" }, { "x-api-version", "20250530" } },
        Timeout = TimeSpan.FromSeconds(15),
    };

    private string? token;
    private DateTime tokenUntil;

    /// <summary>The saved key, or null without one or when it can't be read, for example on another PC.</summary>
    public static OsuKey? Load()
    {
        try
        {
            if (!File.Exists(path)) return null;
            var saved = JsonSerializer.Deserialize<string[]>(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
            return saved is [var id, var secret] ? new OsuKey(id, secret) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { return null; }
    }

    public void Save()
    {
        Directory.CreateDirectory(Settings.Folder);
        File.WriteAllBytes(path, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { id, secret }), null, DataProtectionScope.CurrentUser));
    }

    public static void Remove() => File.Delete(path);

    /// <summary>Signs in to osu! with the key. Throws <see cref="RejectedException"/> when osu! doesn't take it.</summary>
    public async Task SignIn()
    {
        using var response = await http.PostAsync("oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = id, ["client_secret"] = secret, ["grant_type"] = "client_credentials", ["scope"] = "public",
        }));
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) throw new RejectedException();
        if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new LeaderboardFeed.BusyException(30);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        token = json.RootElement.GetProperty("access_token").GetString();
        tokenUntil = DateTime.UtcNow.AddSeconds(json.RootElement.GetProperty("expires_in").GetInt32() - 60);
    }

    /// <summary>A map's top 100. With mods, only scores with exactly those; osu! counts NC as DT, and "NM" is no mods.</summary>
    public async Task<Board> Read(int beatmapId, string[] mods)
    {
        for (bool again = false; ; again = true)
        {
            if (token == null || DateTime.UtcNow >= tokenUntil) await SignIn();
            var now = DateTime.UtcNow;
            using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v2/beatmaps/{beatmapId}/scores?mode=fruits&limit=100{string.Concat(mods.Select(m => $"&mods[]={Uri.EscapeDataString(m)}"))}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Signed out, for example by a new secret made on osu!'s website.
                token = null;
                if (again) throw new RejectedException();
                continue;
            }
            if (response.StatusCode == HttpStatusCode.NotFound) throw new LeaderboardFeed.MissingException();
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable) throw new LeaderboardFeed.BusyException(30);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return new Board(beatmapId, now, [.. json.RootElement.GetProperty("scores").EnumerateArray().Select(parse)], string.Concat(mods));
        }
    }

    /// <summary>The same as track.cyceph.xyz makes of a score.</summary>
    private static BoardScore parse(JsonElement s)
    {
        long number(string name) => s.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
        int hits(string name) => s.GetProperty("statistics").TryGetProperty(name, out var v) ? v.GetInt32() : 0;
        var user = s.GetProperty("user");
        return LeaderboardFeed.Score(s, user.GetProperty("username").GetString()!, user.GetProperty("avatar_url").GetString()!, s.GetProperty("rank").GetString()!,
            // Scores set on lazer have no legacy total; osu!'s classic conversion is close, but often lower.
            number("legacy_total_score") is not 0 and var legacy ? legacy : number("classic_total_score"),
            s.GetProperty("max_combo").GetInt32(),
            // stable counts a missed droplet as a miss; lazer keeps it apart.
            hits("miss") + hits("large_tick_miss"));
    }
}
