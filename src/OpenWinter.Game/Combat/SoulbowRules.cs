using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Soulbow (Complete Psionic 36-37; a fork addition). Its mind arrows are shot from a bow of the mind: an item whose tag
/// begins with <see cref="BowTag"/>, which works only for one who has the Mind Arrow feat. A mind arrow adds Wisdom to damage
/// in place of Strength, counts as magic, carries an enhancement bonus (the Soulbow's own, added to a soulknife's mind blade
/// bonus), the chosen abilities of fork_soulbow.2da and a soulknife's charged psychic strike.
/// fork_soulbow.2da: Cost (as an enhancement bonus), Group (abilities of a group exclude one another), Type/SubType/CostValue/Param
/// (an item property, Type -1 for none) and Flag (what the engine does itself). The choice is a bit for each row, kept on the
/// creature and on its skin.
/// </summary>
public static class SoulbowRules
{
    // The four feats run on from FeatBase (the class line's block for the Soulbow: 27480-27489).
    public const int FeatBase = 27480;
    public const int FeatMindArrow = FeatBase, FeatArrowEnhancement = FeatBase + 1, FeatCloseShot = FeatBase + 2, FeatPhaseArrow = FeatBase + 3;
    /// <summary>PRC8's Throw Mind Blade: its fork_classfeat.2da row tells the soulknife class.</summary>
    public const int FeatThrowMindBlade = 3604;
    /// <summary>Mind blades as PRC8 makes them carry a tag that begins so; the bow of the mind's goes on from it.</summary>
    public const string BladeTag = "prc_sk_mblade_", BowTag = "prc_sk_mblade_zhbow";
    public const string PowerTag = "ZH_SOULBOW";
    /// <summary>The chosen abilities (a bit for each row), the creature type a bane arrow is for (racialtypes row + 1), and a phase arrow nocked.</summary>
    public const string AbilLocal = "ZH_SB_ABIL", BaneLocal = "ZH_SB_BANE", PhaseLocal = "ZH_SB_PHASE";
    /// <summary>PRC8's psychic strike variables (<see cref="SoulknifeRules.PrcStrikeLocal"/>), read for one without the fork's psychic strike.</summary>
    public const string StrikeLocal = SoulknifeRules.PrcStrikeLocal, KnifeLocal = SoulknifeRules.PrcKnifeLocal;
    const string Table = "fork_soulbow";
    const int Permanent = 2, MaxBladeBonus = 5;
    public const int FlagSpeed = 1, FlagWounding = 3, FlagBurst = 5, FlagSeeking = 6, FlagBane = 7, FlagForceBurst = 8,
        FlagMerciful = 9, FlagLucky = 10, FlagPsibane = 12, FlagSuppression = 13, FlagDislocator = 14, FlagDistance = 15;
    /// <summary>Spent today (the engine clears OW_UNTIL_REST_ variables at rest): the lucky reroll, suppressions, dislocations.</summary>
    public const string LuckyLocal = "OW_UNTIL_REST_ZH_SB_LUCKY", SuppressLocal = "OW_UNTIL_REST_ZH_SB_SUPP", DislocateUsedLocal = "OW_UNTIL_REST_ZH_SB_DISL";
    /// <summary>What the Soulbow has told the arrows to hold back (a bit each): the merciful ability, the lucky reroll.</summary>
    public const string HeldLocal = "ZH_SB_HELD";
    public const int HeldMerciful = 1, HeldLucky = 2;
    /// <summary>The next mind arrow is to dislocate its target (1: the script named it; 2: that arrow hit).</summary>
    public const string DislocateLocal = "ZH_SB_DISLOCATE";
    public const int SuppressionsADay = 3, DislocationsADay = 3, DislocatorDc = 17;
    /// <summary>The suppression arrow's power check: 1d20 + 5 + manifester level (10th), at most +15 (Expanded Psionics Handbook 167).</summary>
    public const int SuppressionCheck = 15;
    /// <summary>A dislocated creature is 1-100 miles off: it is gone that many rounds, then back where it stood.</summary>
    public const double DislocationSecondsAMile = 6;
    /// <summary>Why a choice of abilities can't be made (negative, the script's message number).</summary>
    public const int NotSoulbow = -1, OverBudget = -2, SameGroup = -3, NoSuchAbility = -4;
    const int RaceConstruct = 10, RaceUndead = 24, RaceVermin = 25, RaceOoze = 29;

    static bool Owns(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static Item? Skin(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);

    static int Kept(Creature c, string name) =>
        c.Locals.Ints.TryGetValue(name, out int v) ? v : Skin(c)?.Locals.Ints.GetValueOrDefault(name) ?? 0;

    static void Remember(Creature c, string name, int value)
    {
        c.Locals.Ints[name] = value;
        if (Skin(c) is { } skin) skin.Locals.Ints[name] = value;
    }

    static bool Held(Creature c, int what) => (Kept(c, HeldLocal) & what) != 0;

    /// <summary>The Soulbow column of fork_weaponability.2da (its bits are fork_soulbow's rows), or fork_soulbow.2da while that is missing.</summary>
    static WeaponAbilities.Set Abilities(World w) => WeaponAbilities.Of(w, "Soulbow", Table);

    // ------------------------------------------------------------------ levels

    /// <summary>Soulbow levels (fork_classfeat.2da by the Mind Arrow feat).</summary>
    public static int Level(World w, Creature c) => DervishRules.Level(w, c, FeatMindArrow);

    /// <summary>Soulknife levels: by the fork's Mind Blade feat, or PRC8's Throw Mind Blade while a character still has it (fork_classfeat.2da).</summary>
    public static int SoulknifeLevel(World w, Creature c) => Math.Max(DervishRules.Level(w, c, FeatThrowMindBlade), SoulknifeRules.Level(w, c));

    /// <summary>The Soulbow's own enhancement bonus on mind arrows and mind blades: +1 at 3rd level, +2 at 7th.</summary>
    public static int OwnBonus(World w, Creature c) => Level(w, c) switch { >= 7 => 2, >= 3 => 1, _ => 0 };

    /// <summary>A soulknife's mind blade bonus: +1 for each four levels, +5 at most.</summary>
    public static int SoulknifeBonus(World w, Creature c) => Math.Min(MaxBladeBonus, SoulknifeLevel(w, c) / 4);

    /// <summary>What the arrow abilities may cost in all: +1 at 2nd level, +2 at 6th, +3 at 10th.</summary>
    public static int Budget(World w, Creature c) => Level(w, c) switch { >= 10 => 3, >= 6 => 2, >= 2 => 1, _ => 0 };

    /// <summary>Psychic strike dice of a soulknife: 1d8 at 3rd level and one more each four levels after.</summary>
    public static int StrikeDice(World w, Creature c) => SoulknifeRules.StrikeDice(w, c);

    // ------------------------------------------------------------------ the bow and its arrows

    static bool Tagged(Item item, string prefix) => item.Tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Feats taken for the mind blade go for its mind arrows (Complete Psionic 36): PRC8's feat of a kind, or -1.</summary>
    static int MindBladeFeat(WeaponFeat kind) => kind switch
    {
        WeaponFeat.Focus => 3602,
        WeaponFeat.GreaterFocus => 3603,
        WeaponFeat.ImprovedCritical => 3614,
        WeaponFeat.OverwhelmingCritical => 3615,
        WeaponFeat.DevastatingCritical => 3616,
        WeaponFeat.Specialization => 3617,
        WeaponFeat.EpicFocus => 3618,
        WeaponFeat.EpicSpecialization => 3619,
        _ => -1,                                        // a weapon of choice is a melee weapon
    };

    /// <summary>The creature holds a bow of the mind and has this feat for its mind blade.</summary>
    public static bool HasMindBladeFeat(World w, Creature c, int baseItem, WeaponFeat kind) =>
        MindBladeFeat(kind) is >= 0 and var feat && c.Equipment.GetValueOrDefault(EquipSlot.RightHand) is { } bow
        && bow.BaseItem == baseItem && IsBow(w, c, bow) && (Owns(w, c, feat) || SoulknifeRules.BladeFeat(kind) is >= 0 and var own && Owns(w, c, own));

    /// <summary>A mind arrow asks for one free hand (Complete Psionic 36), whatever the bow's shape: the other may hold a shield.</summary>
    public static bool OneHanded(World w, Creature c, Item item) => IsBow(w, c, item);

    /// <summary>A mind arrow does the damage of a composite longbow of its maker's size (Player's Handbook tables 7-4 and 7-5); tabletop rules.</summary>
    public static WeaponStats Sized(AttackContext a, WeaponStats s)
    {
        if (!IsShot(a) || !ForkPsionics.On(a.World)) return s;
        return a.Attacker.Size switch
        {
            1 => s with { NumDice = 1, Die = 4 },
            2 => s with { NumDice = 1, Die = 6 },
            4 => s with { NumDice = 2, Die = 6 },
            >= 5 => s with { NumDice = 3, Die = 6 },
            _ => s,
        };
    }

    /// <summary>The item is a bow of the mind in the hands of one who can shape mind arrows.</summary>
    public static bool IsBow(World w, Creature c, Item? item) => item != null && Tagged(item, BowTag) && Owns(w, c, FeatMindArrow);

    /// <summary>A bow of the mind let go of (put away, swapped, disarmed) is gone: the arrows need the hand, and nothing of them lasts (Complete Psionic 36).</summary>
    public static bool Dissipates(Item? item) => item != null && Tagged(item, BowTag);

    /// <summary>The attack is a mind arrow.</summary>
    public static bool IsShot(AttackContext a) => a.Ranged && !a.Thrown && IsBow(a.World, a.Attacker, a.Weapon);

    static bool HasFlag(World w, int mask, int flag) => Abilities(w).HasFlag(mask, flag);

    /// <summary>The abilities in force: those chosen, as far as the level still pays for them (rows from the first on).</summary>
    public static int Chosen(World w, Creature c)
    {
        int mask = Kept(c, AbilLocal), budget = Budget(w, c), kept = 0;
        if (mask == 0 || budget == 0) return 0;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount && i < WeaponAbilities.MaxBits; i++)
        {
            if (!t.Chosen(mask, i) || t.GetInt(i, "Cost", 0) is var cost && cost > budget) continue;
            budget -= cost;
            kept |= 1 << i;
        }
        return kept;
    }

    /// <summary>
    /// A bow of the mind in a null psionics field is a nonmagical bow, as a mind blade is (Complete Psionic 36, Expanded
    /// Psionics Handbook 27): no enhancement bonus, no abilities, no phase arrow, nothing past damage reduction. Whether it
    /// lasts there is the script's (a Will save, DC 20, when it is formed or the archer goes in).
    /// </summary>
    public static bool Nulled(World w, Creature c) => SoulknifeRules.Nulled(w, c);

    static bool Flagged(AttackContext a, int flag) => IsShot(a) && !Nulled(a.World, a.Attacker) && HasFlag(a.World, Chosen(a.World, a.Attacker), flag);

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
    /// What a mind arrow has beside the bow's own properties: its enhancement bonus and the chosen abilities. A bane arrow
    /// is two better against its creature type and deals 2d6 more.
    /// </summary>
    public static IEnumerable<ItemProperty> Properties(AttackContext a, Item? item)
    {
        if (item == null || item != a.Weapon || !IsShot(a) || Nulled(a.World, a.Attacker)) yield break;
        var w = a.World;
        var c = a.Attacker;
        int enhancement = OwnBonus(w, c) + SoulknifeBonus(w, c);
        if (enhancement > 0) yield return Property(w, CombatK.IpEnhancement, -1, enhancement, -1);
        int mask = Chosen(w, c);
        if (mask == 0) yield break;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Chosen(mask, i) || t.GetInt(i, "Flag", 0) == FlagMerciful && Held(c, HeldMerciful)) continue;
            if (t.GetInt(i, "Type", -1) is >= 0 and var type)
                yield return Property(w, type, t.GetInt(i, "SubType", -1), t.GetInt(i, "CostValue", -1), t.GetInt(i, "Param", -1));
            switch (t.GetInt(i, "Flag", 0))
            {
                case FlagPsibane when a.Target is Creature psionic && IsPsionic(w, psionic):
                    yield return Property(w, CombatK.IpEnhancement, -1, enhancement + 2, -1);
                    yield return Property(w, CombatK.IpDamageBonus, 1, 10, -1);
                    break;
                case FlagBane when Kept(c, BaneLocal) is > 0 and var race:
                    yield return Property(w, CombatK.IpEnhancementVsRace, race - 1, enhancement + 2, -1);
                    yield return Property(w, CombatK.IpDamageVsRace, race - 1, 10, 1);
                    break;
            }
        }
    }

    /// <summary>
    /// What a mind arrow adds to each damage roll: its enhancement bonus (a launcher's own adds none) and Wisdom, which takes
    /// Strength's place (<paramref name="strength"/> is what Strength gave the shot).
    /// </summary>
    public static int ArrowDamage(AttackContext a, int enhancement, int strength) => !IsShot(a) ? 0
        : Math.Max(0, enhancement) + CreatureRules.AbilityModifier(a.World, a.Attacker, NwRules.AbilityWis) - strength;

    /// <summary>
    /// A burst on a critical hit: the row's own damage type (flames and the like d10, force d6), one die for a x2 weapon, two
    /// for x3, three for x4, which the critical doesn't multiply.
    /// </summary>
    public static void BurstDamage(AttackContext a, DamageRoll d)
    {
        if (a.Weapon is not { } bow || !IsShot(a) || Nulled(a.World, a.Attacker) || Chosen(a.World, a.Attacker) is var mask && mask == 0) return;
        int dice = Math.Clamp(((CreatureCombatRules)a.World.System<CombatSystem>().Rules).Stats(bow).CritMult - 1, 1, 3);
        var t = Abilities(a.World);
        for (int i = 0; i < t.RowCount; i++)
        {
            int die = !t.Chosen(mask, i) ? 0 : t.GetInt(i, "Flag", 0) switch { FlagBurst => 10, FlagForceBurst => 6, _ => 0 };
            if (die > 0 && ItemPropertyRules.DamageTypeBits(t.GetInt(i, "SubType", -1)) is > 0 and var type) d.Add(type, a.Dice.Roll(dice, die));
        }
    }

    /// <summary>A mind arrow gets past damage reduction as a magic weapon does, whatever its bonus.</summary>
    public static int DamagePower(AttackContext a, int power) => IsShot(a) && !Nulled(a.World, a.Attacker) ? Math.Max(1, power) : power;

    /// <summary>The Soulbow's bonus on a mind blade (PRC8's item) in the Soulbow's hand: it adds to the blade's own.</summary>
    public static int BladeBonus(AttackContext a) =>
        a.Weapon is { } blade && Tagged(blade, BladeTag) && !Tagged(blade, BowTag) && !Nulled(a.World, a.Attacker) ? OwnBonus(a.World, a.Attacker) : 0;

    /// <summary>Speed arrows: one more shot in a round; it doesn't add to haste.</summary>
    public static bool Speed(World w, Creature c, Item? main) => IsBow(w, c, main) && !Nulled(w, c) && HasFlag(w, Chosen(w, c), FlagSpeed);

    public static bool Wounds(AttackContext a) => Flagged(a, FlagWounding);

    /// <summary>Distance (Dungeon Master's Guide 224): a mind arrow's range increment is doubled (<see cref="ForkShooting.RangeMultiplier"/>; tabletop rules).</summary>
    public static bool Distant(AttackContext a) => a.Ranged && Flagged(a, FlagDistance);

    /// <summary>The same before any attack (the farthest a shot reaches): this shooter's mind bow with Distance, outside a null psionics field.</summary>
    public static bool Distant(World w, Creature shooter, Item? weapon, bool thrown) =>
        !thrown && IsBow(w, shooter, weapon) && !Nulled(w, shooter) && HasFlag(w, Chosen(w, shooter), FlagDistance);

    // ------------------------------------------------------------------ the psionic weapon abilities (Expanded Psionics Handbook 165-167) and merciful

    /// <summary>A merciful arrow: all the damage of the shot is nonlethal, unless the Soulbow told it to hold the ability back.</summary>
    public static bool Merciful(AttackContext a) => Flagged(a, FlagMerciful) && !Held(a.Attacker, HeldMerciful);

    /// <summary>
    /// A psionic creature, for a psibane arrow (XPH p.166): the engine's mark (racialtypes ForkPsionic, the OW_PSIONIC local
    /// for creatures with psi-like abilities, a manifesting class under the tabletop rules, 接口 18), power points of its own,
    /// or a soulknife.
    /// </summary>
    public static bool IsPsionic(World w, Creature c) =>
        ForkPsionics.IsPsionic(w, c) || ForkPsionics.MaxPoints(w, c) > 0 || SoulknifeLevel(w, c) > 0;

    /// <summary>
    /// How many negative levels the bow in <paramref name="c"/>'s hand lays on it (DMG p.225, XPH p.166): anarchic on a
    /// lawful archer, axiomatic on a chaotic one, psibane on a psionic one, one each. None in a null psionics field, where the
    /// bow has no abilities. <see cref="SoulbowWieldingSystem"/> keeps the effect.
    /// </summary>
    public static int WieldPenalty(World w, Creature c)
    {
        if (!IsBow(w, c, c.Equipment.GetValueOrDefault(EquipSlot.RightHand)) || Nulled(w, c)) return 0;
        int mask = Chosen(w, c), n = 0;
        if (mask == 0) return 0;
        var t = Abilities(w);
        for (int i = 0; i < t.RowCount && i < WeaponAbilities.MaxBits; i++)
        {
            if (!t.Chosen(mask, i)) continue;
            if (t.GetInt(i, "Flag", 0) == FlagPsibane && IsPsionic(w, c)) n++;
            else if (t.GetInt(i, "Type", -1) == CombatK.IpDamageVsAlignGroup)
                n += t.GetInt(i, "SubType", -1) switch { AlignLawful => c.LawfulChaotic >= 70 ? 1 : 0, AlignChaotic => c.LawfulChaotic <= 30 ? 1 : 0, _ => 0 };
        }
        return n;
    }

    // The alignment groups an anarchic (hurts lawful) or axiomatic (hurts chaotic) arrow is keyed to (iprp_aligngrp).
    const int AlignLawful = 2, AlignChaotic = 3;

    /// <summary>A lucky arrow that missed: once a day the roll is made again, with the same bonuses (unless the Soulbow saves it).</summary>
    public static bool TakeLucky(AttackContext a)
    {
        if (!Flagged(a, FlagLucky) || Held(a.Attacker, HeldLucky) || a.Attacker.Locals.Ints.GetValueOrDefault(LuckyLocal) != 0) return false;
        a.Attacker.Locals.Ints[LuckyLocal] = 1;
        return true;
    }

    /// <summary>Dislocations left today (0 without the ability).</summary>
    public static int DislocationsLeft(World w, Creature c) => !HasFlag(w, Chosen(w, c), FlagDislocator) ? 0
        : Math.Max(0, DislocationsADay - c.Locals.Ints.GetValueOrDefault(DislocateUsedLocal));

    /// <summary>Lucky rerolls and suppression arrows left today (0 without the ability).</summary>
    public static int LuckyLeft(World w, Creature c) => HasFlag(w, Chosen(w, c), FlagLucky) && c.Locals.Ints.GetValueOrDefault(LuckyLocal) == 0 ? 1 : 0;

    public static int SuppressionsLeft(World w, Creature c) => !HasFlag(w, Chosen(w, c), FlagSuppression) ? 0
        : Math.Max(0, SuppressionsADay - c.Locals.Ints.GetValueOrDefault(SuppressLocal));

    /// <summary>Holds an ability back (<see cref="HeldMerciful"/>, <see cref="HeldLucky"/>) or lets it work again; what is held back after.</summary>
    public static int Switch(Creature c, int what)
    {
        Remember(c, HeldLocal, Kept(c, HeldLocal) ^ what & (HeldMerciful | HeldLucky));
        return Kept(c, HeldLocal);
    }

    /// <summary>
    /// A mind arrow has flown (hit or miss): a phase arrow is spent, and so is a dislocation named for it; one that hit
    /// waits (2) for the blow to land.
    /// </summary>
    public static void Loosed(AttackContext a, bool hit)
    {
        PhaseSpent(a);
        var ints = a.Attacker.Locals.Ints;
        if (!IsShot(a) || ints.GetValueOrDefault(DislocateLocal) != 1) return;
        ints.Remove(DislocateLocal);
        if (DislocationsLeft(a.World, a.Attacker) <= 0) return;
        if (!Rules.ForkCheat.NoCost(a.Attacker)) ints[DislocateUsedLocal] = ints.GetValueOrDefault(DislocateUsedLocal) + 1;
        if (hit) ints[DislocateLocal] = 2;
    }

    /// <summary>The arrow that hit was named to dislocate (asked once).</summary>
    public static bool TakeDislocation(AttackContext a) => IsShot(a) && a.Attacker.Locals.Ints.Remove(DislocateLocal, out int v) && v == 2 && !Nulled(a.World, a.Attacker);

    /// <summary>A psionic power: a spell in one of the manifesting classes' power tables (fork_psionics, in either rules mode), or one PRC8's power scripts (psi_pow_) make.</summary>
    public static bool IsPower(World w, int spell)
    {
        if (spell < 0) return false;
        if (w.Resources.TwoDA("spells").Get(spell, "ImpactScript").StartsWith("psi_pow_", StringComparison.OrdinalIgnoreCase)) return true;
        var books = w.Resources.TwoDA("fork_psionics");
        for (int b = 0; b < books.RowCount; b++)
        {
            string name = books.Get(b, "Powers");
            if (name.Length == 0 || name == "****") continue;
            var t = w.Resources.TwoDA(name);
            for (int row = 0; row < t.RowCount; row++)
                if (t.GetInt(row, "RealSpellID", -1) == spell) return true;
        }
        return false;
    }

    /// <summary>The effect is a power's (dispel psionics touches nothing else).</summary>
    public static bool Suppressible(World w, Effect e) => !e.Hidden && IsPower(w, e.SpellId);

    /// <summary>A suppression arrow that hit something under a power: one of the day's three is spent.</summary>
    public static bool TakeSuppression(AttackContext a)
    {
        var ints = a.Attacker.Locals.Ints;
        if (!Flagged(a, FlagSuppression) || ints.GetValueOrDefault(SuppressLocal) >= SuppressionsADay
            || a.Target is not Creature t || !t.Effects.Any(e => Suppressible(a.World, e))) return false;
        ints[SuppressLocal] = ints.GetValueOrDefault(SuppressLocal) + 1;
        return true;
    }

    // ------------------------------------------------------------------ close combat shot, phase arrow, seeking

    /// <summary>Close Combat Shot (4th level): a mind arrow shot in a threatened square provokes no attack of opportunity.</summary>
    public static bool NoShotProvocation(World w, Creature shooter, Item? weapon) => IsBow(w, shooter, weapon) && Owns(w, shooter, FeatCloseShot);

    /// <summary>A phase arrow is nocked (the script spent the psionic focus and set the variable): the round's one shot.</summary>
    public static bool Phasing(World w, Creature c, Item? main) =>
        c.Locals.Ints.GetValueOrDefault(PhaseLocal) != 0 && IsBow(w, c, main) && Owns(w, c, FeatPhaseArrow);

    /// <summary>The shot is a phase arrow: it goes through armour and shield, and concealment doesn't stop it.</summary>
    public static bool PhaseShot(AttackContext a) => IsShot(a) && !Nulled(a.World, a.Attacker) && a.Attacker.Locals.Ints.GetValueOrDefault(PhaseLocal) == 1 && Phasing(a.World, a.Attacker, a.Weapon);

    /// <summary>The phase arrow has flown: later shots are ordinary, and the variable (now 2) keeps the round at one shot until the script's timer ends it.</summary>
    public static void PhaseSpent(AttackContext a) { if (PhaseShot(a)) a.Attacker.Locals.Ints[PhaseLocal] = 2; }

    /// <summary>Miss chance doesn't apply: a phase arrow, or a seeking one.</summary>
    public static bool IgnoresConcealment(AttackContext a) => PhaseShot(a) || Flagged(a, FlagSeeking);

    // ------------------------------------------------------------------ psychic strike

    /// <summary>A psychic strike does nothing to what has no mind to hurt (<see cref="SoulknifeRules.HasMind"/>).</summary>
    public static bool HasMind(World w, Creature attacker, GameObject target) => SoulknifeRules.HasMind(w, attacker, target);

    /// <summary>The charged psychic strike a mind arrow carries (<see cref="SoulknifeRules.Strike"/>); nothing for anything but a mind arrow.</summary>
    public static (int Dice, int Ability, int Points) Strike(AttackContext a) => IsShot(a) ? SoulknifeRules.Strike(a) : (0, -1, 0);

    // ------------------------------------------------------------------ choosing the abilities

    /// <summary>What is left of the budget after a choice (0 or more), or why the choice can't be made.</summary>
    public static int Plan(World w, Creature c, int mask)
    {
        if (Level(w, c) <= 0) return NotSoulbow;
        return Abilities(w).Plan(mask, Budget(w, c));   // the same codes: OverBudget, SameGroup, NoSuchAbility
    }

    /// <summary>Makes the choice (and names the creature type of a bane arrow: racialtypes row, -1 to leave it).</summary>
    public static int Choose(World w, Creature c, int mask, int race)
    {
        int left = Plan(w, c, mask);
        if (left < 0) return left;
        Remember(c, AbilLocal, mask);
        if (race >= 0) Remember(c, BaneLocal, race + 1);
        return left;
    }

    // ------------------------------------------------------------------ for the scripts

    /// <summary>SoulbowPlan (push the Soulbow, then the abilities as bits): what is left of the budget plus 1, or why not (negative).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulbowPlan")]
    static void PlanCall(Nwnx.NwnxCall n)
    {
        int mask = n.PopInt();
        n.Push(n.PopObject() is Creature c && Plan(n.World, c, mask) is var left ? left < 0 ? left : left + 1 : NotSoulbow);
    }

    /// <summary>SoulbowChoose (push the Soulbow, the abilities as bits, then the bane arrow's racial type or -1): as SoulbowPlan, and keeps the choice.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulbowChoose")]
    static void ChooseCall(Nwnx.NwnxCall n)
    {
        int race = n.PopInt(), mask = n.PopInt();
        n.Push(n.PopObject() is Creature c && Choose(n.World, c, mask, race) is var left ? left < 0 ? left : left + 1 : NotSoulbow);
    }

    /// <summary>SoulbowSwitch (push the Soulbow, then 1 merciful or 2 lucky): holds the ability back or lets it work again; what is held back plus 1.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulbowSwitch")]
    static void SwitchCall(Nwnx.NwnxCall n)
    {
        int what = n.PopInt();
        n.Push(n.PopObject() is Creature c && Level(n.World, c) > 0 ? Switch(c, what) + 1 : 0);
    }

    /// <summary>
    /// SoulbowInfo (push the Soulbow, then what to tell): 0 the abilities chosen (bits), 1 the budget, 2 the bane arrow's racial
    /// type + 1, 3 the arrows' enhancement bonus, 4 Soulbow levels, 5 dislocations, 6 lucky rerolls and 7 suppressions left today,
    /// 8 what is held back (1 merciful, 2 lucky), each plus 1 where 0 is a possible answer (all but 2).
    /// </summary>
    [Nwnx.NwnxFunc("OpenWinter", "SoulbowInfo")]
    static void InfoCall(Nwnx.NwnxCall n)
    {
        int what = n.PopInt();
        if (n.PopObject() is not Creature c) { n.Push(0); return; }
        var w = n.World;
        n.Push(what switch
        {
            0 => Kept(c, AbilLocal) + 1,
            1 => Budget(w, c) + 1,
            2 => Kept(c, BaneLocal),
            3 => OwnBonus(w, c) + SoulknifeBonus(w, c) + 1,
            4 => Level(w, c) + 1,
            5 => DislocationsLeft(w, c) + 1,
            6 => LuckyLeft(w, c) + 1,
            7 => SuppressionsLeft(w, c) + 1,
            8 => Kept(c, HeldLocal) + 1,
            _ => 0,
        });
    }
}
