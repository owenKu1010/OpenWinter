using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Orders: who belongs to the same order as a character and owes it aid (request 164; Complete Warrior p.52, the
/// kensai's Ki Warlord: members of the class of a lower level aid the warlord in reasonable ways - food and shelter,
/// small sums, what another would have to trade for - as long as their oath and alignment allow). The engine only
/// says who is a member and who owes; what the aid is, and whether the request is one the member may grant, is the
/// module's script (<see cref="AidScriptVariable"/>). Any class or organisation can use it: an order is a name.
/// </summary>
public static class ForkOrders
{
    /// <summary>Creature local string: the order it belongs to ("kensai"); int: its standing in it (a class level).</summary>
    public const string OrderLocal = "OW_ORDER", RankLocal = "OW_ORDER_RANK";
    /// <summary>Module local string: the script that runs on a member asked for aid.</summary>
    public const string AidScriptVariable = "OW_ORDER_AID_SCRIPT";
    /// <summary>While that script runs, on the member: who asks (object), what for (int, the caller's own number).</summary>
    public const string AskerLocal = "OW_ORDER_ASKER", KindLocal = "OW_ORDER_AID";
    /// <summary>The member's answer: the script sets it on the member (1 granted, 2 refused); not set counts as granted.</summary>
    public const string AnswerLocal = "OW_ORDER_ANSWER";

    public const int Owes = 1, NotOfTheOrder = 2, NotLower = 3, Hostile = 4, Refused = 5, NoScript = 6, BadArgument = -1;

    public static string Order(Creature c) => c.Locals.Strings.GetValueOrDefault(OrderLocal, "");
    public static int Rank(Creature c) => c.Locals.Ints.GetValueOrDefault(RankLocal);

    /// <summary>Makes the creature a member of an order with a standing; an empty name takes it out.</summary>
    public static void Join(Creature c, string order, int rank)
    {
        if (order.Length == 0) { c.Locals.Strings.Remove(OrderLocal); c.Locals.Ints.Remove(RankLocal); return; }
        c.Locals.Strings[OrderLocal] = order;
        if (rank != 0) c.Locals.Ints[RankLocal] = rank; else c.Locals.Ints.Remove(RankLocal);
    }

    /// <summary>
    /// Whether the member owes the asker aid: <see cref="Owes"/> when both are of the same order, the member's standing
    /// is the lower one, it lives, no player speaks for it and the two are not enemies. Classic rules: nobody owes.
    /// </summary>
    public static int Owed(World w, Creature asker, Creature member)
    {
        string order = Order(asker);
        if (asker == member || order.Length == 0 || !ForkRaceGaps.Tabletop(w)) return NotOfTheOrder;
        if (member.IsDead || member.IsControlled || !string.Equals(order, Order(member), StringComparison.OrdinalIgnoreCase)) return NotOfTheOrder;
        if (Rank(member) >= Rank(asker)) return NotLower;
        if (w.Factions.IsEnemyOf(member, asker) || w.Factions.IsEnemyOf(asker, member)) return Hostile;
        return Owes;
    }

    /// <summary>The members in the asker's area that owe it aid, the nearest first.</summary>
    public static List<Creature> Members(World w, Creature asker)
    {
        if (asker.Area == null) return [];
        return asker.Area.Objects.OfType<Creature>().Where(m => Owed(w, asker, m) == Owes)
            .OrderBy(m => Vector3.DistanceSquared(m.Position, asker.Position)).ThenBy(m => m.Id).ToList();
    }

    /// <summary>
    /// Asks a member for aid of some kind: the module's script runs on the member and gives the aid, or refuses it
    /// (the member's oath or alignment forbid it). <see cref="Owes"/>: granted; otherwise why not.
    /// </summary>
    public static int Ask(World w, Creature asker, Creature member, int kind)
    {
        int owed = Owed(w, asker, member);
        if (owed != Owes) return owed;
        if (w.Module.Locals.Strings.GetValueOrDefault(AidScriptVariable) is not { Length: > 0 } script || w.Scripts == null) return NoScript;
        var locals = member.Locals;
        locals.Objects[AskerLocal] = asker.Id;
        locals.Ints[KindLocal] = kind;
        locals.Ints.Remove(AnswerLocal);
        try
        {
            w.Scripts.Run(script, member.Id);
            return locals.Ints.GetValueOrDefault(AnswerLocal, 1) == 2 ? Refused : Owes;
        }
        finally { locals.Objects.Remove(AskerLocal); locals.Ints.Remove(KindLocal); locals.Ints.Remove(AnswerLocal); }
    }
}
