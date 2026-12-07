using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// What the client's item tooltips, inventory, store and loot windows show about an item: its base
/// type and category, weapon damage or armour figures, properties, charges, weight, value, flags and
/// the requirements the viewer does or doesn't meet. Sent as the "info" member of every item entry.
/// </summary>
public sealed partial class InventorySystem
{
    /// <summary>Tooltip categories (the client's backpack filter tabs group them).</summary>
    public static class ItemCategory
    {
        public const string Weapon = "weapon", Ammo = "ammo", Armor = "armor", Shield = "shield", Apparel = "apparel",
            Jewelry = "jewelry", Consumable = "consumable", Container = "container", Misc = "misc";
    }

    // itempropdef rows that restrict who may use an item (UseLimitation*).
    const int PropUseLimitAlignmentGroup = 62, PropUseLimitSpecificAlignment = 65, PropUseLimitTerrain = 66;
    const int PropThievesTools = 55, PropTrap = 70, PropHealersKit = 80;

    /// <summary>The item's tooltip details as seen by <paramref name="viewer"/> (requirements are checked against them).</summary>
    public object ItemInfo(Item item, Creature? viewer = null)
    {
        var res = _world.Resources;
        var bi = res.TwoDA("baseitems");
        bool valid = item.BaseItem >= 0 && item.BaseItem < bi.RowCount;
        string Tlk(int strref) => strref >= 0 ? res.TlkString(unchecked((uint)strref)) : "";

        string type = valid ? Tlk(bi.GetInt(item.BaseItem, "Name", -1)) : "";
        if (type.Length == 0 && valid) type = bi.Get(item.BaseItem, "label");
        type = type.TrimEnd('*', ' ');
        string category = Category(item.BaseItem);
        // 这张卷轴给哪些职业「学习法术」（决定轮盘上是直接抄还是弹二级菜单）；学不学得会点了才判，level −1 = 现在学不了
        List<object> learnClasses = viewer is { } viewerPc
            ? global::OpenWinter.Game.Rules.ScrollScribing.Offers(_world, viewerPc, item)
                .Select(c => (object)new { @class = c.Class, name = c.Name, spell = c.Spell, level = c.Level }).ToList()
            : new List<object>();

        // Weapons: dice, damage type, critical range.
        string damage = "", damageType = "", critical = "";
        if (category is ItemCategory.Weapon or ItemCategory.Ammo && valid)
        {
            int dice = bi.GetInt(item.BaseItem, "NumDice"), die = bi.GetInt(item.BaseItem, "DieToRoll");
            if (dice > 0 && die > 0)
            {
                int enh = item.Identified ? Rules.Enhancement(item) : 0;
                damage = $"{dice}d{die}" + (enh > 0 ? $" +{enh}" : "");
                damageType = bi.GetInt(item.BaseItem, "WeaponType") switch
                {
                    1 => "Piercing",
                    2 => "Bludgeoning",
                    3 => "Slashing",
                    4 => "Piercing / Slashing",
                    5 => "Bludgeoning / Piercing",
                    _ => "",
                };
                int threat = Math.Max(1, bi.GetInt(item.BaseItem, "CritThreat", 1)), mult = Math.Max(2, bi.GetInt(item.BaseItem, "CritHitMult", 2));
                critical = (threat > 1 ? $"{21 - threat}–20" : "20") + $" / ×{mult}";
                // A double weapon whose ends differ shows both, for the viewer's size; another weapon its dice for that size.
                if (_world.System<CombatSystem>().Rules is CreatureCombatRules rules)
                {
                    int size = viewer?.WieldSize ?? 3;
                    var stats = rules.Stats(item);
                    if (stats.KindRow >= 0)
                    {
                        // A supplement weapon (request 480): its own critical range, multiplier and damage type for this wielder.
                        var own = ForkWeaponEnds.Of(_world, stats, size, false);
                        critical = (own.CritThreat > 1 ? $"{21 - own.CritThreat}–20" : "20") + $" / ×{own.CritMult}";
                        damageType = own.Type switch
                        {
                            1 => "Piercing", 2 => "Bludgeoning", 3 => "Slashing", 4 => "Piercing / Slashing", 5 => "Bludgeoning / Piercing",
                            ForkWeaponStats.BludgeoningSlashing => "Bludgeoning / Slashing", _ => damageType,
                        };
                    }
                    if (ForkWeaponEnds.Both(_world, stats, size) is var (first, other))
                    {
                        damage = $"{first.NumDice}d{first.Die} / {other.NumDice}d{other.Die}" + (enh > 0 ? $" +{enh}" : "");
                        if (first.CritMult != other.CritMult) critical += $" / ×{other.CritMult}";
                    }
                    else if (ForkWeaponEnds.Of(_world, stats, size, false) is var sized && !ReferenceEquals(sized, stats))
                        damage = $"{sized.NumDice}d{sized.Die}" + (enh > 0 ? $" +{enh}" : "");
                }
            }
        }

        // Armour class: armour, shields and anything else with AC (helmets, bracers with AC bonus).
        int ac = item.Identified ? Rules.ACValue(item) : Rules.BaseAC(item);
        bool showAc = category is ItemCategory.Armor or ItemCategory.Shield || ac > 0;
        object? armor = null;
        if (item.BaseItem == ItemRules.BaseItemArmor)
        {
            // A kind the fork_armor.2da table names answers for itself; whatever it leaves as **** is looked
            // up in the original table by the torso part's AC, so a module may correct one figure and not the rest.
            int maxDex = ForkArmor.MaxDex(_world, item);
            int check = ForkArmor.CheckPenalty(_world, item);
            int failure = ForkArmor.SpellFailure(_world, item);
            string kind = ForkArmor.Kind(_world, item);
            if (maxDex == ForkArmor.Unknown || check == ForkArmor.Unknown || failure == ForkArmor.Unknown || kind.Length == 0)
            {
                var t = res.TwoDA("armor");
                int baseAc = Rules.BaseAC(item);
                if (maxDex == ForkArmor.Unknown) maxDex = t.GetInt(baseAc, "DEXBONUS", 100);
                if (check == ForkArmor.Unknown) check = t.GetInt(baseAc, "ACCHECK", 0);
                if (failure == ForkArmor.Unknown) failure = t.GetInt(baseAc, "ARCANEFAILURE%", 0);
                if (kind.Length == 0) kind = baseAc == 0 ? "Clothing" : baseAc <= 3 ? "Light" : baseAc <= 5 ? "Medium" : "Heavy";
            }
            // Mithral (request 419) is applied once, on top of whatever the table or armor.2da said.
            maxDex = global::OpenWinter.Game.Rules.ForkMithral.MaxDex(_world, item, maxDex);
            check = -global::OpenWinter.Game.Rules.ForkMithral.Check(_world, item, Math.Abs(check));
            failure = global::OpenWinter.Game.Rules.ForkMithral.Failure(_world, item, failure);
            armor = new
            {
                name = ForkArmor.Name(_world, item),
                weight = kind,
                maxDex = maxDex >= 100 ? -1 : maxDex,
                checkPenalty = check,
                spellFailure = failure,
                exotic = ForkArmor.Exotic(_world, item),
                druid = ForkArmor.Druid(_world, item),
            };
        }
        else if (category == ItemCategory.Shield && valid)
        {
            // The rulebook tells wooden from steel by weight and price; the original baseitems row cannot, so a
            // kind in fork_shield.2da answers first and the baseitems figures stand in for whatever it leaves out.
            armor = new
            {
                name = ForkShield.Name(_world, item),
                weight = "Shield",
                maxDex = ForkShield.MaxDex(_world, item) is var shieldDex and >= 0 and < 100
                    ? global::OpenWinter.Game.Rules.ForkMithral.MaxDex(_world, item, shieldDex) : -1,
                checkPenalty = -CreatureRules.ShieldCheck(_world, item),
                spellFailure = CreatureRules.ShieldFailure(_world, item),
                exotic = false,
                druid = ForkShield.Druid(_world, item),
            };
        }

        // Properties (identified only), with use limitations listed as requirements instead.
        var properties = new List<object>();
        var requirements = new List<object>();
        bool usable = false;
        // Use Magic Device (or the creature's spell list) may get past a limitation it doesn't meet: then nothing shows red.
        bool passes = viewer != null && _world.System<Skills.SkillSystem>().CanUseItem(viewer, item, out _);
        foreach (var p in item.Properties)
        {
            if (p.DurationType is not (1 or 2)) continue;
            if (p.Type is ItemRules.PropCastSpell or PropHealersKit or PropThievesTools or PropTrap && p.Useable) usable = true;
            if (!item.Identified) continue;
            string text = Requests.Examine.PropertyText(_world, p);
            if (text.Length == 0) continue;
            if (p.Type is >= PropUseLimitAlignmentGroup and <= PropUseLimitTerrain)
            {
                requirements.Add(new { text, met = viewer == null || passes || MeetsLimitation(viewer, item, p.Type) });
                continue;
            }
            int uses = MaxUsesPerDay(p);
            if (uses > 0) text += $" ({Math.Min(p.UsesPerDay, uses)}/{uses} today)";
            properties.Add(new { text, bad = Rules.PropertyCost(p) < 0, temporary = p.DurationType == 1 });
        }

        if (valid && item.Identified && global::OpenWinter.Game.Rules.ForkGear.Name(_world, item.Template) is { Length: > 0 } gear)
            properties.Add(new { text = gear, bad = false, temporary = false });   // 586-10: say what is bolted on (a hidden blade included)

        // Armor uses its physical weight proficiency; weapons/shields use any ReqFeat column.
        if (valid)
        {
            var feats = Enumerable.Range(0, 5).Select(i => bi.ColumnIndex("ReqFeat" + i) >= 0 && !bi.IsEmpty(item.BaseItem, "ReqFeat" + i) ? bi.GetInt(item.BaseItem, "ReqFeat" + i, -1) : -1)
                .Where(f => f >= 0).ToList();
            if (item.BaseItem == ItemRules.BaseItemArmor)
            {
                feats.Clear();
                int armorFeat = ArmorProficiency(item);
                if (armorFeat >= 0) feats.Add(armorFeat);
            }
            if (feats.Count > 0)
            {
                var featTable = res.TwoDA("feat");
                string names = string.Join(" or ", feats.Select(f => Tlk(featTable.GetInt(f, "FEAT", -1))).Where(s => s.Length > 0).Distinct());
                bool met = viewer == null || feats.Any(f => ViewerHasFeat(viewer, f));
                if (names.Length > 0) requirements.Add(new { text = names, met });
            }
        }

        // Item level restriction, when the server enforces it.
        int value = Rules.GoldValue(item);
        if (_world.ItemLevelRestrictions && item.Identified)
        {
            int level = Nwnx.Plugins.ItemPlugin.MinEquipLevel(_world, item);
            if (level > 1 && level <= res.TwoDA("itemvalue").RowCount) requirements.Add(new { text = $"Character level {level}", met = viewer == null || !viewer.IsPC || _world.CanEquipByLevel(viewer, item) });
        }

        int maxCharges = valid ? bi.GetInt(item.BaseItem, "ChargesStarting", 0) : 0;
        bool showCharges = item.Charges > 0 || maxCharges > 0 || item.Properties.Any(p => p.Type == ItemRules.PropCastSpell && p.CostTable == 3 && p.CostTableValue is >= 2 and <= 6);
        return new
        {
            type,
            category,
            panel = Rules.StorePanel(item.BaseItem),
            inventorySound = Rules.InventorySound(item),
            damage,
            damageType,
            critical,
            ac = showAc ? ac : -1,
            armor,
            properties,
            requirements,
            charges = showCharges ? item.Charges : -1,
            weight = Rules.WeightTenths(item),
            value = item.Identified ? value : -1,
            plot = item.Plot,
            // a furniture item: the home's ring offers "Furnish" for these only (ForkHomes.FurniturePlace)
            furniture = item.Locals.Strings.ContainsKey(ForkHomes.FurniturePlace),
            stolen = item.Stolen,
            cursed = item.Cursed,
            usable,
            maxStack = Rules.MaxStack(item.BaseItem),
            width = valid ? Math.Max(1, bi.GetInt(item.BaseItem, "InvSlotWidth", 1)) : 1,
            height = valid ? Math.Max(1, bi.GetInt(item.BaseItem, "InvSlotHeight", 1)) : 1,
            slots = SlotMask(viewer, item),   // 474: a ring also fits the extra ring slots for one with the Extra Rings feat
            // 会抄卷轴的职业（法师等 LearnScroll 职业、卷宗学者）拿着有施法属性的卷轴时，物品轮盘里多一个「学习法术」。
            // 能抄的职业 ≥2 时客户端会展开二级菜单让玩家选；只有 1 个就直接抄。
            learn = viewer != null && learnClasses.Count > 0,
            learnClasses,
        };
    }

    bool ViewerHasFeat(Creature c, int feat) => global::OpenWinter.Game.Rules.CreatureRules.HasFeat(_world, c, feat, ignoreUses: true);

    /// <summary>Use limitations: class (63) and race (64) are checked; alignment and terrain are shown as met.</summary>
    bool MeetsLimitation(Creature c, Item item, int type)
    {
        var limits = item.Properties.Where(p => p.Type == type).Select(p => p.SubType).ToList();
        return type switch
        {
            63 => c.Classes.Any(cl => limits.Contains(cl.Class)),
            64 => limits.Any(c.IsRace),
            _ => true,
        };
    }

    /// <summary>The tooltip category of a base item (from baseitems Category and StorePanel).</summary>
    public string Category(int baseItem)
    {
        var bi = _world.Resources.TwoDA("baseitems");
        if (baseItem < 0 || baseItem >= bi.RowCount) return ItemCategory.Misc;
        if (Rules.IsContainer(baseItem)) return ItemCategory.Container;
        if (baseItem == ItemRules.BaseItemArmor) return ItemCategory.Armor;
        int slots = Rules.EquipableSlots(baseItem);
        if ((slots & (EquipSlot.Neck | EquipSlot.LeftRing | EquipSlot.RightRing)) != 0) return ItemCategory.Jewelry;
        // Gloves, bracers, cloaks, belts, boots and helmets (gloves are listed with melee weapons for monks).
        if ((slots & (EquipSlot.Head | EquipSlot.Arms | EquipSlot.Cloak | EquipSlot.Belt | EquipSlot.Boots)) != 0) return ItemCategory.Apparel;
        return bi.GetInt(baseItem, "Category", 0) switch
        {
            1 or 2 or 7 => ItemCategory.Weapon,
            3 => ItemCategory.Shield,
            6 => ItemCategory.Ammo,
            8 => Rules.IsWeapon(baseItem) ? ItemCategory.Weapon : ItemCategory.Consumable,
            9 or 10 or 11 or 15 or 19 => ItemCategory.Consumable,
            _ => ItemCategory.Misc,
        };
    }
}
