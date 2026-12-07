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
