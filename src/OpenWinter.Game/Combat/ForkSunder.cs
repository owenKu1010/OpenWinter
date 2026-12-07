using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Hardness and hit points of weapons and shields, and what wears them down (tabletop rules only; SRD "Sunder", "Smashing an
/// Object" and "Damaged Objects"). A damaged item works as before until its hit points are gone; then it is destroyed.
/// The damage an item has taken is kept in its local variable <see cref="DamageLocal"/>, so it is saved with the item.
/// A module may list base items in fork_itemhp.2da (BaseItem, Hardness, HP) to set their numbers outright.
/// </summary>
public static class ForkSunder
{
    public const string DamageLocal = "OW_ITEM_DAMAGE";
    /// <summary>Item local int 1: when destroyed it stays as its remains (<see cref="RuinedLocal"/>) instead of vanishing.</summary>
    public const string KeepRemainsLocal = "OW_KEEP_REMAINS";
    /// <summary>Item local int 1: broken to pieces; can't be equipped until repaired. Its properties and UUID stay.</summary>
    public const string RuinedLocal = "OW_ITEM_RUINED";
    /// <summary>Item local string: the UUID of the only creature whose repair mends it (a signature weapon's remains).</summary>
    public const string RepairOnlyLocal = "OW_REPAIR_ONLY";
    /// <summary>Module local string: a script run on every item destroyed this way (OBJECT_SELF the item), just before it goes.</summary>
    public const string DestroyedScriptLocal = "OW_ON_ITEM_DESTROYED";

    public static bool Ruined(Item item) => item.Locals.Ints.GetValueOrDefault(RuinedLocal) != 0;

    public enum Build { None, Blade, Hafted, MetalHafted, Launcher, LightShield, HeavyShield, TowerShield }
    /// <summary>The tabletop's three grips, which set an item's hit points.</summary>
    public enum Grip { Light, OneHanded, TwoHanded }

    public readonly record struct Durability(int Hardness, int HitPoints);

    // baseitems.2da rows. Weapons with a handle of wood; every other slashing or piercing weapon is a blade, and every
    // other bludgeoning one hafted too.
    static readonly HashSet<int> HaftedItems = [2, 10, 18, 33, 38, 40, 55, 58, 60, 63, 92, 95, 108, 111, 115, 116, 213, 214];
    /// <summary>Maces: the only weapons taken as hafted in metal (the table doesn't name them).</summary>
    static readonly HashSet<int> MetalHaftedItems = [9, 122];
    const int SmallShield = 14, LargeShield = 56, TowerShield = 57;
    const int WieldShield = 7;

    /// <summary>iprp_material rows with a hardness of their own in the SRD's tables; anything else is what it usually is.</summary>
    const int Adamantine = 1, Mithral = 11;
    static readonly Dictionary<int, int> MaterialHardness = new()
    {
        [Adamantine] = 20, [5] = 10, [9] = 10, [Mithral] = 15, [14] = 8, [15] = 10,       // cold iron, iron, alchemical silver, steel
        [17] = 2, [31] = 2, [33] = 0, [37] = 5, [40] = 5, [41] = 5, [42] = 5, [43] = 5, [44] = 5, [45] = 5, // hide, leather, cloth, woods
        [21] = 10, [22] = 10, [23] = 10, [24] = 10, [25] = 10, [26] = 10, [27] = 10, [28] = 10, [29] = 10, [30] = 10, // dragonhide
        [76] = 10, [77] = 8, [100] = 0, [101] = 1, [102] = 0, [103] = 0, [104] = 8,       // crystals, paper, glass, ice, rope, stone
    };
    const int IpMaterial = 85;

    public static int Material(Item item) => item.Properties.FirstOrDefault(p => p.Valid && p.Type == IpMaterial)?.CostTableValue ?? 0;

    static bool Wooden(int material) => material is 37 or 40 or 41 or 42 or 43 or 44 or 45;

    public static bool IsShield(World w, Item item)
    {
        var t = w.Resources.TwoDA("baseitems");
        return t.GetInt(item.BaseItem, "BaseAC") > 0 && t.GetInt(item.BaseItem, "WeaponType") == 0 && t.GetInt(item.BaseItem, "WeaponWield") == WieldShield;
    }

    public static Build BuildOf(World w, Item item)
    {
        var t = w.Resources.TwoDA("baseitems");
        if (IsShield(w, item)) return item.BaseItem switch
        {
            SmallShield => Build.LightShield, LargeShield => Build.HeavyShield, TowerShield => Build.TowerShield,
            _ => t.GetInt(item.BaseItem, "BaseAC") switch { 1 => Build.LightShield, 2 => Build.HeavyShield, _ => Build.TowerShield },
        };
        int type = t.GetInt(item.BaseItem, "WeaponType"), wield = t.GetInt(item.BaseItem, "WeaponWield");
        if (type == 0 || wield == CombatK.WieldCreature || t.GetInt(item.BaseItem, "WeaponSize") <= 0) return Build.None;   // no weapon, a creature's own, gloves
        if (!t.IsEmpty(item.BaseItem, "RangedWeapon") && wield != CombatK.WieldThrown) return Build.Launcher;
        if (MetalHaftedItems.Contains(item.BaseItem)) return Build.MetalHafted;
        return HaftedItems.Contains(item.BaseItem) || type is not (1 or 3 or 4) ? Build.Hafted : Build.Blade;
    }

    /// <summary>How a Medium creature holds it (SRD sizes; PRC8 flattens the big weapons' WeaponSize, see <see cref="TwoHandedWeapons"/>).</summary>
    public static Grip GripOf(World w, Item item)
    {
        const int Medium = 3;
        var t = w.Resources.TwoDA("baseitems");
        if (TwoHandedWeapons.NeedsBothHands(w, item.BaseItem, Medium)) return Grip.TwoHanded;
        return t.GetInt(item.BaseItem, "WeaponSize") >= Medium ? Grip.OneHanded : Grip.Light;
    }

    /// <summary>The best plain enhancement bonus; on a shield, the AC bonus.</summary>
    public static int Enhancement(World w, Item item)
    {
        int wanted = IsShield(w, item) ? NwRules.IpAcBonus : CombatK.IpEnhancement, best = 0;
        foreach (var p in item.Properties)
            if (p.Valid && p.Type == wanted) best = Math.Max(best, CreatureRules.PropertyValue(w, p));
        return best;
    }

    /// <summary>An item's hardness and full hit points, or null when it is neither a weapon nor a shield.</summary>
    public static Durability? Of(World w, Item item)
    {
        var build = BuildOf(w, item);
        if (build == Build.None) return null;
        int material = Material(item);
        var grip = GripOf(w, item);
        int byGrip = grip switch { Grip.Light => 2, Grip.OneHanded => 5, _ => 10 };
        var (hardness, hp) = build switch
        {
            Build.Blade => (10, byGrip),
            Build.MetalHafted => (10, grip == Grip.Light ? 10 : 20),
            Build.Launcher => (5, 5),
            Build.LightShield => Wooden(material) ? (5, 7) : (10, 10),
            Build.HeavyShield => Wooden(material) ? (5, 15) : (10, 20),
            Build.TowerShield => (5, 20),
            _ => (5, byGrip),
        };
        if (SoulknifeRules.Durability(item) is { } blade) (hardness, hp) = (blade.Hardness, blade.HitPoints);
        var table = w.Resources.TwoDA("fork_itemhp");
        for (int i = SoulknifeRules.IsBladeItem(item) ? table.RowCount : 0; i < table.RowCount; i++)
            if (table.GetInt(i, "BaseItem", -1) == item.BaseItem)
            {
                hardness = table.GetInt(i, "Hardness", hardness);
                hp = table.GetInt(i, "HP", hp);
                break;
            }
        // Adamantine and mithral harden what is made of metal; on a wooden haft only the head is.
        bool metal = hardness >= 10;
        if (material == Adamantine && metal) hp = hp * 4 / 3;
        if (MaterialHardness.TryGetValue(material, out int own) && (metal || material is not (Adamantine or Mithral or 5 or 9 or 14 or 15))) hardness = own;
        if (Rules.ForkMaterial.Durability(w, item) is { } made)   // request 581: Hardness and HpInch of the fork_material row (the base is steel 30 a inch, wood 10)
        {
            if (made.HpInch > 0) hp = Math.Max(1, hp * made.HpInch / (metal ? 30 : 10));
            hardness = made.Hardness;
        }
        int plus = Enhancement(w, item);
        // Request 760 (Weapons of Legacy ch.1): a legacy item has 10 more hardness and at least 50 hit points.
        if (IsLegacy(w, item)) return new Durability(hardness + 2 * plus + LegacyHardness, Math.Max(50, hp + 10 * plus));
        return new Durability(hardness + 2 * plus, hp + 10 * plus);
    }

    public const int LegacyHardness = 10;

    public static bool IsLegacy(World w, Item item) => Rules.LegacyAbilities.Slots(w, item).Count > 0;

    public static int DamageTaken(Item item) => Math.Max(0, item.Locals.Ints.GetValueOrDefault(DamageLocal));

    static void SetDamage(Item item, int damage)
    {
        if (damage <= 0) item.Locals.Ints.Remove(DamageLocal);
        else item.Locals.Ints[DamageLocal] = damage;
        item.Locals.Touch(DamageLocal);
    }

    /// <summary>What a blow's damage amounts to against an object, before hardness: fire and electricity half, cold a quarter.</summary>
    public static int AgainstObject(DamageRoll d) => d.ByType.Sum(kv => kv.Key switch
    {
        CombatK.DamageFire or CombatK.DamageElectrical => kv.Value / 2,
        CombatK.DamageCold => kv.Value / 4,
        _ => kv.Value,
    });

    /// <summary>An adamantine weapon ignores hardness under 20.</summary>
    public static int EffectiveHardness(int hardness, Item? weapon) => weapon != null && Material(weapon) == Adamantine && hardness < 20 ? 0 : hardness;

    /// <summary>
    /// Deals <paramref name="damage"/> to an item: what passes its hardness wears it down, and at no hit points it is
    /// destroyed (one of a stack). Plot items take none. Returns what got through and whether it was destroyed. The module's
    /// <see cref="DestroyedScriptLocal"/> script runs first; an item marked <see cref="KeepRemainsLocal"/> becomes its
    /// remains instead of vanishing (request 161: a kensai's signature weapon, CW p.50), repaired the usual way.
    /// </summary>
    public static (int Dealt, bool Destroyed) Damage(World w, Item item, int damage, Item? weapon, Creature? striker = null)
    {
        if (item.Plot || Of(w, item) is not { } d) return (0, false);
        // a legacy weapon striking a legacy item goes past what the legacy adds
        int hardness = weapon != null && IsLegacy(w, weapon) && IsLegacy(w, item) ? d.Hardness - LegacyHardness : d.Hardness;
        int dealt = damage - (Rules.ForkBonuses.IgnoresHardness(w, striker, ranged: false) ? 0 : EffectiveHardness(Rules.ForkBonuses.CutHardness(w, striker, hardness), weapon));
        if (dealt <= 0) return (0, false);
        int taken = DamageTaken(item) + dealt;
        if (taken < d.HitPoints) { SetDamage(item, taken); ForkWeaponGraft.Hurt(w, item, dealt, destroyed: false); return (dealt, false); }
        // 597-18: a graft hurts its bearer, and losing it costs Constitution
        ForkWeaponGraft.Hurt(w, item, dealt, destroyed: ForkWeaponGraft.Is(item));
        Destroy(w, item, d.HitPoints);
        return (dealt, true);
    }

    /// <summary>PRC8 scripts that eat a weapon outright with DestroyObject (rusting touches and the like).</summary>
    static readonly HashSet<string> RuiningScripts = new(StringComparer.OrdinalIgnoreCase) { "prc_disp_rust", "prc_onhitcast", "prc_evnt_strmtl" };

    /// <summary>
    /// Request 775 item 1 (Weapons of Legacy ch.1: even a spell like disintegrate leaves the remains): <paramref name="script"/> is
    /// about to delete <paramref name="item"/>. True when it is a ruining script and the item a legacy one, which is then destroyed by
    /// <see cref="Destroy"/> instead. Every other deletion (quests, shops, tidying) is left alone.
    /// </summary>
    public static bool RuinedByScript(World w, Item item, string script)
    {
        if (!RuiningScripts.Contains(script) || item.IsDestroyed
            || !IsLegacy(w, item) && item.Locals.Ints.GetValueOrDefault(Rules.LegacyDiscovery.RemainsFlag) == 0) return false;
        Destroy(w, item);
        return true;
    }

    /// <summary>
    /// Destroys an item (one of a stack) the way a smashed one goes: the module's <see cref="DestroyedScriptLocal"/> script first, and an
    /// item marked <see cref="KeepRemainsLocal"/> becomes its remains. Request 514: acid does the same to what it dissolves. Plot items stay.
    /// </summary>
    public static void Destroy(World w, Item item, int? hitPoints = null)
    {
        if (item.Plot) return;
        if (w.Module.Locals.Strings.GetValueOrDefault(DestroyedScriptLocal) is { Length: > 0 } script && w.Scripts != null)
            w.Scripts.Run(script, item.Id);
        if (item.IsDestroyed) return;
        if (item.StackSize == 1 && (item.Locals.Ints.GetValueOrDefault(KeepRemainsLocal) != 0 || ForkMaterialMore.Reforms(w, item)))
        {
            // Request 760: the legacy's connection ends first; what is left keeps the plan for a reforging.
            if (item.Locals.Ints.GetValueOrDefault(Rules.LegacyDiscovery.RemainsFlag) != 0) Rules.LegacyDiscovery.Broken(w, item);
            // The remains: the same item, same properties, off the body and unusable until repaired (CW p.50).
            SetDamage(item, hitPoints ?? Of(w, item)?.HitPoints ?? 1);
            item.Locals.Ints[RuinedLocal] = 1;
            item.Locals.Touch(RuinedLocal);
            if (w.Get(item.Possessor) is Creature owner && Inventory.InventorySystem.SlotOf(owner, item) >= 0) w.Inventory.Unequip(owner, item, force: true);
            w.MarkChanged(item);
            return;
        }
        SetDamage(item, 0);
        if (item.StackSize > 1) { item.StackSize--; w.MarkChanged(item); }
        else w.Inventory.DestroyItem(item);
    }

    // ------------------------------------------------------------------ repair

    public const int CraftArmor = 25, CraftWeapon = 26;
    const int ExoticProficiency = 44, MartialProficiency = 45;

    /// <summary>The Craft skill and DC that made it: 10 + the AC of a shield; 12, 15 or 18 for a simple, martial or exotic weapon.</summary>
    public static (int Skill, int DC) RepairCheck(World w, Item item)
    {
        var t = w.Resources.TwoDA("baseitems");
        if (IsShield(w, item)) return (CraftArmor, 10 + t.GetInt(item.BaseItem, "BaseAC"));
        var feats = Enumerable.Range(0, 5).Select(i => t.GetInt(item.BaseItem, "ReqFeat" + i, -1)).ToHashSet();
        return (CraftWeapon, ForkClassRules.IsExotic(w, item) || feats.Contains(ExoticProficiency) ? 18 : feats.Contains(MartialProficiency) ? 15 : 12);
    }

    /// <summary>A fifth of the item's price.</summary>
    public static int RepairCost(World w, Item item) => Math.Max(1, w.Inventory.Rules.GoldValue(item) / Math.Max(1, item.StackSize) / 5);

    /// <summary>
    /// Repairs a damaged item outside combat with a Craft check, at a fifth of its price; failing by 5 or more ruins half
    /// the materials. Returns what to tell the player.
    /// </summary>
    public static string Repair(World w, Creature c, Item item)
    {
        if (c.InCombat) return "You can't repair anything in combat.";
        if (Of(w, item) == null || DamageTaken(item) == 0) return "That isn't damaged.";
        if (!MayRepair(w, c, item)) return "Only its owner can repair that.";
        if (ForkMaterialMore.Reforms(w, item))   // request 581: aurorum goes back together (a full-round action, no check)
        {
            SetDamage(item, 0);
            if (item.Locals.Ints.Remove(RuinedLocal)) item.Locals.Touch(RuinedLocal);
            return "The pieces join and it is whole again.";
        }
        int cost = RepairCost(w, item);
        if (c.Gold < cost) return $"The repair costs {cost} gold.";
        var (skill, dc) = RepairCheck(w, item);
        int roll = w.System<CombatSystem>().Dice.Roll(20) + CreatureRules.SkillRank(w, c, skill);
        if (roll >= dc)
        {
            w.Inventory.AddGold(c, -cost);
            SetDamage(item, 0);
            if (item.Locals.Ints.Remove(RuinedLocal)) item.Locals.Touch(RuinedLocal);
            return $"Repaired ({roll} vs. DC {dc}) for {cost} gold.";
        }
        if (dc - roll < 5) return $"The repair makes no progress ({roll} vs. DC {dc}).";
        w.Inventory.AddGold(c, -(cost / 2));
        return $"The repair fails and ruins {cost / 2} gold of materials ({roll} vs. DC {dc}).";
    }

    /// <summary>The item has no <see cref="RepairOnlyLocal"/>, or it names this creature.</summary>
    public static bool MayRepair(World w, Creature c, Item item) =>
        item.Locals.Strings.GetValueOrDefault(RepairOnlyLocal) is not { Length: > 0 } only || only == w.System<PersistenceSystem>().GetUuid(c);

    /// <summary>The damaged item a repair without a target takes: what is in the hands, then the pack.</summary>
    public static Item? FirstDamaged(World w, Creature c) =>
        new[] { c.Equipment.GetValueOrDefault(EquipSlot.RightHand), c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) }
            .Concat(c.Inventory).FirstOrDefault(i => i != null && DamageTaken(i) > 0 && Of(w, i) != null && MayRepair(w, c, i));
}
