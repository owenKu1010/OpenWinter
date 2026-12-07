using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>Attack bonus.</summary>
public sealed partial class CreatureCombatRules
{
    /// <summary>
    /// Attack bonus for one attack: BAB + ability (Str; Dex for ranged, Weapon Finesse and Zen Archery) + size (not for
    /// touch attacks) + weapon enhancement/attack bonus properties (incl. versus the target) + feats + combat mode + two-weapon
    /// fighting + capped effects + the situation (flanking, unseen, prone/helpless target, point blank) +
    /// special attack modifiers - the iterative penalty.
    /// </summary>
    public int AttackBonus(AttackContext a)
    {
        var c = a.Attacker;
        CreatureRules.EnsureInit(_w, c);
        var s = Stats(a.Weapon);
        int ab = CreatureRules.BaseAttackBonus(_w, c);
        ab += AbilityAttackModifier(a, s);
        if (!a.Touch)
        {
            ab += SizeAttackModifier(c.Size); // touch attacks don't get it in the original
            ab += WeaponAttackBonus(a);
            ab += OpenWinter.Game.Rules.ForkMaterial.AtkMod(_w, WeaponItem(a), Enhancement(a)) + OpenWinter.Game.Rules.ForkElemBound.Ground(_w, WeaponItem(a), a.Attacker, a.Target).Attack
                + OpenWinter.Game.Rules.ForkElemBound.Water(_w, WeaponItem(a), a.Attacker, a.Target).Attack;   // request 581: material AtkMod, always-masterwork +1
            ab += FeatAttackBonus(a, s);
            ab += ModeAttackModifier(a, s);
            ab += TwoWeaponModifier(a);
            ab += SpecialAttackModifier(a);
        }
        else if (!_w.ClassicRules) ab += ForkFeatTables.Bonus(_w, c, ForkFeatTables.Attack); // "attack rolls" (a fork addition, tabletop rules)
        ab += EffectAttackModifier(a);
        ab -= ForkArmor.UnfamiliarPenalty(_w, c);                        // 586-1: exotic armour without its feat
        ab -= Game.Rules.ForkLegacyCost.Attack(c);                       // 697: a legacy's personal cost
        if (!a.Touch) ab += SituationAttackModifier(a); // native touch_states: no weapon-combat situation bonuses/penalties
        return ab - a.Penalty - ForkShieldGuardian.GuardPenalty(_w, a) + a.Modifier;
    }

    /// <summary>Strength for melee, Dexterity for ranged (Wisdom with Zen Archery), Dexterity with Weapon Finesse on a light weapon.</summary>
    public int AbilityAttackModifier(AttackContext a, WeaponStats s)
    {
        var c = a.Attacker;
        if (a.Ranged)
        {
            int dex = Mod(c, NwRules.AbilityDex);
            return Has(c, CombatK.FeatZenArchery) ? Math.Max(dex, Mod(c, NwRules.AbilityWis)) : dex;
        }
        if (a.Weapon?.Locals.Ints.GetValueOrDefault(NaturalWeapons.DexAttackLocal) == 1) return Mod(c, NwRules.AbilityDex);   // request 780
        int str = StrMod(a);
        if ((Has(c, CombatK.FeatWeaponFinesse) || OpenWinter.Game.Rules.ForkElemBound.Finesse(_w, WeaponItem(a))) && Finessable(c, s)) return Math.Max(str, Mod(c, NwRules.AbilityDex));
        return str;
    }

    /// <summary>
    /// Weapon Finesse works with unarmed strikes, creature weapons and weapons whose smallest finesse size (baseitems
    /// WeaponFinesseMinimumCreatureSize, or a module override) the wielder reaches. Tables without the column:
    /// weapons smaller than the wielder and the rapier. A base item a module made count as unarmed isn't finessable
    /// for that (parity suite nwnx_weapon: a club or a greatsword so marked uses Strength on nwserver).
    /// </summary>
    public bool Finessable(Creature c, WeaponStats s)
    {
        if (s.Unarmed || s.Creature || DervishRules.LightScimitar(_w, c, s)) return true;
        int size = FinesseSize(s.BaseItem);
        if (size >= 0) return c.WieldSize >= size;
        return !s.FinesseColumn && (s.Size < c.WieldSize || (s.BaseItem == CombatK.BaseRapier && c.WieldSize >= 3));
    }

    /// <summary>The smallest creature size that finesses a base item, -1 for none.</summary>
    public int FinesseSize(int baseItem) =>
        Overrides.FinesseSize.TryGetValue(baseItem, out int size) ? size : baseItem < 0 ? -1 : Stats(baseItem).FinesseSize;

    /// <summary>Size attack modifier (ruleset.2da CREATURE_SIZE_*_ATTACK_*, else creaturesize.2da ACATTACKMOD).</summary>
    public int SizeAttackModifier(int size) => size switch
    {
        1 => RI("CREATURE_SIZE_TINY_ATTACK_BONUS", 2),
        2 => RI("CREATURE_SIZE_SMALL_ATTACK_BONUS", 1),
        4 => RI("CREATURE_SIZE_LARGE_ATTACK_PENALTY", -1),
        5 => RI("CREATURE_SIZE_HUGE_ATTACK_PENALTY", -2),
        _ => _w.Resources.TwoDA("creaturesize").GetInt(size, "ACATTACKMOD", size >= 7 ? -8 : size == 6 ? -4 : 0),   // PHB table 8-1
    };

    /// <summary>Best of the weapon's enhancement and attack bonus properties that apply against the target, less attack/enhancement penalties.</summary>
    public int WeaponAttackBonus(AttackContext a)
    {
        int best = 0, penalty = 0;
        foreach (var p in Props(a, WeaponItem(a)))
        {
            switch (p.Type)
            {
                case CombatK.IpEnhancement or CombatK.IpAttackBonus: best = Math.Max(best, Value(p)); break;
                case CombatK.IpEnhancementVsAlignGroup or CombatK.IpEnhancementVsRace or CombatK.IpEnhancementVsAlign
                    or CombatK.IpAttackVsAlignGroup or CombatK.IpAttackVsRace or CombatK.IpAttackVsAlign:
                    if (ItemPropertyVersus.Applies(_w, p, a.Target)) best = Math.Max(best, Value(p));
                    break;
                case CombatK.IpDecreasedEnhancement or CombatK.IpDecreasedAttack: penalty += Math.Abs(Value(p)); break;
            }
        }
        return Math.Max(best, EnchantArrow(a)) - penalty;
    }

    /// <summary>Weapon Focus, Epic Weapon Focus, weapon master focus, Epic Prowess, Good Aim, Point Blank Shot, racial training, Bane of Enemies, proficiency.</summary>
    public int FeatAttackBonus(AttackContext a, WeaponStats s)
    {
        var c = a.Attacker;
        int b = 0;
        if (HasWeaponFeat(c, s, WeaponFeat.Focus)) b += RI("WEAPON_FOCUS_BONUS", 1);
        if (HasWeaponFeat(c, s, WeaponFeat.EpicFocus)) b += RI("EPIC_WEAPON_FOCUS_BONUS", 2);
        if (HasWeaponFeat(c, s, WeaponFeat.GreaterFocus)) b += Overrides.GreaterFocusAttackBonus;
        if (WeaponOfChoice(c, s))
        {
            if (Has(c, CombatK.FeatSuperiorWeaponFocus)) b += 1;
            if (Has(c, CombatK.FeatEpicSuperiorWeaponFocus)) b += 1;
        }
        if (Has(c, CombatK.FeatEpicProwess)) b += RI("EPIC_PROWESS_ATTACK_BONUS", 1);
        b += ForkFeatTables.Bonus(_w, c, ForkFeatTables.Attack);
        if (!s.Unarmed) b += ForkFeatTables.WeaponHit(_w, c, s.BaseItem);   // request 377
        b += ForkClassRules.FoeAttackBonus(_w, c, a.Target);                  // request 378
        if (s.Thrown && Has(c, CombatK.FeatGoodAim)) b += RI("GOOD_AIM_MODIFIER", 1);
        if (a.Ranged && Has(c, CombatK.FeatPointBlankShot) && a.Distance <= RF("POINT_BLANK_SHOT_MAX_RANGE", 5f))
            b += RI("POINT_BLANK_SHOT_ATTACK_BONUS", 1);
        if (a.Target is Creature t)
        {
            if ((t.CountsAsRace(CombatK.RaceOrc) && Has(c, CombatK.FeatBattleTrainingOrcs))
                || (t.CountsAsRace(CombatK.RaceGoblinoid) && Has(c, CombatK.FeatBattleTrainingGoblins))
                || (t.CountsAsRace(CombatK.RaceReptilian) && Has(c, CombatK.FeatBattleTrainingReptilians)))
                b += RI("OFFENSIVE_TRAINING_MODIFIER", 1);
            if (Has(c, CombatK.FeatEpicBaneOfEnemies) && FavoredEnemy(c, t)) b += RI("EPIC_BANE_OF_ENEMIES_ATTACK_BONUS", 2);
        }
        if (!s.Unarmed && !s.Creature && !SoulbowRules.IsShot(a) && !SoulknifeRules.IsStrike(a)
            && (ForkWeaponProf.Feats(_w, a.Weapon, c) is { Length: > 0 } listed ? listed : s.ProficiencyFeats) is { Length: > 0 } needed && !needed.Any(f => Has(c, f))) b -= 4;   // request 509: the tabletop categories, over the base item's ReqFeat
        if (ForkWeaponProf.GroundPenalty(_w, c, a.Weapon) is > 0 and var grounded) b -= grounded;   // request 698
        if (a.Ranged && !a.Thrown && ForkWeapons.CompositeRating(_w, a.Weapon) is > 0 and var rated) b -= 2 * Math.Max(0, rated - Mod(c, NwRules.AbilityStr));   // request 522: too weak for the bow's rating, -2 a point
        if (a.Weapon?.Locals.Ints.GetValueOrDefault(ForkHiddenBlade.PenaltyLocal) is > 0 and var hidden) b -= hidden;   // request 516: a hidden blade, -2 unless its row says
        // 猴爪：副手拿着东西、单手使「太大才双手」的武器时，攻击 -2（PRC 脚本里的 SetCompositeAttackBonus
        // 在 OpenWinter 没有实现，所以由规则层出这一条）。
        if (!a.Ranged && TwoHandedWeapons.UsesMonkeyGrip(_w, c)
            && TwoHandedWeapons.MonkeyGripMakesItOneHanded(BaseItems, s.BaseItem, c.WieldSize))
            b += RI("MONKEY_GRIP_ATTACK_PENALTY", -2);
        return b;
    }

    /// <summary>Power Attack (melee), Expertise, Flurry of Blows and Rapid Shot modifiers.</summary>
    public int ModeAttackModifier(AttackContext a, WeaponStats s)
    {
        var c = a.Attacker;
        int m = 0;
        // Power Attack does nothing for a creature that isn't a player (nwserver, parity suite combat_modes).
        if (!a.Ranged && c.HasPlayer)
        {
            // DND3R：猛力攻击是可选挡位（每 -1 命中换 +1 伤害；双手 +2；轻型武器不加伤害）
            int paStep = RulesToggles.PnpPowerAttack ? RulesToggles.PowerAttackStep(c) : 0;
            if (paStep > 0) m -= paStep;
            else if (InMode(c, CombatK.ModeImprovedPowerAttack) && Has(c, CombatK.FeatImprovedPowerAttack))
                m += RI("IMPROVED_POWER_ATTACK_TO_HIT_MODIFIER", -10);
            else if (InMode(c, CombatK.ModePowerAttack) && Has(c, CombatK.FeatPowerAttack))
                m += RI("POWER_ATTACK_TO_HIT_MODIFIER", -5);
        }
        int eaStep = RulesToggles.PnpExpertise ? RulesToggles.ExpertiseStep(c) : 0;
        if (eaStep > 0) m -= eaStep;
        else if (InMode(c, CombatK.ModeImprovedExpertise) && Has(c, CombatK.FeatImprovedExpertise))
            m += RI("IMPROVED_EXPERTISE_TO_HIT_MODIFIER", -10);
        else if (InMode(c, CombatK.ModeExpertise) && Has(c, CombatK.FeatExpertise))
            m += RI("EXPERTISE_TO_HIT_MODIFIER", -5);
        var main = Weapons(c).Main;
        if (FlurryActive(c, main)) m += RI("FLURRY_OF_BLOWS_TO_HIT_MODIFIER", -2);
        if (a.Ranged && RapidShotActive(c, main)) m += RI("RAPID_SHOT_TO_HIT_MODIFIER", -2);
        return m;
    }

    /// <summary>Two-weapon fighting: both hands take the normal penalties, lessened by a light off-hand weapon, Two-Weapon Fighting and Ambidexterity.</summary>
    public int TwoWeaponModifier(AttackContext a)
    {
        var c = a.Attacker;
        var (main, off, _) = Weapons(c);
        // Request 553: three or more weapons (a four-armed creature): Multiweapon Fighting makes every attack -2, else the off-hand penalties of the first extra weapon.
        if (Extras(c) is { Count: > 0 } extra && !a.CreatureWeapon && !a.Ranged)
        {
            if (ForkArms.Multiweapon(_w, c)) return -2;
            off ??= extra[0];
        }
        // Mind blades shaped as two and thrown with Multiple Throw: two weapons, the off hand's a short sword.
        bool pairedThrow = SoulknifeRules.PairedThrow(_w, c, main);
        if (a.CreatureWeapon || a.Ranged && !pairedThrow && (a.Weapon == null || !ForkWeaponRange.OneHanded(_w, a.Weapon.BaseItem))) return 0;
        if (pairedThrow) off = main;
        if (off == null) return 0;
        bool light = pairedThrow || SoulknifeRules.Paired(_w, c, off) || (Stats(off).Wield == ForkShieldBash.WieldShield ? ForkArmorSpikes.Is(_w, off) || ForkShieldBash.Light(_w, off.BaseItem)
            : ForkWeaponRange.LightShooter(_w, off.BaseItem) || Stats(off).IsDouble || Stats(off).Size < c.WieldSize || DervishRules.LightScimitar(_w, c, Stats(off)));
        int m = a.OffHand ? RI("OFFHAND_NORMAL_OFFHAND_ATTACK_PENALTY", -10) : RI("ONHAND_NORMAL_OFFHAND_ATTACK_PENALTY", -6);
        if (light) m += RI("LIGHT_OFFHAND_WEAPON_BONUS", 2);
        if (Has(c, CombatK.FeatTwoWeaponFighting)) m += RI("TWO_WEAPON_FIGHTING_BONUS", 2);
        bool twin = ForkClassRules.TwinExotic(_w, c, main, off);
        if (twin && !Has(c, CombatK.FeatTwoWeaponFighting)) m += RI("TWO_WEAPON_FIGHTING_BONUS", 2);   // counts as having Two-Weapon Fighting
        if (a.OffHand && Has(c, CombatK.FeatAmbidexterity)) m += RI("AMBIDEXTERITY_BONUS", 4);
        if (twin && Has(c, CombatK.FeatTwoWeaponFighting)) m = Math.Max(m, -1);                           // already has it: both hands at -1
        return m;
    }

    /// <summary>
    /// EffectAttackIncrease/Decrease for this hand and target, each capped at the attack bonus limit as in the original,
    /// and negative levels.
    /// </summary>
    public int EffectAttackModifier(AttackContext a)
    {
        int inc = 0, dec = 0, levels = 0;
        int hand = a.OffHand ? CombatK.AttackBonusOffHand : CombatK.AttackBonusOnHand;
        // NWNX_NoStack's rule for attack bonuses, when one is set.
        var bonusRule = Nwnx.Plugins.NoStackPlugin.For(_w, Nwnx.Plugins.NoStackPlugin.Category.AttackBonus, penalty: false);
        var penaltyRule = Nwnx.Plugins.NoStackPlugin.For(_w, Nwnx.Plugins.NoStackPlugin.Category.AttackBonus, penalty: true);
        var bonuses = bonusRule != null ? new List<(int, uint, int)>() : null;
        var typed = ForkBonusTypes.NewPool(_w, penalty: false, ruled: bonusRule != null);   // request 76
        var penalties = penaltyRule != null ? new List<(int, uint, int)>() : null;
        // Touch attacks don't count bonuses versus the target's race or alignment (parity suite fx_versus).
        var versus = a.Touch ? null : a.Target;
        foreach (var e in a.Attacker.Effects)
        {
            switch (e.Type)
            {
                case CombatK.EffectAttackIncrease when (e.Ints[1] == CombatK.AttackBonusMisc || e.Ints[1] == hand) && EffectQueries.AppliesVersus(e, versus) && ForkNextAttack.Fits(e, a.Target, _w) && !OpenWinter.Game.Rules.ForkDivineGift.NotForThis(e, a):
                    if (ForkBonusTypes.Calmed(_w, a.Attacker, e, ForkBonusTypes.Attack)) break;
                    if (typed != null && ForkBonusTypes.OfEffect(_w, e, ForkBonusTypes.Attack) is { } btype) typed.Add(btype, ForkBonusTypes.SourceOf(e), e.Ints[0]);
                    else if (bonuses != null) bonuses.Add((e.SpellId, e.Creator, e.Ints[0])); else inc += e.Ints[0];
                    break;
                case CombatK.EffectAttackDecrease when (e.Ints[1] == CombatK.AttackBonusMisc || e.Ints[1] == hand) && EffectQueries.AppliesVersus(e, versus):
                    if (penalties != null) penalties.Add((e.SpellId, e.Creator, e.Ints[0])); else dec += e.Ints[0];
                    break;
                case CombatK.EffectNegativeLevel: levels += Math.Max(0, e.Ints[0]); break;
            }
        }
        if (bonuses != null) inc = bonusRule!.Total(bonuses);
        if (typed != null) { inc += typed.Total; a.TypedAttack = typed; }
        if (penalties != null) dec = penaltyRule!.Total(penalties);
        // Slowed: -2 (measured on the original).
        if (CreatureRules.IsSlowed(a.Attacker)) dec += 2;
        int limit = _w.Limits.AttackBonus;
        return Math.Min(Math.Max(0, inc), limit) - Math.Min(Math.Max(0, dec), limit) - levels;
    }

    /// <summary>
    /// Unseen attacker, blinded attacker, flanking, prone and blind targets, moving targets for ranged attacks,
    /// Opportunist. As in the original, paralysed, stunned or sleeping targets give no bonus, and a blind target only
    /// gives the unseen attacker's +2 once.
    /// </summary>
    public int SituationAttackModifier(AttackContext a)
    {
        int m = 0;
        if (a.AttackerUnseen) m += RI("INVISIBILITY_ATTACK_BONUS", 2);
        if (HasEffect(a.Attacker, CombatK.EffectBlindness)) m += RI("NOSIGHT_TARGET_PENALTY", -4);
        if (a.Flanked) m += RI("FLANK_ATTACK_BONUS", 2) + (ForkClassRules.Pnp(_w) ? Math.Max(0, a.Attacker.Locals.Ints.GetValueOrDefault(FlankExtraLocal)) : 0)
            + (a.Target is Creature flanked ? AllyFlankExtra(a.Attacker, flanked) : 0);   // 617: improved flanking
        m += Math.Max(a.Insight, ForkAttune.Bonus(_w, a)) + ForkBonuses.ToAttack(_w, a.Attacker, a, ForkBonusTypes.HaveFn(a.TypedAttack)) + ForkClassRules.ConsecratedPenalty(_w, a.Attacker) + DervishRules.DanceBonus(_w, a, ForkWeaponEnds.Of(a, Stats(a.Weapon))) + ForkRaceWords.AttackBonus(_w, this, a)
            + KensaiRules.WarlordBonus(_w, a.Attacker) + ForkWeaponRange.AttackModifier(_w, a) + ForkShooting.IntoMeleePenalty(_w, a) + ForkWeapons.LethalAsNonlethalPenalty(_w, a)
            + Prc35Rules.BloodBow(a) + AntiPaladinRules.Slaughter(a) + SavantForm.Mastery(a) + AlagharRules.StrikeAttack(a) + ManAtArmsRules.Prowess(a)
            + (a.Ranged ? ForkWind.RangedModifier(_w, a.Attacker) : 0);
        if (a.Target is Creature t)
        {
            if (HasEffect(t, CombatK.EffectKnockdown) && !(!a.Ranged && ForkProne.NoPenalty(_w, t)))
                m += a.Ranged ? RI("PRONE_RANGED_TARGET_BONUS", -4) : RI("PRONE_MELEE_TARGET_BONUS", 4);
            if (HasEffect(t, CombatK.EffectBlindness) && !a.AttackerUnseen) m += RI("BLIND_TARGET_BONUS", 2);
            if (a.Ranged && t.MoveDirection != System.Numerics.Vector3.Zero) m -= Math.Abs(RI("MOVING_TARGET_PENALTY", 2));
            m -= AttackedMorale(a.Attacker, t);
        }
        m += ForkProne.AttackerPenalty(_w, a) + ForkProne.DefenderBonus(_w, a);
        m += ForkMountSystem.HigherGround(_w, a) + ForkMountSystem.ShotFromSaddle(_w, a);
        m += OpenWinter.Game.Rules.ForkRelicEffects.Retribution(_w, a);   // request 598
        if (a.Kind == AttackKind.Opportunity && Has(a.Attacker, CombatK.FeatOpportunist)) m += RI("OPPORTUNIST_TO_HIT_MODIFIER", 4);
        return m + ForkManeuvers.AttackModifier(_w, a) - ForkRangedWind.Penalty(a);   // 接口 318
    }

    /// <summary>Creature int a form's Specials or a script sets: attack rolls against it take that much as a morale penalty (a pseudonatural creature's tentacled shape, request 719, 4).</summary>
    public const string AttackedMoraleLocal = "OW_ATTACKED_MORALE";

    /// <summary>The morale penalty of an attacker against that target; the undead and constructs have no morale to lose.</summary>
    public int AttackedMorale(Creature attacker, Creature target) =>
        !ForkClassRules.Pnp(_w) || attacker.Race == NwRules.RacialTypeUndead || attacker.Race == CombatK.RaceConstruct ? 0
            : Math.Max(0, target.Locals.Ints.GetValueOrDefault(AttackedMoraleLocal));

    /// <summary>The attack roll modifier of a special attack (knockdown, disarm, called shot, sap, stunning fist, smite).</summary>
    public int SpecialAttackModifier(AttackContext a)
    {
        var c = a.Attacker;
        switch (a.SpecialAttack)
        {
            case CombatK.SpecialKnockdown or CombatK.SpecialImprovedKnockdown:
                return RI("KNOCKDOWN_TO_HIT_MODIFIER", -4) + (a.SpecialFeat == ForkClassRules.FeatExoticTrip ? ForkClassRules.TripWeaponBonus(_w, a.Weapon) : 0);
            case CombatK.SpecialDisarm or CombatK.SpecialImprovedDisarm:
            {
                int m = a.SpecialAttack == CombatK.SpecialImprovedDisarm ? RI("IMPROVED_DISARM_TO_HIT_MODIFIER", -4) : RI("DISARM_TO_HIT_MODIFIER", -6);
                if (a.Target is Creature t && Weapons(t).Main is { } theirs)
                {
                    // Ranged Disarm counts the ranged weapon as a light one.
                    int ours = a.SpecialFeat == ForkClassRules.FeatExoticRangedDisarm ? Math.Min(Stats(a.Weapon).Size, 2) : Stats(a.Weapon).Size;
                    m += (ours - Stats(theirs).Size) * RI("DISARM_WEAPON_SIZE_MODIFIER", 4);
                }
                return m;
            }
            case CombatK.SpecialCalledShotArm or CombatK.SpecialCalledShotLeg: return RI("CALLED_SHOT_TO_HIT_MODIFIER", -4);
            case CombatK.SpecialSap: return RI("SAP_TO_HIT_MODIFIER", -4);
            case CombatK.SpecialStunningFist: return RI("STUNNING_FIST_TO_HIT_MODIFIER", -4);
        }
        return (SmiteApplies(a) ? Math.Max(0, Mod(c, NwRules.AbilityCha)) : 0) + HunterOfTheDeadRules.SmiteAttack(a);
    }

    /// <summary>Smite Evil against an evil target, Smite Good against a good one.</summary>
    public bool SmiteApplies(AttackContext a) => a.Target is Creature t && (
        (a.SpecialFeat == NwRules.FeatSmiteEvil && CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignEvil) ||
        (a.SpecialFeat == NwRules.FeatSmiteGood && CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignGood) || AntiPaladinRules.SmiteApplies(a));
}
