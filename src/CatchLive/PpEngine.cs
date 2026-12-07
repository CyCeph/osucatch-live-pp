using System.Text;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Catch.Difficulty;
using osu.Game.Rulesets.Catch.Mods;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Difficulty;
#if !REWORK
using osu.Game.Rulesets.Difficulty.Skills;
#endif
using osu.Game.Rulesets.Mods;
#if !REWORK
using osu.Game.Utils;
#endif
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace CatchLive;

/// <summary>
/// Hit counts of a catch play, in osu!stable's terms: 300 = fruits caught, 100 = droplets caught,
/// 50 = tiny droplets caught, katu = tiny droplets missed, miss = fruits and droplets missed.
/// </summary>
public record struct Hits(int Fruits, int Droplets, int TinyDroplets, int TinyMisses, int Misses, int MaxCombo)
{
    public int JudgedComboObjects => Fruits + Droplets + Misses;

    public double Accuracy
    {
        get
        {
            int total = Fruits + Droplets + TinyDroplets + TinyMisses + Misses;
            return total == 0 ? 1 : (double)(Fruits + Droplets + TinyDroplets) / total;
        }
    }
}

public record LivePp(double Pp, double FcPp, double Stars, double Accuracy);

/// <summary>
/// One map with one mod combination, calculated once when the map starts. Every update after
/// that only runs the performance calculator (cheap) on the difficulty up to the current object.
/// </summary>
public sealed class MapPp
{
    private static readonly CatchRuleset ruleset = new();

    private readonly BeatmapInfo beatmapInfo;
    private readonly List<TimedDifficultyAttributes> timed;
    private readonly CatchPerformanceCalculator performance = (CatchPerformanceCalculator)ruleset.CreatePerformanceCalculator()!;

    public Mod[] Mods { get; }
    public CatchDifficultyAttributes Full { get; }
    public int TotalFruits { get; }
    public int TotalDroplets { get; }
    public int TotalTinyDroplets { get; }
    public double SsPp { get; }
    /// <summary>Strain peak of each section, oldest first; one section is <see cref="SectionMs"/> of map time.</summary>
    public double[] Strains { get; }
    public double SectionMs { get; }
    public double FirstObjectTime { get; }
    public double LastObjectTime { get; }
    public string Artist { get; }
    public string Title { get; }
    public string Version { get; }
    public string Creator { get; }

    public MapPp(string osuContent, Mod[] mods)
    {
        Mods = mods;
        var working = new FlatWorkingBeatmap(Decode(osuContent));
        beatmapInfo = working.BeatmapInfo;
        Artist = beatmapInfo.Metadata.Artist;
        Title = beatmapInfo.Metadata.Title;
        Version = beatmapInfo.DifficultyName;
        Creator = beatmapInfo.Metadata.Author.Username;

        var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, mods);
        foreach (var h in playable.HitObjects)
        {
            if (h is Fruit) TotalFruits++;
            if (h is not JuiceStream stream) continue;
            foreach (var n in stream.NestedHitObjects)
            {
                if (n is Fruit) TotalFruits++;
                else if (n is TinyDroplet) TotalTinyDroplets++;
                else if (n is Droplet) TotalDroplets++;
            }
        }
        FirstObjectTime = playable.HitObjects.Count > 0 ? playable.HitObjects[0].StartTime : 0;
        LastObjectTime = playable.HitObjects.Count > 0 ? playable.HitObjects.Max(h => h is JuiceStream j ? j.EndTime : h.StartTime) : 0;

#if REWORK
        // A rework build (an osu! fork's calculator, see src/Rework): pp and stars only. The graph
        // always comes from live osu!, since forks don't all have the hooks it needs.
        var calculator = ruleset.CreateDifficultyCalculator(working);
        timed = calculator.CalculateTimed(mods);
        Full = timed.Count > 0 ? (CatchDifficultyAttributes)timed[^1].Attributes : (CatchDifficultyAttributes)calculator.Calculate(mods);
        Strains = [];
#else
        var calculator = new StrainCapturingCalculator(working);
        timed = calculator.CalculateTimed(mods);
        Full = timed.Count > 0 ? (CatchDifficultyAttributes)timed[^1].Attributes : (CatchDifficultyAttributes)calculator.Calculate(mods);
        Strains = calculator.LastStrainPeaks;
        // Strain sections are SectionLength ms of difficulty time; rate mods stretch that in map time.
        SectionMs = calculator.SectionLength * ModUtils.CalculateRateWithMods(mods);
#endif
        SsPp = Calculate(Full, new Hits(TotalFruits, TotalDroplets, TotalTinyDroplets, 0, 0, Full.MaxCombo));
    }

    public LivePp Update(Hits hits)
    {
        int judged = hits.JudgedComboObjects;
        var partial = attributesAt(judged);
        double pp = partial == null ? 0 : Calculate(partial, hits);

        // If FC: every miss so far counts as caught, and the rest of the map is caught too.
        // Tiny droplets already missed stay missed; that's what keeps the accuracy below 100%.
        int tinyLeft = Math.Max(0, TotalTinyDroplets - hits.TinyDroplets - hits.TinyMisses);
        var fc = new Hits(TotalFruits, TotalDroplets, hits.TinyDroplets + tinyLeft, hits.TinyMisses, 0, Full.MaxCombo);
        double fcPp = Calculate(Full, fc);

        return new LivePp(pp, fcPp, partial?.StarRating ?? 0, hits.Accuracy);
    }

    /// <summary>The difficulty of the map up to and including the judged-th fruit or droplet.</summary>
    private CatchDifficultyAttributes? attributesAt(int judged)
    {
        if (judged <= 0 || timed.Count == 0) return null;
        if (judged >= Full.MaxCombo) return Full;
        // Each timed entry is the difficulty up to one difficulty object; MaxCombo counts the
        // fruits and droplets so far, so the last entry with MaxCombo <= judged is where we are.
        int lo = 0, hi = timed.Count - 1, best = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (((CatchDifficultyAttributes)timed[mid].Attributes).MaxCombo <= judged) { best = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return best < 0 ? (CatchDifficultyAttributes)timed[0].Attributes : (CatchDifficultyAttributes)timed[best].Attributes;
    }

    public double Calculate(CatchDifficultyAttributes attributes, Hits hits)
    {
        var score = new ScoreInfo(beatmapInfo, ruleset.RulesetInfo)
        {
            Mods = Mods,
            Accuracy = hits.Accuracy,
            MaxCombo = hits.MaxCombo,
            Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Great] = hits.Fruits,
                [HitResult.LargeTickHit] = hits.Droplets,
                [HitResult.SmallTickHit] = hits.TinyDroplets,
                [HitResult.SmallTickMiss] = hits.TinyMisses,
                [HitResult.Miss] = hits.Misses,
            },
        };
        return performance.Calculate(score, attributes).Total;
    }

    public static Beatmap Decode(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        using var reader = new LineBufferedReader(stream);
        var beatmap = osu.Game.Beatmaps.Formats.Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        int mode = beatmap.BeatmapInfo.Ruleset.OnlineID;
        if (mode != 0 && mode != 2)
            throw new ArgumentException($"mode {mode} can't be played in osu!catch");
        return beatmap;
    }

    /// <summary>Two-letter mod codes in any order (HD, EZ, HR, DT, NC, HT, FL); NM or empty for none.</summary>
    public static Mod[] ParseMods(string key)
    {
        if (key == "" || key == "NM") return [];
        var mods = new List<Mod>();
        for (int i = 0; i + 1 < key.Length; i += 2)
        {
            Mod? mod = key.Substring(i, 2) switch
            {
                "HD" => new CatchModHidden(),
                "EZ" => new CatchModEasy(),
                "HR" => new CatchModHardRock(),
                "DT" or "NC" => new CatchModDoubleTime(),
                "HT" => new CatchModHalfTime(),
                "FL" => new CatchModFlashlight(),
                _ => null, // NF, SD, PF, CL and the like don't change pp
            };
            if (mod != null && mods.All(m => m.GetType() != mod.GetType())) mods.Add(mod);
        }
        return mods.ToArray();
    }

#if !REWORK
    /// <summary>The catch calculator, keeping the strain peaks of its last calculation for the graph.</summary>
    private sealed class StrainCapturingCalculator(IWorkingBeatmap beatmap) : CatchDifficultyCalculator(ruleset.RulesetInfo, beatmap)
    {
        public double[] LastStrainPeaks { get; private set; } = [];
        public int SectionLength { get; private set; } = 400;

        protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
        {
            if (skills.Length > 0 && skills[0] is StrainSkill strain)
            {
                SectionLength = (int)typeof(StrainSkill).GetProperty("SectionLength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(strain)!;
                LastStrainPeaks = strain.GetCurrentStrainPeaks().ToArray();
            }
            return base.CreateDifficultyAttributes(beatmap, mods, skills);
        }
    }
#endif
}
