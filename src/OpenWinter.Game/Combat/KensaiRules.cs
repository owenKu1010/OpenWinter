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
/// or pierces, 3 melee that cuts, 4 melee that bludgeons), Align (1 not for evil owners, 2 not for good ones), Group (abilities of
/// a group replace one another), Type/SubType/CostValue/Param (an item property, Type -1 for none) and Flag (what the engine does itself).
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
    const string OwnerLocal = "ZH_KS_OWNER", EnhLocal = "ZH_KS_ENH", AbilLocal = "ZH_KS_ABIL", ItemLocal = "ZH_KS_ITEM", Other = "2";
    const string Fists = "fists", Table = "fork_kensai";
    const int MaxEnhancement = 5, Permanent = 2, XpPerSquare = 40;
    public const string BrokenLocal = "OW_KENSAI_BROKEN", AtonedLocal = "OW_KENSAI_ATONED", ForsakeEvent = "OW_ON_KENSAI_FORSAKE",
        OathEvent = "OW_ON_KENSAI_OATH";
    public const string Alignment = "ALIGNMENT", Forsaken = "FORSAKE", Script = "SCRIPT", Atoned = "ATONED";
    public const string Dropped = "DROPPED", Stored = "STORED", Given = "GIVEN", Sold = "SOLD";
    public const int FlagSpeed = 1, FlagVorpal = 2, FlagWounding = 3, FlagDisruption = 4, FlagBurst = 5;

    /// <summary>Why a weapon can't be given a power, as a negative price (the script's message number).</summary>
    public const int NotKensai = -1, NoFocus = -2, WrongWeapon = -3, LevelLimit = -4, HasIt = -5, NeedsEnhancement = -6, EnhancementLimit = -7,
        NoExperience = -8, WrongAlignment = -9;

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

    static bool FistsChosen(World w, Creature c) => Chosen(c) == Fists && Has(w, c, FeatSignature);

    /// <summary>An unarmed strike, also as PRC8 makes one (a creature weapon it puts on the character).</summary>
    static bool Unarmed(AttackContext a) => a.Weapon == null ? !a.Ranged
        : a.CreatureWeapon && (a.Weapon.Tag.StartsWith("prc_unarmed_", StringComparison.OrdinalIgnoreCase)
            || a.Weapon.Template.GetString("TemplateResRef").StartsWith("prc_unarmed_", StringComparison.OrdinalIgnoreCase));

    /// <summary>What the fists' powers add to an unarmed strike.</summary>
    public static IEnumerable<ItemProperty> FistProperties(AttackContext a) =>
        Unarmed(a) && FistsChosen(a.World, a.Attacker)
            ? Powers(a.World, FistInt(a.Attacker, EnhLocal), FistInt(a.Attacker, AbilLocal), 2) : [];

    static TwoDA Abilities(World w) => w.Resources.TwoDA(Table);

    static bool HasRow(int mask, int row) => (mask & (1 << row)) != 0;

    static IEnumerable<ItemProperty> Powers(World w, int enhancement, int mask, int critMultiplier)
    {
        if (enhancement > 0) yield return Property(w, CombatK.IpEnhancement, -1, enhancement, -1);
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!HasRow(mask, i)) continue;
            if (t.GetInt(i, "Type", -1) is >= 0 and var type)
                yield return Property(w, type, t.GetInt(i, "SubType", -1), t.GetInt(i, "CostValue", -1), t.GetInt(i, "Param", -1));
            // A burst adds dice to a critical: one ten-sided die, and one more for each step of the multiplier above x2.
            if (t.GetInt(i, "Flag", 0) == FlagBurst)
                yield return Property(w, CombatK.IpMassiveCriticals, -1, critMultiplier >= 4 ? 55 : critMultiplier == 3 ? 13 : 9, -1);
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
    static bool Weapon(World w, Creature c, out Item? item, out WeaponStats stats)
    {
        item = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        stats = Rules(w).Stats(item);
        return item == null || Rules(w).IsWeapon(item) && item.StackSize <= 1;
    }

    static bool Fits(WeaponStats s, int kind)
    {
        bool cuts = s.Type is 3 or 4, pierces = s.Type is 1 or 4 or 5, bludgeons = s.Type is 2 or 5;
        return kind == 0 || !s.Ranged && kind switch { 1 => true, 2 => cuts || pierces, 3 => cuts, 4 => bludgeons, _ => false };
    }

    /// <summary>
    /// The state a choice leads to, and its price in experience (or why it isn't possible). Choice 0 raises the enhancement
    /// bonus by one, n adds row n-1 of the table.
    /// </summary>
    static int Plan(World w, Creature c, int choice, out Item? item, out int enhancement, out int mask)
    {
        enhancement = mask = 0;
        bool usable = Weapon(w, c, out item, out var stats);
        int level = Level(w, c, FeatSignature);
        if (level <= 0) return NotKensai;
        if (!usable) return WrongWeapon;
        if (!Rules(w).HasWeaponFeat(c, stats, WeaponFeat.Focus)) return NoFocus;
        var weapon = item;
        if (item == null ? Chosen(c) == Fists : IsSignature(w, c, item))
        {
            enhancement = item == null ? FistInt(c, EnhLocal) : Int(item, EnhLocal);
            mask = item == null ? FistInt(c, AbilLocal) : Int(item, AbilLocal);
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
            if (row < 0 || row >= t.RowCount) return WrongWeapon;
            if (HasRow(mask, row)) return HasIt;
            if (Math.Max(enhancement, nativeEnhancement) < 1) return NeedsEnhancement;
            if (!Fits(stats, t.GetInt(row, "Kind", 0))) return WrongWeapon;
            int side = CreatureRules.GoodEvil(c.GoodEvil), barred = t.GetInt(row, "Align", 0);
            if (barred == 1 && side == NwRules.AlignEvil || barred == 2 && side == NwRules.AlignGood) return WrongAlignment;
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
        // Both hands are imbued, and each natural weapon costs a tenth more.
        if (item == null) price = price * 12 / 10;
        return c.Experience - price < CreatureRules.XPForLevel(w, c.TotalLevel) ? NoExperience : price;
    }

    /// <summary>The price in experience of a power for the weapon in hand, or (negative) why it can't have it.</summary>
    public static int Quote(World w, Creature c, int choice) => Plan(w, c, choice, out _, out _, out _);

    /// <summary>The end of the ritual: pays the price and gives the power. The old signature weapon, if another, loses its own.</summary>
    public static int Imbue(World w, Creature c, int choice)
    {
        int price = Plan(w, c, choice, out var item, out int enhancement, out int mask);
        if (price < 0) return price;
        CreatureRules.SetXP(w, c, c.Experience - price);
        string id = item == null ? Fists : Uuid(w, item);
        if (Chosen(c) is { Length: > 0 } old && old != id) Forsake(w, c, old);
        Remember(c, ItemLocal, id);
        if (item == null)
        {
            Remember(c, EnhLocal, enhancement);
            Remember(c, AbilLocal, mask);
            return price;
        }
        // Another Kensai's weapon, or one this Kensai has left: what it had is gone.
        if (item.Locals.Strings.ContainsKey(OwnerLocal) && !IsSignature(w, c, item)) Clear(w, item);
        item.Locals.Strings[OwnerLocal] = Uuid(w, c);
        item.Locals.Ints[EnhLocal] = enhancement;
        item.Locals.Ints[AbilLocal] = mask;
        item.Properties.RemoveAll(p => IsPower(p) && !ForkClassRules.OnOtherEnd(p));
        item.Properties.AddRange(Powers(w, enhancement, mask, Rules(w).Stats(item).CritMult));
        item.Reprice();
        w.MarkChanged(item);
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
        if (old == Fists)
        {
            Remember(c, EnhLocal, 0);
            Remember(c, AbilLocal, 0);
        }
        else if (w.System<PersistenceSystem>().ByUuid(old) is Item item) Clear(w, item);
    }

    static void Clear(World w, Item item)
    {
        item.Properties.RemoveAll(IsPower);
        item.Locals.Strings.Remove(OwnerLocal);
        foreach (var name in new[] { EnhLocal, AbilLocal, EnhLocal + Other, AbilLocal + Other }) item.Locals.Ints.Remove(name);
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

    /// <summary>The engine's own ability (Flag) is on what this attack strikes with.</summary>
    static bool Flagged(AttackContext a, int flag)
    {
        var w = a.World;
        int mask = 0;
        if (IsSignature(w, a.Attacker, a.Weapon))
        {
            mask = Int(a.Weapon!, ForkClassRules.OtherEndStrikes(w, a.Attacker, a.Weapon!, a.OffHand, a.ExtraAttack) ? AbilLocal + Other : AbilLocal);
            if (!ForkClassRules.Pnp(w)) mask |= Int(a.Weapon!, AbilLocal + Other);
        }
        else if (Unarmed(a) && FistsChosen(w, a.Attacker)) mask = FistInt(a.Attacker, AbilLocal);
        return HasFlag(w, mask, flag);
    }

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
        if (main == null) return FistsChosen(w, c) && HasFlag(w, FistInt(c, AbilLocal), FlagSpeed);
        return IsSignature(w, c, main) && HasFlag(w, Int(main, AbilLocal), FlagSpeed);
    }

    public static bool Vorpal(AttackOutcome o) => o.Roll == 20 && o.Critical && !o.CriticalImmune && Flagged(o.Context, FlagVorpal);

    public static bool Wounds(AttackContext a) => Flagged(a, FlagWounding);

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
            || w.Resources.TwoDA("skills").Get(skill, "Label") is not ("Bluff" or "Persuade" or "GatherInformation" or "Intimidate")) return 0;
        int level = Level(w, c, FeatProjection);
        return level >= 8 ? level : level / 2;
    }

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
    /// Withstand: against a spell that fills an area the Kensai may make a Concentration check for the Reflex save, and
    /// does when that is the likelier to succeed. Null when the save is rolled as usual.
    /// </summary>
    public static int? Withstand(World w, Creature c, int save, int dc, int saveType, GameObject? versus, int spell, int extra)
    {
        if (save != NwRules.SaveReflex || spell < 0 || !Has(w, c, FeatWithstand) || !AreaSpell(w, spell)) return null;
        if (CreatureRules.ImmunityForSaveType(saveType) is > 0 and var immune && CreatureRules.IsImmune(w, c, immune, versus)) return null;
        var skills = w.System<SkillSystem>();
        int check = Math.Clamp(21 + skills.Bonus(c, SkillIds.Concentration) - dc, 0, 20);
        int reflex = Math.Clamp(21 + CreatureRules.SavingThrow(w, c, save, saveType, versus) + extra - dc, 1, 19);
        if (check <= reflex) return null;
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

    /// <summary>KensaiLawful (push the creature): 1 when it still keeps its oath, 2 when not.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "KensaiLawful")]
    static void LawfulCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c && Keeps(n.World, c) ? 1 : 2);
}
