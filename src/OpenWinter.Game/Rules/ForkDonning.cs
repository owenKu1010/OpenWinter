using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Donning armour (request 579; PHB p.123, Table 7-6 "Donning Armor"; tabletop rules, and only in combat, where rounds count: out of combat a change
/// of armour is at once). Putting on body armour in combat takes time, and the armour does not count until then (the old armour stays on meanwhile).
/// The time is the row's optional fork_armor.2da columns <c>DonRounds</c> and <c>HastyRounds</c>, or by its Kind (light, medium, heavy; else by its base AC, 1 to 4 light):
/// light 10 rounds (a minute), hastily 5; medium and heavy 40 rounds (4 minutes), hastily 10 (a minute). Hastily means the armour's AC is 1 less and its
/// check penalty 1 more; the creature's local int <see cref="HastyLocal"/> ≠ 0 asks for it for the next armour (a script or the player's choice), and
/// <see cref="QuickDonField"/> on the armour's gear (fork_gear <c>QuickDon</c> 1: the quick-don harness) takes the check penalty away. Removing armour
/// takes no time here. Armour with its own times (the Thurkasian breastplate: 30 rounds, hastily 1) says so in the table. The PHB's help rule (half the time) is not done.
/// </summary>
public static class ForkDonning
{
    public const string HastyLocal = "OW_DON_HASTY", HastyMark = "OW_HASTY_DON", ArrivingMark = "OW_DON_ARRIVING", PendingLocal = "OW_DONNING_UNTIL";
    public const string QuickDonField = "QuickDon";
    const int LightMaxAc = 4;
    const double RoundSeconds = 6;

    /// <summary>Rounds the armour takes to put on: the table's cell, else the book's by kind.</summary>
    public static int Rounds(World w, Item armour, bool hasty)
    {
        int said = hasty ? ForkArmor.HastyRounds(w, armour) : ForkArmor.DonRounds(w, armour);
        if (said != ForkArmor.Unknown) return Math.Max(0, said);
        // hastily with only the usual time said: the same
        if (hasty && ForkArmor.DonRounds(w, armour) is var usual && usual != ForkArmor.Unknown) return Math.Max(0, usual);
        string kind = ForkArmor.Kind(w, armour);
        bool light = kind.Length > 0 ? kind == "light" : CreatureRules.ArmourItemAC(w, armour) is >= 1 and <= LightMaxAc;
        return hasty ? (light ? 5 : 10) : (light ? 10 : 40);
    }

    /// <summary>Whether the armour was put on hastily (its AC 1 less, its check penalty 1 more).</summary>
    public static bool Hasty(Item? armour) => armour != null && armour.Locals.Ints.GetValueOrDefault(HastyMark) != 0;

    /// <summary>The check penalty a hasty donning adds (positive; 0 with the quick-don harness).</summary>
    public static int CheckAdd(World w, Item armour) => Hasty(armour) && ForkGear.QuickDon(w, armour) == 0 ? 1 : 0;

    /// <summary>
    /// Called when a creature is to put body armour on. True: the donning has begun (the armour goes on after the time, by itself), the caller does nothing now.
    /// False: it goes on at once (out of combat, classic rules, no time).
    /// </summary>
    public static bool Begin(World w, Inventory.InventorySystem inv, Creature c, Item armour, int slot)
    {
        if (armour.Locals.Ints.Remove(ArrivingMark)) return false;               // it has just arrived: on it goes
        if (!ForkClassRules.Pnp(w) || !c.InCombat || c.IsDead) { armour.Locals.Ints.Remove(HastyMark); return false; }
        if (CreatureRules.ArmourItemAC(w, armour) <= 0) return false;            // clothes
        bool hasty = c.Locals.Ints.GetValueOrDefault(HastyLocal) != 0;
        int rounds = Rounds(w, armour, hasty);
        if (rounds <= 0) { armour.Locals.Ints.Remove(HastyMark); return false; }
        if (c.Locals.Ints.GetValueOrDefault(PendingLocal) > w.Time) { if (c.HasPlayer) w.Output?.SendMessage(c, "You are already putting on armour."); return true; }
        double seconds = rounds * RoundSeconds;
        c.Locals.Ints[PendingLocal] = (int)Math.Ceiling(w.Time + seconds);
        if (c.HasPlayer) w.Output?.SendMessage(c, $"You start putting on the armour: {rounds} round{(rounds == 1 ? "" : "s")}.");
        uint cid = c.Id, aid = armour.Id;
        w.After(seconds, () =>
        {
            if (w.Get(cid) is not Creature who || who.IsDead || w.Get(aid) is not Item piece || piece.IsDestroyed) return;
            who.Locals.Ints.Remove(PendingLocal);
            if (inv.Owner(piece) != who) return;
            if (hasty) piece.Locals.Ints[HastyMark] = 1; else piece.Locals.Ints.Remove(HastyMark);
            piece.Locals.Ints[ArrivingMark] = 1;
            if (!inv.Equip(who, piece, slot)) { piece.Locals.Ints.Remove(ArrivingMark); piece.Locals.Ints.Remove(HastyMark); }
        }, persist: false);
        return true;
    }
}
