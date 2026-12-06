using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Immediate-action answers by moment (request 429, fork_reaction.2da).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>ReactionCount (push creature, event; pops how many spells and feats it has that answer that moment, 0 for none or classic rules).</summary>
    [NwnxFunc("OpenWinter", "ReactionCount")]
    static void ReactionCount(NwnxCall n)
    {
        int ev = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null || !Enum.IsDefined((ReactionEvent)ev) ? 0 : ForkReactions.For(n.World, c, (ReactionEvent)ev).Count);
    }

    /// <summary>Reaction (push creature, event, index; pops "Kind:Id:Cost:Allowed" such as "Spell:20106:4:1", cost as TurnEconomy numbers it, Allowed 0 when the turn rules refuse it now; empty past the last).</summary>
    [NwnxFunc("OpenWinter", "Reaction")]
    static void Reaction(NwnxCall n)
    {
        int index = n.PopInt(), ev = n.PopInt();
        var c = n.PopObject<Creature>();
        var list = c == null || !Enum.IsDefined((ReactionEvent)ev) ? [] : ForkReactions.For(n.World, c, (ReactionEvent)ev);
        n.Push(index >= 0 && index < list.Count ? $"{list[index].Kind}:{list[index].Id}:{list[index].Cost}:{(list[index].Allowed ? 1 : 0)}" : "");
    }
}
