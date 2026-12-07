using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Hidden blades (request 516, second part): the gear of <see cref="ForkGear"/> that holds a blade (a boot blade, a sleeve
/// blade, an elbow or knee blade, an instrument's, a bow blade, a hand crossbow blade, a crossbow bayonet). A fork_gear
/// row with Blade = a base item number counts, while the creature has it out, as a weapon of that base item, at -BladePenalty
/// (2 unless the row says) to hit; BladePenalty is empty or 2. Getting it out (<see cref="Draw"/>) or putting it away
/// (<see cref="Away"/>) is a move action. The item carrying the gear (an item whose xGear field is the row's Label) must be
/// worn or, for a row with Carried 1, anywhere in the creature's pack. Where it is used:
/// <list type="bullet">
/// <item>Over 0 (the default; boot, elbow, knee, sleeve, instrument blades): in place of the bare hand, when nothing is
/// held in the main hand;</item>
/// <item>Over 1 (bayonets and blades on a bow or crossbow): in place of the shooter in the main hand, for blows in melee.</item>
/// </list>
/// The stand-in weapon is made when needed from the base item, is nobody's possession and is never saved: what is saved
/// is the creature's string <see cref="Local"/>, the label of the gear out. Tabletop rules only.
/// </summary>
public static class ForkHiddenBlade
{
    public const string Local = "OW_BLADE", PenaltyLocal = "OW_BLADE_PENALTY";
    public const int Done = 1, Off = 0, Unknown = -1, NotCarried = -2, AlreadyOut = -3, NotOut = -4;
    static readonly ConditionalWeakTable<Creature, Item> Made = new();

    static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(ForkGear.Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Blade", -1) >= 0 && string.Equals(t.Get(i, "Label").Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    static string GearOf(Item item) => item.Template.GetString(ForkGear.GearField, "").Trim();

    /// <summary>The item that carries the gear called <paramref name="label"/> on <paramref name="c"/>, or null.</summary>
    static Item? CarrierOf(World w, Creature c, string label, bool carried)
    {
        foreach (var item in c.Equipment.Values)
            if (item != null && string.Equals(GearOf(item), label, StringComparison.OrdinalIgnoreCase)) return item;
        if (carried)
            foreach (var item in c.Inventory)
                if (string.Equals(GearOf(item), label, StringComparison.OrdinalIgnoreCase)) return item;
        return null;
    }

    /// <summary>The label of the blade <paramref name="c"/> has out, or "".</summary>
    public static string Out(Creature c) => c.Locals.Strings.GetValueOrDefault(Local) ?? "";

    /// <summary>Gets the blade of the gear <paramref name="label"/> out: 1 done, 0 not in use (classic rules or no table), -1 no such blade, -2 the creature doesn't carry it, -3 one is already out.</summary>
    public static int Draw(World w, Creature c, string label)
    {
        if (!ForkClassRules.Pnp(w) || w.Resources.TwoDA(ForkGear.Table).RowCount == 0) return Off;
        int row = Row(w, label);
        if (row < 0) return Unknown;
        if (Out(c).Length > 0) return AlreadyOut;
        var t = w.Resources.TwoDA(ForkGear.Table);
        if (CarrierOf(w, c, label, t.GetInt(row, "Carried", 0) == 1) == null) return NotCarried;
        c.Locals.Strings[Local] = t.Get(row, "Label").Trim();
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        return Done;
    }

    /// <summary>Puts the blade away: 1 done, -4 none is out.</summary>
    public static int Away(World w, Creature c)
    {
        if (Out(c).Length == 0) return NotOut;
        c.Locals.Strings.Remove(Local);
        Made.Remove(c);
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        return Done;
    }

    /// <summary>
    /// The weapon to strike with in place of <paramref name="main"/> (null when the hand is bare), or null when no blade is
    /// out or it doesn't apply. A blade whose gear is gone is put away.
    /// </summary>
    public static Item? StandIn(World w, Creature c, Item? main)
    {
        if (c.Locals.Strings.Count == 0 || !c.Locals.Strings.TryGetValue(Local, out string? label) || string.IsNullOrEmpty(label)) return null;
        var t = w.Resources.TwoDA(ForkGear.Table);
        int row = Row(w, label);
        if (row < 0 || !ForkClassRules.Pnp(w) || CarrierOf(w, c, label, t.GetInt(row, "Carried", 0) == 1) is not { } carrier)
        {
            c.Locals.Strings.Remove(Local);
            Made.Remove(c);
            return null;
        }
        bool over = t.GetInt(row, "Over", 0) == 1;
        if (over ? main != carrier : main != null) return null;
        int baseItem = t.GetInt(row, "Blade", -1), penalty = t.GetInt(row, "BladePenalty", 2);
        if (Made.TryGetValue(c, out var made) && made.BaseItem == baseItem && made.Locals.Ints.GetValueOrDefault(PenaltyLocal) == penalty) return made;
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem));
        item.Locals.Ints[PenaltyLocal] = penalty;
        item.Droppable = false;
        Made.Remove(c);
        Made.Add(c, item);
        return item;
    }
}
