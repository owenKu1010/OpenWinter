using System.Globalization;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Inventory;

/// <summary>Item rules read from baseitems.2da and the item property tables: stacking, slots, weight, AC and value.</summary>
public sealed class ItemRules
{
    public const int BaseItemInvalid = 256, BaseItemArmor = 16, BaseItemGold = 76;
    public const int PropAcBonus = 1, PropEnhancement = 6, PropCastSpell = 15, PropWeightReduction = 11, PropAttackBonus = 56,
        PropContainerWeight = 32, PropWeightIncrease = 81;
    public const int DurationPermanent = 2;

    /// <summary>baseitems.2da's spell scroll row; the original keys scroll behaviour (preparation, icon) by this id.</summary>
    public const int SpellScrollBaseItem = 75;

    /// <summary>Preparation style of an item cast; eligibility and resource use are independent.</summary>
    public enum SpellItemStyle { Ordinary, Potion, Scroll, CraftedScroll }

    /// <summary>
    /// Native preparation is keyed by base-item ID: custom clones retain ordinary casting.
    /// Crafted scrolls (105) do not share scroll 75's two-second preparation; crafted wands
    /// (106), rods, staves and custom rows use the ordinary item phase. Use restrictions
    /// and the need to equip are separate, table-driven rules.
    /// </summary>
    public static SpellItemStyle SpellStyle(int baseItem) => baseItem switch
    {
        49 or 104 => SpellItemStyle.Potion,
        SpellScrollBaseItem => SpellItemStyle.Scroll,
        105 => SpellItemStyle.CraftedScroll,
        _ => SpellItemStyle.Ordinary,
    };

    public static bool IsPotion(int baseItem) => SpellStyle(baseItem) == SpellItemStyle.Potion;

    readonly World _world;
    public ItemRules(World world) { _world = world; }

    TwoDA BaseItems => _world.Resources.TwoDA("baseitems");

    bool Valid(int baseItem) => baseItem >= 0 && baseItem < BaseItems.RowCount && BaseItems.Get(baseItem, "label").Length > 0;

    /// <summary>Largest stack for a base item (baseitems Stacking), at least 1.</summary>
    public int MaxStack(int baseItem) => Valid(baseItem) ? Math.Max(1, BaseItems.GetInt(baseItem, "Stacking", 1)) : 1;

    /// <summary>EquipableSlots bit mask (slot bits as in <see cref="EquipSlot"/>).</summary>
    public int EquipableSlots(int baseItem)
    {
        if (!Valid(baseItem)) return 0;
        var s = BaseItems.Get(baseItem, "EquipableSlots");
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    public bool IsContainer(int baseItem) => Valid(baseItem) && BaseItems.GetInt(baseItem, "Container") == 1;
    public bool IsRangedWeapon(int baseItem) => Valid(baseItem) && !BaseItems.IsEmpty(baseItem, "RangedWeapon");
    public int WeaponType(int baseItem) => Valid(baseItem) ? BaseItems.GetInt(baseItem, "WeaponType") : 0;
    public int WeaponWield(int baseItem) => Valid(baseItem) ? BaseItems.GetInt(baseItem, "WeaponWield") : 0;
    public int WeaponSize(int baseItem) => Valid(baseItem) ? BaseItems.GetInt(baseItem, "WeaponSize") : 0;

    /// <summary>A hand-held weapon (melee or ranged), not a shield, torch or creature weapon.</summary>
    public bool IsWeapon(int baseItem) =>
        Valid(baseItem) && WeaponType(baseItem) > 0 && (EquipableSlots(baseItem) & EquipSlot.RightHand) != 0 && WeaponWield(baseItem) != 9;

    /// <summary>
    /// A creature can wield this item (anything that isn't a weapon): a weapon at most one size larger than the creature
    /// (baseitems WeaponSize against CREATURE_SIZE_*) and at most two smaller. Measured on nwserver (parity suite
    /// combat_equip): a large ogre or hill giant can't take a dagger, a huge giant nothing below size 3.
    /// </summary>
    public bool FitsWielder(int baseItem, int creatureSize) =>
        !IsWeapon(baseItem) || (WeaponSize(baseItem) <= creatureSize + 1 && WeaponSize(baseItem) >= creatureSize - 2);

    /// <summary>Needs both hands for this creature (bows, crossbows, polearms, double weapons, or too big).
    /// 猴爪让这类「太大才双手」的武器不占副手；副手真的拿了东西才按单手结算（UsesMonkeyGrip）。</summary>
    public bool IsTwoHanded(int baseItem, Creature c) =>
        IsWeapon(baseItem) && !global::OpenWinter.Game.Rules.ForkWeaponRange.OneHanded(_world, baseItem) && Combat.TwoHandedWeapons.NeedsBothHands(_world, baseItem, c.WieldSize,
            Combat.TwoHandedWeapons.HasMonkeyGrip(_world, c));

    /// <summary>Average damage of one hit with the base weapon, plus enhancement and damage bonus properties (for ActionEquipMostDamaging*).</summary>
    public float AverageDamage(Item item)
    {
        if (!Valid(item.BaseItem)) return 0;
        int dice = BaseItems.GetInt(item.BaseItem, "NumDice"), die = BaseItems.GetInt(item.BaseItem, "DieToRoll");
        float avg = dice * (die + 1) / 2f;
        avg += Enhancement(item);
        foreach (var p in item.Properties)
            if (p.Type == 16) avg += DamageCost(p.CostTableValue); // ITEM_PROPERTY_DAMAGE_BONUS
        return avg;
    }

    static float DamageCost(int costValue) => costValue switch
    {
        // IPRP_DAMAGECOST rows: 1..5 flat, then dice; approximate the average.
        <= 5 => costValue,
        6 => 3.5f,
        7 => 7,
        8 => 10.5f,
        9 => 14,
        10 => 6,
        11 => 4.5f,
        12 => 4,
        13 => 9,
        14 => 5.5f,
        _ => costValue - 10,
    };

    /// <summary>Highest enhancement bonus on a weapon (unconditional only).</summary>
    public int Enhancement(Item item)
    {
        int best = 0;
        foreach (var p in item.Properties)
            if (p.Type == PropEnhancement) best = Math.Max(best, p.CostTableValue);
        return best;
    }

    /// <summary>Whether itemprops.2da lets a property type go on a base item (the base item's PropColumn).</summary>
    public bool AllowsProperty(int baseItem, int type)
    {
        var t = _world.Resources.TwoDA("itemprops");
        if (type < 0 || type >= t.RowCount) return false;
        // Rows without a PropColumn (deleted and padding rows) take anything.
        if (baseItem < 0 || baseItem >= BaseItems.RowCount || !int.TryParse(BaseItems.Get(baseItem, "PropColumn"), out int col)) return true;
        return col >= 0 && col < t.Columns.Length && t.GetInt(type, t.Columns[col], 0) == 1;
    }

    /// <summary>Inventory grid footprint in cells (InvSlotWidth x InvSlotHeight, at least 1 x 1).</summary>
    public (int W, int H) Footprint(int baseItem) => Valid(baseItem)
        ? (Math.Max(1, BaseItems.GetInt(baseItem, "InvSlotWidth", 1)), Math.Max(1, BaseItems.GetInt(baseItem, "InvSlotHeight", 1)))
        : (1, 1);

    /// <summary>Inventory grid cells the item takes (InvSlotWidth x InvSlotHeight).</summary>
    public int Cells(int baseItem) => Valid(baseItem)
        ? Math.Max(1, BaseItems.GetInt(baseItem, "InvSlotWidth", 1)) * Math.Max(1, BaseItems.GetInt(baseItem, "InvSlotHeight", 1))
        : 1;

    /// <summary>Store panel for a base item, as a UTM StoreList category id (0 armour, 1 misc, 2 potions, 3 rings, 4 weapons).</summary>
    public int StorePanel(int baseItem)
    {
        if (!Valid(baseItem)) return 1;
        // baseitems StorePanel numbers weapons 1 and miscellaneous 4; the store lists swap those two.
        return BaseItems.GetInt(baseItem, "StorePanel", 4) switch { 0 => 0, 1 => 4, 2 => 2, 3 => 3, _ => 1 };
    }

    /// <summary>Placement cue: armor uses its physical base AC, unaffected by magical AC bonuses.</summary>
    public string InventorySound(Item item)
    {
        // Native armor keeps these resources even when inventorysnds row4 is redirected.
        if (item.BaseItem == BaseItemArmor)
            return BaseAC(item) switch
            {
                <= 1 => "it_materialcloth",
                <= 3 => "it_armorleather",
                <= 5 => "it_armorchain",
                _ => "it_armorplate",
            };
        int row = BaseItems.GetInt(item.BaseItem, "InvSoundType", -1);
        return _world.Resources.TwoDA("inventorysnds").Get(row, "InventorySound");
    }

    // ----- armour class -----

    /// <summary>
    /// Base AC of armour (its fork_armor.2da kind, or else the ACBONUS of its torso part in parts_chest) or a shield
    /// (baseitems BaseAC).
    /// </summary>
    public int BaseAC(Item item)
    {
        if (item.BaseItem == BaseItemArmor)
        {
            if (global::OpenWinter.Game.Rules.ForkArmor.Ac(_world, item) is var kind
                && kind != global::OpenWinter.Game.Rules.ForkArmor.Unknown) return kind;
            int torso = (int)CreatureFactory.Wide(item.Template, "ArmorPart_Torso");
            return (int)_world.Resources.TwoDA("parts_chest").GetFloat(torso, "ACBONUS");
        }
        return Valid(item.BaseItem) ? BaseItems.GetInt(item.BaseItem, "BaseAC") : 0;
    }

    /// <summary>
    /// GetItemACValue: base AC plus every unconditional AC bonus property, added up (temporary ones too);
    /// decreased AC and AC versus something don't count.
    /// </summary>
    public int ACValue(Item item)
    {
        int ac = BaseAC(item);
        foreach (var p in item.Properties)
            if (p.Type == PropAcBonus) ac += p.CostTableValue;
        return ac;
    }

    // ----- weight -----

    /// <summary>
    /// GetWeight of an item in tenths of a pound: the base weight (armour by AC) times any base weight reduction,
    /// plus any weight increase, times the stack, plus container contents (less the container's weight reduction).
    /// </summary>
    public int WeightTenths(Item item) => WeightTenths(item, 0);

    int WeightTenths(Item item, int depth)
    {
        float unit;
        if (item.BaseItem == BaseItemArmor) unit = ArmourWeightTenths(item);
        else if (ShieldWeightTenths(item) is var shieldWeight && shieldWeight >= 0) unit = shieldWeight;
        else if (global::OpenWinter.Game.Rules.ForkWeaponKind.WeightTenths(_world, item) is var kindWeight && kindWeight >= 0) unit = kindWeight;
        else if (Valid(item.BaseItem)) unit = BaseItems.GetInt(item.BaseItem, "TenthLBS") * global::OpenWinter.Game.Rules.ForkWeaponRange.WeightFactor(_world, item.BaseItem, _world.Inventory.Owner(item) as Creature);
        else unit = 0;
        // Spikes bolted to the armour or the shield weigh five pounds more (PHB "Armor Spikes", "Shield Spikes").
        if (global::OpenWinter.Game.Rules.ForkGear.ExtraWeightTenths(_world, item.Template) is var extra && extra > 0) unit += extra;
        float containerReduction = 0, reduced = 1;
        foreach (var p in item.Properties)
        {
            // Several reductions don't combine: the strongest applies.
            if (p.Type == PropWeightReduction) reduced = Math.Min(reduced, CostTableFloat(p, "Value", 1));
            else if (p.Type == PropWeightIncrease) unit += _world.Resources.TwoDA("iprp_weightinc").GetInt(p.Param1Value, "Value", 0);
            else if (p.Type == PropContainerWeight) containerReduction = Math.Max(containerReduction, CostTableFloat(p, "Value", 0));
        }
        unit *= reduced;
        unit = unit * global::OpenWinter.Game.Rules.ForkMithral.WeightPct(_world, item) / 100;   // request 419: mithral weighs half
        if (item.WeightOverride >= 0) unit = item.WeightOverride;
        long total = (long)unit * Math.Max(1, item.StackSize);
        if (item.Inventory.Count > 0 && depth < 4)
        {
            long contents = item.Inventory.Sum(i => (long)WeightTenths(i, depth + 1));
            total += contents - (long)(contents * Math.Clamp(containerReduction, 0f, 1f));
        }
        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>
    /// Weight of a piece of body armour in tenths of a pound: its fork_armor.2da kind when that says, and otherwise the
    /// armor.2da row its AC points at.
    /// </summary>
    int ArmourWeightTenths(Item item)
    {
        int said = global::OpenWinter.Game.Rules.ForkArmor.WeightTenths(_world, item);
        return said != global::OpenWinter.Game.Rules.ForkArmor.Unknown
            ? said
            : _world.Resources.TwoDA("armor").GetInt(BaseAC(item), "WEIGHT", 0);
    }

    /// <summary>
    /// Weight of a shield in tenths of a pound: its fork_shield.2da kind when that says, and otherwise its base item's.
    /// -1 when this is not a shield at all (nothing else in baseitems has an AC).
    /// </summary>
    int ShieldWeightTenths(Item item)
    {
        if (!Valid(item.BaseItem) || BaseItems.GetInt(item.BaseItem, "BaseAC") <= 0) return -1;
        int said = global::OpenWinter.Game.Rules.ForkShield.WeightTenths(_world, item);
        return said != global::OpenWinter.Game.Rules.ForkShield.Unknown ? said : BaseItems.GetInt(item.BaseItem, "TenthLBS");
    }

    /// <summary>Base price of a shield: its fork_shield.2da kind when that says, else its base item's; -1 when not a shield.</summary>
    float ShieldCost(Item item)
    {
        if (!Valid(item.BaseItem) || BaseItems.GetInt(item.BaseItem, "BaseAC") <= 0) return -1;
        int said = global::OpenWinter.Game.Rules.ForkShield.Cost(_world, item);
        return said != global::OpenWinter.Game.Rules.ForkShield.Unknown ? said : BaseItems.GetFloat(item.BaseItem, "BaseCost");
    }

    /// <summary>
    /// What the item's special material (fork_material.2da) adds to its base price: a flat sum by armour weight class, shield
    /// or weapon, plus a sum per pound where the book prices it that way. Zero for ordinary iron and for the classic rules.
    /// </summary>
    float MaterialPrice(Item item)
    {
        var rules = global::OpenWinter.Game.Rules.ForkMaterial.Row(_world, item);
        if (rules == global::OpenWinter.Game.Rules.ForkMaterial.Unknown || _world.ClassicRules) return 0;
        if (item.BaseItem == BaseItemArmor)
        {
            int ac = BaseAC(item), tenths = ArmourWeightTenths(item);
            string kind = global::OpenWinter.Game.Rules.ForkArmor.Kind(_world, item);
            string column = kind.Length > 0 ? (kind.StartsWith("l", StringComparison.OrdinalIgnoreCase) ? "Light" : kind.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "Medium" : "Heavy")
                : ac <= 3 ? "Light" : ac <= 5 ? "Medium" : "Heavy";
            return global::OpenWinter.Game.Rules.ForkMaterial.PriceAdded(_world, item, column, tenths / 10);
        }
        if (ShieldWeightTenths(item) is var shield && shield >= 0)
            return global::OpenWinter.Game.Rules.ForkMaterial.PriceAdded(_world, item, "Shield", shield / 10);
        // Request 481: ammunition pays the material's AmmoAdd a piece when it names one, not the weapon sum (adamantine: 3,000 for a weapon, 60 for an arrow).
        if (IsAmmunition(item.BaseItem) && global::OpenWinter.Game.Rules.ForkMaterial.AmmoAdd(_world, item) > 0) return 0;
        int pounds = Valid(item.BaseItem) ? BaseItems.GetInt(item.BaseItem, "TenthLBS") / 10 : 0;
        return global::OpenWinter.Game.Rules.ForkMaterial.PriceAdded(_world, item, "Weapon", pounds);
    }

    /// <summary>A column of the property's itempropdef cost table at its cost table value.</summary>
    float CostTableFloat(ItemProperty p, string column, float fallback)
    {
        int table = _world.Resources.TwoDA("itempropdef").GetInt(p.Type, "CostTableResRef", 0);
        var costTables = _world.Resources.TwoDA("iprp_costtable");
        if (table <= 0 || table >= costTables.RowCount) return fallback;
        return _world.Resources.TwoDA(costTables.Get(table, "Name")).GetFloat(p.CostTableValue, column, fallback);
    }

    /// <summary>
    /// Total carried weight of a creature in tenths of a pound (inventory and equipment; while polymorphed, the
    /// equipment it put away still weighs and the form's items don't).
    /// </summary>
    public int CarriedTenths(Creature c) =>
        (int)Math.Min(int.MaxValue, c.Inventory.Sum(i => (long)WeightTenths(i))
            + global::OpenWinter.Game.Rules.EffectSystem.OwnEquipment(c).Sum(kv => (long)WeightTenths(kv.Value)));

    /// <summary>
    /// The Strength that sets carrying capacity: the score with its effects, or a form's Strength while polymorphed
    /// (visual scene polymorphpc: the Rakshasa's 17 gives 173 lbs where the player's own 10 gave 86). Effects count
    /// (encumberdrive: Strength 10 raised to 14 carries 100 lbs unencumbered, lowered to 6 is encumbered at 65).
    /// </summary>
    public int CarryStrength(Creature c) => global::OpenWinter.Game.Rules.CreatureRules.AbilityScore(_world, c, 0);

    /// <summary>
    /// 0 = normal, 1 = encumbered, 2 = overloaded (encumbrance.2da by strength; values are tenths of a pound). The load
    /// weighs what gravity makes it where she is (接口 168: twice in heavy, half in light, nothing in none); the items'
    /// own weights stay.
    /// </summary>
    public int Encumbrance(Creature c)
    {
        var t = _world.Resources.TwoDA("encumbrance");
        int str = Math.Clamp(CarryStrength(c), 0, Math.Max(0, t.RowCount - 1));
        int carried = (int)Math.Min(int.MaxValue, CarriedTenths(c) * (double)global::OpenWinter.Game.Rules.ForkGravity.WeightFactor(_world, c));
        int normal = t.GetInt(str, "Normal", int.MaxValue), heavy = t.GetInt(str, "Heavy", int.MaxValue);
        var (moreNormal, moreHeavy) = global::OpenWinter.Game.Rules.ForkPartyCarry.Extra(_world, c);   // W011, opt-in
        normal = (int)Math.Min(int.MaxValue, (long)normal + moreNormal); heavy = (int)Math.Min(int.MaxValue, (long)heavy + moreHeavy);
        return carried > heavy ? 2 : carried > normal ? 1 : 0;
    }

    // ----- value -----

    /// <summary>
    /// GetGoldPieceValue, as the original prices items (single precision throughout):
    /// <c>unit = int((BaseCost + int(1000 * Multiplier^2) - int(1000 * NegMultiplier^2) + int(SpellCosts)) * ItemMultiplier) + AddCost</c>,
    /// where each property costs (itempropdef Cost, or the subtype's Cost when that is blank) * the cost table
    /// value's Cost. Unidentified items are worth int(BaseCost * ItemMultiplier). A full stack is worth at least
    /// 1 and smaller stacks their share of it; plot items and creature items are worth 0.
    /// </summary>
    public int GoldValue(Item item)
    {
        if (item.HeldValue is { } held && item.HeldAt == _world.Time) return held;
        if (item.Plot || IsCreatureItem(item.BaseItem)) return 0;
        int maxStack = MaxStack(item.BaseItem);
        long unit = (item.BaseValueOverride ?? (long)UnitValue(item, item.Identified)) + (item.Identified ? item.AddCost : 0);
        long full = Math.Max(1, unit * maxStack);
        return (int)Math.Clamp(full * Math.Max(1, item.StackSize) / maxStack, 0, int.MaxValue);
    }

    /// <summary>Arrows, bolts and bullets: what goes in the ammunition slots.</summary>
    public bool IsAmmunition(int baseItem) => Valid(baseItem) && (EquipableSlots(baseItem) & (EquipSlot.Arrows | EquipSlot.Bolts | EquipSlot.Bullets)) != 0;

    /// <summary>Creature weapons, hides and the like: base items only creature slots take.</summary>
    public bool IsCreatureItem(int baseItem)
    {
        const int creatureSlots = EquipSlot.CreatureLeft | EquipSlot.CreatureRight | EquipSlot.CreatureBite | EquipSlot.CreatureArmour;
        int slots = EquipableSlots(baseItem);
        return (slots & creatureSlots) != 0 && (slots & ~creatureSlots) == 0;
    }

    /// <summary>Value of one unit, before AddCost; without properties when <paramref name="includeProperties"/> is false (unidentified).</summary>
    public double UnitValue(Item item, bool includeProperties)
    {
        if (!Valid(item.BaseItem)) return 0;
        float baseCost;
        if (item.BaseItem == BaseItemArmor)
        {
            int said = global::OpenWinter.Game.Rules.ForkArmor.Cost(_world, item);
            baseCost = said != global::OpenWinter.Game.Rules.ForkArmor.Unknown
                ? said
                : _world.Resources.TwoDA("armor").GetFloat(BaseAC(item), "COST");
        }
        else if (ShieldCost(item) is var shieldCost && shieldCost >= 0) baseCost = shieldCost;
        else if (global::OpenWinter.Game.Rules.ForkWeaponKind.Cost(_world, item) is var kindCost && kindCost >= 0) baseCost = kindCost;
        else baseCost = BaseItems.GetFloat(item.BaseItem, "BaseCost");
        // Request 481: a material that costs a multiple of the normal price multiplies the base price (and, where the book says so, the masterwork
        // surcharge with it); what the gear, the material's flat sums and the enchantment cost are added after.
        int mult = global::OpenWinter.Game.Rules.ForkMaterial.PriceMultPct(_world, item);
        if (mult != 100)
        {
            bool ammo = IsAmmunition(item.BaseItem);
            float masterwork = global::OpenWinter.Game.Rules.ForkMaterial.MultiplyMasterwork(_world, item)
                ? ammo ? global::OpenWinter.Game.Rules.ForkMaterial.MasterworkAmmunition
                : item.BaseItem == BaseItemArmor || ShieldCost(item) >= 0 ? global::OpenWinter.Game.Rules.ForkMaterial.MasterworkArmour
                : global::OpenWinter.Game.Rules.ForkMaterial.MasterworkWeapon : 0;
            baseCost = (baseCost + masterwork) * mult / 100f;
        }
        baseCost += global::OpenWinter.Game.Rules.ForkGear.ExtraCost(_world, item.Template);
        float itemMult = BaseItems.GetFloat(item.BaseItem, "ItemMultiplier", 0);
        // Request 481: what the material adds in gold (the book's sums: +3,000 for an adamantine weapon, +50 gp a pound, an arrow's 60) is added to the price
        // the base item's multiplier has given, not multiplied by it.
        int ammoAdd = (IsAmmunition(item.BaseItem) ? global::OpenWinter.Game.Rules.ForkMaterial.AmmoAdd(_world, item) : 0) + (int)MaterialPrice(item);
        if (!includeProperties) return Math.Max(0, (int)(baseCost * itemMult)) + ammoAdd;
        float pos = 0, neg = 0;
        // Cast spell costs: the most expensive counts in full, one other at 75%, the rest at 50%. The 75% one is
        // the dearest seen while it wasn't the most expensive so far (a property that later loses first place drops to 50%).
        float best = 0, second = 0, rest = 0;
        int charges = item.PricedCharges ??= item.Charges; // the first read after a change fixes the value
        // RemoveItemProperty takes the property off only once the running script ends: until then a reprice
        // (AddItemProperty, SetIdentified) still counts it (items_value_charges: a stripped stock wand given a new
        // spell is worth both spells until the script returns).
        var props = item.RemovedProperties is { } removed && item.HeldAt == _world.Time
            ? removed.Concat(item.Properties) : item.Properties;
        foreach (var p in props)
        {
            if (p.DurationType != DurationPermanent || Combat.KensaiRules.IsPower(p)) continue;   // worth nothing to anyone else
            float cost = PropertyCost(p);
            if (p.Type == PropCastSpell)
            {
                // Charge-based uses (iprp_chargecost rows 2-6) scale with the charges the item had when priced.
                if (p.CostTableValue is >= 2 and <= 6) cost *= Nwnx.Plugins.NwnxTweaks.Of(_world).ChargeCostMultiplier(charges);
                if (cost > best) { rest += best * 0.5f; best = cost; }
                else if (cost > second) { rest += second * 0.5f; second = cost; }
                else rest += cost * 0.5f;
            }
            else if (cost >= 0) pos += cost;
            else neg -= cost;
        }
        int quadratic = (int)(1000f * (pos * pos)) - (int)(1000f * (neg * neg));
        int spells = (int)(best + second * 0.75f + rest);
        // A material that costs more for being enchanted (cold iron, kheferu: +2,000) adds it when the item carries a magical property.
        if (props.Any(p => p.DurationType == DurationPermanent && !Combat.OccultSlayerRules.IsMundane(p.Type))) ammoAdd += global::OpenWinter.Game.Rules.ForkMaterial.MagicAdd(_world, item);
        return Math.Max(0, (int)((baseCost + quadratic + spells) * itemMult)) + ammoAdd;
    }

    /// <summary>Cost contribution of one item property (negative for penalties).</summary>
    public float PropertyCost(ItemProperty p)
    {
        var def = _world.Resources.TwoDA("itempropdef");
        if (p.Type < 0 || p.Type >= def.RowCount) return 0;
        // The property's own cost, or (when itempropdef leaves it blank) the subtype's cost.
        float propCost = 0;
        if (!def.IsEmpty(p.Type, "Cost")) propCost = def.GetFloat(p.Type, "Cost");
        else if (def.Get(p.Type, "SubTypeResRef") is { Length: > 0 } subTable)
        {
            var t = _world.Resources.TwoDA(subTable);
            if (t.ColumnIndex("Cost") >= 0) propCost = t.GetFloat(p.SubType, "Cost");
        }
        // The cost table is itempropdef's, whatever the property itself names (some blueprints store another).
        float valueCost = 1;
        var costTables = _world.Resources.TwoDA("iprp_costtable");
        int table = def.GetInt(p.Type, "CostTableResRef", 0);
        if (table > 0 && table < costTables.RowCount)
        {
            var t = _world.Resources.TwoDA(costTables.Get(table, "Name"));
            if (t.ColumnIndex("Cost") >= 0) valueCost = t.GetFloat(p.CostTableValue, "Cost");
        }
        return propCost * valueCost;
    }
}
