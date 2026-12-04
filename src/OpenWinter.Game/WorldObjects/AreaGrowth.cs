using System.Numerics;
using OpenWinter.Game.Areas;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// A walkable edge that grows with the game calendar (a fork addition, request 167: Genesis, whose demiplane gains a
/// foot of radius a day up to 180 feet, then a foot a week, and is cast again for another 180 feet). The schedule is
/// kept in the area's locals so it is saved with the area, and <see cref="AreaBounds"/> is set from it: no script has to
/// tick. The radius is the one last fixed (<c>OW_GROW_R0</c>) plus the hours since (<c>OW_GROW_H0</c>, the calendar's
/// <see cref="GameClock.TotalHours"/>) at <c>OW_GROW_RATE</c> metres a day, until <c>OW_GROW_CAP</c>, and after that at
/// <c>OW_GROW_SLOW</c> metres a day. It also stops where the circle reaches the nearest side of the area
/// (<c>OW_GROW_EDGE</c> is then 1): the edge never asks for a second area, the demiplane is as big as its area.
/// </summary>
public sealed class AreaGrowth : IWorldSystem
{
    public const string LocalR0 = "OW_GROW_R0", LocalHours = "OW_GROW_H0", LocalRate = "OW_GROW_RATE", LocalCap = "OW_GROW_CAP",
        LocalSlow = "OW_GROW_SLOW", LocalEdge = "OW_GROW_EDGE";
    const float Interval = 5f;
    readonly World _world;
    float _wait = Interval;

    public AreaGrowth(World world) { _world = world; }

    static readonly string[] All = { LocalR0, LocalHours, LocalRate, LocalCap, LocalSlow, LocalEdge };

    /// <summary>
    /// Starts (or restarts) the growth now: a circle at the centre of the given radius, growing <paramref name="perDay"/>
    /// metres a day to <paramref name="cap"/>, then <paramref name="slowPerDay"/>. A start radius of 0 or less takes
    /// the growth and the edge away. The edge is put on the area at once.
    /// </summary>
    public static void Start(World w, Area area, Vector2 centre, float start, float perDay, float cap, float slowPerDay)
    {
        if (start <= 0)
        {
            foreach (var name in All) { area.Locals.Floats.Remove(name); area.Locals.Ints.Remove(name); area.Locals.Touch(name); }
            AreaBounds.Set(area, centre, 0);
            return;
        }
        area.Locals.Floats[LocalRate] = Math.Max(0, perDay);
        area.Locals.Floats[LocalCap] = Math.Max(start, cap);
        area.Locals.Floats[LocalSlow] = Math.Max(0, slowPerDay);
        Rebase(w, area, start);
        foreach (var name in All) area.Locals.Touch(name);
        Apply(w, area, centre);
    }

    /// <summary>Raises the cap by metres (casting Genesis again): what has grown so far is kept and growth goes on. False when no growth is set.</summary>
    public static bool Extend(World w, Area area, float metres)
    {
        if (!Has(area)) return false;
        float now = Radius(w, area);
        area.Locals.Floats[LocalCap] = Math.Max(now, area.Locals.Floats[LocalCap]) + Math.Max(0, metres);
        Rebase(w, area, now);
        foreach (var name in All) area.Locals.Touch(name);
        Apply(w, area, null);
        return true;
    }

    public static bool Has(Area area) => area.Locals.Floats.GetValueOrDefault(LocalR0) > 0;

    static void Rebase(World w, Area area, float radius)
    {
        area.Locals.Floats[LocalR0] = radius;
        area.Locals.Ints[LocalHours] = (int)Math.Min(int.MaxValue, w.Clock.TotalHours);
    }

    /// <summary>The radius the schedule gives now, before the area's own sides; 0 when no growth is set.</summary>
    public static float Radius(World w, Area area)
    {
        var f = area.Locals.Floats;
        float r0 = f.GetValueOrDefault(LocalR0);
        if (r0 <= 0) return 0;
        float days = Math.Max(0, w.Clock.TotalHours - area.Locals.Ints.GetValueOrDefault(LocalHours)) / 24f;
        return RadiusAfter(r0, f.GetValueOrDefault(LocalRate), f.GetValueOrDefault(LocalCap), f.GetValueOrDefault(LocalSlow), days);
    }

    /// <summary>The radius after some days: at the fast rate up to the cap, then at the slow one.</summary>
    public static float RadiusAfter(float start, float perDay, float cap, float slowPerDay, float days)
    {
        if (start >= cap) return start + slowPerDay * days;
        if (perDay <= 0) return start;
        float toCap = (cap - start) / perDay;
        return days <= toCap ? start + perDay * days : cap + slowPerDay * (days - toCap);
    }

    /// <summary>The nearest side of the area to the centre, in metres; 0 when the area has no size.</summary>
    public static float Room(Area area, Vector2 c)
    {
        float w = area.Width * Area.TileSize, h = area.Height * Area.TileSize;
        return w <= 0 || h <= 0 ? 0 : Math.Max(0, Math.Min(Math.Min(c.X, w - c.X), Math.Min(c.Y, h - c.Y)));
    }

    static void Apply(World w, Area area, Vector2? centre)
    {
        if (!Has(area)) return;
        var floats = area.Locals.Floats;
        var c = centre ?? new Vector2(floats.GetValueOrDefault(AreaBounds.LocalX), floats.GetValueOrDefault(AreaBounds.LocalY));
        float r = Radius(w, area), room = Room(area, c);
        bool edge = room > 0 && r >= room;
        if (edge) r = room;
        int was = area.Locals.Ints.GetValueOrDefault(LocalEdge);
        area.Locals.Ints[LocalEdge] = edge ? 1 : 0;
        if (was != (edge ? 1 : 0)) area.Locals.Touch(LocalEdge);
        if (AreaBounds.Of(area) is { } n && Math.Abs(n.Radius - r) < 0.05f && Math.Abs(n.X - c.X) < 0.01f && Math.Abs(n.Y - c.Y) < 0.01f) return;
        AreaBounds.Set(area, c, r);
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        foreach (var area in _world.Areas) Apply(_world, area, null);
    }
}
