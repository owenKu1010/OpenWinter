using System.Numerics;
using OpenWinter.Game.Areas;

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

    // Read back from the locals now and then: a loaded save, or a script that wrote them itself.
    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        foreach (var area in _world.Areas) Apply(area);
    }
}
