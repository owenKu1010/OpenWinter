using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Donning and removing armour (request 579; PHB p.123, Table 7-6 "Donning Armor"). Played under <see cref="PnpRule.ArmourDonning"/> (on unless left out; off or classic
/// rules: armour goes on and off at once, in and out of combat, with no penalty), for a creature with a player; scripted creatures change armour at once.
/// Putting body armour on takes time, and it does not count until then (the old armour stays on meanwhile, and its removal time is added). The times are the row's
/// optional fork_armor.2da columns <c>DonRounds</c>, <c>HastyRounds</c> and <c>DoffRounds</c>, or by its Kind and base AC as the table has them:
/// light (padded to chain shirt): on 10 rounds (a minute), hastily 5, off 10; medium: on 40 rounds (4 minutes, with help), hastily 10, off 10;
/// heavy: on 40 rounds (with help), hastily 10, off 1d4+1 minutes (half-plate and full plate hasty 40 in the table). Hastily means the armour's AC is 1 less and its check
/// penalty 1 more; the creature's local <see cref="HastyLocal"/> ≠ 0 asks for it (a script or the player's choice), and a harness (fork_gear <see cref="QuickDonField"/> 1) takes the penalty away.
/// Help: a friendly, able creature within 3 m (not itself being armoured) halves the time; armour that needs help (<c>NeedsHelp</c> 1, or by default medium and heavy) cannot be put on
/// carefully without it, only hastily. Not done: the helper's own time is not spent, one helper may help any number at once, and shields (a move action) go on at once.
/// </summary>
public static class ForkDonning
{
    public const string HastyLocal = "OW_DON_HASTY", HastyMark = "OW_HASTY_DON", ArrivingMark = "OW_DON_ARRIVING", PendingLocal = "OW_DONNING_UNTIL", LeavingMark = "OW_DOFF_NOW";
    public const string QuickDonField = "QuickDon";
    const int LightMaxAc = 4;
    const double RoundSeconds = 6, HelpReachMeters = 3;

    static bool Light(World w, Item armour)
    {
        string kind = ForkArmor.Kind(w, armour);
        return kind.Length > 0 ? kind == "light" : CreatureRules.ArmourItemAC(w, armour) is >= 1 and <= LightMaxAc;
    }

    /// <summary>Whether the armour cannot be put on carefully without help.</summary>
    public static bool NeedsHelp(World w, Item armour) => ForkArmor.NeedsHelp(w, armour) is var said && said != ForkArmor.Unknown ? said != 0 : !Light(w, armour);

    /// <summary>Rounds the armour takes to put on alone: the table's cell, else the book's by kind.</summary>
    public static int Rounds(World w, Item armour, bool hasty)
    {
        int said = hasty ? ForkArmor.HastyRounds(w, armour) : ForkArmor.DonRounds(w, armour);
        if (said != ForkArmor.Unknown) return Math.Max(0, said);
        // hastily with only the usual time said: the same
        if (hasty && ForkArmor.DonRounds(w, armour) is var usual && usual != ForkArmor.Unknown) return Math.Max(0, usual);
        bool light = Light(w, armour);
        return hasty ? (light ? 5 : 10) : (light ? 10 : 40);
    }

    /// <summary>Rounds the armour takes to take off: the table's cell, else a minute, and for heavy armour 1d4+1 minutes.</summary>
    public static int RemoveRounds(World w, Item armour, Func<int>? d4 = null)
    {
        int said = ForkArmor.DoffRounds(w, armour);
        if (said != ForkArmor.Unknown) return Math.Max(0, said);
        return ForkArmor.Kind(w, armour) == "heavy" ? 10 * ((d4 != null ? d4() : Random.Shared.Next(1, 5)) + 1) : 10;
    }

    /// <summary>Whether a friendly, able creature stands close enough to help.</summary>
    public static bool HasHelper(World w, Creature c)
    {
        if (c.Area == null) return false;
        foreach (var o in c.Area.Objects)
            if (o is Creature h && h != c && !h.IsDead && h.Locals.Ints.GetValueOrDefault(PendingLocal) <= w.Time
                && System.Numerics.Vector3.Distance(h.Position, c.Position) <= HelpReachMeters && w.Factions.IsFriend(h, c)) return true;
        return false;
    }

    /// <summary>Whether the armour was put on hastily (its AC 1 less, its check penalty 1 more).</summary>
    public static bool Hasty(Item? armour) => armour != null && armour.Locals.Ints.GetValueOrDefault(HastyMark) != 0;

    /// <summary>The check penalty a hasty donning adds (positive; 0 with the quick-don harness).</summary>
    public static int CheckAdd(World w, Item armour) => Hasty(armour) && ForkGear.QuickDon(w, armour) == 0 ? 1 : 0;

    static bool Timed(World w, Creature c, Item armour) =>
        w.Pnp(PnpRule.ArmourDonning) && c.HasPlayer && !c.IsDead && CreatureRules.ArmourItemAC(w, armour) > 0;

    /// <summary>
    /// Called when a creature is to put body armour on. True: the donning has begun (the armour goes on after the time, by itself), the caller does nothing now.
    /// False: it goes on at once (switch off, a scripted creature, clothes, no time).
    /// </summary>
    public static bool Begin(World w, Inventory.InventorySystem inv, Creature c, Item armour, int slot)
    {
        if (armour.Locals.Ints.Remove(ArrivingMark)) return false;               // it has just arrived: on it goes
        if (!Timed(w, c, armour)) { armour.Locals.Ints.Remove(HastyMark); return false; }
        bool help = HasHelper(w, c);
        bool hasty = c.Locals.Ints.GetValueOrDefault(HastyLocal) != 0 || (!help && NeedsHelp(w, armour));   // without help, such armour goes on hastily or not at all
        int rounds = Rounds(w, armour, hasty);
        if (help && !hasty) rounds = (rounds + 1) / 2;
        // the armour worn now comes off first
        if (c.Equipment.TryGetValue(EquipSlot.Chest, out var old) && old != armour && CreatureRules.ArmourItemAC(w, old) > 0) rounds += RemoveRounds(w, old);
        if (rounds <= 0) { armour.Locals.Ints.Remove(HastyMark); return false; }
        if (c.Locals.Ints.GetValueOrDefault(PendingLocal) > w.Time) { w.Output?.SendMessage(c, "You are already changing armour."); return true; }
        double seconds = rounds * RoundSeconds;
        c.Locals.Ints[PendingLocal] = (int)Math.Ceiling(w.Time + seconds);
        w.Output?.SendMessage(c, $"You start putting on the armour: {rounds} round{(rounds == 1 ? "" : "s")}{(help ? ", with help" : "")}{(hasty ? ", in a hurry" : "")}.");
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

    /// <summary>
    /// Called when a creature is to take body armour off. True: the removal has begun (the armour comes off after the time, by itself).
    /// False: it comes off at once. Help does not shorten removal (the book says nothing of it).
    /// </summary>
    public static bool BeginRemoval(World w, Inventory.InventorySystem inv, Creature c, Item armour)
    {
        if (armour.Locals.Ints.Remove(LeavingMark)) { armour.Locals.Ints.Remove(HastyMark); return false; }
        if (!Timed(w, c, armour)) { armour.Locals.Ints.Remove(HastyMark); return false; }
        int rounds = RemoveRounds(w, armour);
        if (rounds <= 0) { armour.Locals.Ints.Remove(HastyMark); return false; }
        if (c.Locals.Ints.GetValueOrDefault(PendingLocal) > w.Time) { w.Output?.SendMessage(c, "You are already changing armour."); return true; }
        double seconds = rounds * RoundSeconds;
        c.Locals.Ints[PendingLocal] = (int)Math.Ceiling(w.Time + seconds);
        w.Output?.SendMessage(c, $"You start taking off the armour: {rounds} round{(rounds == 1 ? "" : "s")}.");
        uint cid = c.Id, aid = armour.Id;
        w.After(seconds, () =>
        {
            if (w.Get(cid) is not Creature who || who.IsDead || w.Get(aid) is not Item piece || piece.IsDestroyed) return;
            who.Locals.Ints.Remove(PendingLocal);
            piece.Locals.Ints[LeavingMark] = 1;
            if (!inv.Unequip(who, piece)) piece.Locals.Ints.Remove(LeavingMark);
        }, persist: false);
        return true;
    }
}
