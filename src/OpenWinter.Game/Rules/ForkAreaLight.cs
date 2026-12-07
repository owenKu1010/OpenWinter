using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 262: an area of effect that is darker or brighter inside (XPH control light). Its light is a percent of
/// the usual: 0 pitch dark, 100 unchanged, 300 three times as bright (the power moves it in steps of 5; above 200 it holds one round, the script's). The mark rides
/// on the effect's fourth string as "OW_LIGHT:percent"; a script may change it on the live object too. What it does
/// to a creature standing in it: at 50% or darker those who need light see it only at that share of their sight
/// range, and at 0% not at all (low-light vision doesn't help; darkvision sees as far as it reaches; blindsight and
/// hearing are untouched); Hide gets +1 for each 25% taken away, up to +4; at 150% or brighter it is seen that much
/// farther, up to three times the usual range at 300. Where zones overlap the darkest wins, else the brightest. Both rule sets alike.
/// </summary>
public static class ForkAreaLight
{
    public const string Mark = "OW_LIGHT:";
    public const int Max = 300;

    static readonly ConditionalWeakTable<World, HashSet<AreaOfEffect>> _zones = new();

    /// <summary>Marks the area-of-effect parts of <paramref name="e"/> with a light level; null when out of 0–300.</summary>
    public static Effect? Light(Effect e, int percent)
    {
        if (percent is < 0 or > Max) return null;
        ForkAreaShapes.SetToken(e, Mark, percent.ToString(CultureInfo.InvariantCulture));
        return e;
    }

    /// <summary>Gives a new area-of-effect object the light level its effect carries.</summary>
    public static void Apply(World w, Effect e, AreaOfEffect aoe)
    {
        if (ForkAreaShapes.Token(e, Mark) is { } v && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct) && pct is >= 0 and <= Max)
            Set(w, aoe, pct, tell: false);
    }

    /// <summary>Sets the light level of a live area of effect (-1 takes it away); false when out of range. Its effect remembers it for the save.</summary>
    public static bool Set(World w, AreaOfEffect aoe, int percent, bool tell = true)
    {
        if (percent is < -1 or > Max) return false;
        aoe.LightPercent = percent;
        var zones = _zones.GetValue(w, _ => new());
        if (percent < 0) zones.Remove(aoe); else zones.Add(aoe);
        if (aoe.PlacedBy is { } placed && percent >= 0) ForkAreaShapes.SetToken(placed, Mark, percent.ToString(CultureInfo.InvariantCulture));
        if (tell && aoe.Area is { } area) ForkHiddenAreas.Notify(w, "aoe-light", aoe, area, new { id = aoe.Id, percent });
        return true;
    }

    /// <summary>Whether any area of effect in the area changes the light.</summary>
    public static bool Any(World w, Area? area)
    {
        if (area == null || !_zones.TryGetValue(w, out var zones) || zones.Count == 0) return false;
        zones.RemoveWhere(z => z.IsDestroyed);
        foreach (var z in zones) if (z.Area == area) return true;
        return false;
    }

    /// <summary>The light at a spot in percent: 100 where nothing changes it; the darkest zone over it, else the brightest.</summary>
    public static int At(World w, Area? area, Vector3 p)
    {
        if (!Any(w, area)) return 100;
        int low = 100, high = 100;
        foreach (var z in _zones.GetValue(w, _ => new()))
        {
            if (z.Area != area || z.LightPercent < 0 || !z.Contains(p)) continue;
            low = Math.Min(low, z.LightPercent);
            high = Math.Max(high, z.LightPercent);
        }
        return low < 100 ? low : high;
    }

    public static int At(World w, GameObject o) => At(w, o.Area, o.Position);

    /// <summary>The Hide bonus of one standing there: +1 for each 25% of the light taken away, up to +4.</summary>
    public static int HideBonus(World w, Creature hider) => At(w, hider) is < 100 and var pct ? Math.Min(4, (100 - pct) / 25) : 0;

    /// <summary>
    /// The range in metres at which the observer sees the target, given the range without the zones
    /// (<paramref name="see"/>): the light where the target stands decides.
    /// </summary>
    public static float Sight(World w, Creature observer, Creature target, float see)
    {
        int pct = At(w, target);
        if (pct is > 50 and < 150) return see;
        if (pct >= 150) return see * pct / 100f;
        float dark = CreatureRules.NightSightOf(w, observer) == NightSight.Dark
            ? (float)Math.Min(CreatureRules.DarkvisionFeetOf(w, observer), 100_000) * CreatureRules.FeetToMeters : 0f;
        return Math.Min(see, Math.Max(see * pct / 100f, dark));
    }

    /// <summary>Whether pitch dark hides the target from the observer: it stands in 0% light and the observer's darkvision doesn't reach it.</summary>
    public static bool Hides(World w, Creature observer, Creature target) =>
        Any(w, target.Area) && At(w, target) == 0 && observer.Area == target.Area
        && Vector3.Distance(observer.Position, target.Position) is var apart
        && !(CreatureRules.NightSightOf(w, observer) == NightSight.Dark && apart <= CreatureRules.DarkvisionFeetOf(w, observer) * (double)CreatureRules.FeetToMeters)
        && CreatureRules.BlindsightFeet(w, observer) * (double)CreatureRules.FeetToMeters < apart;
}

/// <summary>
/// Request 508: how well lit the place a creature stands is: 0 dark, 1 dim (shadowy: night outdoors, or a zone at half light or
/// less), 2 normal or bright. The place says it by the area's integer local <see cref="AreaLocal"/> (0, 1 or 2; an interior a
/// script keeps dark or dim) or, unset, by the clock (outdoors at night is dim, <see cref="ForkDimSight.Dim"/>); a creature that
/// carries a light or glows (<see cref="ForkLight"/>) stands in normal light of its own; a light-changing area of effect
/// (<see cref="ForkAreaLight"/>) at 0% makes it dark and at 50% or less dim, whatever else. Both rule sets alike.
/// </summary>
public static class ForkLightLevel
{
    public const string AreaLocal = "OW_LIGHT_LEVEL";
    public const int Dark = 0, Dim = 1, Bright = 2;

    public static int Of(World w, GameObject o)
    {
        int level = o.Area is { } area && area.Locals.Ints.TryGetValue(AreaLocal, out int said) ? Math.Clamp(said, Dark, Bright)
            : ForkDimSight.Dim(w, o.Area) ? Dim : Bright;
        if (level < Bright && o is Creature c && (ForkLight.Feet(c) > 0 || ForkDimSight.CarriesLight(w, c))) level = Bright;
        int zone = ForkAreaLight.At(w, o);
        return Math.Min(level, zone <= 0 ? Dark : zone <= 50 ? Dim : Bright);
    }

    /// <summary>Whether the place is dim or dark.</summary>
    public static bool Dimly(World w, GameObject o) => Of(w, o) <= Dim;
}
