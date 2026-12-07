using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The motion a creature is shown in (a fork addition): flying, swimming, climbing or held in a grapple. Only the
/// picture follows it: the client keeps the creature's skeleton and parts and plays another animation model's clips of
/// the same names (fork_motion.2da, <see cref="OpenWinter.Aurora.Models.MotionClips"/>). It is worked out from what
/// the creature is doing each time its look is sent, and is no part of the creature: the phenotype is not touched and
/// nothing is saved.
/// </summary>
public static partial class CreatureRules
{
    /// <summary>A script's say: 1 to 4 shows that motion whatever the creature does, -1 shows none.</summary>
    public const string MotionLocal = "OW_MOTION";

    /// <summary>One of <see cref="Appearance"/>'s Motion constants.</summary>
    public static byte Motion(World world, Creature c)
    {
        int forced = c.Locals.Ints.GetValueOrDefault(MotionLocal);
        if (forced != 0) return forced is > 0 and <= Appearance.MotionGrappled ? (byte)forced : Appearance.MotionNone;
        if (c.IsDead) return Appearance.MotionNone;
        if (world.Systems.OfType<GrappleSystem>().FirstOrDefault()?.HolderOf(c) != null) return Appearance.MotionGrappled;
        if (IsClinging(c)) return Appearance.MotionClimbing;
        // Scorn Earth's foot over the ground is a stand, not a flight.
        if (FlyHeight(c) > HoverHeight) return Appearance.MotionFlying;
        if (c.Area != null && IsSwimming(world, c) && !ForkWaterWalk.Boated(world, c)) return Appearance.MotionSwimming;
        return Appearance.MotionNone;
    }
}
