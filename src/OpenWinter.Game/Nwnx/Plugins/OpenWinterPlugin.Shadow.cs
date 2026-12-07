using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Shadow Walk (request 597 item 13, <see cref="ForkShadowWalk"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>ShadowWalkReady (push the creature; pops 1 when it stands in dim light or darker, else 0).</summary>
    [NwnxFunc("OpenWinter", "ShadowWalkReady")]
    static void ShadowWalkReady(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && ForkShadowWalk.Ready(n.World, c) ? 1 : 0);

    /// <summary>
    /// ShadowWalkLand (push the creature, the place aimed at; pops where it ends up, an invalid location for no creature or area; the creature's int
    /// OW_SHADOW_TIRED is 1 when no open place was found and the travellers are to be fatigued).
    /// </summary>
    [NwnxFunc("OpenWinter", "ShadowWalkLand")]
    static void ShadowWalkLand(NwnxCall n)
    {
        var at = n.PopLocation();
        if (n.PopObject<Creature>() is not { } c || n.World.Get<Area>(at.Area) is not { } area) { n.Push(new NwnxValue(NwnxType.Location, Location.Invalid)); return; }
        var (position, tired) = ForkShadowWalk.Land(area, at.Position, n.World.System<Combat.CombatSystem>().Dice);
        c.Locals.Ints[ForkShadowWalk.TiredLocal] = tired ? 1 : 0;
        c.Locals.Touch(ForkShadowWalk.TiredLocal);
        n.Push(new NwnxValue(NwnxType.Location, new Location(at.Area, position, at.FacingDegrees)));
    }

    /// <summary>ShadowWalkStray (pops 1 when a traveller that lost the leader wanders the Plane of Shadow, 2 when it falls back to the Material Plane).</summary>
    [NwnxFunc("OpenWinter", "ShadowWalkStray")]
    static void ShadowWalkStray(NwnxCall n) => n.Push(ForkShadowWalk.Stray(n.World.System<Combat.CombatSystem>().Dice));
}

/// <summary>Forced landing and surfacing (request 563 item 11, <see cref="ForkGround"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>ForceGround (push the creature, the seconds; pops 1 done, 0 no creature). A flier comes down and can't fly, a swimmer stays at the surface, until the time is up; 0 seconds lets it go.</summary>
    [NwnxFunc("OpenWinter", "ForceGround")]
    static void ForceGround(NwnxCall n)
    {
        float seconds = n.PopFloat();
        n.Push(ForkGround.Force(n.World, n.PopObject<Creature>(), seconds) ? 1 : 0);
    }

    /// <summary>GroundHeld (push the creature; pops 1 while a forced hold is on it).</summary>
    [NwnxFunc("OpenWinter", "GroundHeld")]
    static void GroundHeld(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkGround.Active(n.World, c) ? 1 : 0);
}

/// <summary>Things out of the time stream (request 577 item 2, <see cref="ForkOutOfTime"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>OutOfTime (push the object, the seconds, the weight limit in pounds; pops 1 done, -1 not an item on the ground or placeable, -2 too heavy or no weight known, -3 no time).</summary>
    [NwnxFunc("OpenWinter", "OutOfTime")]
    static void OutOfTime(NwnxCall n)
    {
        int pounds = n.PopInt();
        float seconds = n.PopFloat();
        n.Push(n.World.System<ForkOutOfTime>().Take(n.PopObject(), seconds, pounds));
    }

    /// <summary>BackInTime (push the object; pops 1 when it was out and is back now).</summary>
    [NwnxFunc("OpenWinter", "BackInTime")]
    static void BackInTime(NwnxCall n) => n.Push(n.World.System<ForkOutOfTime>().Return(n.PopObject()) ? 1 : 0);

    /// <summary>OutOfTimeLeft (push the object; pops the seconds left out of the time stream, 0 when it is not).</summary>
    [NwnxFunc("OpenWinter", "OutOfTimeLeft")]
    static void OutOfTimeLeft(NwnxCall n) =>
        n.Push(n.PopObject() is { } o && o.Locals.Ints.TryGetValue(ForkOutOfTime.UntilLocal, out int until) ? (float)Math.Max(0, until - n.World.Time) : 0f);
}
