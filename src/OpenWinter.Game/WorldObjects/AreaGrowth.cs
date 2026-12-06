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
/// (<c>OW_GROW_EDGE</c> is then 1): by default the demiplane is as big as its area.
/// <para>An area with the integer <c>OW_GROW_NEXT</c> set (the Genesis script sets it) grows past its sides instead: when the circle reaches
/// a side, an area like it (same tileset and size, the area's own sky and weather, painted with the string <c>OW_GROW_TERRAIN</c>, the
/// tileset's default terrain if there is none) is made next to it, tagged <c>&lt;tag&gt;_g&lt;x&gt;_&lt;y&gt;</c> for its place in a
/// grid around the first area, and joined to its neighbours by <see cref="AreaLinks"/>; the circle goes on across the join, so a creature
/// walks out of one area into the next and the demiplane is as round as its radius. Up to 3 x 3 areas, then the circle stops at the
/// outer sides of them (<c>OW_GROW_EDGE</c> is 1). The made areas keep <c>OW_GROW_OF</c> (the first area's tag).</para>
/// </summary>
public sealed class AreaGrowth : IWorldSystem
{
    public const string LocalR0 = "OW_GROW_R0", LocalHours = "OW_GROW_H0", LocalRate = "OW_GROW_RATE", LocalCap = "OW_GROW_CAP",
        LocalSlow = "OW_GROW_SLOW", LocalEdge = "OW_GROW_EDGE", LocalNext = "OW_GROW_NEXT", LocalTerrain = "OW_GROW_TERRAIN", LocalOf = "OW_GROW_OF";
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
            foreach (var other in w.Areas.Where(o => o.Locals.Strings.GetValueOrDefault(LocalOf) == Key(area))) AreaBounds.Set(other, centre, 0);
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
        float r = Radius(w, area);
        if (area.Locals.Ints.GetValueOrDefault(LocalNext) != 0 && Key(area).Length > 0 && area.Width > 0 && area.Height > 0 && ApplyGrid(w, area, c, r)) return;
        float room = Room(area, c);
        bool edge = room > 0 && r >= room;
        if (edge) r = room;
        int was = area.Locals.Ints.GetValueOrDefault(LocalEdge);
        area.Locals.Ints[LocalEdge] = edge ? 1 : 0;
        if (was != (edge ? 1 : 0)) area.Locals.Touch(LocalEdge);
        if (AreaBounds.Of(area) is { } n && Math.Abs(n.Radius - r) < 0.05f && Math.Abs(n.X - c.X) < 0.01f && Math.Abs(n.Y - c.Y) < 0.01f) return;
        AreaBounds.Set(area, c, r);
    }

    static string Key(Area a) => a.Tag.Length > 0 ? a.Tag : a.ResRef;

    /// <summary>The tag of the area at a place in the grid around the first area ("tag_g1_-1"), the first area itself at 0, 0.</summary>
    public static string CellTag(Area first, int gx, int gy) => gx == 0 && gy == 0 ? Key(first) : $"{Key(first)}_g{gx}_{gy}";

    /// <summary>How far the point is from the rectangle (0 inside).</summary>
    static float RectDistance(Vector2 p, float x0, float y0, float x1, float y1)
    {
        float dx = Math.Max(Math.Max(x0 - p.X, 0), p.X - x1), dy = Math.Max(Math.Max(y0 - p.Y, 0), p.Y - y1);
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// The growth of an area that goes on into areas next to it (OW_GROW_NEXT). False when the areas it needs can't be made (the
    /// circle then stays inside the first area as it always did).
    /// </summary>
    static bool ApplyGrid(World w, Area first, Vector2 c, float r)
    {
        float aw = first.Width * Area.TileSize, ah = first.Height * Area.TileSize;
        // Up to one area each way; the circle stops where that block does.
        float room = Math.Min(Math.Min(c.X + aw, 2 * aw - c.X), Math.Min(c.Y + ah, 2 * ah - c.Y));
        bool edge = r >= room;
        if (edge) r = room;
        var cells = new List<(int X, int Y, Area Area)> { (0, 0, first) };
        for (int gx = -1; gx <= 1; gx++)
            for (int gy = -1; gy <= 1; gy++)
            {
                if (gx == 0 && gy == 0 || RectDistance(c, gx * aw, gy * ah, (gx + 1) * aw, (gy + 1) * ah) >= r) continue;
                var cell = w.FindArea(CellTag(first, gx, gy)) ?? Make(w, first, gx, gy);
                if (cell == null) return false;
                cells.Add((gx, gy, cell));
            }
        foreach (var (gx, gy, cell) in cells)
        {
            if (cell != first && cell.Locals.Strings.GetValueOrDefault(LocalOf) != Key(first)) { cell.Locals.Strings[LocalOf] = Key(first); cell.Locals.Touch(LocalOf); }
            var at = new Vector2(c.X - gx * aw, c.Y - gy * ah);
            if (!(AreaBounds.Of(cell) is { } n && Math.Abs(n.Radius - r) < 0.05f && Math.Abs(n.X - at.X) < 0.01f && Math.Abs(n.Y - at.Y) < 0.01f)) AreaBounds.Set(cell, at, r);
            foreach (var (dx, dy, side, other) in new[] { (1, 0, AreaLinks.East, AreaLinks.West), (0, 1, AreaLinks.North, AreaLinks.South) })
                if (cells.FirstOrDefault(k => k.X == gx + dx && k.Y == gy + dy) is { Area: { } next }
                    && !AreaLinks.Of(cell).Any(l => l.Side == side && l.Area == Key(next)))
                    AreaLinks.Link(cell, side, next, other, 0);
        }
        int was = first.Locals.Ints.GetValueOrDefault(LocalEdge);
        first.Locals.Ints[LocalEdge] = edge ? 1 : 0;
        if (was != (edge ? 1 : 0)) first.Locals.Touch(LocalEdge);
        return true;
    }

    /// <summary>An area like the first one for a place in its grid (null when it can't be made).</summary>
    static Area? Make(World w, Area first, int gx, int gy)
    {
        string terrain = first.Locals.Strings.GetValueOrDefault(LocalTerrain) ?? "";
        var area = AreaInstancing.CreateTerrain(w, first.Tileset, first.Width, first.Height, terrain, CellTag(first, gx, gy), first.Name.ToString() ?? "");
        if (area == null) return null;
        area.Name = first.Name.Clone();
        area.MusicDay = first.MusicDay; area.MusicNight = first.MusicNight; area.MusicBattle = first.MusicBattle; area.MusicDelay = first.MusicDelay;
        area.AmbientDay = first.AmbientDay; area.AmbientNight = first.AmbientNight;
        area.AmbientDayVolume = first.AmbientDayVolume; area.AmbientNightVolume = first.AmbientNightVolume;
        area.Environment = first.Environment?.Clone();
        // The first area's own sky, fog, light and weather (what the .are file holds besides the tiles).
        string[] own = { "Tag", "Name", "Tileset", "Width", "Height", "Tile_List", "ResRef", "ID", "OnEnter", "OnExit", "OnHeartbeat", "OnUserDefined" };
        foreach (var f in first.Are.DeepClone().Fields.Where(f => !own.Contains(f.Label)))
        {
            area.Are.Remove(f.Label);
            area.Are.Fields.Add(f);
        }
        foreach (var (k, v) in first.Locals.Ints)
            if (k.StartsWith("OW_", StringComparison.Ordinal) && !All.Contains(k) && k is not (AreaBounds.LocalX or AreaBounds.LocalY or AreaBounds.LocalRadius or AreaBounds.LocalEdge) && k != LocalNext) area.Locals.Ints[k] = v;
        foreach (var (k, v) in first.Locals.Strings)
            if (k.StartsWith("OW_", StringComparison.Ordinal) && k is not (AreaLinks.LinksLocal or LocalTerrain or LocalOf)) area.Locals.Strings[k] = v;
        return area;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        foreach (var area in _world.Areas) Apply(_world, area, null);
    }
}
