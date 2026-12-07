using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 613 (the leaps and runs along walls a feat or class variant gives; tabletop rules only). fork_feat_move (Kind Leap, Rise, WallRun) puts
/// feet on the creature's integers <see cref="FeetLocal"/> (how far it may leap in one go: a standing leap needs no run-up, as the Standing Leap variant),
/// <see cref="RiseLocal"/> (how much higher than where it stands the ground it lands on may be: the roof jumper's leap from roof to roof) and
/// <see cref="WallLocal"/> (how far along a wall it may run, the wall runner's one round of running on a vertical surface); <see cref="Leap"/> is the move.
/// The game has no Jump skill, so what the feet allow is the whole check; a script that wants a Jump check makes it first.
/// </summary>
public static class ForkLeap
{
    public const string FeetLocal = "OW_LEAP_FEET", RiseLocal = "OW_LEAP_RISE_FEET", WallLocal = "OW_WALLRUN_FEET";
    const float FeetToMetres = 0.3048f, Step = 0.5f;

    public static int Feet(Creature c) => c.Locals.Ints.GetValueOrDefault(FeetLocal);
    public static int RiseFeet(Creature c) => c.Locals.Ints.GetValueOrDefault(RiseLocal);
    public static int WallFeet(Creature c) => c.Locals.Ints.GetValueOrDefault(WallLocal);

    /// <summary>
    /// The creature leaps (dx, dy) metres: kind 0, an ordinary leap (at most <see cref="FeetLocal"/> feet), ground at most <see cref="RiseLocal"/> feet above
    /// or any way below; kind 1, a run along a wall (at most <see cref="WallLocal"/> feet, the end up to that much higher than the start). It lands on the
    /// farthest ground it can reach in that line, nearer when the full distance has none (what lies between is jumped over, walls included: the caller aims it); metres it went, 0 for none (also under the classic rules).
    /// </summary>
    public static float Leap(World w, Creature c, float dx, float dy, int kind = 0)
    {
        if (!ForkRaceGaps.Tabletop(w) || c.Area is not { } area || c.IsDead || CreatureRules.IsFlying(c)) return 0;
        int feet = kind == 1 ? WallFeet(c) : Feet(c);
        if (feet <= 0) return 0;
        var by = new Vector2(dx, dy);
        float asked = by.Length();
        if (asked < 0.3f) return 0;
        var dir = by / asked;
        float reach = Math.Min(asked, feet * FeetToMetres);
        float up = (kind == 1 ? feet : RiseFeet(c)) * FeetToMetres;
        for (float d = reach; d >= 1f; d -= Step)
        {
            var p = c.Position + new Vector3(dir * d, 0);
            if (area.Walkmesh.GroundHeight(p.X, p.Y, c.Position.Z, up + 0.5f) is not { } z || z - c.Position.Z > up + 0.01f) continue;
            c.Position = new Vector3(p.X, p.Y, z);
            w.MarkChanged(c);
            return d;
        }
        return 0;
    }
}
