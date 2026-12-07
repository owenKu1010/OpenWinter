using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Moving and resizing an area of effect that is already there (request 565 item 9, XPH Control Flames).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// AreaOfEffectMove (push the area of effect, the place; pops 1 moved, -1 not an area of effect, -2 the place is in another area).
    /// Membership follows at the next step (those in it leave or enter as if it had moved), the clients are told.
    /// </summary>
    [NwnxFunc("OpenWinter", "AreaOfEffectMove")]
    static void AreaOfEffectMove(NwnxCall n)
    {
        var to = n.PopLocation();
        if (n.PopObject() is not AreaOfEffect aoe || aoe.IsDestroyed || aoe.Area == null) { n.Push(-1); return; }
        if (aoe.Area.Id != to.Area) { n.Push(-2); return; }
        aoe.Position = to.Position;
        n.World.MarkChanged(aoe);
        ForkHiddenAreas.Notify(n.World, "aoe-moved", aoe, aoe.Area, new { id = aoe.Id, pos = new[] { aoe.Position.X, aoe.Position.Y, aoe.Position.Z }, facing = aoe.FacingDegrees });
        n.Push(1);
    }

    /// <summary>
    /// AreaOfEffectResize (push the area of effect, the radius in metres for a circle, the length, the width: 0 or less keeps what it was; pops 1 done, -1 not an
    /// area of effect). A circle uses the radius, a rectangle the length and width. Who is inside is worked out again at the next step; the look of a
    /// persistent visual effect is the script's to remake.
    /// </summary>
    [NwnxFunc("OpenWinter", "AreaOfEffectResize")]
    static void AreaOfEffectResize(NwnxCall n)
    {
        float width = n.PopFloat(), length = n.PopFloat(), radius = n.PopFloat();
        if (n.PopObject() is not AreaOfEffect aoe || aoe.IsDestroyed) { n.Push(-1); return; }
        if (radius > 0) aoe.Radius = radius;
        if (length > 0) aoe.Length = length;
        if (width > 0) aoe.Width = width;
        aoe.LastPosition = null;                      // as if it had just appeared: every object is tested again
        n.World.MarkChanged(aoe);
        n.Push(1);
    }
}
