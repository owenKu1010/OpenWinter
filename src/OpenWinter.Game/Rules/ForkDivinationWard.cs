using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A ward against divination (request 432 item 2; PHB Mind Blank, Sequester, Private Sanctum; tabletop rules only: classic rules
/// ignore it). Any creature, item, door, placeable or area can carry it: <see cref="Set"/> for a number of seconds (negative:
/// until taken off, 0: takes it off). While it holds, a spell of the Divination school cast at the warded thing fails outright
/// (no caster level check, unlike nondetection), <see cref="ForkDivination.CanDivine"/> answers no, and See Invisibility and True
/// Seeing do not show the warded creature. A thing standing in a warded area is warded as well (Private Sanctum), except its
/// own divinations and the area itself. Saved with the object: the float local OW_DIVWARD (game time it ends, -1 for always).
/// </summary>
public static class ForkDivinationWard
{
    public const string Local = "OW_DIVWARD";

    /// <summary>Wards the thing for this many seconds: more than 0 for that long, below 0 for good, 0 takes the ward off.</summary>
    public static void Set(World w, GameObject o, int seconds)
    {
        if (seconds == 0) o.Locals.Floats.Remove(Local);
        else o.Locals.Floats[Local] = seconds < 0 ? -1f : (float)(w.GameTime + seconds);
        o.Locals.Touch(Local);
        w.MarkChanged(o);
    }

    static bool Holds(World w, GameObject o)
    {
        if (o.Locals.Floats.Count == 0 || !o.Locals.Floats.TryGetValue(Local, out float until)) return false;
        if (until < 0 || w.GameTime < until) return true;
        o.Locals.Floats.Remove(Local);
        o.Locals.Touch(Local);
        return false;
    }

    /// <summary>The thing itself carries a ward that still holds.</summary>
    public static bool Own(World w, GameObject o) => ForkRaceGaps.Tabletop(w) && Holds(w, o);

    /// <summary>The thing is warded: its own ward, or the ward of the area it stands in.</summary>
    public static bool IsWarded(World w, GameObject o)
    {
        if (!ForkRaceGaps.Tabletop(w)) return false;
        if (Holds(w, o)) return true;
        return o is not Area && o.Area is { } area && Holds(w, area);
    }
}
