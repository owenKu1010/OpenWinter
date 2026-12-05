using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// A round edge to where an area can be walked (a fork addition, request 167: a demiplane that grows). It is kept in the
/// area's float locals OW_BOUNDS_X, OW_BOUNDS_Y and OW_BOUNDS_R (metres; a radius of 0 or less is no edge), so it is saved
/// with the area, and the system puts it on the walkmesh: nothing stands, walks, flies or lands outside.
/// </summary>
public sealed class AreaBounds : IWorldSystem
{
    public const string LocalX = "OW_BOUNDS_X", LocalY = "OW_BOUNDS_Y", LocalRadius = "OW_BOUNDS_R";
    const float Interval = 0.5f;
    readonly World _world;
    float _wait = Interval;

    public AreaBounds(World world) { _world = world; }

    /// <summary>Sets or (radius 0 or less) removes the edge, at once.</summary>
    public static void Set(Area area, Vector2 centre, float radius)
    {
        var floats = area.Locals.Floats;
        if (radius > 0) { floats[LocalX] = centre.X; floats[LocalY] = centre.Y; floats[LocalRadius] = radius; }
        else foreach (var name in new[] { LocalX, LocalY, LocalRadius }) { floats.Remove(name); }
        foreach (var name in new[] { LocalX, LocalY, LocalRadius }) area.Locals.Touch(name);
        Apply(area);
    }

    /// <summary>The edge in force: centre and radius, or null.</summary>
    public static (float X, float Y, float Radius)? Of(Area area)
    {
        var floats = area.Locals.Floats;
        float r = floats.GetValueOrDefault(LocalRadius);
        return r > 0 ? (floats.GetValueOrDefault(LocalX), floats.GetValueOrDefault(LocalY), r) : null;
    }

    static void Apply(Area area)
    {
        var want = Of(area);
        if (area.Walkmesh.Limit == want) return;
        area.Walkmesh.Limit = want;
        area.ResetPathfinders();
    }

    /// <summary>Notice <c>area-bounds</c> (request 430 option): the edge in the format of one entry of the <c>zones</c> notice, or null when there is none. The area's string local OW_BOUNDS_EDGE (void or fog) reaches the client as the zone's OW_ZONE_EDGE.</summary>
    public const string Notice = "area-bounds", LocalEdge = "OW_BOUNDS_EDGE";
    const float Tolerance = 0.5f;

    public static object Data(Area area)
    {
        var strings = new Dictionary<string, string>();
        if (area.Locals.Strings.GetValueOrDefault(LocalEdge) is { Length: > 0 } edge) strings["OW_ZONE_EDGE"] = edge;
        return new
        {
            bounds = Of(area) is { } b ? new
            {
                id = 0, tag = "bounds", x = b.X, y = b.Y, radius = b.Radius, open = false, rate = 0f, cap = b.Radius,
                ints = new Dictionary<string, int>(), floats = new Dictionary<string, float>(), strings,
            } : null,
        };
    }

    /// <summary>On arrival: the edge, when the area has one.</summary>
    public static void SendTo(World w, Creature pc, Area area)
    {
        if (Of(area) != null) w.Output?.Notify(Notice, area, Data(area), pc);
    }

    readonly Dictionary<uint, (float X, float Y, float R)> _told = new();

    // Read back from the locals now and then: a loaded save, or a script that wrote them itself. The clients are told when the edge appears, goes or moves (grows) by half a metre.
    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        foreach (var area in _world.Areas)
        {
            Apply(area);
            var now = Of(area);
            bool had = _told.TryGetValue(area.Id, out var was);
            bool changed = now is { } b
                ? !had || MathF.Abs(b.Radius - was.R) >= Tolerance || MathF.Abs(b.X - was.X) >= Tolerance || MathF.Abs(b.Y - was.Y) >= Tolerance
                : had;
            if (!changed) continue;
            if (now is { } e) _told[area.Id] = (e.X, e.Y, e.Radius); else _told.Remove(area.Id);
            _world.Output?.Notify(Notice, area, Data(area));
        }
    }
}
