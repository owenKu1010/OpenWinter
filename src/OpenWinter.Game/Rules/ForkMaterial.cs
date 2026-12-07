using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The special materials of the rulebooks (mithral, adamantine, darkwood, dragonhide, glassteel, …) as one table instead of
/// one hard-coded rule each. An item names its material in <see cref="MaterialField"/> (a row label of
/// <c>fork_material.2da</c>); the old integer local <c>OW_MITHRAL</c> = 1 still means "mithral" and is answered by the
/// table's <c>mithral</c> row when it has one, and by the built-in numbers when it has not.
/// <para>
/// Columns: <c>Label</c>, <c>Name</c>, <c>Light</c>, <c>Medium</c>, <c>Heavy</c>, <c>Shield</c> (price added to armour of that
/// weight class or to a shield), <c>Weapon</c> (price added to a weapon), <c>PerLb</c> (price added per pound to anything
/// else), <c>Hardness</c>, <c>HpInch</c>, <c>WeightPct</c> (100 = unchanged, 50 = half), <c>AsfCut</c> (arcane failure
/// points removed), <c>CheckCut</c> (check penalty points removed, never below none), <c>DexUp</c> (maximum Dexterity bonus
/// added; no cap stays no cap), <c>Lighter</c> (1 = armour counts as one weight class lighter), <c>Druid</c> (1 = not metal),
/// <c>Armor</c>, <c>Weap</c> (1 = may be made of it), <c>Note</c>. Request 508 (optional): <c>DimAsfCut</c> (more arcane failure points
/// removed while the wearer stands in dim light or darkness, <see cref="ForkLightLevel"/>), <c>SkillBonus</c> ("hide:2;movesilently:2",
/// unnamed bonuses while worn), <c>DimRegen</c> (hit points a round regained in dim light or darkness). Request 532 (optional): <c>DamageCut</c> (damage points a weapon of it does less per hit, never below 1 in all: alchemical silver 1). A column left as <c>****</c> means no change, so a table
/// may fill only what the book says. Classic rules ignore all of it, like mithral always did.
/// </para>
/// </summary>
public static class ForkMaterial
{
    public const string Table = "fork_material";
    public const string MaterialField = "xMaterial";
    /// <summary>A string local naming a table row (label), for an item made of the material in play (crafting, K2) rather than coming from a blueprint's <see cref="MaterialField"/>.</summary>
    public const string MaterialLocal = "OW_MATERIAL";
    public const int Unknown = -1;

    /// <summary>What a material does to the numbers; every field already resolved (no <c>****</c> left).</summary>
    public sealed record Effect(string Label, int AsfCut, int CheckCut, int DexUp, bool Lighter, int WeightPct, bool NotMetal);

    /// <summary>The built-in mithral, used for <c>OW_MITHRAL</c> when the module ships no table row for it.</summary>
    static readonly Effect BuiltInMithral = new("mithral", ForkMithral.AsfCut, ForkMithral.CheckCut, ForkMithral.DexBonus, true, 50, false);

    public static TwoDA? Sheet(World w) => w.Resources.TwoDA(Table) is { RowCount: > 0 } table ? table : null;

    /// <summary>The table row an item's material points at, or <see cref="Unknown"/>.</summary>
    public static int Row(World w, Item item)
    {
        if (Sheet(w) is not { } table) return Unknown;
        string said = item.Locals.Strings.GetValueOrDefault(MaterialLocal, "").Trim();
        if (said.Length == 0) said = item.Template.GetString(MaterialField, "").Trim();
        if (said.Length == 0 && item.Locals.Ints.GetValueOrDefault(ForkMithral.Local) == 1) said = "mithral";
        if (said.Length == 0) return Unknown;
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), said, StringComparison.OrdinalIgnoreCase)) return row;
        return Unknown;
    }

    /// <summary>The effect of the item's material, or null for none (and always null under the classic rules).</summary>
    public static Effect? Of(World w, Item? item)
    {
        if (item == null || w.ClassicRules) return null;
        int row = Row(w, item);
        if (row != Unknown && Sheet(w) is { } table)
            return new Effect(table.Get(row, "Label").Trim(), Number(table, row, "AsfCut"), Number(table, row, "CheckCut"),
                Number(table, row, "DexUp"), Number(table, row, "Lighter") == 1, Number(table, row, "WeightPct", 100), Number(table, row, "Druid") == 1);
        return item.Locals.Ints.GetValueOrDefault(ForkMithral.Local) == 1 ? BuiltInMithral : null;
    }

    /// <summary>The price the material adds to an armour (by weight class 0 light, 1 medium, 2 heavy), shield or weapon, in gold.</summary>
    public static int PriceAdded(World w, Item item, string column, int pounds)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        int flat = Number(table, row, column);
        return flat + Number(table, row, "PerLb") * Math.Max(0, pounds);
    }

    /// <summary>The masterwork surcharge of the book (PHB, DMG): armour and shields 150 gp, weapons 300 gp, ammunition 6 gp a piece.</summary>
    public const int MasterworkArmour = 150, MasterworkWeapon = 300, MasterworkAmmunition = 6;

    /// <summary>
    /// Request 481: the percentage the material puts on the item's normal price (<c>PriceMult</c>, 200 = twice; ****, 0 or below = 100, no change).
    /// It multiplies the base price of the item only, as the book words it ("twice the price of a normal weapon"); the flat sums of
    /// <see cref="PriceAdded"/> and the price of what is enchanted on it come on top. 100 for the classic rules.
    /// </summary>
    public static int PriceMultPct(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 100;
        int pct = Number(table, row, "PriceMult", 100);
        return pct <= 0 ? 100 : pct;
    }

    /// <summary>
    /// Request 481: <c>Masterwork</c> = 1 says the book's multiplier is of the masterwork item's price (dragonhide, chitin and wildwood armour
    /// "cost twice as much as masterwork armour of the type"): the masterwork surcharge is part of what is multiplied. Only when the item does
    /// not already carry the masterwork quality property, which prices it itself.
    /// </summary>
    public static bool MultiplyMasterwork(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table || Number(table, row, "Masterwork") != 1) return false;
        foreach (var p in item.Properties) if (p.Type == QualityProperty && p.DurationType == Inventory.ItemRules.DurationPermanent) return false;
        return true;
    }

    /// <summary>Request 481: <c>MagicAdd</c>, gold more for the enchantment when the item carries a magical property (cold iron and kheferu: 2,000). 0 for the classic rules.</summary>
    public static int MagicAdd(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        return Math.Max(0, Number(table, row, "MagicAdd"));
    }

    const int QualityProperty = 86;

    /// <summary>Request 481: what an ammunition piece of this material costs more (<c>AmmoAdd</c>, gold a piece: adamantine 60, silver 2, ...). 0 for the classic rules.</summary>
    public static int AmmoAdd(World w, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        return Math.Max(0, Number(table, row, "AmmoAdd"));
    }

    // ------------------------------------------------------------------ request 532 (alchemical silver)

    /// <summary>
    /// Damage points a weapon's material takes off each hit (<c>DamageCut</c>; alchemical silver 1, DMG p.284; the total of a blow is never below 1).
    /// The row is the item's <c>xMaterial</c> row, or else the row whose Label names the same words as the item's material property
    /// (iprp_matcost "Silver_Alchemical" = fork_material "alchemical_silver", the order of the words and the case don't matter). 0 for classic rules.
    /// </summary>
    public static int DamageCut(World w, Item? item)
    {
        if (item == null || w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "DamageCut") < 0) return 0;
        int row = Row(w, item);
        if (row == Unknown && Combat.ForkSunder.Material(item) is > 0 and var made
            && w.Resources.TwoDA("iprp_matcost").Get(made, "Label") is { Length: > 0 } label)
        {
            string want = Words(label);
            for (int r = 0; r < table.RowCount && row == Unknown; r++)
                if (Words(table.Get(r, "Label")) == want) row = r;
        }
        return row == Unknown ? 0 : Math.Max(0, Number(table, row, "DamageCut"));
    }

    static string Words(string label) =>
        string.Join('_', label.Split(['_', ' ', '-'], StringSplitOptions.RemoveEmptyEntries).Select(x => x.ToLowerInvariant()).Order(StringComparer.Ordinal));

    // ------------------------------------------------------------------ request 508 (shadowsilk)

    /// <summary>Armour arcane failure points a material takes off while its wearer stands in dim light or darkness (<c>DimAsfCut</c>; 0 otherwise or on classic rules).</summary>
    public static int DimAsfCut(World w, Creature c, Item item)
    {
        if (w.ClassicRules || Row(w, item) is var row && row == Unknown || Sheet(w) is not { } table) return 0;
        int cut = Number(table, row, "DimAsfCut");
        return cut > 0 && ForkLightLevel.Dimly(w, c) ? cut : 0;
    }

    /// <summary>Hit points a worn item's material restores each round while the wearer stands in dim light or darkness (<c>DimRegen</c>).</summary>
    public static int DimRegen(World w, Creature c)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "DimRegen") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values)
            if (Row(w, item) is var row && row != Unknown) total += Math.Max(0, Number(table, row, "DimRegen"));
        return total > 0 && ForkLightLevel.Dimly(w, c) ? total : 0;
    }

    /// <summary>
    /// The unnamed bonus to a skill the creature's worn items give by their material (<c>SkillBonus</c>: "skill:bonus;skill:bonus", the
    /// skill a skills.2da Label (case and spaces ignored, "hide", "MoveSilently") or a row number). Every worn item counts.
    /// </summary>
    public static int SkillBonus(World w, Creature c, int skill)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "SkillBonus") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values)
        {
            if (Row(w, item) is var row && row == Unknown) continue;
            total += SkillPart(w, table.Get(row, "SkillBonus"), skill);
        }
        return total;
    }

    /// <summary>The bonus to <paramref name="skill"/> a "skill:bonus;skill:bonus" cell gives (request 508 materials, request 516 gear).</summary>
    public static int SkillPart(World w, string cell, int skill)
    {
        int total = 0;
        foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0 || !int.TryParse(part.AsSpan(colon + 1), out int bonus) || SkillOf(w, part[..colon]) != skill) continue;
            total += bonus;
        }
        return total;
    }

    static int SkillOf(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var skills = w.Resources.TwoDA("skills");
        string want = new string(name.Where(char.IsLetterOrDigit).ToArray());
        for (int r = 0; r < skills.RowCount; r++)
            if (string.Equals(new string(skills.Get(r, "Label").Where(char.IsLetterOrDigit).ToArray()), want, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    // ------------------------------------------------------------------ requests 580, 581, 584 (more of the material table)

    /// <summary>
    /// Request 581: damage reduction of armour by its material, the column <c>ArmorDr</c> ("1;2;3" for light, medium and heavy armour
    /// by base AC 1-3, 4-5, 6 and up; one number for all). Overcome by nothing, or by what follows a slash as fork_reduction writes
    /// it ("3/piercing", susalian chainweave; <see cref="ArmorDrBypass"/>); doesn't add to other reduction. 0 for none.
    /// </summary>
    public static int ArmorDr(World w, Creature c)
    {
        if (w.ClassicRules || !c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return 0;
        var parts = Cell(w, armour, "ArmorDr").Split('/')[0].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int ac = w.Inventory.Rules.BaseAC(armour);
        if (parts.Length == 0 || ac <= 0) return 0;
        int at = ac <= 3 ? 0 : ac <= 5 ? 1 : 2;
        return int.TryParse(parts[Math.Min(at, parts.Length - 1)], out int dr) ? Math.Max(0, dr) : 0;
    }

    /// <summary>What overcomes <see cref="ArmorDr"/>; <see cref="ReductionBypass.Nothing"/> when the cell names nothing.</summary>
    public static ReductionBypass ArmorDrBypass(World w, Creature c)
    {
        if (!c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return ReductionBypass.Nothing;
        var cell = Cell(w, armour, "ArmorDr").Split('/');
        return cell.Length > 1 && ReductionBypass.Parse(cell[1]) is { } bypass ? bypass : ReductionBypass.Nothing;
    }

    internal static string Cell(World w, Item? item, string column)
    {
        if (item == null || w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, column) < 0) return "";
        int row = Row(w, item);
        if (row == Unknown) return "";
        string cell = table.Get(row, column).Trim();
        return cell == "****" ? "" : cell;
    }

    static int CellNumber(World w, Item? item, string column) => int.TryParse(Cell(w, item, column), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;

    /// <summary>Request 581: <c>Hardness</c> and <c>HpInch</c> of the material row of the item (xMaterial), or null when the row names none. Used by sundering and object damage.</summary>
    public static (int Hardness, int HpInch)? Durability(World w, Item item) =>
        int.TryParse(Cell(w, item, "Hardness"), out int h) ? (h, CellNumber(w, item, "HpInch")) : null;

    /// <summary>Request 581: <c>AtkMod</c> of a weapon's material (bronze −1, bone and stone −2), added to the attack roll; plus 1 for a material that is always of masterwork make when no enhancement already gives it.</summary>
    public static int AtkMod(World w, Item? weapon, int enhancement) => CellNumber(w, weapon, "AtkMod") + (enhancement <= 0 && AlwaysMasterwork(w, weapon) ? 1 : 0);

    /// <summary>Request 581: <c>DmgMod</c> of a weapon's material (bronze −1, bone and stone −2, silver −1, targath −1); a number, negative takes damage off.</summary>
    public static int DmgMod(World w, Item? weapon) => CellNumber(w, weapon, "DmgMod");

    /// <summary>Request 581: <c>CritConfirm</c>, the bonus a weapon's material adds to the roll that confirms a critical hit (read by the data; not yet wired into the confirmation roll).</summary>
    public static int CritConfirm(World w, Item? weapon) => CellNumber(w, weapon, "CritConfirm");

    /// <summary>Request 581: <c>MasterworkMade</c> = 1, the material is always of masterwork make (darkwood, dragonhide, chitin ...): armour check −1, weapon attack +1, unless the item already carries the masterwork quality property.</summary>
    public static bool AlwaysMasterwork(World w, Item? item)
    {
        if (item == null || CellNumber(w, item, "MasterworkMade") != 1) return false;
        foreach (var p in item.Properties) if (p.Type == QualityProperty && p.DurationType == Inventory.ItemRules.DurationPermanent) return false;
        return true;
    }

    /// <summary>
    /// Request 581: <c>DrBypass</c> names what a blow of this weapon (or ammunition) counts as against damage reduction, <see cref="BlowTraits"/> names joined with + (silver, coldiron, adamantine, good, earth, magic ...).
    /// None for no row and for classic rules.
    /// </summary>
    public static BlowTraits Traits(World w, Item? item)
    {
        var traits = BlowTraits.None;
        foreach (var name in Cell(w, item, "DrBypass").Split(['+', ';', '|', ' '], StringSplitOptions.RemoveEmptyEntries))
            if (!name.All(char.IsDigit) && Enum.TryParse<BlowTraits>(name, true, out var t)) traits |= t;
        return traits;
    }

    /// <summary>One piece of the extra damage a material adds: a damage type (CombatK bits), dice and faces, or a flat sum.</summary>
    public readonly record struct Extra(int Type, int Dice, int Faces, int Flat);

    /// <summary>
    /// Requests 580, 581: <c>DmgAdd</c>, "type:amount;type:amount" extra damage of a weapon's material. Slashing, piercing or bludgeoning adds to the blow's own damage
    /// only when the weapon deals that kind (blue ice slashing +1); cold, fire, acid, electrical, sonic, divine, magical, negative are energy damage of that type; amount is a number or "NdM" (hellfrost 1d6 cold).
    /// </summary>
    public static IEnumerable<Extra> DmgAdd(World w, Item? weapon, int weaponKinds) => ParseDmgAdd(Cell(w, weapon, "DmgAdd"), weaponKinds);

    /// <summary>A "type:amount;type:amount" cell read as extra damage (also fork_elembound's DmgAdd).</summary>
    public static IEnumerable<Extra> ParseDmgAdd(string cell, int weaponKinds)
    {
        foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0) continue;
            int type = part[..colon].ToLowerInvariant() switch
            {
                "slashing" => Combat.CombatK.DamageSlashing, "piercing" => Combat.CombatK.DamagePiercing, "bludgeoning" => Combat.CombatK.DamageBludgeoning,
                "cold" => Combat.CombatK.DamageCold, "fire" => Combat.CombatK.DamageFire, "acid" => Combat.CombatK.DamageAcid,
                "electrical" => Combat.CombatK.DamageElectrical, "sonic" => Combat.CombatK.DamageSonic, "divine" => Combat.CombatK.DamageDivine,
                "magical" => Combat.CombatK.DamageMagical, "negative" => Combat.CombatK.DamageNegative, _ => -1,
            };
            if (type < 0 || (type & Combat.CombatK.PhysicalDamage) != 0 && (weaponKinds & type) == 0) continue;
            string amount = part[(colon + 1)..];
            int d = amount.IndexOf('d');
            if (d > 0 && int.TryParse(amount.AsSpan(0, d), out int dice) && int.TryParse(amount.AsSpan(d + 1), out int faces)) yield return new(type, dice, faces, 0);
            else if (int.TryParse(amount, out int flat)) yield return new(type, 0, 0, flat);
        }
    }

    /// <summary>Request 581: <c>AcMod</c>, armour class an armour's material adds (wildwood −1). Added to the armour part.</summary>
    public static int AcMod(World w, Item? armour) => CellNumber(w, armour, "AcMod");

    /// <summary>Request 580: <c>ColdSave</c> = 1 on a worn item (blue ice armour): −1 to Reflex saves and to initiative unless the wearer resists or is immune to cold (by item) or has Cold Endurance.</summary>
    public static int ColdPenalty(World w, Creature c)
    {
        if (w.ClassicRules || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "ColdSave") < 0) return 0;
        bool worn = false;
        foreach (var item in c.Equipment.Values) if (CellNumber(w, item, "ColdSave") > 0) worn = true;
        if (!worn) return 0;
        int cold = Combat.CombatK.DamageCold;
        if (ItemPropertyRules.ItemDamageImmunity(w, c, cold) > 0 || ItemPropertyRules.ItemDamageResistance(w, c, cold) > 0
            || CreatureRules.HasFeat(w, c, ForkWeatherSystem.ColdEndurance)) return 0;
        return 1;
    }

    /// <summary>Request 580: <c>ColdArcaneFree</c> = 1 on the worn armour: casting a spell with the cold descriptor takes no arcane failure from the armour.</summary>
    public static bool ColdArcaneFree(World w, Creature c, int descriptors) =>
        (descriptors & ColdDescriptor) != 0 && !w.ClassicRules && c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) && CellNumber(w, armour, "ColdArcaneFree") > 0;

    const int ColdDescriptor = 0x8;

    // ------------------------------------------------------------------ request 581 (armour and save columns)

    /// <summary>Request 581: <c>CritDefense</c>, armour class a worn item's material adds against the roll that confirms a critical hit against its wearer (heartwire +2). Summed over what is worn.</summary>
    public static int CritDefense(World w, Creature c)
    {
        if (w.ClassicRules || c.Equipment.Count == 0 || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "CritDefense") < 0) return 0;
        int total = 0;
        foreach (var item in c.Equipment.Values.Distinct()) total += CellNumber(w, item, "CritDefense");
        return total;
    }

    static readonly Dictionary<string, int> SaveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mind"] = NwRules.SaveTypeMind, ["poison"] = NwRules.SaveTypePoison, ["disease"] = NwRules.SaveTypeDisease, ["fear"] = NwRules.SaveTypeFear,
        ["sonic"] = NwRules.SaveTypeSonic, ["acid"] = NwRules.SaveTypeAcid, ["fire"] = NwRules.SaveTypeFire, ["electricity"] = NwRules.SaveTypeElectricity,
        ["cold"] = NwRules.SaveTypeCold, ["death"] = NwRules.SaveTypeDeath, ["spell"] = NwRules.SaveTypeSpell, ["evil"] = NwRules.SaveTypeEvil,
        ["good"] = NwRules.SaveTypeGood, ["law"] = NwRules.SaveTypeLaw, ["chaos"] = NwRules.SaveTypeChaos, ["paralysis"] = NwRules.SaveTypeParalysis,
        ["negative"] = NwRules.SaveTypeNegative, ["positive"] = NwRules.SaveTypePositive, ["divine"] = NwRules.SaveTypeDivine, ["trap"] = NwRules.SaveTypeTrap,
    };

    /// <summary>
    /// Request 581: <c>SaveBonus</c> of worn items' materials, "type:n;type:n": the type is a saving throw (<c>fort</c>, <c>ref</c>, <c>will</c>: that save against anything) or a
    /// save type (<c>spell</c>, <c>disease</c>, <c>sonic</c>, <c>evil</c> ...: any save of that kind; <c>all</c>: every save). The bonuses of one type are not stacked among
    /// items (the best of each counts), as the unnamed bonuses of the same source aren't.
    /// </summary>
    public static int SaveBonus(World w, Creature c, int save, int saveType)
    {
        if (w.ClassicRules || c.Equipment.Count == 0 || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "SaveBonus") < 0) return 0;
        var best = new Dictionary<string, int>();
        foreach (var item in c.Equipment.Values.Distinct())
            foreach (var part in Cell(w, item, "SaveBonus").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0 || !int.TryParse(part.AsSpan(colon + 1), out int n)) continue;
                string kind = part[..colon].ToLowerInvariant();
                bool applies = kind switch
                {
                    "all" => true, "fort" => save == NwRules.SaveFort, "ref" or "reflex" => save == NwRules.SaveReflex, "will" => save == NwRules.SaveWill,
                    _ => saveType != NwRules.SaveTypeAll && SaveNames.TryGetValue(kind, out int type) && type == saveType,
                };
                if (applies && n > best.GetValueOrDefault(kind)) best[kind] = n;
            }
        return best.Values.Sum();
    }

    /// <summary>Request 584 (c): <c>DragonImmune</c> = 1 on a worn item's material (dragonhide): the wearer is wholly immune to the energy of the dragon the hide came from (the item's local string OW_DRAGON_ENERGY, "fire", "cold", "acid", "electrical", "sonic"). 0 or 100 (percent) for the damage type asked.</summary>
    public static int DragonImmunityPercent(World w, GameObject o, int damageType)
    {
        if (w.ClassicRules || o is not Creature c || c.Equipment.Count == 0 || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "DragonImmune") < 0) return 0;
        foreach (var item in c.Equipment.Values.Distinct())
        {
            if (CellNumber(w, item, "DragonImmune") != 1) continue;
            int type = item.Locals.Strings.GetValueOrDefault(ForkDragonParts.EnergyLocal, "").ToLowerInvariant() switch
            {
                "fire" => Combat.CombatK.DamageFire, "cold" => Combat.CombatK.DamageCold, "acid" => Combat.CombatK.DamageAcid,
                "electrical" or "electricity" => Combat.CombatK.DamageElectrical, "sonic" => Combat.CombatK.DamageSonic, _ => 0,
            };
            if (type != 0 && (damageType & type) != 0) return 100;
        }
        return 0;
    }

    /// <summary>Request 584 (b): <c>NonMagic</c> = 1 on the item's material (dragoncraft pieces are mundane): an Antimagic Field and the like don't touch it. Scripts and rules ask it before suppressing an item.</summary>
    public static bool NonMagic(World w, Item item) => CellNumber(w, item, "NonMagic") == 1 || item.Locals.Ints.GetValueOrDefault("OW_NONMAGIC") != 0;

    /// <summary>Request 581: <c>EnergyResist</c>, the resistance to each of acid, cold, electricity, fire and sonic damage a worn item's material gives (dragoncraft 5). The best counts.</summary>
    public static int EnergyResist(World w, GameObject o, int damageType)
    {
        const int Energy = Combat.CombatK.DamageAcid | Combat.CombatK.DamageCold | Combat.CombatK.DamageElectrical | Combat.CombatK.DamageFire | Combat.CombatK.DamageSonic;
        if (w.ClassicRules || o is not Creature c || (damageType & Energy) == 0 || c.Equipment.Count == 0 || Sheet(w) is not { } table || Array.IndexOf(table.Columns, "EnergyResist") < 0) return 0;
        int best = 0;
        foreach (var item in c.Equipment.Values.Distinct()) best = Math.Max(best, CellNumber(w, item, "EnergyResist"));
        return best;
    }

    /// <summary>
    /// What working the material adds to the Craft DC (columns <c>CraftDcAdd</c>, for weapons and other items, and <c>CraftDcAddArmor</c>, for armour and shields;
    /// empty = 0; Eberron Campaign Setting ch.3 "Skills": byeshk +5 weapons and other items, +8 armour and shields). 0 under the classic rules or for a material the table doesn't list.
    /// For the crafting flows that roll a Craft check (mundane work, U); magic item making (ItemMaterials.Apply) has no such check.
    /// </summary>
    public static int CraftDcAdd(World w, string label, bool armorOrShield)
    {
        if (w.ClassicRules || Sheet(w) is not { } table) return 0;
        for (int row = 0; row < table.RowCount; row++)
            if (string.Equals(table.Get(row, "Label").Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase))
                return Number(table, row, armorOrShield ? "CraftDcAddArmor" : "CraftDcAdd");
        return 0;
    }

    static int Number(TwoDA table, int row, string column, int fallback = 0)
    {
        if (Array.IndexOf(table.Columns, column) < 0) return fallback;
        string cell = table.Get(row, column).Trim();
        return cell.Length == 0 || cell == "****" ? fallback
            : int.TryParse(cell, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : fallback;
    }
}
