using OpenWinter.Game.Scripting;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The soulknife's mind blade (Expanded Psionics Handbook 26-28), the fork's own in place of PRC8's. The blade is an item whose
/// tag is <see cref="BladeTag"/> (a short sword, longsword, bastard sword, a short sword in each hand, or the throwing axe a thrown one is carried as): it works as a mind blade only for one who has the Mind
/// Blade feat. It is a magic weapon whatever its bonus, of its wielder's size (tabletop rules), with +1 enhancement for each four
/// soulknife levels (+5 at 20th), hardness 10 and 10 hit points, and it is gone the moment it leaves the hand. Feats taken for
/// the mind blade (Weapon Focus and the like) count for it in any shape. PRC8's soulknife feats are swapped for the fork's
/// when a character comes in or levels (<see cref="Migrate"/>), those the fork has made so far; the rest stay PRC8's.
/// </summary>
public static class SoulknifeRules
{
    // The class line's block for the soulknife: 27660-27679.
    public const int FeatMindBlade = 27660, FeatThrow = 27661, FeatPsychicStrike = 27662, FeatFreeDraw = 27663, FeatShape = 27664,
        FeatEnhancement = 27665, FeatBladewind = 27666, FeatKnifeToTheSoul = 27667, FeatMultipleThrow = 27668;
    public const int FeatFocus = 27669, FeatGreaterFocus = 27670, FeatSpecialization = 27671, FeatGreaterSpecialization = 27672,
        FeatImprovedCritical = 27673, FeatOverwhelmingCritical = 27674, FeatDevastatingCritical = 27675, FeatEpicFocus = 27676,
        FeatEpicSpecialization = 27677, FeatWeaponOfChoice = 27678;
    /// <summary>The blade's tag. It begins as PRC8's mind blade does, so PRC8's throw and psychic strike still take it until the fork's own are made.</summary>
    public const string BladeTag = "prc_sk_mblade_zhsk";
    public const string PowerTag = "ZH_SOULKNIFE";
    public const int BladeHardness = 10, BladeHitPoints = 10, MaxBonus = 5;
    const int Permanent = 2, ShortSword = 0, Longsword = 1, BastardSword = 3;
    /// <summary>The base item a thrown mind blade takes (throwing axe): the script turns the blade in the hand into it and back.</summary>
    public const int ThrownBlade = 63;

    /// <summary>PRC8's soulknife feats and the fork's feat each becomes (0: it is dropped, PRC8's own convenience).</summary>
    public static readonly IReadOnlyList<(int Prc, int Fork)> Swaps =
    [
        (3600, FeatMindBlade), (3601, FeatMindBlade), (3602, FeatFocus), (3603, FeatGreaterFocus), (3614, FeatImprovedCritical),
        (3615, FeatOverwhelmingCritical), (3616, FeatDevastatingCritical), (3617, FeatSpecialization), (3618, FeatEpicFocus),
        (3619, FeatEpicSpecialization), (3621, 0), (3622, FeatWeaponOfChoice),
        (3604, FeatThrow), (3605, FeatPsychicStrike), (3610, FeatKnifeToTheSoul), (3620, FeatMultipleThrow), (3607, FeatShape), (3609, FeatBladewind),
        (3606, FeatFreeDraw), (3608, FeatEnhancement),
    ];

    /// <summary>PRC8 feats that go once the fork's feat beside them is made: Knife to the Soul's two die radials.</summary>
    public static readonly IReadOnlyList<(int Prc, int Fork)> Drops = [(3611, FeatKnifeToTheSoul), (3612, FeatKnifeToTheSoul)];

    static bool AnyPrc(Creature c) => Swaps.Any(s => c.Feats.Contains(s.Prc)) || Drops.Any(s => c.Feats.Contains(s.Prc));

    static bool Owns(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>Soulknife levels (fork_classfeat.2da by the Mind Blade feat).</summary>
    public static int Level(World w, Creature c) => DervishRules.Level(w, c, FeatMindBlade);

    /// <summary>The mind blade's enhancement bonus: +1 at 4th level and each four levels after, +5 at most.</summary>
    public static int Bonus(World w, Creature c) => Math.Min(MaxBonus, Level(w, c) / 4);

    /// <summary>The item is a mind blade (whoever holds it).</summary>
    public static bool IsBladeItem(Item? item) => item != null && item.Tag.Equals(BladeTag, StringComparison.OrdinalIgnoreCase);

    /// <summary>The item is a mind blade in the hand of one who can form it.</summary>
    public static bool IsBlade(World w, Creature c, Item? item) => IsBladeItem(item) && Owns(w, c, FeatMindBlade);

    /// <summary>The attack is made with a mind blade.</summary>
    public static bool IsStrike(AttackContext a) => IsBlade(a.World, a.Attacker, a.Weapon);

    /// <summary>The fork's mind blade feat of a kind, or -1.</summary>
    public static int BladeFeat(WeaponFeat kind) => kind switch
    {
        WeaponFeat.Focus => FeatFocus,
        WeaponFeat.GreaterFocus => FeatGreaterFocus,
        WeaponFeat.Specialization => FeatSpecialization,
        WeaponFeat.GreaterSpecialization => FeatGreaterSpecialization,
        WeaponFeat.ImprovedCritical => FeatImprovedCritical,
        WeaponFeat.OverwhelmingCritical => FeatOverwhelmingCritical,
        WeaponFeat.DevastatingCritical => FeatDevastatingCritical,
        WeaponFeat.EpicFocus => FeatEpicFocus,
        WeaponFeat.EpicSpecialization => FeatEpicSpecialization,
        WeaponFeat.WeaponOfChoice => FeatWeaponOfChoice,
        _ => -1,
    };

    /// <summary>A mind blade of this base item is in either hand and the creature has this feat for the mind blade.</summary>
    public static bool HasBladeFeat(World w, Creature c, int baseItem, WeaponFeat kind)
    {
        int feat = BladeFeat(kind);
        if (feat < 0 || !Owns(w, c, feat)) return false;
        foreach (var slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
            if (c.Equipment.GetValueOrDefault(slot) is { } blade && blade.BaseItem == baseItem && IsBlade(w, c, blade)) return true;
        return false;
    }

    /// <summary>One who forms a mind blade is proficient with it, in every shape.</summary>
    public static bool Proficient(World w, Creature c, Item? item) => IsBlade(w, c, item);

    static ItemProperty Property(World w, int type, int cost)
    {
        var def = w.Resources.TwoDA("itempropdef");
        return new ItemProperty
        {
            Type = type, SubType = -1, CostTable = def.GetInt(type, "CostTableResRef", -1), CostTableValue = cost,
            Param1 = -1, Param1Value = -1, DurationType = Permanent, Tag = PowerTag, OnItem = true,
        };
    }

    /// <summary>
    /// What a mind blade has beside the item's own properties: its enhancement bonus (less what Defending puts on armour
    /// class) and the abilities of Mind Blade Enhancement. In a null psionics field it is a plain weapon.
    /// </summary>
    public static IEnumerable<ItemProperty> Properties(AttackContext a, Item? item)
    {
        if (item == null || item != a.Weapon || !IsStrike(a) || Nulled(a.World, a.Attacker)) yield break;
        int bonus = BladeBonus(a.World, a.Attacker, item) - Defending(a.World, a.Attacker);
        if (bonus > 0) yield return Property(a.World, CombatK.IpEnhancement, bonus);
        var set = Abilities(a.World);
        foreach (int bit in Bits(a))
            if (WeaponAbilities.Property(a.World, set, bit, PowerTag) is { } p) yield return p;
    }

    /// <summary>The blade's own bonus: two blades are each a point lower (Shape Mind Blade), a 12th-level soulknife's +3 blade two +2 ones.</summary>
    static int BladeBonus(World w, Creature c, Item item) => Bonus(w, c) - (Paired(w, c, item) ? 1 : 0);

    /// <summary>A mind blade gets past damage reduction as a magic weapon does, whatever its bonus, except in a null psionics field.</summary>
    public static int DamagePower(AttackContext a, int power) => IsStrike(a) && !Nulled(a.World, a.Attacker) ? Math.Max(1, power) : power;

    /// <summary>
    /// A mind blade in a null psionics field is a nonmagical weapon (Expanded Psionics Handbook 27): no enhancement bonus, no
    /// abilities. Whether it lasts there is the script's (a Will save, DC 20, as the soulknife goes in).
    /// </summary>
    public static bool Nulled(World w, Creature c) => NullField.Psionic(w, c);

    // ------------------------------------------------------------------ mind blade enhancement

    /// <summary>
    /// Mind Blade Enhancement (6th level; Expanded Psionics Handbook 27): weapon special abilities worth +1 in all, +2 at
    /// 10th level, +3 at 14th, +4 at 18th, the same on every blade until the soulknife spends 8 hours choosing again.
    /// fork_weaponability.2da's Soulknife column gives each ability's bit in the choice, which is kept on the creature and its
    /// skin (<see cref="AbilLocal"/>).
    /// </summary>
    public const string AbilLocal = "ZH_SK_ABIL", Column = "Soulknife";
    /// <summary>How much of its enhancement bonus a Defending blade puts on its wielder's armour class (the wielder's standing choice).</summary>
    public const string DefendLocal = "ZH_SK_DEFEND";
    /// <summary>The lucky reroll, spent today (the engine clears OW_UNTIL_REST_ variables at rest).</summary>
    public const string LuckyLocal = "OW_UNTIL_REST_ZH_SK_LUCKY";
    /// <summary>The temporary power points a mindfeeder blade gave, still on the creature (added to OW_PSI_BONUS, or PRC8's points).</summary>
    public const string FedPointsLocal = "ZH_SK_FED_PP";
    public const int FlagLucky = 10, FlagSuppression = 13, FlagVicious = 15, FlagDefending = 16, FlagMightyCleaving = 17, FlagSundering = 18,
        FlagMindcrusher = 19, FlagBodyfeeder = 20, FlagMindfeeder = 21, FlagSoulbreaker = 22;
    public const int MindcrusherDc = 17, SoulbreakerDc = 18;
    /// <summary>The tags of bodyfeeder's temporary hit points and soulbreaker's negative levels.</summary>
    public const string BodyfeederTag = "ZH_SK_BODYFEEDER", SoulbreakerTag = "ZH_SK_SOULBREAKER";
    /// <summary>Bodyfeeder's hit points and mindfeeder's power points last 10 minutes.</summary>
    public const float FeedSeconds = 600f;
    /// <summary>PRC8's power points (psi_inc_ppoints POWER_POINT_VARNAME), read under the classic rules.</summary>
    public const string PrcPowerPoints = "PRC_PowerPoints";
    /// <summary>Kinds 1-4 in the table: a melee weapon's ability, which a thrown blade doesn't have (keen, vicious, mighty cleaving, sundering).</summary>
    const int KindMelee = 1, KindLastMelee = 4;

    public static WeaponAbilities.Set Abilities(World w) => WeaponAbilities.Of(w, Column);

    static Item? Skin(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);

    static int Kept(Creature c, string name) =>
        c.Locals.Ints.TryGetValue(name, out int v) ? v : Skin(c)?.Locals.Ints.GetValueOrDefault(name) ?? 0;

    /// <summary>What the abilities may be worth in all: nothing without the feat.</summary>
    public static int Budget(World w, Creature c) => !Owns(w, c, FeatEnhancement) ? 0
        : Level(w, c) switch { >= 18 => 4, >= 14 => 3, >= 10 => 2, >= 6 => 1, _ => 0 };

    /// <summary>The abilities in force: those chosen, as far as the level still pays for them (bits from the first on).</summary>
    public static int Chosen(World w, Creature c)
    {
        int mask = Kept(c, AbilLocal), budget = Budget(w, c), kept = 0;
        if (mask <= 0 || budget <= 0) return 0;
        var set = Abilities(w);
        for (int bit = 0; bit < set.RowCount && bit < WeaponAbilities.MaxBits; bit++)
        {
            if (!set.Chosen(mask, bit) || set.GetInt(bit, "Cost", 0) is var cost && cost > budget) continue;
            budget -= cost;
            kept |= 1 << bit;
        }
        return kept;
    }

    /// <summary>The chosen abilities this blow of a mind blade has (a thrown blade lacks the melee ones).</summary>
    static IEnumerable<int> Bits(AttackContext a)
    {
        if (!IsStrike(a) || Nulled(a.World, a.Attacker)) yield break;
        int mask = Chosen(a.World, a.Attacker);
        if (mask == 0) yield break;
        var set = Abilities(a.World);
        for (int bit = 0; bit < set.RowCount; bit++)
            if (set.Chosen(mask, bit) && !(a.Ranged && set.GetInt(bit, "Kind", 0) is >= KindMelee and <= KindLastMelee)) yield return bit;
    }

    /// <summary>This blow of a mind blade has the ability.</summary>
    public static bool Flagged(AttackContext a, int flag)
    {
        var set = Abilities(a.World);
        return Bits(a).Any(bit => set.GetInt(bit, "Flag", 0) == flag);
    }

    /// <summary>The blade in the creature's main hand has the ability (for what isn't a blow: armour class, sunder).</summary>
    static bool Holds(World w, Creature c, int flag) =>
        IsBlade(w, c, c.Equipment.GetValueOrDefault(EquipSlot.RightHand)) && !Nulled(w, c) && Abilities(w).HasFlag(Chosen(w, c), flag);

    /// <summary>
    /// Defending (Dungeon Master's Guide 225): the part of the main-hand blade's enhancement bonus the wielder has put on its
    /// armour class, a bonus that stacks with all others. The book has it chosen at the start of each turn; here it is a standing
    /// choice the script sets.
    /// </summary>
    public static int Defending(World w, Creature c)
    {
        if (!Holds(w, c, FlagDefending) || c.Locals.Ints.GetValueOrDefault(DefendLocal) is not (> 0 and var points)) return 0;
        return Math.Clamp(points, 0, Math.Max(0, BladeBonus(w, c, c.Equipment[EquipSlot.RightHand])));
    }

    /// <summary>Mighty cleaving (Dungeon Master's Guide 225): one more cleave a round for one with Cleave.</summary>
    public static int ExtraCleaves(World w, Creature c) => Holds(w, c, FlagMightyCleaving) ? 1 : 0;

    /// <summary>Sundering (Expanded Psionics Handbook 167): the wielder sunders as if it had Improved Sunder.</summary>
    public static bool Sundering(World w, Creature c) => Holds(w, c, FlagSundering);

    /// <summary>Lucky (Expanded Psionics Handbook 165): once a day a missed attack is rolled again. True when the reroll is taken now.</summary>
    public static bool TakeLucky(AttackContext a)
    {
        if (!Flagged(a, FlagLucky) || a.Attacker.Locals.Ints.GetValueOrDefault(LuckyLocal) != 0) return false;
        a.Attacker.Locals.Ints[LuckyLocal] = 1;
        a.Attacker.Locals.Touch(LuckyLocal);
        return true;
    }

    /// <summary>
    /// Psychokinetic burst on a critical hit (Expanded Psionics Handbook 166): 1d6 force more for a x2 weapon, 2d6 for x3, 3d6
    /// for x4, which the critical doesn't multiply. The row's own damage type (its item property's) is used.
    /// </summary>
    public static void BurstDamage(AttackContext a, DamageRoll d)
    {
        if (a.Weapon is not { } blade) return;
        var set = Abilities(a.World);
        int dice = -1;
        foreach (int bit in Bits(a))
        {
            if (set.GetInt(bit, "Flag", 0) != WeaponAbilities.FlagForceBurst || ItemPropertyRules.DamageTypeBits(set.GetInt(bit, "SubType", -1)) is not (> 0 and var type)) continue;
            if (dice < 0) dice = Math.Clamp(((CreatureCombatRules)a.World.System<CombatSystem>().Rules).Stats(blade).CritMult - 1, 1, 3);
            d.Add(type, a.Dice.Roll(dice, 6));
        }
    }

    /// <summary>The damage type vicious hurts its wielder with: the vicious row's own (its item property's), magical when unset.</summary>
    public static int ViciousType(AttackContext a)
    {
        var set = Abilities(a.World);
        foreach (int bit in Bits(a))
            if (set.GetInt(bit, "Flag", 0) == FlagVicious && ItemPropertyRules.DamageTypeBits(set.GetInt(bit, "SubType", -1)) is > 0 and var type) return type;
        return ItemPropertyRules.DamageTypeBits(5);
    }

    /// <summary>Mindfeeder feeds on any but constructs and undead.</summary>
    public static bool Feeds(Creature t) => t.Race is not (RaceConstruct or RaceUndead);

    /// <summary>Power points the creature has now:the fork's under the tabletop rules, PRC8's under the classic ones.</summary>
    public static int PowerPoints(World w, Creature c) => ForkClassRules.Pnp(w) ? ForkPsionics.PointsLeft(w, c)
        : Math.Max(0, c.Locals.Ints.GetValueOrDefault(PrcPowerPoints));

    /// <summary>Takes up to that many power points; how many were taken.</summary>
    public static int DrainPowerPoints(World w, Creature c, int points)
    {
        int taken = Math.Min(Math.Max(0, points), PowerPoints(w, c));
        if (taken <= 0) return 0;
        if (ForkClassRules.Pnp(w)) ForkPsionics.Spend(w, c, taken);
        else { c.Locals.Ints[PrcPowerPoints] -= taken; c.Locals.Touch(PrcPowerPoints); }
        return taken;
    }

    /// <summary>
    /// Mindfeeder's temporary power points (Expanded Psionics Handbook 166): they don't stack, the higher stands. Under the
    /// tabletop rules they are OW_PSI_BONUS points, under the classic ones PRC8's points beyond its maximum; this returns how
    /// many were added (to be taken back when they run out).
    /// </summary>
    public static int Feed(World w, Creature c, int points)
    {
        int had = c.Locals.Ints.GetValueOrDefault(FedPointsLocal), more = points - had;
        if (more <= 0) return 0;
        string local = ForkClassRules.Pnp(w) ? ForkPsionics.LocalBonus : PrcPowerPoints;
        c.Locals.Ints[local] = c.Locals.Ints.GetValueOrDefault(local) + more;
        c.Locals.Ints[FedPointsLocal] = points;
        c.Locals.Touch(local);
        c.Locals.Touch(FedPointsLocal);
        return more;
    }

    /// <summary>Mindfeeder's points run out: those still there of what it gave go.</summary>
    public static void Starve(World w, Creature c, int points)
    {
        int had = c.Locals.Ints.GetValueOrDefault(FedPointsLocal);
        if (had <= 0) return;
        int gone = Math.Min(had, points);
        string local = ForkClassRules.Pnp(w) ? ForkPsionics.LocalBonus : PrcPowerPoints;
        c.Locals.Ints[local] = Math.Max(0, c.Locals.Ints.GetValueOrDefault(local) - gone);
        if (had - gone <= 0) c.Locals.Ints.Remove(FedPointsLocal); else c.Locals.Ints[FedPointsLocal] = had - gone;
        c.Locals.Touch(local);
        c.Locals.Touch(FedPointsLocal);
    }

    /// <summary>
    /// A mind blade is of its wielder's size: the damage of a short sword (longsword, bastard sword; a thrown blade is a short sword) of that size (Player's
    /// Handbook tables 7-4 and 7-5); tabletop rules. Fine and diminutive wielders take the tiny die, gargantuan and colossal the huge.
    /// </summary>
    public static WeaponStats Sized(AttackContext a, WeaponStats s)
    {
        if (!IsStrike(a)) return s;
        // A thrown mind blade is still the short sword it was (1d6, 19-20/x2), not the throwing axe it is carried as.
        if (a.Weapon!.BaseItem == ThrownBlade) s = s with { NumDice = 1, Die = 6, CritThreat = 2, CritMult = 2 };
        if (!ForkClassRules.Pnp(a.World)) return s;
        int size = Math.Clamp(a.Attacker.Size, 1, 5);
        (int n, int d)[]? row = a.Weapon!.BaseItem switch
        {
            ShortSword or ThrownBlade => [(1, 3), (1, 4), (1, 6), (1, 8), (2, 6)],
            Longsword => [(1, 4), (1, 6), (1, 8), (2, 6), (3, 6)],
            BastardSword => [(1, 6), (1, 8), (1, 10), (2, 8), (3, 8)],
            _ => null,
        };
        return row == null ? s : s with { NumDice = row[size - 1].n, Die = row[size - 1].d };
    }

    // ------------------------------------------------------------------ psychic strike and knife to the soul

    /// <summary>
    /// The fork's variables: a psychic strike charged, holding Knife to the Soul as it was set when the blade was imbued
    /// plus one (the soulknife decides when he imbues his mind blade: Expanded Psionics Handbook 28), and Knife to the Soul
    /// as set for the next imbuing (bits 0-1 the ability: 1 Int, 2 Wis, 3 Cha; the rest how many dice are given up, as PRC8's).
    /// </summary>
    public const string StrikeLocal = "ZH_SK_STRIKE", KnifeLocal = "ZH_SK_KNIFE";
    /// <summary>PRC8's variables, read for one who still has PRC8's psychic strike and not the fork's.</summary>
    public const string PrcStrikeLocal = "PRC_PSI_SK_PsychisStrike_MainHand", PrcKnifeLocal = "PRC_PSI_SK_KnifeToTheSoul";
    const int RaceConstruct = 10, RaceUndead = 24, RaceVermin = 25, RaceOoze = 29;

    /// <summary>Psychic strike dice: 1d8 at 3rd soulknife level and one more each four levels after (+5d8 at 19th).</summary>
    public static int StrikeDice(World w, Creature c) => SoulbowRules.SoulknifeLevel(w, c) is >= 3 and var n ? (n + 1) / 4 : 0;

    /// <summary>A psychic strike does nothing to what has no mind to hurt: undead, constructs, oozes, vermin, and whatever nothing of the mind affects.</summary>
    public static bool HasMind(World w, Creature attacker, GameObject target) => target is Creature t
        && t.Race is not (RaceConstruct or RaceUndead or RaceVermin or RaceOoze) && !CreatureRules.IsImmune(w, t, NwRules.ImmunityMind, attacker);

    /// <summary>The variables the creature's psychic strike is kept in: the fork's, or PRC8's for one with only PRC8's feat.</summary>
    public static (string Strike, string Knife, bool Own) Locals(World w, Creature c) =>
        Owns(w, c, FeatPsychicStrike) ? (StrikeLocal, KnifeLocal, true) : (PrcStrikeLocal, PrcKnifeLocal, false);

    /// <summary>A psychic strike is charged.</summary>
    public static bool Charged(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(Locals(w, c).Strike) != 0;

    /// <summary>
    /// The charged psychic strike this attack carries (Expanded Psionics Handbook 27): a mind blade's strike, thrown or not,
    /// or a soulbow's mind arrow (Complete Psionic 37). How many d8 it deals, and (Knife to the Soul, 13th level) the ability
    /// and how many points of it the dice given up deal instead. Nothing when none is charged or the target has no mind.
    /// </summary>
    public static (int Dice, int Ability, int Points) Strike(AttackContext a)
    {
        var (w, c) = (a.World, a.Attacker);
        if (!IsStrike(a) && !SoulbowRules.IsShot(a)) return (0, -1, 0);
        var (strike, knifeLocal, own) = Locals(w, c);
        if (c.Locals.Ints.GetValueOrDefault(strike) == 0 || !HasMind(w, c, a.Target)) return (0, -1, 0);
        int dice = StrikeDice(w, c);
        if (dice <= 0) return (0, -1, 0);
        int knife = !own ? c.Locals.Ints.GetValueOrDefault(knifeLocal)
            : Owns(w, c, FeatKnifeToTheSoul) ? c.Locals.Ints.GetValueOrDefault(strike) - 1 : 0;
        int ability = (knife & 3) switch { 1 => NwRules.AbilityInt, 2 => NwRules.AbilityWis, 3 => NwRules.AbilityCha, _ => -1 };
        int points = ability < 0 ? 0 : Math.Clamp(knife >> 2, 0, dice);
        return (dice - points, ability, points);
    }

    /// <summary>The strike's dice on a hit's damage (not multiplied on a critical hit).</summary>
    public static void StrikeDamage(AttackContext a, DamageRoll d)
    {
        if (Strike(a).Dice is > 0 and var dice) d.Add(CombatK.DamageMagical, a.Dice.Roll(dice, 8));
    }

    /// <summary>The strike is spent (it stays charged after a miss, or against what has no mind).</summary>
    public static void Spend(AttackContext a) => a.Attacker.Locals.Ints.Remove(Locals(a.World, a.Attacker).Strike);

    // ------------------------------------------------------------------ shape mind blade

    /// <summary>
    /// The shape a soulknife gave its mind blade with Shape Mind Blade (5th level; Expanded Psionics Handbook 27), kept for
    /// every blade it forms after: <see cref="ShapeShortSword"/>, a longsword, a bastard sword or a short sword in each hand.
    /// The script forms the blade of that shape; the engine reads it only for a thrown blade, which is carried as one item.
    /// </summary>
    public const string ShapeLocal = "ZH_SK_SHAPE";
    public const int ShapeShortSword = 0, ShapeLongsword = 1, ShapeBastardSword = 2, ShapePair = 3;

    /// <summary>The shape of the soulknife's blade (a short sword for one without Shape Mind Blade).</summary>
    public static int Shape(World w, Creature c) => Owns(w, c, FeatShape) ? c.Locals.Ints.GetValueOrDefault(ShapeLocal) : ShapeShortSword;

    /// <summary>The blade is one of two: a mind blade in each hand, or a thrown blade of a soulknife whose blade is shaped as two.</summary>
    public static bool Paired(World w, Creature c, Item? item)
    {
        if (!IsBlade(w, c, item)) return false;
        if (item!.BaseItem == ThrownBlade) return Shape(w, c) == ShapePair;
        return IsBlade(w, c, c.Equipment.GetValueOrDefault(EquipSlot.RightHand)) && IsBlade(w, c, c.Equipment.GetValueOrDefault(EquipSlot.LeftHand));
    }

    /// <summary>
    /// Whether a mind blade takes both hands, or null for anything else. It is always of its wielder's size, so a short
    /// sword or longsword takes one hand even for a small soulknife; a bastard sword takes two unless the soulknife has the
    /// exotic proficiency for it (one of the base item's ReqFeat0-4), and then gets half again its Strength bonus.
    /// </summary>
    public static bool? TwoHanded(World w, Creature c, Item? item)
    {
        if (!IsBlade(w, c, item)) return null;
        if (item!.BaseItem != BastardSword) return false;
        var bi = w.Resources.TwoDA("baseitems");
        for (int i = 0; i < 5; i++)
        {
            string column = "ReqFeat" + i;
            if (bi.ColumnIndex(column) < 0 || bi.IsEmpty(BastardSword, column)) continue;
            if (Owns(w, c, bi.GetInt(BastardSword, column))) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ throwing

    /// <summary>The weapon is a thrown mind blade in the hand of its maker.</summary>
    public static bool IsThrownBlade(World w, Creature c, Item? item) => item?.BaseItem == ThrownBlade && IsBlade(w, c, item);

    /// <summary>
    /// A thrown mind blade isn't used up: it dissipates when it is thrown and the soulknife forms the next (a move action in
    /// the book, a free one with Free Draw); here the blade simply stays in the hand.
    /// </summary>
    public static bool KeptWhenThrown(AttackContext a) => a.Thrown && IsThrownBlade(a.World, a.Attacker, a.Weapon);

    /// <summary>
    /// Throwing a mind blade is a standard action (Expanded Psionics Handbook 27): one throw a round, until Multiple Throw
    /// (17th level) lets a soulknife throw as many as its full attack has attacks.
    /// </summary>
    public static bool OneThrow(World w, Creature c, Item? main) => IsThrownBlade(w, c, main) && !Owns(w, c, FeatMultipleThrow);

    /// <summary>
    /// Multiple Throw with the blade shaped as two: the off hand's attacks are throws too (a 17th-level soulknife with
    /// +12/+7 throws four), with the penalties of fighting with two weapons, the off hand's light.
    /// </summary>
    public static bool PairedThrow(World w, Creature c, Item? main) =>
        IsThrownBlade(w, c, main) && Owns(w, c, FeatMultipleThrow) && Shape(w, c) == ShapePair;

    /// <summary>A mind blade's hardness and hit points before its enhancement bonus (Expanded Psionics Handbook 27), or null for anything else.</summary>
    public static ForkSunder.Durability? Durability(Item item) => IsBladeItem(item) ? new ForkSunder.Durability(BladeHardness, BladeHitPoints) : null;

    /// <summary>A mind blade that leaves the hand is gone (a thrown one goes when its throw is done).</summary>
    public static bool Dissipates(Item item) => IsBladeItem(item);

    /// <summary>
    /// Swaps a soulknife's PRC8 feats in the feat list for the fork's (those the module's feat.2da has rows for). Anyone
    /// without soulknife levels is left alone; PRC8 bonus feats on the creature skin are not touched.
    /// </summary>
    public static void Migrate(World w, Creature c)
    {
        MarkFreeDraw(c);
        if (!AnyPrc(c)) return;            // nothing of PRC8's: no tables read
        var feats = w.Resources.TwoDA("feat");
        Migrate(w, c, fork => feats.RowCount > fork && !feats.IsEmpty(fork, "LABEL"));
    }

    /// <summary>The same, with the fork's feats made so far told by <paramref name="made"/>.</summary>
    public static void Migrate(World w, Creature c, Func<int, bool> made)
    {
        if (!AnyPrc(c)) return;
        var classfeat = w.Resources.TwoDA("fork_classfeat");
        int soulknife = -1;
        for (int i = 0; i < classfeat.RowCount; i++)
            if (classfeat.GetInt(i, "Feat", -1) == FeatMindBlade) { soulknife = classfeat.GetInt(i, "Class", -1); break; }
        if (soulknife < 0 || CreatureRules.ClassLevel(c, soulknife) <= 0) return;
        foreach (var (prc, fork) in Swaps)
        {
            if (!c.Feats.Contains(prc)) continue;
            if (fork > 0 && !made(fork)) continue;   // not made yet: PRC8's stays
            c.Feats.RemoveAll(f => f == prc);
            if (fork > 0 && !c.Feats.Contains(fork)) c.Feats.Add(fork);
        }
        foreach (var (prc, fork) in Drops)
            if (made(fork)) c.Feats.RemoveAll(f => f == prc);
        MarkFreeDraw(c);
    }

    /// <summary>
    /// Free Draw (5th level; Expanded Psionics Handbook 27): the mind blade is formed as a free action. fork_feataction.2da
    /// changes a feat's cost by a local int, so the feat is marked with <see cref="FreeDrawLocal"/> as the character comes in
    /// or levels.
    /// </summary>
    public const string FreeDrawLocal = "ZH_SK_FREEDRAW";

    static void MarkFreeDraw(Creature c)
    {
        bool has = c.Feats.Contains(FeatFreeDraw);
        if (has == (c.Locals.Ints.GetValueOrDefault(FreeDrawLocal) != 0)) return;
        if (has) c.Locals.Ints[FreeDrawLocal] = 1; else c.Locals.Ints.Remove(FreeDrawLocal);
        c.Locals.Touch(FreeDrawLocal);
    }
}
