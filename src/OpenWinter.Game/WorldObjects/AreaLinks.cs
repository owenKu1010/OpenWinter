using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// Two areas joined edge to edge (request 167, item 4: a demiplane grown past what one area holds): a creature that walks up to the
/// linked edge of one area steps out of the matching edge of the other, at the same place along the edge (shifted by the link's
/// offset), and walks on. Sides: 0 north (y at its highest), 1 east (x), 2 south (y 0), 3 west (x 0). A link is kept in the locals of
/// both areas (<see cref="LinksLocal"/>: side,tag of the other area,its side,offset metres; each separated by ";"), so it is saved with
/// them. Both rule sets.
/// </summary>
public sealed class AreaLinks : IWorldSystem
{
    public const string LinksLocal = "OW_LINKS", CrossedLocal = "OW_LINK_AT";
    public const int North = 0, East = 1, South = 2, West = 3;
    const float Interval = 0.2f, Reach = 0.8f, Inset = 1.4f, Cooldown = 2f;
    readonly World _world;
    float _wait;

    public AreaLinks(World world) { _world = world; }

    public readonly record struct Edge(int Side, string Area, int OtherSide, float Offset);

    public static List<Edge> Of(Area area)
    {
        var list = new List<Edge>();
        foreach (var part in (area.Locals.Strings.GetValueOrDefault(LinksLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Split(',');
            if (p.Length == 4 && int.TryParse(p[0], out int side) && int.TryParse(p[2], out int other)
                && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float off))
                list.Add(new Edge(side, p[1], other, off));
        }
        return list;
    }

    static void Write(Area area, List<Edge> links)
    {
        if (links.Count == 0) area.Locals.Strings.Remove(LinksLocal);
        else area.Locals.Strings[LinksLocal] = string.Join(';', links.Select(l =>
            string.Join(',', l.Side.ToString(CultureInfo.InvariantCulture), l.Area, l.OtherSide.ToString(CultureInfo.InvariantCulture), l.Offset.ToString("R", CultureInfo.InvariantCulture))));
        area.Locals.Touch(LinksLocal);
    }

    static string Key(Area a) => a.Tag.Length > 0 ? a.Tag : a.ResRef;

    /// <summary>
    /// Joins side <paramref name="sideA"/> of <paramref name="a"/> to side <paramref name="sideB"/> of <paramref name="b"/>; a place at
    /// x (or y) along A's edge is at x + <paramref name="offset"/> along B's. Replaces an earlier link of either side. False for a
    /// side outside 0–3, the same area twice, or areas without a tag or resref to name them by.
    /// </summary>
    public static bool Link(Area a, int sideA, Area b, int sideB, float offset)
    {
        if (sideA is < 0 or > 3 || sideB is < 0 or > 3 || a == b || Key(a).Length == 0 || Key(b).Length == 0) return false;
        Unlink(a, sideA);
        Unlink(b, sideB);
        var la = Of(a); la.Add(new Edge(sideA, Key(b), sideB, offset)); Write(a, la);
        var lb = Of(b); lb.Add(new Edge(sideB, Key(a), sideA, -offset)); Write(b, lb);
        return true;
    }

    /// <summary>Takes away the link on a side (and the other end of it). True when there was one.</summary>
    public static bool Unlink(Area a, int side, World? w = null)
    {
        var list = Of(a);
        int i = list.FindIndex(l => l.Side == side);
        if (i < 0) return false;
        var gone = list[i];
        list.RemoveAt(i);
        Write(a, list);
        if (w?.FindArea(gone.Area) is { } other)
        {
            var lo = Of(other);
            lo.RemoveAll(l => l.Side == gone.OtherSide && l.Area == Key(a));
            Write(other, lo);
        }
        return true;
    }

    /// <summary>The place a creature steps out at when it crosses side <paramref name="link"/> of <paramref name="from"/> at this position, or null.</summary>
    public static Vector3? Destination(World w, Area from, Edge link, Vector3 pos, out Area? to)
    {
        to = w.FindArea(link.Area);
        if (to == null) return null;
        float along = link.Side is North or South ? pos.X : pos.Y;
        along += link.Offset;
        float wide = to.Width * Area.TileSize, high = to.Height * Area.TileSize;
        along = Math.Clamp(along, Inset, Math.Max(Inset, (link.OtherSide is North or South ? wide : high) - Inset));
        return link.OtherSide switch
        {
            North => new Vector3(along, high - Inset, pos.Z),
            South => new Vector3(along, Inset, pos.Z),
            East => new Vector3(wide - Inset, along, pos.Z),
            _ => new Vector3(Inset, along, pos.Z),
        };
    }

    static float Facing(int side) => side switch { North => 90f, East => 0f, South => 270f, _ => 180f };

    public void Step(float dt)
    {
        if ((_wait -= dt) > 0) return;
        _wait = Interval;
        foreach (var area in _world.Areas.ToList())
        {
            if (!area.Locals.Strings.ContainsKey(LinksLocal)) continue;
            var links = Of(area);
            float wide = area.Width * Area.TileSize, high = area.Height * Area.TileSize;
            foreach (var o in area.Objects.OfType<Creature>().ToList())
            {
                if (o.IsDead || o.MoveDirection == Vector3.Zero || _world.Time - o.Locals.Floats.GetValueOrDefault(CrossedLocal, -99f) < Cooldown) continue;
                foreach (var link in links)
                {
                    bool at = link.Side switch
                    {
                        North => o.Position.Y >= high - Reach && o.MoveDirection.Y > 0,
                        South => o.Position.Y <= Reach && o.MoveDirection.Y < 0,
                        East => o.Position.X >= wide - Reach && o.MoveDirection.X > 0,
                        _ => o.Position.X <= Reach && o.MoveDirection.X < 0,
                    };
                    if (!at || Destination(_world, area, link, o.Position, out var to) is not { } spot || to == null) continue;
                    o.Locals.Floats[CrossedLocal] = (float)_world.Time;
                    _world.Jump(o, new Location(to.Id, spot, Facing(link.OtherSide) + 180f), teleport: false);
                    break;
                }
            }
        }
    }
}
