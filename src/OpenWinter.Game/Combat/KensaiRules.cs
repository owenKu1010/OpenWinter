using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Kensai (Complete Warrior 49-52; a fork addition). A signature weapon carries its powers as item properties tagged
/// <see cref="PowerTag"/>, which work only in its owner's hands; bare hands keep theirs on the creature. The abilities a
/// weapon can be given are rows of fork_kensai.2da: Cost (as an enhancement bonus), Kind (0 any weapon, 1 melee, 2 melee that cuts
/// or pierces, 3 melee that cuts, 4 melee that bludgeons, 5 ranged), Align (the wielder it gives a negative level to: 1 evil, 2 good,
/// 3 chaotic, 4 lawful), Group (abilities of a group replace one another), Type/SubType/CostValue/Param (an item property, Type -1
/// for none), Flag (what the engine does itself) and Element/Die (the dice a burst or thundering weapon adds to a critical).
/// Natural weapons (fists, or one kind of creature weapon) keep their powers on the creature.
/// Every ability works only while the Kensai is lawful (an alignment that has changed breaks the oath).
/// 接口 160 (Complete Warrior p.50–51, ex-kensai): under the PnP rules a broken oath stays broken until an atonement: the
/// local <see cref="BrokenLocal"/> (also on the skin) is set when the Kensai is seen not lawful, gives its signature weapon
/// away or sells it (the event <see cref="ForsakeEvent"/> first, which may skip it; dropping it or putting it in a
/// container only fires the event), or a script says so. It loses every Kensai ability and can't take Kensai levels until
/// an atonement (a spell whose spells.2da Label holds "Atonement") from a caster of its alignment lands on it while it is
/// lawful (or turns lawful afterwards). The classic rules keep the alignment alone.
/// </summary>
public static class KensaiRules
{
    public const int FeatSignature = 27290, FeatProjection = 27292, FeatWithstand = 27293, FeatWarlord = 27295;
    public const string PowerTag = "ZH_KENSAI", InstillTag = "ZH_Instill:";
    const string OwnerLocal = "ZH_KS_OWNER", EnhLocal = "ZH_KS_ENH", ItemLocal = "ZH_KS_ITEM", Other = "2";
    /// <summary>Bane's creature type (racial type + 1), on the weapon or the creature like the other powers.</summary>
    const string BaneLocal = "ZH_KS_BANE";
    /// <summary>What the script asks about: the natural weapon to imbue (its base item; 0 for the main hand or fists) and bane's type (+1).</summary>
    public const string TargetLocal = "ZH_KS_TARGET", BanePickLocal = "ZH_KS_BANE_PICK";
    /// <summary>The player's choices: 1 suppresses merciful; Withstand 0 takes the likelier, 1 always Concentration, 2 never.</summary>
    public const string MercyOffLocal = "ZH_KS_MERCY_OFF", WithstandLocal = "ZH_KS_WITHSTAND";
    public const string MisalignedTag = "ZH_KS_MISALIGNED";
    const string Fists = "fists", Natural = "nat:";
    /// <summary>The Kensai's table before the shared one; still read while fork_weapability.2da has no Kensai column.</summary>
    public const string Table = "fork_kensai";
    /// <summary>The local (on the weapon, or the creature for fists) that keeps the chosen abilities as a mask of bits.</summary>
    public const string MaskLocal = "ZH_KS_ABIL";
    const string AbilLocal = MaskLocal;
    const int MaxEnhancement = 5, Permanent = 2, XpPerSquare = 40, BaneBonus = 2, PhysicalRow = 4, TwoD6 = 10;
    public const int FlagSpeed = 1, FlagVorpal = 2, FlagWounding = 3, FlagDisruption = 4, FlagBurst = 5, FlagThundering = 6, FlagVicious = 7,
        FlagMerciful = 8, FlagDistance = 9, FlagSeeking = 10, FlagBane = 11, FlagDefending = 12, FlagBrilliant = 13, FlagMightyCleaving = 14,
        FlagKiFocus = 15, FlagSpellStoring = 16, FlagGhostTouch = 17, FlagThrowing = 18, FlagReturning = 19;
    /// <summary>
    /// The player's choices for the newer abilities: how much enhancement defending moves to AC; 1 to catch the next spell cast at the
    /// Kensai in a spell storing weapon; 1 to hold the stored spell instead of letting it go on the next hit.
    /// </summary>
    public const string DefendLocal = "ZH_KS_DEFEND", StoringLocal = "ZH_KS_STORING", HoldLocal = "ZH_KS_STORE_HOLD";
    /// <summary>The stored spell (its row + 1, 0 for none), on the weapon or, for fists or natural weapons, the creature.</summary>
    public const string StoredLocal = "ZH_KS_SP_ID";
    const string StoredLevel = "ZH_KS_SP_CL", StoredMeta = "ZH_KS_SP_META", StoredClass = "ZH_KS_SP_CLASS", StoredSpellLevel = "ZH_KS_SP_LVL",
        StoredDc = "ZH_KS_SP_DC";
    const int MaxStoredLevel = 3;
    public const string BrokenLocal = "OW_KENSAI_BROKEN", AtonedLocal = "OW_KENSAI_ATONED", ForsakeEvent = "OW_ON_KENSAI_FORSAKE",
        OathEvent = "OW_ON_KENSAI_OATH";
    public const string Alignment = "ALIGNMENT", Forsaken = "FORSAKE", Script = "SCRIPT", Atoned = "ATONED";
    public const string Dropped = "DROPPED", Stored = "STORED", Given = "GIVEN", Sold = "SOLD";

    /// <summary>Why a weapon can't be given a power, as a negative price (the script's message number).</summary>
    public const int NotKensai = -1, NoFocus = -2, WrongWeapon = -3, LevelLimit = -4, HasIt = -5, NeedsEnhancement = -6, EnhancementLimit = -7,
        NoExperience = -8, WrongAlignment = -9, NotMasterwork = -10, NoBaneType = -11;

    static bool Lawful(Creature c) => CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignLawful;

    /// <summary>Lawful, and (PnP) no broken oath waiting for an atonement.</summary>
    public static bool Keeps(World w, Creature c) => Lawful(c) && !(ForkClassRules.Pnp(w) && Broken(c));

    /// <summary>The creature has the feat and still keeps its oath.</summary>
    public static bool Has(World w, Creature c, int feat) => Keeps(w, c) && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>The Kensai level behind a feat (fork_classfeat.2da), 0 without it.</summary>
    static int Level(World w, Creature c, int feat) => Keeps(w, c) ? DervishRules.Level(w, c, feat) : 0;

    static int Int(GameObject o, string name) => o.Locals.Ints.GetValueOrDefault(name);

    static CreatureCombatRules Rules(World w) => (CreatureCombatRules)w.System<CombatSystem>().Rules;

    // ------------------------------------------------------------------ the signature weapon

    public static bool IsPower(ItemProperty p) => p.Tag.Contains(PowerTag, StringComparison.Ordinal);

    /// <summary>A creature's lasting variables sit on its skin too, which travels between modules where the variables don't.</summary>
    static Item? Skin(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);

    static string Chosen(Creature c) =>
        c.Locals.Strings.GetValueOrDefault(ItemLocal) ?? Skin(c)?.Locals.Strings.GetValueOrDefault(ItemLocal) ?? "";

    static int FistInt(Creature c, string name) =>
        c.Locals.Ints.TryGetValue(name, out int v) ? v : Skin(c) is { } skin ? Int(skin, name) : 0;

    static string Uuid(World w, GameObject o) => w.System<PersistenceSystem>().GetUuid(o);

    /// <summary>The weapon is this creature's signature weapon, and the creature still keeps its oath.</summary>
    public static bool IsSignature(World w, Creature c, Item? weapon) =>
        weapon != null && weapon.Locals.Strings.GetValueOrDefault(OwnerLocal) is { Length: > 0 } owner && Has(w, c, FeatSignature)
        && owner == Uuid(w, c) && (Chosen(c) is not { Length: > 0 } chosen || chosen == Uuid(w, weapon));

    /// <summary>Fists or a kind of natural weapon is the signature weapon (its powers sit on the creature).</summary>
    static bool BodyChosen(World w, Creature c) => (Chosen(c) == Fists || Chosen(c).StartsWith(Natural, StringComparison.Ordinal)) && Has(w, c, FeatSignature);

    internal static bool PrcUnarmed(Item i) => i.Tag.StartsWith("prc_unarmed_", StringComparison.OrdinalIgnoreCase)
        || i.Template.GetString("TemplateResRef").StartsWith("prc_unarmed_", StringComparison.OrdinalIgnoreCase);

    /// <summary>An unarmed strike, also as PRC8 makes one (a creature weapon it puts on the character).</summary>
    static bool Unarmed(AttackContext a) => a.Weapon == null ? !a.Ranged : a.CreatureWeapon && PrcUnarmed(a.Weapon);

    /// <summary>The natural weapon an attack strikes with, as the signature weapon names it ("" for a manufactured one).</summary>
    static string BodyId(AttackContext a) => Unarmed(a) ? Fists : a.CreatureWeapon && a.Weapon != null ? Natural + a.Weapon.BaseItem : "";

    static bool BodyStrikes(AttackContext a) => BodyId(a) is { Length: > 0 } id && Chosen(a.Attacker) == id && Has(a.World, a.Attacker, FeatSignature);

    /// <summary>What the powers of fists or natural weapons add to a blow with them.</summary>
    public static IEnumerable<ItemProperty> FistProperties(AttackContext a) =>
        BodyStrikes(a) ? Powers(a.World, FistInt(a.Attacker, EnhLocal), FistInt(a.Attacker, AbilLocal), FistInt(a.Attacker, BaneLocal), FistInt(a.Attacker, EnhLocal)) : [];

    /// <summary>The Kensai's column of fork_weapability.2da (the bits are the rows of the old fork_kensai.2da, which is read without it).</summary>
    public const string Column = "Kensai";

    static WeaponAbilities.Set Abilities(World w) => WeaponAbilities.Of(w, Column, Table);

    static bool HasRow(int mask, int row) => row is >= 0 and < WeaponAbilities.MaxBits && (mask & (1 << row)) != 0;

    /// <summary>
    /// The item properties of the powers. Bane (<paramref name="bane"/> a racial type + 1) is an enhancement bonus two higher than
    /// <paramref name="weaponEnhancement"/> (the weapon's best) and 2d6 more damage against that type.
    /// </summary>
    static IEnumerable<ItemProperty> Powers(World w, int enhancement, int mask, int bane, int weaponEnhancement)
    {
        if (enhancement > 0) yield return Property(w, CombatK.IpEnhancement, -1, enhancement, -1);
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!HasRow(mask, i)) continue;
            if (t.GetInt(i, "Type", -1) is >= 0 and var type)
                yield return Property(w, type, t.GetInt(i, "SubType", -1), t.GetInt(i, "CostValue", -1), t.GetInt(i, "Param", -1));
            if (t.GetInt(i, "Flag", 0) == FlagBane && bane > 0)
            {
                yield return Property(w, CombatK.IpEnhancementVsRace, bane - 1, Math.Max(enhancement, weaponEnhancement) + BaneBonus, -1);
                yield return Property(w, CombatK.IpDamageVsRace, bane - 1, TwoD6, PhysicalRow);
            }
        }
    }

    static ItemProperty Property(World w, int type, int subType, int cost, int param)
    {
        var def = w.Resources.TwoDA("itempropdef");
        return new ItemProperty
        {
            Type = type, SubType = subType, CostTable = def.GetInt(type, "CostTableResRef", -1), CostTableValue = cost,
            Param1 = param < 0 ? -1 : def.GetInt(type, "Param1ResRef", -1), Param1Value = param, DurationType = Permanent, Tag = PowerTag, OnItem = true,
        };
    }

    /// <summary>
    /// What the weapon (the end in front, of a double one) is worth without the Kensai's powers: its enhancement bonus, and
    /// the abilities of its own that the table knows, except the rows in <paramref name="mask"/>, which the powers count already.
    /// </summary>
    static (int Enhancement, int Abilities) Native(World w, Item? item, int mask)
    {
        if (item == null) return (0, 0);
        int enhancement = 0, abilities = 0;
        var t = Abilities(w);
        foreach (var p in item.Properties)
        {
            if (!p.Valid || p.DurationType != Permanent || IsPower(p) || ForkClassRules.OnOtherEnd(p)) continue;
            if (p.Type is CombatK.IpEnhancement or CombatK.IpAttackBonus)
            {
                enhancement = Math.Max(enhancement, CreatureRules.PropertyValue(w, p));
                continue;
            }
            for (int i = 0; i < t.RowCount; i++)
            {
                int sub = t.GetInt(i, "SubType", -1);
                if (t.GetInt(i, "Type", -1) != p.Type || sub >= 0 && sub != p.SubType || t.GetInt(i, "Flag", 0) != 0) continue;
                if (!HasRow(mask, i)) abilities += t.GetInt(i, "Cost", 0);
                break;
            }
        }
        return (enhancement, abilities);
    }

    static int MaskCost(World w, int mask)
    {
        int total = 0;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++) if (HasRow(mask, i)) total += t.GetInt(i, "Cost", 0);
        return total;
    }

    /// <summary>
    /// The weapon a ritual works on: the one in the main hand, or bare hands. False for what can't be a signature weapon
    /// (a shield or tool in the main hand, a stack of throwing weapons).
    /// </summary>
    static bool Weapon(World w, Creature c, out Item? item, out WeaponStats stats) => Weapon(w, c, out item, out stats, out _);

    /// <summary>
    /// Also the natural weapons the script asked about (<see cref="TargetLocal"/>, with the main hand empty): the first of them in
    /// <paramref name="item"/> and how many the creature has in <paramref name="natural"/> (0 for a manufactured weapon or fists).
    /// </summary>
    static bool Weapon(World w, Creature c, out Item? item, out WeaponStats stats, out int natural)
    {
        item = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        natural = 0;
        if (item == null && Int(c, TargetLocal) is > 0 and var baseItem)
        {
            foreach (int slot in new[] { EquipSlot.CreatureLeft, EquipSlot.CreatureRight, EquipSlot.CreatureBite })
                if (c.Equipment.GetValueOrDefault(slot) is { } n && n.BaseItem == baseItem && !PrcUnarmed(n)) { item ??= n; natural++; }
            stats = Rules(w).Stats(item);
            return item != null;
        }
        stats = Rules(w).Stats(item);
        return item == null || Rules(w).IsWeapon(item) && item.StackSize <= 1;
    }

    static bool Fits(WeaponStats s, int kind) => WeaponAbilities.Fits(s, kind);

    /// <summary>The name the signature weapon goes by: fists, a kind of natural weapon, or the item.</summary>
    static string Id(World w, Item? item, int natural) => item == null ? Fists : natural > 0 ? Natural + item.BaseItem : Uuid(w, item);

    /// <summary>
    /// The state a choice leads to, and its price in experience (or why it isn't possible). Choice 0 raises the enhancement
    /// bonus by one, n adds row n-1 of the table.
    /// </summary>
    static int Plan(World w, Creature c, int choice, out Item? item, out int enhancement, out int mask) =>
        Plan(w, c, choice, out item, out enhancement, out mask, out _, out _);

    static int Plan(World w, Creature c, int choice, out Item? item, out int enhancement, out int mask, out int bane, out int natural)
    {
        enhancement = mask = bane = 0;
        bool usable = Weapon(w, c, out item, out var stats, out natural);
        int level = Level(w, c, FeatSignature);
        if (level <= 0) return NotKensai;
        if (!usable) return WrongWeapon;
        if (!Rules(w).HasWeaponFeat(c, stats, WeaponFeat.Focus)) return NoFocus;
        // A manufactured weapon has to be masterwork at least (a magic one is).
        if (item != null && natural == 0 && ForkClassRules.Pnp(w) && !OccultSlayerRules.IsMasterwork(w, item)) return NotMasterwork;
        var weapon = item;
        bool body = item == null || natural > 0;
        if (body ? Chosen(c) == Id(w, item, natural) : IsSignature(w, c, item))
        {
            enhancement = body ? FistInt(c, EnhLocal) : Int(item!, EnhLocal);
            mask = body ? FistInt(c, AbilLocal) : Int(item!, AbilLocal);
            bane = body ? FistInt(c, BaneLocal) : Int(item!, BaneLocal);
        }
        int nativeEnhancement = Native(w, weapon, 0).Enhancement;
        int Total(int e, int m) => Math.Max(e, nativeEnhancement) + MaskCost(w, m) + Native(w, weapon, m).Abilities;
        int before = Total(enhancement, mask);
        if (choice == 0)
        {
            enhancement = Math.Max(enhancement, nativeEnhancement) + 1;
            if (enhancement > MaxEnhancement) return EnhancementLimit;
        }
        else
        {
            var t = Abilities(w);
            int row = choice - 1;
            if (!t.Has(row)) return WrongWeapon;
            if (!ForkClassRules.Pnp(w) && t.GetInt(row, "Flag", 0) is FlagGhostTouch or FlagThrowing or FlagReturning) return WrongWeapon;   // request 456, 16: the swordsage's own, tabletop only
            if (HasRow(mask, row)) return HasIt;
            if (Math.Max(enhancement, nativeEnhancement) < 1) return NeedsEnhancement;
            if (!Fits(stats, t.GetInt(row, "Kind", 0))) return WrongWeapon;
            if (t.GetInt(row, "Flag", 0) == FlagBane)
            {
                bane = Int(c, BanePickLocal);
                if (bane <= 0) return NoBaneType;
            }
            int group = t.GetInt(row, "Group", 0);
            for (int i = 0; i < t.RowCount; i++)
            {
                if (group == 0 || !HasRow(mask, i) || t.GetInt(i, "Group", 0) != group) continue;
                if (t.GetInt(i, "Cost", 0) >= t.GetInt(row, "Cost", 0)) return HasIt;
                mask &= ~(1 << i);
            }
            mask |= 1 << row;
            if (Total(enhancement, mask) <= before) return HasIt;      // the weapon has it of its own
        }
        int after = Total(enhancement, mask);
        if (after > level) return LevelLimit;
        int price = XpPerSquare * (after * after - before * before);
        // Every natural weapon of the kind is imbued, each a tenth more: both hands, two claws, one bite.
        if (item == null) price = price * 12 / 10;
        else if (natural > 0) price = price * (10 + natural) / 10;
        return c.Experience - price < CreatureRules.XPForLevel(w, c.TotalLevel) ? NoExperience : price;
    }

    /// <summary>The price in experience of a power for the weapon in hand, or (negative) why it can't have it.</summary>
    public static int Quote(World w, Creature c, int choice) => Plan(w, c, choice, out _, out _, out _);

    /// <summary>The end of the ritual: pays the price and gives the power. The old signature weapon, if another, loses its own.</summary>
    public static int Imbue(World w, Creature c, int choice)
    {
        int price = Plan(w, c, choice, out var item, out int enhancement, out int mask, out int bane, out int natural);
        if (price < 0) return price;
        CreatureRules.SetXP(w, c, c.Experience - price);
        string id = Id(w, item, natural);
        if (Chosen(c) is { Length: > 0 } old && old != id) Forsake(w, c, old);
        Remember(c, ItemLocal, id);
        if (item == null || natural > 0)
        {
            Remember(c, EnhLocal, enhancement);
            Remember(c, AbilLocal, mask);
            Remember(c, BaneLocal, bane);
            Wielded(w, c);
            return price;
        }
        // Another Kensai's weapon, or one this Kensai has left: what it had is gone.
        if (item.Locals.Strings.ContainsKey(OwnerLocal) && !IsSignature(w, c, item)) Clear(w, item);
        item.Locals.Strings[OwnerLocal] = Uuid(w, c);
        item.Locals.Ints[EnhLocal] = enhancement;
        item.Locals.Ints[AbilLocal] = mask;
        item.Locals.Ints[BaneLocal] = bane;
        item.Properties.RemoveAll(p => IsPower(p) && !ForkClassRules.OnOtherEnd(p));
        item.Properties.AddRange(Powers(w, enhancement, mask, bane, Native(w, item, 0).Enhancement));
        item.Reprice();
        w.MarkChanged(item);
        Wielded(w, c);
        return price;
    }

    static void Remember(Creature c, string name, string value)
    {
        c.Locals.Strings[name] = value;
        if (Skin(c) is { } skin) skin.Locals.Strings[name] = value;
    }

    static void Remember(Creature c, string name, int value)
    {
        c.Locals.Ints[name] = value;
        if (Skin(c) is { } skin) skin.Locals.Ints[name] = value;
    }

    static void Forsake(World w, Creature c, string old)
    {
        if (old == Fists || old.StartsWith(Natural, StringComparison.Ordinal))
        {
            Remember(c, EnhLocal, 0);
            Remember(c, AbilLocal, 0);
            Remember(c, BaneLocal, 0);
            Remember(c, StoredLocal, 0);
        }
        else if (w.System<PersistenceSystem>().ByUuid(old) is Item item) Clear(w, item);
    }

    static void Clear(World w, Item item)
    {
        item.Properties.RemoveAll(IsPower);
        item.Locals.Strings.Remove(OwnerLocal);
        foreach (var name in new[] { EnhLocal, AbilLocal, BaneLocal, EnhLocal + Other, AbilLocal + Other, StoredLocal }) item.Locals.Ints.Remove(name);
        item.Reprice();
        w.MarkChanged(item);
    }

    /// <summary>A double weapon turned round (<see cref="ForkClassRules.SwapEnds"/>): what each end has been paid for goes with it.</summary>
    public static void SwapEnds(Item item)
    {
        foreach (var name in new[] { EnhLocal, AbilLocal })
        {
            int first = Int(item, name), other = Int(item, name + Other);
            if (first == 0 && other == 0) continue;
            item.Locals.Ints[name] = other;
            item.Locals.Ints[name + Other] = first;
        }
    }

    /// <summary>The abilities on what this attack strikes with: the signature weapon's end, or the fists or natural weapons.</summary>
    static int Mask(AttackContext a)
    {
        var w = a.World;
        int mask = 0;
        if (IsSignature(w, a.Attacker, a.Weapon))
        {
            mask = Int(a.Weapon!, ForkClassRules.OtherEndStrikes(w, a.Attacker, a.Weapon!, a.OffHand, a.ExtraAttack) ? AbilLocal + Other : AbilLocal);
            if (!ForkClassRules.Pnp(w)) mask |= Int(a.Weapon!, AbilLocal + Other);
        }
        else if (BodyStrikes(a)) mask = FistInt(a.Attacker, AbilLocal);
        return mask;
    }

    /// <summary>The engine's own ability (Flag) is on what this attack strikes with.</summary>
    static bool Flagged(AttackContext a, int flag) => HasFlag(a.World, Mask(a), flag);

    /// <summary>The OnHit scripts (fork_weapability.2da) of the abilities on what this attack strikes with.</summary>
    public static IEnumerable<string> HitScripts(AttackContext a) => Mask(a) is not 0 and var mask ? Abilities(a.World).HitScripts(mask) : Array.Empty<string>();

    static bool HasFlag(World w, int mask, int flag)
    {
        if (mask == 0) return false;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++) if (HasRow(mask, i) && t.GetInt(i, "Flag", 0) == flag) return true;
        return false;
    }

    /// <summary>Speed: one more attack with the weapon in a round; it doesn't add to haste.</summary>
    public static bool Speed(World w, Creature c, Item? main)
    {
        if (main == null) return BodyChosen(w, c) && HasFlag(w, FistInt(c, AbilLocal), FlagSpeed);
        return IsSignature(w, c, main) && HasFlag(w, Int(main, AbilLocal), FlagSpeed);
    }

    public static bool Vorpal(AttackOutcome o) => o.Roll == 20 && o.Critical && !o.CriticalImmune && Flagged(o.Context, FlagVorpal);

    public static bool IsVorpal(AttackContext a) => Flagged(a, FlagVorpal);

    public static bool Wounds(AttackContext a) => Flagged(a, FlagWounding);

    /// <summary>Seeking (DMG 225): a ranged attack's miss chances don't apply.</summary>
    public static bool Seeks(AttackContext a) => a.Ranged && Flagged(a, FlagSeeking);

    /// <summary>Distance (DMG 224): the range increment is doubled.</summary>
    public static bool Distant(AttackContext a) => a.Ranged && Flagged(a, FlagDistance);

    /// <summary>Ghost touch (DMG 224), tabletop only: the blow strikes an incorporeal creature as usual (<see cref="ForkIncorporeal"/>).</summary>
    public static bool GhostTouches(AttackContext a) => ForkClassRules.Pnp(a.World) && Flagged(a, FlagGhostTouch);

    /// <summary>Throwing (DMG 226), tabletop only: the signature weapon is thrown without the -4 (<see cref="CombatSystem.ThrowMelee"/>).</summary>
    public static bool Throws(AttackContext a) => ForkClassRules.Pnp(a.World) && Flagged(a, FlagThrowing);

    /// <summary>Returning (DMG 225), tabletop only: the thrown signature weapon comes back to its owner's hand.</summary>
    public static bool ComesBack(AttackContext a) => ForkClassRules.Pnp(a.World) && Flagged(a, FlagReturning);

    /// <summary>Merciful (DMG 225): the blow's damage is nonlethal, unless the Kensai has suppressed it.</summary>
    public static bool Merciful(AttackContext a) => Flagged(a, FlagMerciful) && Int(a.Attacker, MercyOffLocal) == 0;

    /// <summary>Vicious (DMG 226): a melee hit also deals 1d6 to the wielder.</summary>
    public static bool Vicious(AttackContext a) => !a.Ranged && Flagged(a, FlagVicious);

    /// <summary>Thundering (DMG 226): a critical deafens for good unless the target makes a DC 14 Fortitude save.</summary>
    public static bool Thunders(AttackContext a) => Flagged(a, FlagThundering);

    /// <summary>The signature weapon the creature holds in its main hand, or fists or natural weapons (null item) when that is it, if it has the ability.</summary>
    static bool Holds(World w, Creature c, int flag, out Item? item)
    {
        item = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        if (item != null) return IsSignature(w, c, item) && HasFlag(w, Int(item, AbilLocal) | (ForkClassRules.Pnp(w) ? 0 : Int(item, AbilLocal + Other)), flag);
        return BodyChosen(w, c) && HasFlag(w, FistInt(c, AbilLocal), flag);
    }

    /// <summary>
    /// Defending (DMG 225): the enhancement the Kensai has moved to AC (<see cref="DefendLocal"/>), no more than the weapon has. It
    /// comes off this attack's enhancement bonus.
    /// </summary>
    public static int Defended(AttackContext a, int enhancement) =>
        !a.Ranged && enhancement > 0 && Flagged(a, FlagDefending) ? Math.Min(enhancement, Math.Max(0, Int(a.Attacker, DefendLocal))) : 0;

    /// <summary>The AC a defending signature weapon in hand gives its wielder: a bonus that stacks with all others.</summary>
    public static int DefendingBonus(World w, Creature c)
    {
        int want = Int(c, DefendLocal);
        if (want <= 0 || !Holds(w, c, FlagDefending, out var item)) return 0;
        int enhancement = item == null ? FistInt(c, EnhLocal) : Math.Max(Int(item, EnhLocal), Native(w, item, 0).Enhancement);
        return Math.Min(want, enhancement);
    }

    /// <summary>Brilliant energy (DMG 224): armour and shield bonuses don't count against it.</summary>
    public static bool Brilliant(AttackContext a) => Flagged(a, FlagBrilliant);

    /// <summary>A brilliant energy weapon can't harm undead, constructs or objects.</summary>
    public static bool HarmsNothing(AttackContext a) =>
        Brilliant(a) && (a.Target is not Creature t || t.Race is NwRules.RacialTypeUndead or CombatK.RaceConstruct);

    /// <summary>Mighty cleaving (DMG 225): one more Cleave a round.</summary>
    public static int ExtraCleaves(World w, Creature c) => Holds(w, c, FlagMightyCleaving, out _) ? 1 : 0;

    /// <summary>Ki focus (DMG 225): ki attacks (Stunning Fist, Quivering Palm, ki strike) go through the weapon as through a fist.</summary>
    public static bool KiFocused(AttackContext a) => !a.Ranged && Flagged(a, FlagKiFocus);

    static int StoreInt(Creature c, Item? item, string name) => item != null ? Int(item, name) : FistInt(c, name);

    static void StoreSet(World w, Creature c, Item? item, string name, int value)
    {
        if (item == null) { Remember(c, name, value); return; }
        item.Locals.Ints[name] = value;
        w.MarkChanged(item);
    }

    /// <summary>A spell anyone can aim at a creature (not personal, not only a spot).</summary>
    internal static bool AimsAtCreatures(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        if (t.Get(spell, "Range") == "P") return false;
        var target = t.Get(spell, "TargetType");
        return target.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(target.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int bits) && (bits & 2) != 0;
    }

    /// <summary>
    /// Spell storing (DMG 225): with <see cref="StoringLocal"/> set, a spell of 3rd level or lower that can target a creature, cast at a
    /// Kensai holding an empty spell storing weapon, goes into the weapon instead of taking effect: its caster level, metamagic and
    /// DC are the caster's. True when it was caught (the impact script doesn't run).
    /// </summary>
    public static bool Stores(World w, GameObject caster, SpellCastInfo info)
    {
        if (info.FeatId >= 0 || w.Get(info.Target) is not Creature c || Int(c, StoringLocal) == 0) return false;
        if (!Holds(w, c, FlagSpellStoring, out var item) || StoreInt(c, item, StoredLocal) > 0) return false;
        int level = info.SpellLevel >= 0 ? info.SpellLevel : w.Resources.TwoDA("spells").GetInt(info.SpellId, "Innate");
        if (level > MaxStoredLevel || !AimsAtCreatures(w, info.SpellId)) return false;
        StoreSet(w, c, item, StoredLocal, info.SpellId + 1);
        StoreSet(w, c, item, StoredLevel, info.CasterLevel);
        StoreSet(w, c, item, StoredMeta, info.MetaMagicCast);
        StoreSet(w, c, item, StoredClass, info.ClassType);
        StoreSet(w, c, item, StoredSpellLevel, level);
        StoreSet(w, c, item, StoredDc, CreatureRules.SpellSaveDC(w, caster));
        c.Locals.Ints.Remove(StoringLocal);
        ForkManeuvers.Tell(w, c, "The spell is stored in your weapon.");
        if (caster != c && caster is Creature other) ForkManeuvers.Tell(w, other, "The spell is stored in the weapon.");
        return true;
    }

    /// <summary>
    /// A melee hit with a spell storing weapon lets its spell go at the creature struck, unless the Kensai holds it
    /// (<see cref="HoldLocal"/>): the cast, or null.
    /// </summary>
    public static SpellCastInfo? Release(AttackContext a)
    {
        var w = a.World;
        if (a.Ranged || a.Target is not Creature t || !Flagged(a, FlagSpellStoring) || Int(a.Attacker, HoldLocal) != 0) return null;
        var item = IsSignature(w, a.Attacker, a.Weapon) ? a.Weapon : null;
        int spell = StoreInt(a.Attacker, item, StoredLocal) - 1;
        if (spell < 0) return null;
        var info = new SpellCastInfo
        {
            SpellId = spell, CasterLevel = StoreInt(a.Attacker, item, StoredLevel), MetaMagic = StoreInt(a.Attacker, item, StoredMeta),
            ClassType = StoreInt(a.Attacker, item, StoredClass), SpellLevel = StoreInt(a.Attacker, item, StoredSpellLevel),
            SaveDC = StoreInt(a.Attacker, item, StoredDc), Target = t.Id, TargetLocation = t.Location,
        };
        StoreSet(w, a.Attacker, item, StoredLocal, 0);
        ForkManeuvers.Tell(w, a.Attacker, "Your weapon lets its stored spell go.");
        return info;
    }

    /// <summary>
    /// The dice of the powers that aren't multiplied: merciful 1d6, vicious 2d6 (both like the weapon's own damage), and on a
    /// critical a burst's or thundering weapon's dice of its element, one die for x2, two for x3, three for x4 (DMG 224-226).
    /// </summary>
    public static void ExtraDamage(AttackContext a, DamageRoll d, int baseType, bool critical, int multiplier)
    {
        int mask = Mask(a);
        if (mask == 0) return;
        var w = a.World;
        if (HasFlag(w, mask, FlagMerciful) && Int(a.Attacker, MercyOffLocal) == 0) d.Add(baseType, a.Dice.Roll(1, 6));
        if (!a.Ranged && HasFlag(w, mask, FlagVicious)) d.Add(baseType, a.Dice.Roll(2, 6));
        if (!critical || multiplier < 2) return;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++)
            if (HasRow(mask, i) && t.GetInt(i, "Flag", 0) is FlagBurst or FlagThundering && t.GetInt(i, "Element", 0) is > 0 and var element)
                d.Add(element, a.Dice.Roll(multiplier - 1, Math.Max(1, t.GetInt(i, "Die", 10))));
    }

    /// <summary>
    /// A holy, unholy, axiomatic or anarchic signature weapon gives its wielder a negative level while held when the wielder is of
    /// the alignment it opposes (DMG 225): an effect tagged <see cref="MisalignedTag"/>, renewed when the hands change.
    /// </summary>
    public static void Wielded(World w, Creature c)
    {
        if (Chosen(c).Length == 0 && !c.Effects.Any(e => e.Tag == MisalignedTag)) return;
        int levels = 0;
        var t = Abilities(w);
        void Count(int mask)
        {
            for (int i = 0; i < t.RowCount; i++)
                if (HasRow(mask, i) && t.GetInt(i, "Align", 0) switch
                    {
                        1 => CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignEvil,
                        2 => CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignGood,
                        3 => CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignChaotic,
                        4 => CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignLawful,
                        _ => false,
                    }) { levels++; return; }
        }
        foreach (int slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
            if (c.Equipment.GetValueOrDefault(slot) is { } item && IsSignature(w, c, item))
                Count(Int(item, AbilLocal) | Int(item, AbilLocal + Other));
        if (BodyChosen(w, c)) Count(FistInt(c, AbilLocal));
        var effects = w.System<EffectSystem>();
        int now = c.Effects.Where(e => e.Tag == MisalignedTag).Sum(e => e.Ints[0]);
        if (now == levels) return;
        effects.RemoveWhere(c, e => e.Tag == MisalignedTag);
        if (levels == 0) return;
        var k = EffectConstants.Of(w);
        var drain = new Effect { Type = k["EFFECT_TYPE_NEGATIVELEVEL"], SubType = k.Supernatural, Creator = c.Id, Tag = MisalignedTag };
        drain.Ints[0] = levels;
        effects.Apply(drain, k.Permanent, c, 0);
    }

    public static bool Disrupts(AttackContext a) => a.Target is Creature t && t.Race == NwRules.RacialTypeUndead && Flagged(a, FlagDisruption);

    /// <summary>The signature launcher of a shot: what it shoots carries its powers (the original's launchers add no enhancement to damage).</summary>
    public static Item? Launcher(AttackContext a) => a.Ranged && !a.Thrown && IsSignature(a.World, a.Attacker, a.Weapon) ? a.Weapon : null;

    /// <summary>A signature launcher's enhancement bonus on damage.</summary>
    public static int LauncherDamage(AttackContext a, int enhancement) => Launcher(a) == null ? 0 : Math.Max(0, enhancement);

    // ------------------------------------------------------------------ the other abilities

    /// <summary>
    /// The bonus on a skill: Ki Projection (half the class level on Bluff, Persuade, Gather Information and Intimidate, all of it
    /// from 8th level on) and, for Concentration, a Ki Warlord's presence.
    /// </summary>
    public static int SkillBonus(World w, Creature c, int skill)
    {
        if (skill == SkillIds.Concentration) return WarlordBonus(w, c);
        if (!CreatureRules.HasFeat(w, c, FeatProjection, ignoreUses: true)
            || !Projects(w, skill)) return 0;
        int level = Level(w, c, FeatProjection);
        return level >= 8 ? level : level / 2;
    }

    /// <summary>What <see cref="DoubtPenalty"/> takes off.</summary>
    public const int Doubted = 10;

    /// <summary>
    /// Request 278 (PnP): a creature that saw through a Ki Projection speaker's bluff (<see cref="ForkLies.Doubts"/>) has +10
    /// against its Bluff, Diplomacy, Gather Information and Intimidate until trust is won back. Returned as what the speaker's
    /// check loses (0 or -10), for a check or a contest against <paramref name="listener"/>.
    /// </summary>
    public static int DoubtPenalty(World w, Creature speaker, GameObject? listener, int skill) =>
        listener is Creature other && other != speaker && ForkRaceGaps.Tabletop(w) && ForkLies.Doubts(speaker, other)
        && CreatureRules.HasFeat(w, speaker, FeatProjection, ignoreUses: true) && Projects(w, skill) ? -Doubted : 0;

    static bool Projects(World w, int skill) =>
        w.Resources.TwoDA("skills").Get(skill, "Label") is "Bluff" or "Persuade" or "GatherInformation" or "Intimidate";

    /// <summary>
    /// Ki Warlord: where there is fighting, allies within 30 feet of one have a +1 morale bonus on attack rolls, Will saves and
    /// Concentration checks (+2 when lawful). It inspires those around the warlord, not the warlord; several don't add up.
    /// </summary>
    public static int WarlordBonus(World w, GameObject o)
    {
        if (o is not Creature { IsDead: false, Area: not null } c) return 0;
        foreach (var other in c.Area.Objects.OfType<Creature>())
            if (other != c && !other.IsDead && (other.InCombat || c.InCombat)
                && System.Numerics.Vector3.Distance(other.Position, c.Position) <= 30 * 0.3048f
                && Has(w, other, FeatWarlord) && w.Factions.IsFriendOf(other, c)) return Lawful(c) ? 2 : 1;
        return 0;
    }

    /// <summary>
    /// Withstand: against a spell that fills an area the Kensai may make a Concentration check for the Reflex save. The player
    /// chooses (<see cref="WithstandLocal"/>): always, never, or whichever is the likelier to succeed. Null when the save is rolled as usual.
    /// </summary>
    public static int? Withstand(World w, Creature c, int save, int dc, int saveType, GameObject? versus, int spell, int extra)
    {
        int mode = Int(c, WithstandLocal);
        if (mode == 2 || save != NwRules.SaveReflex || spell < 0 || !Has(w, c, FeatWithstand) || !AreaSpell(w, spell)) return null;
        if (CreatureRules.ImmunityForSaveType(saveType) is > 0 and var immune && CreatureRules.IsImmune(w, c, immune, versus)) return null;
        var skills = w.System<SkillSystem>();
        int check = Math.Clamp(21 + skills.Bonus(c, SkillIds.Concentration) - dc, 0, 20);
        int reflex = Math.Clamp(21 + CreatureRules.SavingThrow(w, c, save, saveType, versus) + extra - dc, 1, 19);
        if (mode == 0 && check <= reflex) return null;
        return skills.Check(c, SkillIds.Concentration, dc, versus: versus).Success ? CreatureRules.SaveSucceeded : CreatureRules.SaveFailed;
    }

    /// <summary>A spell (not a creature's ability or a feat) with an area.</summary>
    static bool AreaSpell(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        if (t.GetInt(spell, "UserType", 0) != 1) return false;
        if (t.ColumnIndex("TargetShape") >= 0 && !t.IsEmpty(spell, "TargetShape")) return true;
        var target = t.Get(spell, "TargetType");
        return target.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(target.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int bits) && (bits & 4) != 0;
    }

    /// <summary>
    /// Instill: what the Kensai has given away, or someone has been given: an effect tagged ZH_Instill:attack:fort:reflex:will, the base
    /// attack bonus (part 0) and base saves (parts 1-3) it adds, negative on the giver.
    /// </summary>
    public static int Instilled(Creature c, int part)
    {
        int total = 0;
        foreach (var e in c.Effects)
        {
            if (!e.Tag.StartsWith(InstillTag, StringComparison.Ordinal)) continue;
            var parts = e.Tag[InstillTag.Length..].Split(':');
            if (part < parts.Length && int.TryParse(parts[part], out int v)) total += v;
        }
        return total;
    }

    // ------------------------------------------------------------------ the oath (接口 160)

    /// <summary>A broken oath is waiting for an atonement (the local, or the skin's).</summary>
    public static bool Broken(Creature c) => FistInt(c, BrokenLocal) == 1;

    /// <summary>The Kensai class: the fork_classfeat row giving the signature weapon; -1 without one.</summary>
    public static int ClassId(World w)
    {
        var t = w.Resources.TwoDA("fork_classfeat");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == FeatSignature) return t.GetInt(i, "Class", -1);
        return -1;
    }

    static bool IsKensai(World w, Creature c) => CreatureRules.HasFeat(w, c, FeatSignature, ignoreUses: true);

    /// <summary>
    /// Breaks the Kensai's oath (PnP rules; false under the classic rules or when it is broken already), firing
    /// <see cref="OathEvent"/> (REASON, ITEM) and telling a player.
    /// </summary>
    public static bool BreakOath(World w, Creature c, string reason, Item? item = null)
    {
        if (!ForkClassRules.Pnp(w) || Broken(c)) return false;
        Remember(c, BrokenLocal, 1);
        Forget(c, AtonedLocal);
        Nwnx.NwnxEvent.Begin(w, OathEvent, c)?.Add("REASON", reason).Add("ITEM", item).Fire();
        if (c.IsPC) w.Output?.SendMessage(c, "你违背了剑圣的誓言，失去所有剑圣能力，也不能再升剑圣等级，直到有人为你施放赎罪术。");
        return true;
    }

    /// <summary>
    /// Ends a broken oath (an atonement). A Kensai not lawful now keeps it until it is lawful again, and is not seen as
    /// breaking it anew meanwhile. False when nothing was broken.
    /// </summary>
    public static bool Atone(World w, Creature c)
    {
        if (!Broken(c)) return false;
        Forget(c, BrokenLocal);
        if (!Lawful(c)) Remember(c, AtonedLocal, 1);
        Nwnx.NwnxEvent.Begin(w, OathEvent, c)?.Add("REASON", Atoned).Add("ITEM", (GameObject?)null).Fire();
        if (c.IsPC) w.Output?.SendMessage(c, "赎罪术洗清了你违背的誓言。");
        return true;
    }

    static void Forget(Creature c, string name)
    {
        c.Locals.Ints.Remove(name);
        Skin(c)?.Locals.Ints.Remove(name);
    }

    /// <summary>Once a second (SpellSystem): a Kensai seen not lawful has broken its oath (PnP rules).</summary>
    public static void Poll(World w)
    {
        if (!ForkClassRules.Pnp(w)) return;
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>())
            {
                if (c.IsDead || c.IsDestroyed || Broken(c) || !IsKensai(w, c)) continue;
                if (Lawful(c)) { if (FistInt(c, AtonedLocal) != 0) Forget(c, AtonedLocal); continue; }
                if (FistInt(c, AtonedLocal) == 0) BreakOath(w, c, Alignment);
            }
    }

    /// <summary>A spell landed (SpellSystem.Landed): an atonement from a caster of the Kensai's alignment ends a broken oath.</summary>
    public static void SpellLanded(World w, GameObject target, uint caster, int spell)
    {
        if (target is not Creature c || spell < 0 || !Broken(c) || !ForkClassRules.Pnp(w)) return;
        if (w.Resources.TwoDA("spells").Get(spell, "Label").IndexOf("Atonement", StringComparison.OrdinalIgnoreCase) < 0) return;
        if (w.Get(caster) is Creature by && by != c && (CreatureRules.LawChaos(by.LawfulChaotic) != CreatureRules.LawChaos(c.LawfulChaotic)
            || CreatureRules.GoodEvil(by.GoodEvil) != CreatureRules.GoodEvil(c.GoodEvil))) return;
        Atone(w, c);
    }

    /// <summary>
    /// An item left a creature's hands of its own doing (InventorySystem: given, sold, dropped, put away). Its signature
    /// weapon (or a bag holding it) fires <see cref="ForsakeEvent"/> (ITEM, HOW, TO); unless skipped, giving or selling it
    /// breaks the oath (PnP rules).
    /// </summary>
    public static void LeftHands(World w, Creature c, Item item, GameObject? to)
    {
        if (!ForkClassRules.Pnp(w) || c.IsDead || c.IsDestroyed || Broken(c) || !IsKensai(w, c)) return;
        string uuid = Uuid(w, c);
        var weapon = new[] { item }.Concat(item.Inventory).FirstOrDefault(i => i.Locals.Strings.GetValueOrDefault(OwnerLocal) == uuid);
        if (weapon == null) return;
        string how = to switch { Store => Sold, Creature => Given, null => Dropped, _ => Stored };
        if (Nwnx.NwnxEvent.Begin(w, ForsakeEvent, c)?.Add("ITEM", weapon).Add("HOW", how).Add("TO", to).Fire() == true) return;
        if (how is Given or Sold) BreakOath(w, c, Forsaken, weapon);
    }

    /// <summary>Why a Kensai can't take a level in its class: a broken oath (PnP rules).</summary>
    public static bool BarsLevel(World w, Creature c, int cls) => cls >= 0 && cls == ClassId(w) && ForkClassRules.Pnp(w) && Broken(c);

    // ------------------------------------------------------------------ for the scripts

    /// <summary>KensaiOathBroken (push the creature): 1 when a broken oath waits for an atonement, 2 when not.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiOathBroken")]
    static void BrokenCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c && Broken(c) ? 1 : 2);

    /// <summary>KensaiBreakOath (push the creature): breaks its oath (a script's judgement); 1 done, 2 not (classic, or broken already).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiBreakOath")]
    static void BreakCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c && BreakOath(n.World, c, Script) ? 1 : 2);

    /// <summary>KensaiAtone (push the creature): ends a broken oath as an atonement does; 1 done, 2 nothing was broken.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiAtone")]
    static void AtoneCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c && Atone(n.World, c) ? 1 : 2);

    /// <summary>KensaiQuote (push the Kensai, then the choice): the price, or why not (negative).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiQuote")]
    static void QuoteCall(Nwnx.NwnxCall n)
    {
        int choice = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Quote(n.World, c, choice) : NotKensai);
    }

    /// <summary>KensaiImbue (push the Kensai, then the choice): gives the power; the price paid, or why not (negative).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiImbue")]
    static void ImbueCall(Nwnx.NwnxCall n)
    {
        int choice = n.PopInt();
        n.Push(n.PopObject() is Creature c ? Imbue(n.World, c, choice) : NotKensai);
    }

    /// <summary>KensaiBaseSave (push the creature, then SAVING_THROW_FORT/REFLEX/WILL): its base saving throw.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiBaseSave")]
    static void BaseSaveCall(Nwnx.NwnxCall n)
    {
        int save = n.PopInt();
        n.Push(n.PopObject() is Creature c ? CreatureRules.BaseSave(n.World, c, save) : 0);
    }

    /// <summary>KensaiFlag (push the Kensai, then a Flag): 1 when what the ritual works on (the main hand, or the natural weapons asked about) has that power.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiFlag")]
    static void FlagCall(Nwnx.NwnxCall n)
    {
        int flag = n.PopInt();
        if (n.PopObject() is not Creature c || !Weapon(n.World, c, out var item, out _, out int natural)) { n.Push(0); return; }
        bool body = item == null || natural > 0;
        int mask = body ? (Chosen(c) == Id(n.World, item, natural) ? FistInt(c, AbilLocal) : 0)
            : IsSignature(n.World, c, item) ? Int(item!, AbilLocal) | Int(item!, AbilLocal + Other) : 0;
        n.Push(HasFlag(n.World, mask, flag) ? 1 : 0);
    }

    /// <summary>KensaiLawful (push the creature): 1 when it still keeps its oath, 2 when not.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiLawful")]
    static void LawfulCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c && Keeps(n.World, c) ? 1 : 2);
}
