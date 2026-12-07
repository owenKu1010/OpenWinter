using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// "The caster makes an obvious change in the surroundings" (request 564 item 12; XPH Mind Blank / Mass Mind Blank-style rules that give a target a new
/// save when something visible and lasting happens around the one who cast them). The NWNX event <see cref="Event"/> runs on the actor (data: KIND,
/// SPELL_ID, AREA, POS_X, POS_Y, POS_Z). The engine raises it by itself when a creature makes an area of effect that is not hidden (kind <see cref="KindArea"/>:
/// a fog, a wall of fire, a zone); a script's own change (a conjured wall, a transformed terrain) raises it with OW_NotifyVisibleChange (kind <see cref="KindScript"/>).
/// Nothing can be skipped; the handler finds who watches (the protected ones the spell's own scripts keep).
/// </summary>
public static class ForkVisibleChange
{
    public const string Event = "OW_ON_VISIBLE_CHANGE";
    public const string KindArea = "area", KindScript = "script";

    /// <summary>Raises the event on <paramref name="actor"/>.</summary>
    public static void Raise(World w, GameObject actor, string kind, int spell, Location at)
    {
        var area = w.Get(at.Area) as Areas.Area ?? actor.Area;
        NwnxEvent.Begin(w, Event, actor)?.Add("KIND", kind).Add("SPELL_ID", spell).Add("AREA", area).Position("POS_", at.Position).Fire();
    }

    /// <summary>An area of effect has just been made: its maker caused a visible change, unless it is hidden or has no maker.</summary>
    public static void AreaMade(World w, AreaOfEffect aoe)
    {
        if (aoe.HideDC > 0 || aoe.Area == null || w.Get<Creature>(aoe.Creator) is not { } maker || maker.IsDestroyed) return;
        Raise(w, maker, KindArea, aoe.SpellId, new Location(aoe.Area.Id, aoe.Position, aoe.FacingDegrees));
    }

    /// <summary>NotifyVisibleChange (push the actor, the place, the spell or -1; pops 1 when the event was raised).</summary>
    [NwnxFunc("OpenWinter", "NotifyVisibleChange")]
    static void NotifyCall(NwnxCall n)
    {
        int spell = n.PopInt();
        var at = n.PopLocation();
        if (n.PopObject() is not { } actor) { n.Push(0); return; }
        Raise(n.World, actor, KindScript, spell, at);
        n.Push(1);
    }
}
