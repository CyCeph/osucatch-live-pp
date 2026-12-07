namespace CatchLive;

/// <summary>
/// What the app calls in a rework build. Only plain types cross over: the app and each rework
/// load their own copies of osu!'s code side by side, so their osu! types aren't the same types.
/// </summary>
public static class ReworkEntry
{
    public static object Create(string osuContent, string modKey) => new MapPp(osuContent, MapPp.ParseMods(modKey));

    /// <returns>Star rating, SS pp and max combo of the whole map.</returns>
    public static double[] Info(object map)
    {
        var m = (MapPp)map;
        return [m.Full.StarRating, m.SsPp, m.Full.MaxCombo];
    }

    /// <returns>Current pp, if-FC pp, stars so far and accuracy (0 to 1).</returns>
    public static double[] Update(object map, int fruits, int droplets, int tinyDroplets, int tinyMisses, int misses, int maxCombo)
    {
        var live = ((MapPp)map).Update(new Hits(fruits, droplets, tinyDroplets, tinyMisses, misses, maxCombo));
        return [live.Pp, live.FcPp, live.Stars, live.Accuracy];
    }
}
