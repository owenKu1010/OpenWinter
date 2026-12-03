using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    static ForkTurnBased Turns(NwnxCall n) => n.World.System<ForkTurnBased>();

    /// <summary>TurnInEncounter (push an object; pops OW_YES it is in the encounter under way, or OW_NO).</summary>
    [NwnxFunc("OpenWinter", "TurnInEncounter")]
    static void TurnInEncounter(NwnxCall n)
    {
        var o = n.PopObject();
        n.Push(Turns(n).Involves(o) ? 1 : 2);
    }

    /// <summary>TurnCurrent (pops the creature whose turn it is, or the invalid object).</summary>
    [NwnxFunc("OpenWinter", "TurnCurrent")]
    static void TurnCurrent(NwnxCall n) => n.PushObject(n.World.Get<Creature>(Turns(n).Order?.Current ?? GameObject.InvalidId)?.Id ?? GameObject.InvalidId);

    /// <summary>TurnRound (pops the round: 0 surprise, 1 or more, -1 without an encounter).</summary>
    [NwnxFunc("OpenWinter", "TurnRound")]
    static void TurnRound(NwnxCall n) => n.Push(Turns(n).Round);

    /// <summary>TurnSecondsLeft (pops the seconds of acting left in the turn under way, a float).</summary>
    [NwnxFunc("OpenWinter", "TurnSecondsLeft")]
    static void TurnSecondsLeft(NwnxCall n) => n.Push((float)Turns(n).TurnSecondsLeft);

    /// <summary>TurnCheck (push the creature, the kind, the cost or 0, the feet; pops 0 it may, else the reason; -1 bad call).</summary>
    [NwnxFunc("OpenWinter", "TurnCheck")]
    static void TurnCheck(NwnxCall n)
    {
        float feet = n.PopFloat();
        int cost = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Enum.IsDefined((TurnActionKind)kind)
            ? (int)Turns(n).Can(c, (TurnActionKind)kind, cost, feet) : -1);
    }

    /// <summary>TurnActionsLeft (push the creature; pops the bits 1 standard, 2 move, 4 full-round, 8 swift, 16 immediate, 32 step).</summary>
    [NwnxFunc("OpenWinter", "TurnActionsLeft")]
    static void TurnActionsLeft(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Turns(n).ActionsLeft(c) : 0);

    /// <summary>TurnFeetLeft (push the creature; pops the feet it could still move this turn, a float).</summary>
    [NwnxFunc("OpenWinter", "TurnFeetLeft")]
    static void TurnFeetLeft(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Turns(n).FeetLeft(c) : 0f);

    /// <summary>TurnEnd (push the creature; pops OW_YES its turn is over, OW_NO it was not its turn).</summary>
    [NwnxFunc("OpenWinter", "TurnEnd")]
    static void TurnEnd(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && Turns(n).EndTurn(c) ? 1 : 2);

    /// <summary>TurnEncounterEnd (pops OW_YES the world is back in real time, OW_NO there was no encounter).</summary>
    [NwnxFunc("OpenWinter", "TurnEncounterEnd")]
    static void TurnEncounterEnd(NwnxCall n) => n.Push(Turns(n).Stop() ? 1 : 2);
}
