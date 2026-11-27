using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Swimming (a fork addition; the original engine has none). A race with a swim speed in the racialtypes.2da column
/// ForkSwim (feet per round) may cross water too deep to walk in, at that speed against a walker's 30.
/// </summary>
public static partial class CreatureRules
{
    const float WalkerFeet = 30f;

    /// <summary>Swim speed in feet; 0 for creatures that can't swim (every race without the column).</summary>
    public static int SwimSpeed(World world, Creature c) => Math.Max(0, world.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkSwim", 0));

    /// <summary>The ground of the creature's area as it can move over it.</summary>
    public static Walkmesh GroundFor(World world, Creature c) =>
        SwimSpeed(world, c) > 0 ? c.Area!.Walkmesh.Swimming : c.Area!.Walkmesh;

    /// <summary>The creature is a swimmer and has deep water, not walkable ground, under it.</summary>
    public static bool IsSwimming(World world, Creature c) =>
        c.Area is { } area && SwimSpeed(world, c) > 0
        && area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
        && area.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null;

    /// <summary>What the water does to the creature's movement rate (1 out of the water).</summary>
    public static float SwimSpeedFactor(World world, Creature c) => IsSwimming(world, c) ? SwimSpeed(world, c) / WalkerFeet : 1f;
}
