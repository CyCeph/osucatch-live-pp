using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace CatchLive;

/// <summary>
/// Pp for the leaderboard's rows on one map, with osu!'s calculator or a rework's. The slow part, the difficulty, is worked
/// out once for each mod combination and kept, so a newer copy of the scores only costs the quick part.
/// </summary>
internal sealed class RowPp(string osuContent, ReworkCalculator? rework)
{
    // MapPp exists twice: the app's own, and one in the rework's build with that build's osu! types. Reflection and
    // dynamic use either one the same way, so calculators people already have work for this too.
    private readonly Type mapType = rework?.MapType ?? typeof(MapPp);
    private readonly Dictionary<string, object?> maps = [];
    public int Combinations => maps.Count;

    /// <summary>These scores with this calculator's pp, or none (null) where there isn't any.</summary>
    /// <param name="all">False leaves osu!'s own numbers and only fills in the scores it hasn't worked out yet.</param>
    public BoardScore[] Price(BoardScore[] scores, bool all)
    {
        lock (maps)
            return [.. scores.Select(s =>
            {
                bool given = s.Pp != null;
                if (given ? !all : s.Processed) return s; // no pp on a score osu! is done with means it gives none
                return s with { Pp = calculate(s, given), Estimated = !all };
            })];
    }

    private double? calculate(BoardScore s, bool ranked)
    {
        try
        {
            var mods = s.FullMods.Where(m => m.Settings != null || m.Acronym is not ("CL" or "SD" or "PF"))
                .Select(m => m with { Acronym = m.Acronym switch { "NC" => "DT", "DC" => "HT", var a => a } }).OrderBy(m => m.Acronym).ToArray();
            string key = string.Join(' ', mods.Select(m => m.Acronym + m.Settings));
            if (!maps.TryGetValue(key, out object? map))
            {
                maps[key] = null; // stays so if it fails, so it isn't tried for every score
                maps[key] = map = Load(mapType, osuContent, mods);
            }
            if (map == null) return null;
            dynamic m = map;
            if (!ranked && ((IEnumerable<dynamic>)m.Mods).Any(mod => !mod.Ranked)) return null;

            // Scores come with accuracy, combo and misses, which leave only one way the counts can be: every fruit and
            // droplet that isn't missed is caught, and the rest of the accuracy is missed tiny droplets.
            int fruits = m.TotalFruits, droplets = m.TotalDroplets, tiny = m.TotalTinyDroplets, total = fruits + droplets + tiny;
            int caught = fruits + droplets - s.Misses, tinyCaught = Math.Clamp((int)Math.Round(s.Accuracy * total) - caught, 0, tiny);
            if (caught < 0 || s.Combo > fruits + droplets) return null; // not this version of the map
            var hits = new Hits(Math.Max(0, fruits - s.Misses), Math.Min(droplets, caught), tinyCaught, tiny - tinyCaught, s.Misses, s.Combo);
            double pp = rework != null ? rework.Update(map, hits).Pp : ((MapPp)map).Update(hits).Pp;
            return double.IsFinite(pp) ? pp : null;
        }
        catch { return null; }
    }

    /// <summary>A map with any mods and settings, for either <see cref="MapPp"/>.</summary>
    public static object Load(Type mapType, string osuContent, ScoreMod[] mods)
    {
        var constructor = mapType.GetConstructors()[0];
        var modType = constructor.GetParameters()[1].ParameterType.GetElementType()!;
        dynamic ruleset = mapType.GetField("ruleset", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var made = Array.CreateInstance(modType, mods.Length);
        for (int i = 0; i < mods.Length; i++)
        {
            object mod = ruleset.CreateModFromAcronym(mods[i].Acronym) ?? throw new NotSupportedException(mods[i].Acronym);
            // Custom speeds and the like: "speed_change" in a score is the mod's SpeedChange. The switches go first, since one
            // of them (extended_limits) decides how far the numbers may go.
            if (mods[i].Settings is { } settings)
                foreach (var setting in JsonDocument.Parse(settings).RootElement.EnumerateObject().OrderBy(s => s.Value.ValueKind == JsonValueKind.Number))
                {
                    var property = mod.GetType().GetProperty(setting.Name.Replace("_", ""), BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                    ((dynamic)property!.GetValue(mod)!).Parse(setting.Value.ToString(), CultureInfo.InvariantCulture);
                }
            made.SetValue(mod, i);
        }
        return constructor.Invoke([osuContent, made]);
    }
}
