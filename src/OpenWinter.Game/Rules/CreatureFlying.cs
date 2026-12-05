using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Flight (a fork addition; the original engine has none). A creature whose local <c>OW_FLY</c> is above zero hovers that
/// many decimetres over the ground: it crosses water, lava and pits and the footprints of placeables (walls and closed doors
/// still stop it), and the clients see it up in the air. The local belongs to a script (the Rainbow Servant's wings set it
/// and clear it when their minute is up).
/// </summary>
public static partial class CreatureRules
{
    public const string FlyLocal = "OW_FLY";
    /// <summary>Creature int OW_NO_FLY = 1 (request 446: a form without wings): no flight, whatever its Fly local says.</summary>
    public const string NoFlyLocal = "OW_NO_FLY";

    /// <summary>Ledge height a flier crosses in one step (a walker's is 0.9 m).</summary>
    public const float FlyStep = 4f;
    const float ClimbRate = 2f;

    /// <summary>Scorn Earth (Elocater, feat 27071): hovers a foot over the ground, so it crosses water and lava and ignores the ground.</summary>
    public const int FeatScornEarth = 27071;
    public const float HoverHeight = 0.3f;
    /// <summary>How high over the ground a creature stands when it isn't flying: a foot with Scorn Earth.</summary>
    public static float StandingHeight(Creature c) => !c.IsDead && c.Feats.Contains(FeatScornEarth) ? HoverHeight : 0;

    /// <summary>The height (m) the creature is meant to be flying at; 0 when it is not, or is dead.</summary>
    public static float FlyHeight(Creature c) =>
        c.IsDead || IsBurrowing(c) || c.Locals.Ints.GetValueOrDefault(NoFlyLocal) != 0 ? 0 : IsClinging(c) ? ClingHeight(c) : Math.Max(c.Feats.Contains(FeatScornEarth) || ForkCloudWalk.Standing(c) ? HoverHeight : 0, Math.Max(0, c.Locals.Ints.GetValueOrDefault(FlyLocal)) / 10f);

    public static bool IsFlying(Creature c) => FlyHeight(c) > 0;

    /// <summary>Climbs or sinks the creature toward its flight height at 2 m/s; true when the height changed.</summary>
    public static bool StepAltitude(Creature c, float dt, World? world = null)
    {
        float want = FlyHeight(c);
        if (c.FlightAltitude == want) return false;
        float d = want - c.FlightAltitude;
        float rate = world != null && d < 0 && Combat.ForkPsiClassRules.Sinks(world, c) ? Combat.ForkPsiClassRules.SinkRate : ForkFlight.VerticalRate(c, d > 0, world) ?? ClimbRate;
        c.FlightAltitude = Math.Abs(d) <= rate * dt ? want : c.FlightAltitude + Math.Sign(d) * rate * dt;
        return true;
    }
}
