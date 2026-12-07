using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// The way to a place (a fork addition, request 92: PHB p.225 find the path, Complete Adventurer p.43 dungeon
/// delver): the next place to make for (the target, or the door or trigger leading towards it through the fewest
/// areas, as <see cref="AreaRoutes"/> plans moves), the direction to walk now (the first bend of the walkable path
/// there, as the creature itself moves: swimming, flying, climbing, burrowing), and the traps on that stretch.
/// Both rule sets.
/// </summary>
public static class ForkFindPath
{
    /// <summary>
    /// Where <paramref name="c"/> should make for next on its way to <paramref name="target"/>: the target itself in
    /// its area, else the first door or trigger of the route (<paramref name="via"/>). Null when no route leads there.
    /// <paramref name="transitions"/>: how many transitions the route takes.
    /// </summary>
    public static Location? Next(World w, Creature c, Location target, out GameObject? via, out int transitions)
    {
        via = null; transitions = -1;
        if (c.Area is not { } area || w.Get(target.Area) is not Area to) return null;
        if (AreaRoutes.Plan(w, area, c.Position, to) is not { } route) return null;
        transitions = route.Count;
        if (route.Count == 0) return target;
        via = route[0];
        return new Location(area.Id, via is Door door ? InterAreaMoveAction.DoorStand(w, c, door) : via.Position, c.FacingDegrees);
    }

    /// <summary>The walkable path from <paramref name="c"/> to where it should make for next, or null.</summary>
    public static List<Vector3>? Leg(World w, Creature c, Location target)
    {
        if (Next(w, c, target, out _, out _) is not { } next || c.Area is not { } area) return null;
        var finder = area.PathfinderFor(passClosedDoors: true, swim: Rules.ForkWaterWalk.Crosses(w, c), fly: Rules.CreatureRules.IsFlying(c),
            climb: Rules.CreatureRules.Climbs(w, c), burrow: Rules.CreatureRules.IsBurrowing(c),
            ethereal: Rules.ForkPlaneLayer.CrossesWalls(w, c) && Rules.ForkPlaneLayer.EtherealGround(w, area) != null);
        var path = finder.FindPath(c.Position, next.Position);
        if (path == null) return null;
        if (path.Count == 0 || Vector3.DistanceSquared(path[0], c.Position) > 1e-4f) path.Insert(0, c.Position);
        return path;
    }

    public const int NoWay = -1, Walk = 0, Open = 1, Unlock = 2, Climb = 3;

    /// <summary>
    /// 接口 546: what the next step of the way takes (PHB p.225 find the path, CAd p.43): <see cref="Walk"/> to go on foot, <see cref="Open"/> when a
    /// closed door is next (<paramref name="at"/>), <see cref="Unlock"/> when it is locked, <see cref="Climb"/> when the stretch
    /// to the next place has a climb in it (steep ground a walker can't take: <paramref name="at"/> is the place it is made for), <see cref="NoWay"/> when there is none.
    /// </summary>
    public static int Action(World w, Creature c, Location target, out GameObject? at)
    {
        at = null;
        if (Next(w, c, target, out var via, out _) is not { } next || c.Area is not { } area) return NoWay;
        if (via is Door door)
        {
            at = door;
            return door.Locked ? Unlock : !door.IsOpen ? Open : Walk;
        }
        at = via;
        if (Leg(w, c, target) is null) return NoWay;
        var plain = area.PathfinderFor(passClosedDoors: true, swim: Rules.ForkWaterWalk.Crosses(w, c), fly: Rules.CreatureRules.IsFlying(c));
        return plain.FindPath(c.Position, next.Position) == null ? Climb : Walk;
    }

    /// <summary>The facing (degrees, 0 east, counterclockwise) to walk now, or null when there is no way.</summary>
    public static float? Direction(World w, Creature c, Location target)
    {
        if (Leg(w, c, target) is not { } path) return null;
        foreach (var p in path.Skip(1))
        {
            var d = p - c.Position;
            if (d.X * d.X + d.Y * d.Y < 0.01f) continue;
            float deg = MathF.Atan2(d.Y, d.X) * 180 / MathF.PI;
            return deg < 0 ? deg + 360 : deg;
        }
        return null;
    }

    /// <summary>
    /// Armed traps on the stretch to where <paramref name="c"/> should make for next, nearest first: trap triggers the
    /// path crosses, and trapped doors and placeables within <paramref name="reach"/> metres of it (the route's door
    /// among them). Found or not, all are told.
    /// </summary>
    public static List<GameObject> Traps(World w, Creature c, Location target, float reach = 1.5f)
    {
        var found = new List<(GameObject O, float Along)>();
        if (Leg(w, c, target) is not { } path || c.Area is not { } area) return [];
        var samples = new List<(Vector3 P, float Along)>();
        float along = 0;
        for (int i = 1; i < path.Count; i++)
        {
            float len = Vector3.Distance(path[i - 1], path[i]);
            int n = Math.Max(1, (int)MathF.Ceiling(len / 0.5f));
            for (int k = 0; k <= n; k++) samples.Add((Vector3.Lerp(path[i - 1], path[i], (float)k / n), along + len * k / n));
            along += len;
        }
        if (samples.Count == 0) samples.Add((c.Position, 0));
        foreach (var o in area.Objects)
        {
            if (o.IsDestroyed || o is not ITrappable trap || !trap.IsTrapped || !trap.Trap.Active) continue;
            float? at = null;
            if (o is Trigger t)
            {
                foreach (var (p, a) in samples) if (t.Contains(p)) { at = a; break; }
            }
            else
                foreach (var (p, a) in samples)
                    if (Vector2.DistanceSquared(new(p.X, p.Y), new(o.Position.X, o.Position.Y)) <= reach * reach) { at = a; break; }
            if (at is { } x) found.Add((o, x));
        }
        return found.OrderBy(f => f.Along).Select(f => f.O).ToList();
    }
}
