using System.Numerics;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Cover between an attacker and a target (SRD "Cover"). Plain geometry, not used by the combat rules yet. Lines go between
/// the corners of the two creatures' spaces, squares turned to face each other since there is no grid.
/// </summary>
public static class ForkCover
{
    public enum Degree { None, Soft, Cover, Total }

    public const float Foot = 0.3048f;
    /// <summary>A low obstacle covers creatures within 30 feet of it.</summary>
    public const float LowObstacleRange = 30 * Foot;

    /// <summary>A creature, or where it stands: the centre and the side of its space.</summary>
    public readonly record struct Space(Vector2 Centre, float Side);

    /// <summary>A stretch of wall or the side of a placeable; <paramref name="Low"/> when no higher than half the creature behind it.</summary>
    public readonly record struct Wall(Vector2 From, Vector2 To, bool Low = false);

    public static int ArmorBonus(Degree d) => d is Degree.Soft or Degree.Cover ? 4 : 0;
    /// <summary>+2 on Reflex saves against what comes from the other side; soft cover gives none.</summary>
    public static int ReflexBonus(Degree d) => d == Degree.Cover ? 2 : 0;
    /// <summary>No attack of opportunity against an opponent with cover; the book makes no exception for soft cover.</summary>
    public static bool StopsOpportunity(Degree d) => d != Degree.None;

    /// <summary>The corners of a space whose sides face <paramref name="towards"/>.</summary>
    public static Vector2[] Corners(Space s, Vector2 towards)
    {
        var forward = towards - s.Centre;
        forward = forward.LengthSquared() < 1e-6f ? Vector2.UnitX : Vector2.Normalize(forward);
        var side = new Vector2(-forward.Y, forward.X);
        float h = s.Side / 2;
        return [s.Centre + (forward + side) * h, s.Centre + (forward - side) * h, s.Centre + (-forward + side) * h, s.Centre + (-forward - side) * h];
    }

    /// <summary>
    /// A ranged attack, or melee against a target that isn't adjacent: from the attacker's best corner, the target has
    /// cover if any line to one of its corners is blocked. Creatures in the way give soft cover. Walls that leave no
    /// line at all between the two spaces are total cover, low ones never. A low wall counts only with the target within
    /// 30 feet of it and no farther from it than the attacker.
    /// </summary>
    public static Degree Ranged(Space attacker, Space target, IReadOnlyCollection<Wall> walls, IReadOnlyCollection<Space> creatures)
    {
        var from = Corners(attacker, target.Centre);
        var to = Corners(target, attacker.Centre);
        var counted = walls.Where(w => !w.Low || LowCovers(w, attacker.Centre, target.Centre)).ToList();
        // Line of effect: from anywhere in one space to anywhere in the other, so the centres count too.
        var fromAll = from.Append(attacker.Centre);
        var toAll = to.Append(target.Centre).ToList();
        if (fromAll.All(a => toAll.All(b => counted.Any(w => !w.Low && Crosses(a, b, w))))) return Degree.Total;
        var best = Degree.Cover;
        foreach (var a in from)
        {
            var here = Degree.None;
            foreach (var b in to)
            {
                if (counted.Any(w => Crosses(a, b, w))) { here = Degree.Cover; break; }
                if (creatures.Any(c => Crosses(a, b, c))) here = Degree.Soft;
            }
            if (here < best) best = here;
        }
        return best;
    }

    /// <summary>Melee against an adjacent target: cover if any line between the two spaces goes through a wall, low ones included; creatures give none.</summary>
    public static Degree Melee(Space attacker, Space target, IReadOnlyCollection<Wall> walls)
    {
        var from = Corners(attacker, target.Centre);
        var to = Corners(target, attacker.Centre);
        if (from.Append(attacker.Centre).All(a => to.Append(target.Centre).All(b => walls.Any(w => !w.Low && Crosses(a, b, w))))) return Degree.Total;
        return from.Any(a => to.Any(b => walls.Any(w => Crosses(a, b, w)))) ? Degree.Cover : Degree.None;
    }

    static bool LowCovers(Wall w, Vector2 attacker, Vector2 target)
    {
        float theirs = DistanceTo(target, w), mine = DistanceTo(attacker, w);
        return theirs <= LowObstacleRange && mine >= theirs;
    }

    public static float DistanceTo(Vector2 p, Wall w)
    {
        var d = w.To - w.From;
        float length = d.LengthSquared();
        float t = length < 1e-9f ? 0 : Math.Clamp(Vector2.Dot(p - w.From, d) / length, 0f, 1f);
        return Vector2.Distance(p, w.From + d * t);
    }

    /// <summary>Whether the line goes through the wall: touching its end counts, running along it doesn't.</summary>
    static bool Crosses(Vector2 a, Vector2 b, Wall w)
    {
        static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
        var r = b - a;
        var s = w.To - w.From;
        float denominator = Cross(r, s);
        if (MathF.Abs(denominator) < 1e-9f) return false;
        float t = Cross(w.From - a, s) / denominator, u = Cross(w.From - a, r) / denominator;
        return t is > 1e-4f and < 1 - 1e-4f && u is >= 0 and <= 1;
    }

    /// <summary>Whether the line passes through a creature's space, taken as a circle inside it (a line along the edge misses).</summary>
    static bool Crosses(Vector2 a, Vector2 b, Space c) => DistanceTo(c.Centre, new Wall(a, b)) < c.Side / 2 - 1e-3f;
}
