using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The pieces of gear the rulebooks bolt onto other gear. The core book gives three (SRD "Armor Spikes", "Shield
/// Spikes", "Gauntlet, Locked"):
/// <list type="bullet">
/// <item>Armour spikes (PHB table): ten pounds, 50 gp, and 1d6 piercing (1d4 for a Small wearer) when the wearer grapples.</item>
/// <item>Shield spikes: five pounds, 10 gp, and the shield bash becomes piercing. A shield cannot carry spikes
/// and be used as armour spikes at the same time, which is what carrying only one shield already means.</item>
/// <item>A locked gauntlet: five pounds, 8 gp (a plain gauntlet is two pounds, 2 gp); the weapon in that hand cannot be knocked out of it, and the hand is spent
/// (it can hold the weapon and nothing else), which is why taking it off takes a full-round action.</item>
/// </list>
/// The supplements add a dozen more, and they are the same shape: a thing bolted onto armour or a shield that costs a
/// little gold and usually some weight. They live in <c>fork_gear.2da</c>, and an item says which one it carries in
/// <see cref="GearField"/>. The weight and the price are applied, and the optional numeric columns (request 516):
/// <c>AcCheck</c>, <c>ArcaneFail</c>, <c>MaxDex</c>, <c>Spikes</c>, <c>SkillBonus</c>; what the rest do is in the <c>Note</c> column.
/// <para>
/// A module that ships neither the fields nor the table is unaffected.
/// </para>
/// </summary>
public static class ForkGear
{
    /// <summary>Set on armour or a shield that carries spikes.</summary>
    public const string SpikesField = "xSpikes";

    /// <summary>Set on a gauntlet that locks around the weapon.</summary>
    public const string LockedField = "xLockedGauntlet";

    /// <summary>Weight shield spikes add, in tenths of a pound (five pounds).</summary>
    public const int SpikesTenths = 50;

    /// <summary>Weight armour spikes add, in tenths of a pound (ten pounds, PHB).</summary>
    public const int ArmourSpikesTenths = 100;

    /// <summary>Price armour spikes add, in gold; shield spikes add <see cref="ShieldSpikesCost"/>.</summary>
    public const int ArmourSpikesCost = 50, ShieldSpikesCost = 10;

    /// <summary>What a locked gauntlet has over a plain one (5 lb and 8 gp against 2 lb and 2 gp): tenths of a pound and gold.</summary>
    public const int LockedTenths = 30, LockedCost = 6;

    /// <summary>The base item of body armour.</summary>
    const int ArmourBaseItem = 16;

    /// <summary>The module table of the bolt-on gear the supplements add.</summary>
    public const string Table = "fork_gear";

    /// <summary>The item field naming which supplement gear it carries: a row label.</summary>
    public const string GearField = "xGear";

    /// <summary>Returned where neither the item nor the table knows the answer.</summary>
    public const int Unknown = -1;

    /// <summary>The table, or null when the module ships none.</summary>
    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row describing the gear this item carries, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, GffStruct template)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = template.GetString(GearField, "").Trim();
        if (said.Length == 0) return Unknown;
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return row;
        return Unknown;
    }

    /// <summary>
    /// What the gear adds to the item's weight, in tenths of a pound: spikes are five pounds, and the table's own
    /// <c>Weight</c> column covers the rest. Zero when it carries nothing.
    /// </summary>
    public static int ExtraWeightTenths(World w, GffStruct template)
    {
        int extra = Spiked(template) ? (template.GetInt("BaseItem", 0) == ArmourBaseItem ? ArmourSpikesTenths : SpikesTenths) : 0;
        if (Locked(template)) extra += LockedTenths;
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return extra;
        return extra + Math.Max(0, table.GetInt(row, "Weight", 0));
    }

    /// <summary>What the gear adds to the item's price, in gold. Zero when it carries nothing.</summary>
    public static int ExtraCost(World w, GffStruct template)
    {
        int extra = Spiked(template) ? (template.GetInt("BaseItem", 0) == ArmourBaseItem ? ArmourSpikesCost : ShieldSpikesCost) : 0;
        if (Locked(template)) extra += LockedCost;
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return extra;
        return extra + Math.Max(0, table.GetInt(row, "Cost", 0));
    }

    // ------------------------------------------------------------------ request 516 (the numbers a piece of gear changes)

    static int Column(World w, Item? item, string column)
    {
        if (item == null || w.ClassicRules || Row(w, item.Template) is var row && row == Unknown || Sheet(w) is not { } table
            || Array.IndexOf(table.Columns, column) < 0) return 0;
        return table.GetInt(row, column, 0);
    }

    /// <summary>The base item of the blade the gear on this item carries (fork_gear <c>Blade</c>: a bayonet's spear), or -1 for none (request 586 item 11).</summary>
    public static int BladeBase(World w, Item? item)
    {
        if (item == null || w.ClassicRules || Row(w, item.Template) is var row && row == Unknown || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "Blade") < 0) return -1;
        return table.GetInt(row, "Blade", -1);
    }

    /// <summary>1 when the gear on the armour is a quick-don harness (optional column <c>QuickDon</c>; request 579): a hasty donning costs no extra check penalty.</summary>
    public static int QuickDon(World w, Item? item) => Column(w, item, "QuickDon");

    /// <summary>Points the gear adds to the armour check penalty of the item it is on (<c>AcCheck</c>, positive = worse).</summary>
    public static int CheckAdd(World w, Item? item) => Column(w, item, "AcCheck");

    /// <summary>Percent the gear adds to arcane spell failure (<c>ArcaneFail</c>, negative = better).</summary>
    public static int ArcaneAdd(World w, Item? item) => Column(w, item, "ArcaneFail");

    /// <summary>Points the gear adds to the maximum Dexterity bonus (<c>MaxDex</c>, negative = lower).</summary>
    public static int DexAdd(World w, Item? item) => Column(w, item, "MaxDex");

    /// <summary>The bonus the gear on the worn armour gives against being bull rushed, tripped or overrun (<c>StableBonus</c>; stability weights, request 586 item 9).</summary>
    public static int StableBonus(World w, Creature c) => c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) ? Column(w, armour, "StableBonus") : 0;

    /// <summary>1 when the gear on the worn armour keeps its check penalty from counting twice on Swim checks (<c>SwimOnce</c>; the buoyancy aid, request 586 item 5).</summary>
    public static bool SwimOnce(World w, Creature c) => c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Column(w, armour, "SwimOnce") == 1;

    /// <summary>The gear does what armour spikes do when the wearer grapples (<c>Spikes</c> = 1: armour razors, netcutter spikes).</summary>
    public static bool Spikes(World w, Item? item) => Column(w, item, "Spikes") == 1;

    /// <summary>The gear is shield spikes (<c>ShieldSpikes</c> = 1, request 555): the shield's bash goes up a die and pierces.</summary>
    public static bool ShieldSpikes(World w, Item? item) => Column(w, item, "ShieldSpikes") == 1;

    /// <summary>The unnamed bonus to a skill the gear on the creature's worn items gives (<c>SkillBonus</c>, "skill:bonus;…" as for materials).</summary>
    public static int SkillBonus(World w, Creature c, int skill)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "SkillBonus") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values)
            if (Row(w, item.Template) is var row && row != Unknown && Counts(w, c, item, table, row))
                total += ForkMaterial.SkillPart(w, table.Get(row, "SkillBonus"), skill);
        return total;
    }

    /// <summary>The item local naming the ground a piece of camouflage was painted for (a <see cref="Terrain"/> name).</summary>
    public const string CamouflageLocal = "OW_CAMO";

    /// <summary>
    /// Whether the row's bonuses work here (request 586): <c>ArmourOnly</c> = 1 does nothing off body armour (Stormwrack: a keel gives a
    /// shield no benefit); <c>Terrain</c> is the ground it works on, a <see cref="Terrain"/> name or <c>ITEM</c> for the item's own <see cref="CamouflageLocal"/>.
    /// </summary>
    static bool Counts(World w, Creature c, Item item, TwoDA table, int row)
    {
        if (Array.IndexOf(table.Columns, "ArmourOnly") >= 0 && table.GetInt(row, "ArmourOnly", 0) == 1 && item.BaseItem != ArmourBaseItem) return false;
        if (Array.IndexOf(table.Columns, "Terrain") < 0) return true;
        string ground = table.Get(row, "Terrain").Trim();
        if (ground.Length == 0 || ground == "****") return true;
        if (ground.Equals("ITEM", StringComparison.OrdinalIgnoreCase)) ground = item.Locals.Strings.GetValueOrDefault(CamouflageLocal) ?? "";
        return ground.Equals(ForkTerrain.Of(w, c).ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What the worn armour's gear adds to getting out of a net, a web or the like (<c>EntangleEscape</c>; netcutter spikes, Races of the Wild:
    /// +4 on the Strength or Escape Artist check, for a wearer proficient with the armour).
    /// </summary>
    public static int EntangleBonus(World w, Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Column(w, armour, "EntangleEscape") is var bonus and not 0
            && w.System<Inventory.InventorySystem>().HasProficiency(c, armour) && ForkArmor.UnfamiliarPenalty(w, c) == 0 ? bonus : 0;

    /// <summary>The highest Search DC to find a blade hidden in what the creature wears (<c>HiddenDC</c>; request 586 item 10), 0 for none.</summary>
    public static int HiddenDC(World w, Creature c) => c.Equipment.Values.Select(i => Column(w, i, "HiddenDC")).DefaultIfEmpty(0).Max();

    [Nwnx.NwnxFunc("OpenWinter", "HiddenBladeDC")]
    static void HiddenBladeCall(Nwnx.NwnxCall n)
    {
        var c = n.PopObject<Creature>();
        n.Push(c == null ? 0 : HiddenDC(n.World, c));
    }

    /// <summary>The table's name for the gear ("迷彩"), empty when it names none.</summary>
    public static string Name(World w, GffStruct template)
    {
        int row = Row(w, template);
        if (row == Unknown || Sheet(w) is not { } table) return "";
        string name = table.Get(row, "Name").Trim();
        return name == "****" ? "" : name;
    }

    public static bool Spiked(GffStruct template) => template.GetInt(SpikesField, 0) != 0;

    public static bool Spiked(Item? item) => item != null && Spiked(item.Template);

    /// <summary>Its armour carries spikes.</summary>
    public static bool WearingArmourSpikes(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Spiked(armour);

    /// <summary>Armour spikes, or gear that works the same (request 516).</summary>
    public static bool WearingArmourSpikes(World w, Creature c) =>
        WearingArmourSpikes(c) || c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && Spikes(w, armour);

    /// <summary>Its shield carries spikes.</summary>
    public static bool CarryingShieldSpikes(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.LeftHand, out var shield) && Spiked(shield);

    public static bool Locked(GffStruct template) => template.GetInt(LockedField, 0) != 0;

    public static bool Locked(Item? item) => item != null && Locked(item.Template);

    /// <summary>Its gauntlet is locked: the weapon in that hand cannot be disarmed.</summary>
    public static bool LockedHand(Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Arms, out var gauntlet) && Locked(gauntlet);
}
