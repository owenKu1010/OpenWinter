using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// 接口 318: wind that tells only on ranged weapon attacks (DMG wind table: strong -2, severe -4, windstorm and worse
/// no normal ranged attacks). Both rule sets. It comes from an effect (<see cref="Effect.RangedWind"/>,
/// OW_EffectRangedWind) on the attacker or the target, or from the area's int local <see cref="AreaLocal"/>: a number
/// above 0 is the attack penalty, <see cref="Impossible"/> means the shot misses. Winds don't add up: the worst one
/// counts. Spell rays and other touch attacks aren't weapon attacks and are left alone. Effects are saved with their
/// holder, the local with its area.
/// 接口 327 (XPH Control Air): wind the shot only passes through. Any object in the area (an area of effect, a
/// placeable, a waypoint) with the int local <see cref="ZoneLocal"/> (written the same way) is a zone of wind: a
/// circle of the float local <see cref="ZoneRadiusLocal"/> meters around it, or, without that, an area of effect's own
/// shape. A shot whose straight line from attacker to target crosses it (seen from above) takes its wind, wherever the
/// two stand. Saved with the object.
/// </summary>
public static class ForkRangedWind
{
    public const string AreaLocal = "OW_RANGED_WIND";
    /// <summary>接口 327: the wind of a zone a shot passes through, and its radius in meters.</summary>
    public const string ZoneLocal = "OW_WIND_ZONE", ZoneRadiusLocal = "OW_WIND_ZONE_RADIUS";
    /// <summary>接口 524 (PHB wind wall): a zone that is a wall (its length in metres, along the object's facing), one that only normal missiles are stopped by, and the weapon that is no normal missile.</summary>
    public const string ZoneLengthLocal = "OW_WIND_ZONE_LENGTH", ZoneNormalLocal = "OW_WIND_ZONE_NORMAL", MassiveLocal = "OW_MASSIVE_MISSILE";
    const float Step = 0.25f;
    public const int Impossible = -1;

    static int Worse(int a, int b) => a == Impossible || b == Impossible ? Impossible : Math.Max(a, b);

    static int On(GameObject? o)
    {
        int worst = 0;
        if (o != null)
            foreach (var e in o.Effects)
                if (e.RangedWind != 0) worst = Worse(worst, e.RangedWind);
        return worst;
    }

    /// <summary>The wind on a shot: 0 none, a penalty, or <see cref="Impossible"/>.</summary>
    public static int Of(Creature attacker, GameObject? target, Item? weapon = null)
    {
        int area = attacker.Area?.Locals.Ints.GetValueOrDefault(AreaLocal) ?? 0;
        return Worse(Worse(Worse(area < 0 ? Impossible : area, On(attacker)), On(target)), Crossed(attacker, target, weapon));
    }

    /// <summary>接口 327: the worst wind of the zones the line of the shot crosses.</summary>
    public static int Crossed(Creature attacker, GameObject? target, Item? weapon = null)
    {
        bool massive = weapon != null && weapon.Locals.Ints.GetValueOrDefault(MassiveLocal) != 0;
        if (target == null || attacker.Area is not { } area || target.Area != area) return 0;
        var from = new System.Numerics.Vector2(attacker.Position.X, attacker.Position.Y);
        var to = new System.Numerics.Vector2(target.Position.X, target.Position.Y);
        int worst = 0;
        foreach (var o in area.Objects)
        {
            if (o.IsDestroyed || !o.Locals.Ints.TryGetValue(ZoneLocal, out int wind) || wind == 0) continue;
            if (massive && o.Locals.Ints.GetValueOrDefault(ZoneNormalLocal) != 0) continue;   // a boulder, a ballista bolt: no wind wall stops it
            wind = wind < 0 ? Impossible : wind;
            if (worst == Impossible || worst >= wind && wind != Impossible) continue;
            if (Crosses(o, from, to)) worst = Worse(worst, wind);
        }
        return worst;
    }

    /// <summary>Request 766: object int: not 0, the wind wall (it has a length) also stops Tiny or smaller flyers and gaseous creatures (PHB, wind wall).</summary>
    public const string ZoneBlocksLocal = "OW_WIND_ZONE_BLOCKS";

    /// <summary>The wind wall between two spots of an area, seen from above, that gases can't pass; null when there is none.</summary>
    public static GameObject? WallBetween(OpenWinter.Game.Areas.Area area, System.Numerics.Vector3 from, System.Numerics.Vector3 to)
    {
        var a = new System.Numerics.Vector2(from.X, from.Y);
        var b = new System.Numerics.Vector2(to.X, to.Y);
        foreach (var o in area.Objects)
            if (!o.IsDestroyed && o.Locals.Ints.GetValueOrDefault(ZoneBlocksLocal) != 0
                && o.Locals.Floats.GetValueOrDefault(ZoneLengthLocal) > 0 && Crosses(o, a, b)) return o;
        return null;
    }

    /// <summary>The wind wall that stops this step: for a flyer of Tiny size or smaller and one in gaseous form (OW_WIND_BLOWN) only.</summary>
    public static GameObject? BarsMove(Creature c, System.Numerics.Vector3 to)
    {
        if (c.Area is not { } area) return null;
        bool gas = c.Locals.Ints.GetValueOrDefault("OW_WIND_BLOWN") != 0;
        if (!gas && !(c.Size <= 1 && (Rules.CreatureRules.IsFlying(c) || Rules.ForkFlight.IsAloft(c)))) return null;
        return WallBetween(area, c.Position, to);
    }

    /// <summary>WindWallBetween (push the area, x1, y1, x2, y2; pops the wall object between the two spots, or invalid).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WindWallBetween")]
    static void BetweenCall(Nwnx.NwnxCall n)
    {
        float y2 = n.PopFloat(), x2 = n.PopFloat(), y1 = n.PopFloat(), x1 = n.PopFloat();
        var area = n.PopObject<OpenWinter.Game.Areas.Area>();
        n.PushObject((area == null ? null : WallBetween(area, new(x1, y1, 0), new(x2, y2, 0)))?.Id ?? GameObject.InvalidId);
    }

    static bool Crosses(GameObject zone, System.Numerics.Vector2 from, System.Numerics.Vector2 to)
    {
        var centre = new System.Numerics.Vector2(zone.Position.X, zone.Position.Y);
        if (zone.Locals.Floats.GetValueOrDefault(ZoneLengthLocal) is > 0 and var wallLength)
        {
            // A wall: a segment of that length through the object, along its facing, seen from above.
            float a = zone.FacingDegrees * MathF.PI / 180f;
            var half = new System.Numerics.Vector2(MathF.Cos(a), MathF.Sin(a)) * (wallLength / 2);
            return SegmentsCross(from, to, centre - half, centre + half);
        }
        if (zone.Locals.Floats.GetValueOrDefault(ZoneRadiusLocal) is > 0 and var radius)
        {
            var line = to - from;
            float t = line.LengthSquared() > 0 ? Math.Clamp(System.Numerics.Vector2.Dot(centre - from, line) / line.LengthSquared(), 0, 1) : 0;
            return System.Numerics.Vector2.Distance(from + t * line, centre) <= radius;
        }
        if (zone is not AreaOfEffect aoe) return false;
        float length = System.Numerics.Vector2.Distance(from, to);
        int steps = Math.Max(1, (int)MathF.Ceiling(length / Step));
        for (int i = 0; i <= steps; i++)
        {
            var p = System.Numerics.Vector2.Lerp(from, to, (float)i / steps);
            if (aoe.EdgeDistance(new System.Numerics.Vector3(p.X, p.Y, aoe.Position.Z)) <= 0) return true;
        }
        return false;
    }

    static bool SegmentsCross(System.Numerics.Vector2 p, System.Numerics.Vector2 q, System.Numerics.Vector2 r, System.Numerics.Vector2 s)
    {
        float Side(System.Numerics.Vector2 a, System.Numerics.Vector2 b, System.Numerics.Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        float d1 = Side(p, q, r), d2 = Side(p, q, s), d3 = Side(r, s, p), d4 = Side(r, s, q);
        return d1 * d2 <= 0 && d3 * d4 <= 0 && !(d1 == 0 && d2 == 0);
    }

    public static int Penalty(AttackContext a) => a.Ranged && Of(a.Attacker, a.Target, a.Weapon) is > 0 and var n ? n : 0;

    public static bool Blows(AttackContext a) => a.Ranged && Of(a.Attacker, a.Target, a.Weapon) == Impossible;

    /// <summary>A copy of <paramref name="e"/> that carries the wind (0: no longer).</summary>
    public static Effect Mark(Effect e, int wind)
    {
        var copy = e.Copy();
        copy.RangedWind = wind < 0 ? Impossible : wind;
        foreach (var leaf in copy.Linked) leaf.RangedWind = copy.RangedWind;   // a link is applied as its leaves
        return copy;
    }

    /// <summary>MarkRangedWind (push the effect, then the penalty, -1 impossible, 0 none; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "MarkRangedWind")]
    static void MarkCall(Nwnx.NwnxCall n)
    {
        int wind = n.PopInt();
        var e = n.PopEffect() ?? new Effect();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Mark(e, wind)));
        n.Push(1);
    }
}
