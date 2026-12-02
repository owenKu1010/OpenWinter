using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Gravity for scripts (接口 168): what <see cref="ForkGravity"/> says at a place, and the die a fall there rolls, for pits,
/// traps and other falls a script deals out. The engine's own falls (off a rock face, wings giving out) already roll it.
/// </summary>
public static class ForkGravityCalls
{
    /// <summary>GravityAt (push the location; pops OW_YES, then the gravity: 0 normal, 1 heavy, 2 light, 3 none, 4 objective, 5 subjective).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "GravityAt")]
    static void GravityAt(Nwnx.NwnxCall n)
    {
        var l = n.PopLocation();
        n.Push(n.World.Get(l.Area) is Area area ? (int)ForkGravity.Of(n.World, area, l.Position) : 0);
        n.Push(1);
    }

    /// <summary>FallDie (push the creature; pops OW_YES, then the die of falling damage for every 10 feet where it is: 6, 10, 4, or 0 when it doesn't fall).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "FallDie")]
    static void FallDie(Nwnx.NwnxCall n)
    {
        n.Push(n.PopObject<Creature>() is { } c ? ForkGravity.FallDie(n.World, c) : 6);
        n.Push(1);
    }
}
