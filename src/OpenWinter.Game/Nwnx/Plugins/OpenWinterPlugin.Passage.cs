using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Passages through walls (passwall, phase door) and the way to a place (find the path), for scripts (request 92).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// Passage (push the start location (its facing is the way in), depth, width (metres), seconds (0 until closed),
    /// the one creature who may use it (invalid: everyone); pops its number, 0 bad sizes, -1 not a location in an area).
    /// </summary>
    [NwnxFunc("OpenWinter", "Passage")]
    static void Passage(NwnxCall n)
    {
        uint only = n.PopObjectId(); float seconds = n.PopFloat(); float width = n.PopFloat(); float depth = n.PopFloat();
        var at = n.PopLocation();
        if (n.World.Get(at.Area) is not Area area) { n.Push(-1); return; }
        var who = n.World.Get(only) is Creature ? new[] { only } : null;
        n.Push(n.World.System<ForkPassage>().Open(area, at.Position, at.FacingDegrees, depth, width, seconds, who));
    }

    /// <summary>PassageAllow (push the passage, a creature; pops 1, 2 no such passage, -1 not a creature).</summary>
    [NwnxFunc("OpenWinter", "PassageAllow")]
    static void PassageAllow(NwnxCall n)
    {
        var c = n.PopObject<Creature>(); int id = n.PopInt();
        n.Push(c == null ? -1 : n.World.System<ForkPassage>().Allow(id, c.Id) ? 1 : 2);
    }

    /// <summary>PassageClose (push the passage; pops 1 closed, 2 no such passage).</summary>
    [NwnxFunc("OpenWinter", "PassageClose")]
    static void PassageClose(NwnxCall n) => n.Push(n.World.System<ForkPassage>().Close(n.PopInt()) ? 1 : 2);

    /// <summary>PassageAt (push a location; pops the passage it is in, or 0).</summary>
    [NwnxFunc("OpenWinter", "PassageAt")]
    static void PassageAt(NwnxCall n)
    {
        var at = n.PopLocation();
        n.Push(n.World.Get(at.Area) is Area area ? n.World.System<ForkPassage>().At(area, at.Position) : 0);
    }

    /// <summary>PathNext (push the creature, the target; pops the location to make for next, invalid when no way leads there).</summary>
    [NwnxFunc("OpenWinter", "PathNext")]
    static void PathNext(NwnxCall n)
    {
        var target = n.PopLocation();
        var next = n.PopObject<Creature>() is { } c ? ForkFindPath.Next(n.World, c, target, out _, out _) : null;
        n.Push(new NwnxValue(NwnxType.Location, next ?? Location.Invalid));
    }

    /// <summary>PathTransitions (push the creature, the target; pops how many doors or triggers lie between, -1 no way).</summary>
    [NwnxFunc("OpenWinter", "PathTransitions")]
    static void PathTransitions(NwnxCall n)
    {
        var target = n.PopLocation();
        int count = -1;
        if (n.PopObject<Creature>() is { } c) ForkFindPath.Next(n.World, c, target, out _, out count);
        n.Push(count);
    }

    /// <summary>接口 546: PathAction (push the creature, the target; pops what the next step takes: 0 walk, 1 open a door, 2 unlock one, 3 climb, -1 no way).</summary>
    [NwnxFunc("OpenWinter", "PathAction")]
    static void PathAction(NwnxCall n)
    {
        var target = n.PopLocation();
        n.Push(n.PopObject<Creature>() is { } c ? ForkFindPath.Action(n.World, c, target, out _) : ForkFindPath.NoWay);
    }

    /// <summary>接口 546: PathActionObject (push the creature, the target; pops the door the action is on, or the trigger the way leads through, invalid when there is none).</summary>
    [NwnxFunc("OpenWinter", "PathActionObject")]
    static void PathActionObject(NwnxCall n)
    {
        var target = n.PopLocation();
        GameObject? at = null;
        if (n.PopObject<Creature>() is { } c) ForkFindPath.Action(n.World, c, target, out at);
        n.PushObject(at?.Id ?? GameObject.InvalidId);
    }

    /// <summary>接口 546: DestinationPanel (push the player, the script; pops 1, or 2 when it is not a player's creature or no script is named). Opens the list of places to set out for on the player's client; the pick, or the cancel, runs the script on the player.</summary>
    [NwnxFunc("OpenWinter", "DestinationPanel")]
    static void DestinationPanel(NwnxCall n)
    {
        string script = n.PopString();
        n.Push(n.PopObject<Creature>() is { } pc && OpenWinter.Game.Players.ForkDestinations.Open(n.World, pc, script) ? 1 : 2);
    }

    /// <summary>接口 546: DestinationPicked (pops the place the last pick of the list named, an invalid location when it was cancelled).</summary>
    [NwnxFunc("OpenWinter", "DestinationPicked")]
    static void DestinationPicked(NwnxCall n) => n.Push(new NwnxValue(NwnxType.Location, n.World.LastDestination ?? Location.Invalid));

    /// <summary>接口 546: NearestExit (push the creature; pops the place to stand at to take the nearest door or transition of its area that leads to another area, an invalid location when there is none).</summary>
    [NwnxFunc("OpenWinter", "NearestExit")]
    static void NearestExit(NwnxCall n)
    {
        var at = n.PopObject<Creature>() is { } c && OpenWinter.Game.Players.ForkDestinations.NearestExit(n.World, c) is { } e
            ? new Location(c.Area!.Id, e.Via is Door d ? OpenWinter.Game.WorldObjects.InterAreaMoveAction.DoorStand(n.World, c, d) : e.Via.Position, 0f) : Location.Invalid;
        n.Push(new NwnxValue(NwnxType.Location, at));
    }

    /// <summary>PathDirection (push the creature, the target; pops the facing to walk now in degrees, -1.0 no way).</summary>
    [NwnxFunc("OpenWinter", "PathDirection")]
    static void PathDirection(NwnxCall n)
    {
        var target = n.PopLocation();
        n.Push(n.PopObject<Creature>() is { } c && ForkFindPath.Direction(n.World, c, target) is { } deg ? deg : -1f);
    }

    /// <summary>PathTrap (push the creature, the target, which (0 the nearest); pops that armed trap on the stretch ahead, or invalid).</summary>
    [NwnxFunc("OpenWinter", "PathTrap")]
    static void PathTrap(NwnxCall n)
    {
        int nth = n.PopInt(); var target = n.PopLocation();
        var traps = n.PopObject<Creature>() is { } c ? ForkFindPath.Traps(n.World, c, target) : [];
        n.PushObject(nth >= 0 && nth < traps.Count ? traps[nth].Id : GameObject.InvalidId);
    }
}
