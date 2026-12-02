using System.Numerics;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Flanking by position (SRD "Flanking"): an attacker in melee flanks a target that a friend threatens from its opposite
/// border or corner. The tabletop rules ask it (CreatureCombatRules.FlanksByPosition); the original goes by whom the target attacks.
/// <para>The book tells opposite sides by the squares of a grid. Here creatures stand anywhere, and rounding each of two
/// adjacent creatures to one of the eight squares round the target moves it by up to 22.5 degrees, so two that a grid
/// could call opposite stand at least <see cref="MinAngle"/> degrees apart as seen from the target.</para>
/// </summary>
public static class ForkFlanking
{
    public const float MinAngle = 135f;

    /// <summary>Someone who may help flank. Reach is how far it attacks in melee; none (0) neither flanks nor helps.</summary>
    public readonly record struct Flanker(Vector2 Position, float Reach, bool Threatens);

    /// <summary>The angle in degrees between two creatures as seen from the target; 0 when either stands on it.</summary>
    public static float Angle(Vector2 a, Vector2 target, Vector2 b)
    {
        var u = a - target;
        var v = b - target;
        if (u.LengthSquared() < 1e-6f || v.LengthSquared() < 1e-6f) return 0;
        return MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(u), Vector2.Normalize(v)), -1f, 1f)) * 180f / MathF.PI;
    }

    public static bool Opposite(Vector2 a, Vector2 target, Vector2 b) => Angle(a, target, b) >= MinAngle - 0.01f;

    /// <summary>
    /// Whether the attacker gets the flanking bonus: it attacks in melee with some reach, and a friend that threatens the
    /// target (with some reach of its own) stands on the other side. The attacker itself needn't threaten, only attack.
    /// </summary>
    public static bool Flanks(Vector2 attacker, float attackerReach, Vector2 target, IEnumerable<Flanker> friends) =>
        attackerReach > 0 && friends.Any(f => f.Threatens && f.Reach > 0 && Opposite(attacker, target, f.Position));
}
