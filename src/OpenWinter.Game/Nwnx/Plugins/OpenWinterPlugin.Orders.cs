using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Orders for scripts (request 164): who is of the same order and owes aid (<see cref="ForkOrders"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>JoinOrder (push the creature, the order's name - empty takes it out - its standing; pops 1 done, 2 not a creature).</summary>
    [NwnxFunc("OpenWinter", "JoinOrder")]
    static void JoinOrder(NwnxCall n)
    {
        int rank = n.PopInt();
        string order = n.PopString();
        if (n.PopObject<Creature>() is not { } c) { n.Push(2); return; }
        ForkOrders.Join(c, order, rank);
        n.Push(1);
    }

    /// <summary>OrderOwes (push the asker, the member; pops 1 owes aid, 2 not of the order, 3 not of a lower standing, 4 enemies, -1 not creatures).</summary>
    [NwnxFunc("OpenWinter", "OrderOwes")]
    static void OrderOwes(NwnxCall n)
    {
        var member = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } asker && member != null ? ForkOrders.Owed(n.World, asker, member) : ForkOrders.BadArgument);
    }

    /// <summary>OrderMember (push the asker, which one from 0, the nearest first; pops the member of its area that owes it aid, or invalid).</summary>
    [NwnxFunc("OpenWinter", "OrderMember")]
    static void OrderMember(NwnxCall n)
    {
        int index = n.PopInt();
        var members = n.PopObject<Creature>() is { } asker ? ForkOrders.Members(n.World, asker) : [];
        n.PushObject(index >= 0 && index < members.Count ? members[index].Id : GameObject.InvalidId);
    }

    /// <summary>OrderAsk (push the asker, the member, the kind of aid; pops 1 granted, 2-4 as OrderOwes, 5 refused, 6 the module has no aid script, -1 not creatures).</summary>
    [NwnxFunc("OpenWinter", "OrderAsk")]
    static void OrderAsk(NwnxCall n)
    {
        int kind = n.PopInt();
        var member = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } asker && member != null ? ForkOrders.Ask(n.World, asker, member, kind) : ForkOrders.BadArgument);
    }
}
