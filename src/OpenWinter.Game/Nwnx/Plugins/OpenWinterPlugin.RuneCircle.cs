using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Rune circles (request 534, <see cref="ForkRuneCircle"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// RuneCircleCreate (push the maker, the place, the label of fork_runecircle, the radius in feet or 0 for the table's; pops the circle's placeable,
    /// invalid when there is no such circle or place, or the maker is not of the kind the circle needs).
    /// </summary>
    [NwnxFunc("OpenWinter", "RuneCircleCreate")]
    static void RuneCircleCreate(NwnxCall n)
    {
        int feet = n.PopInt();
        string label = n.PopString();
        var at = n.PopLocation();
        var maker = n.PopObject<Creature>();
        n.PushObject(ForkRuneCircle.Create(n.World, at, label, maker, feet)?.Id ?? GameObject.InvalidId);
    }

    /// <summary>RuneCircleLabel (push an object; pops the label of the circle it is, "" when it is not a standing rune circle).</summary>
    [NwnxFunc("OpenWinter", "RuneCircleLabel")]
    static void RuneCircleLabel(NwnxCall n) =>
        n.Push(n.PopObject<Placeable>() is { IsDestroyed: false, Tag: ForkRuneCircle.Tag } p && p.Locals.Strings.TryGetValue(ForkRuneCircle.LabelLocal, out string? l) ? l : "");

    /// <summary>CanSeeExactHitPoints (push the viewer, then the creature; pops 1 when the viewer knows its exact hit points by Combat Awareness, request 573).</summary>
    [NwnxFunc("OpenWinter", "CanSeeExactHitPoints")]
    static void CanSeeExactHitPoints(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var viewer = n.PopObject<Creature>();
        n.Push(viewer != null && target != null && Combat.ForkCombatFocus.SeesExactHitPoints(n.World, viewer, target) ? 1 : 0);
    }

    /// <summary>RuneCircleCount (push a creature; pops how many rune circles it stands in and gets the effect of).</summary>
    [NwnxFunc("OpenWinter", "RuneCircleCount")]
    static void RuneCircleCount(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkRuneCircle.Inside(n.World, c).Count : 0);
}
