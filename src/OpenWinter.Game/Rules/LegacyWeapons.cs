using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Weapons of Legacy (传古武器), the native side of PRC8's handbook card 35: the rows of wol_items.2da, whether a character may take one
/// (the row's TestScript answers TRUE when she may not), its price, and the three rituals that wake it (least, lesser, greater).
/// A character has one legacy item at most. State is PRC's own persistent ints LegacyOwner / LegacyRitual; the item itself and the
/// ritual's feats are still given by PRC's script code, run through the wrapper zh_wol.
/// </summary>
public static class LegacyWeapons
{
    public const string Table = "wol_items", Script = "zh_wol";
    public const string OwnerVariable = "LegacyOwner", RitualVariable = "LegacyRitual";
    public const string OpLocal = "ZH_WOL_OP", RowLocal = "ZH_WOL_ROW";
    public const string NoGainSwitch = "PRC_DISABLE_WOL_GAIN";
    public const int FeatLeast = 5300, FeatLesser = 5301, FeatGreater = 5302, LastRow = 60;
    const int OpTake = 1, OpRitual = 2;

    public sealed record Weapon(int Row, string Name, string Text, int Cost, string Test, string ResRef = "");

    /// <summary>The next ritual of the character's own item: tier 1 least, 2 lesser, 3 greater.</summary>
    public sealed record Ritual(int Tier, int Cost, List<string> Problems);

    public static bool Enabled(World w) => w.Module.Locals.Ints.GetValueOrDefault(NoGainSwitch) == 0;

    public static List<Weapon> All(World w)
    {
        var list = new List<Weapon>();
        try
        {
            var t = w.Resources.TwoDA(Table);
            for (int row = 1; row <= LastRow && row < t.RowCount; row++)
            {
                string test = Cell(t, row, "TestScript");
                if (test.Length == 0) continue;
                var name = ProgressionRules.Tlk(w, Table, row, "Name");
                list.Add(new Weapon(row, name.Length > 0 ? name : Cell(t, row, "Label"), ProgressionRules.Tlk(w, Table, row, "Description"), t.GetInt(row, "Cost", 0), test, Cell(t, row, "ResRef")));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string col) => t.Get(row, col) is { } s && s != "****" ? s.Trim() : "";

    /// <summary>The row of the character's legacy item, or 0.</summary>
    public static int Owned(World w, Creature pc) => PrcPsionics.Read(w, pc, OwnerVariable);

    public static List<string> Problems(World w, Creature pc, Weapon weapon)
    {
        var why = new List<string>();
        if (!Enabled(w)) why.Add("Legacy weapons can't be gained in this game.");
        if (LegacyDiscovery.Has(w, pc)) why.Add("You already have a legacy item.");
        if (w.Scripts?.Has(weapon.Test) != true || w.Scripts.Run(weapon.Test, pc.Id) != 0 || w.Scripts.LastRunFailed) why.Add("You don't meet this weapon's requirements.");
        if (pc.Gold < weapon.Cost) why.Add($"You need {weapon.Cost} gold.");
        return why;
    }

    /// <summary>Takes up a legacy weapon. PRC's code pays for it, creates and equips it (or first sends her to its trial area).</summary>
    public static bool Take(World w, Creature pc, int row)
    {
        if (All(w).FirstOrDefault(x => x.Row == row) is not { } weapon) return false;
        var why = Problems(w, pc, weapon);
        if (why.Count == 0 && w.Scripts?.Has(Script) != true) why.Add("This server can't hand out legacy weapons yet.");
        if (why.Count > 0) { w.Output?.SendMessage(pc, why[0]); return false; }
        Call(w, pc, OpTake, row);
        return true;
    }

    public static Ritual? Next(World w, Creature pc)
    {
        int row = Owned(w, pc);
        if (row == 0 || CreatureRules.HasFeat(w, pc, FeatGreater)) return null;
        int tier = CreatureRules.HasFeat(w, pc, FeatLesser) ? 3 : CreatureRules.HasFeat(w, pc, FeatLeast) ? 2 : 1;
        int cost;
        try { cost = w.Resources.TwoDA(Table).GetInt(row, tier == 3 ? "Greater" : tier == 2 ? "Lesser" : "Least", 0); }
        catch (Exception) { return null; }
        if (cost <= 999) return null;   // PRC: a ritual always costs at least 1000; less means the item has none
        // The legacy champion pays no gold for the lesser and greater rituals (Weapons of Legacy; request 694).
        if (tier == 2 && CreatureRules.HasFeat(w, pc, LegacyAbilities.FeatFreeLesser, ignoreUses: true)
            || tier == 3 && CreatureRules.HasFeat(w, pc, LegacyAbilities.FeatFreeGreater, ignoreUses: true)) cost = 0;
        var why = new List<string>();
        if (pc.Gold < cost) why.Add($"You need {cost} gold.");
        return new Ritual(tier, cost, why);
    }

    public static bool Perform(World w, Creature pc)
    {
        if (Next(w, pc) is not { } next) return false;
        if (w.Scripts?.Has(Script) != true) { w.Output?.SendMessage(pc, "This server can't hand out legacy weapons yet."); return false; }
        if (next.Problems.Count > 0) { w.Output?.SendMessage(pc, next.Problems[0]); return false; }
        w.Inventory.ChangeGold(pc, -next.Cost);
        Call(w, pc, OpRitual, Owned(w, pc));
        LegacyAbilities.ApplyLater(w, pc);
        return true;
    }

    static void Call(World w, Creature pc, int op, int row)
    {
        pc.Locals.Ints[OpLocal] = op;
        pc.Locals.Ints[RowLocal] = row;
        w.Scripts!.Run(Script, pc.Id);
    }
}
