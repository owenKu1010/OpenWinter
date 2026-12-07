using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 655: a script asks the player to choose a known place or creature and carries on in another script, in place of
/// PRC8's conversations (prc_teleprt_conv, prc_scry_conv). The client gets "places" or "known-creatures" with ask true and
/// answers place-pick or creature-pick with {pick} or {cancel}; the waiting script then runs on the character and reads
/// OW_PlacePicked or OW_KnownCreaturePicked (-1: cancelled).
/// </summary>
public static class ForkPickAsk
{
    public const int Places = 0, Creatures = 1;
    public const string PlaceLocal = "OW_ASK_PLACE", CreatureLocal = "OW_ASK_CREATURE";

    static string Local(int kind) => kind == Creatures ? CreatureLocal : PlaceLocal;

    /// <summary>Notes the script that waits and forgets the old pick. The caller sends the list.</summary>
    public static void Wait(Creature c, int kind, string script)
    {
        c.Locals.Strings[Local(kind)] = script;
        c.Locals.Ints.Remove(kind == Creatures ? ForkKnownCreatures.LocalPick : ForkPlaces.LocalPick);
    }

    /// <summary>The player answered (picked, or cancelled): the waiting script runs once. False when none waited.</summary>
    public static bool Answered(World w, Creature c, int kind)
    {
        if (c.Locals.Strings.GetValueOrDefault(Local(kind)) is not { Length: > 0 } script) return false;
        c.Locals.Strings.Remove(Local(kind));
        w.Scripts?.Run(script, c.Id);
        return true;
    }

    /// <summary>PickAsk (push the creature, the kind (0 place, 1 creature) and the script; pops 1 asked, 2 no player to ask).</summary>
    [NwnxFunc("OpenWinter", "PickAsk")]
    static void Call(NwnxCall n)
    {
        string script = n.PopString();
        int kind = n.PopInt();
        if (n.PopObject<Creature>() is not { HasPlayer: true } c || script.Length == 0) { n.Push(2); return; }
        Wait(c, kind, script);
        Requests.SpellbookRequests.SendPicks(n.World, c, c, kind, true);
        n.Push(1);
    }
}
