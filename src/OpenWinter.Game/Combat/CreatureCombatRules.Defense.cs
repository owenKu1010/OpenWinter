using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>Armour class against an attacker, concealment, critical threat and immunity.</summary>
public sealed partial class CreatureCombatRules
{
    /// <summary>DAMAGE_TYPE_* bits a weapon deals (baseitems WeaponType), for AC-versus-damage-type and damage.</summary>
    public static int WeaponDamageBits(WeaponStats s) => s.Type switch
    {
        1 => CombatK.DamagePiercing,
        2 => CombatK.DamageBludgeoning,
        3 => CombatK.DamageSlashing,
        4 => CombatK.DamagePiercing | CombatK.DamageSlashing,
        5 => CombatK.DamageBludgeoning | CombatK.DamagePiercing,
        OpenWinter.Game.Rules.ForkWeaponStats.BludgeoningSlashing => CombatK.DamageBludgeoning | CombatK.DamageSlashing,
        _ => CombatK.DamageBludgeoning,
    };

    /// <summary>
    /// The target's AC against this attack: the creature rules' AC with versus-attacker effects and item
    /// properties, minus Dexterity and the dodge part (bonuses and penalties) when denied Dexterity, plus Dodge
    /// against the current opponent, Mobility against attacks of opportunity, Expertise and racial defensive
    /// training. Scripted touch attacks face 10 + size + deflection and any Dexterity penalty. Doors and placeables use
    /// their template AC.
    /// </summary>
    public int ArmorClass(AttackContext a)
    {
        switch (a.Target)
        {
            case Placeable p: return (int)p.Template.GetInt("AC", 5);
            case Door d: return (int)d.Template.GetInt("AC", 5);
            case not Creature: return 10;
        }
        var t = (Creature)a.Target;
        // Weapon combat retains Dexterity under paralysis/stun/sleep; scripted touch attacks use the
        // helpless score of 3 (native touch_states), while only entanglement does so for weapons.
        var parts = CreatureRules.ArmorClass(_w, t, a.Attacker, WeaponDamageBits(ForkWeaponEnds.Of(a, Stats(a.Weapon))), helplessDex: a.Touch || HasEffect(t, CombatK.EffectEntangle));
        // An ectoplasmic cocoon is an inanimate object around the creature (XPH p.94; SRD, objects: 10 + size, Dexterity 0 is -5, inanimate another -2): the blows fall on it.
        if (ForkClassRules.Pnp(_w) && ForkEncase.Encased(t)) return 10 + parts.Size - 7;
        int insight = ForkRaceWords.ArmorClass(_w, t);
        // An insight bonus from an effect (Defensive Precognition) is lost with the Dexterity bonus; insight bonuses don't stack.
        insight = Math.Max(insight, CreatureRules.InsightArmor(_w, t, a.Attacker, a.TargetDeniedDex));
        // Defending stacks with every other bonus, also against touch attacks.
        insight += KensaiRules.DefendingBonus(_w, t);
        // A thrown net only has to touch (tabletop rules): armour, shield and natural armour don't count.
        if (a.Thrown && NetWeapon.IsPnpNet(_w, a.Weapon))
            parts = parts with { Armour = 0, ArmourEnchant = 0, Shield = 0, ShieldEnchant = 0, Natural = 0 };
        // A phase arrow passes through armour and shield.
        if (SoulbowRules.PhaseShot(a)) parts = parts with { Armour = 0, ArmourEnchant = 0, Shield = 0, ShieldEnchant = 0 };
        // Brilliant energy passes through armour and shields (not natural armour).
        if (KensaiRules.Brilliant(a)) parts = parts with { Armour = 0, ArmourEnchant = 0, Shield = 0, ShieldEnchant = 0 };
        // 接口 165: an incorporeal attacker's blows ignore armour, shield and natural armour (MM p.310), but not deflection and force bonuses.
        if (ForkClassRules.Pnp(_w) && ForkIncorporeal.Is(_w, a.Attacker) && !ForkIncorporeal.Is(_w, t))
            parts = parts with { Armour = 0, ArmourEnchant = 0, Shield = 0, ShieldEnchant = 0, Natural = 0 };
        // request 672: ghostly armour and shield don't stop what is material
        if (ForkIncorporeal.GhostGear(_w, t) && !ForkIncorporeal.Is(_w, a.Attacker))
            parts = parts with { Armour = 0, ArmourEnchant = 0, Shield = 0, ShieldEnchant = 0 };
        // A defending mind blade's bonus stacks with every other (Dungeon Master's Guide 225).
        int defending = SoulknifeRules.Defending(_w, t);
        if (a.Touch) return 10 + parts.Size + parts.Deflection + Math.Min(0, parts.Dex) + insight + defending;
        int dodge = parts.Dodge;
        if (a.TargetDeniedDex)
        {
            if (parts.Dex > 0) parts.Dex = 0;
            dodge = 0;
        }
        else
        {
            var combat = _w.System<CombatSystem>();
            uint opponent = combat.TargetOf(t);
            var (anyFoe, focusExtra) = ForkCombatFocus.Defense(_w, t);   // PHB2 Combat Defense: switching Dodge is an immediate action
            if (Has(t, CombatK.FeatDodge) && (anyFoe || opponent == a.Attacker.Id || opponent == GameObject.InvalidId))
                dodge += RI("DODGE_AC_BONUS", 1) + focusExtra;
            // request 630: Midnight Dodge, against the one creature chosen (else the one being attacked)
            uint chosen = t.Locals.Objects.GetValueOrDefault(ForkBonuses.DodgeTargetLocal, GameObject.InvalidId);
            if (chosen == GameObject.InvalidId || _w.Get(chosen) == null) chosen = opponent;
            if (chosen == a.Attacker.Id || chosen == GameObject.InvalidId) dodge += ForkBonuses.Extra(_w, t, "DodgeTarget");
            if (a.Kind == AttackKind.Opportunity && Has(t, CombatK.FeatMobility)) dodge += RI("MOBILITY_DODGE_BONUS", 4);
            dodge += ForkRaceWords.DodgeAgainst(_w, t, a.Attacker);
            dodge = Math.Min(dodge, RI("MAX_AC_DODGE_MOD", 20));
        }
        parts.Dodge = dodge;
        int ac = parts.Total + insight;
        int eaStep = RulesToggles.PnpExpertise ? RulesToggles.ExpertiseStep(t) : 0;
        int expert = eaStep > 0 ? eaStep
            : InMode(t, CombatK.ModeImprovedExpertise) && Has(t, CombatK.FeatImprovedExpertise) ? RI("IMPROVED_EXPERTISE_AC_BONUS", 10)
            : InMode(t, CombatK.ModeExpertise) && Has(t, CombatK.FeatExpertise) ? RI("EXPERTISE_AC_BONUS", 5) : 0;
        if (expert > 0) ac += expert + Math.Min(expert, Math.Max(0, ForkBonuses.Extra(_w, t, "ExpertiseAC")));   // request 630
        if (a.Kind == AttackKind.Opportunity && OpenWinter.Game.Rules.ForkRun.Running(t)) ac += ForkBonuses.Extra(_w, t, "RunAooAC");
        if (a.Attacker.CountsAsRace(CombatK.RaceGiant) && Has(t, CombatK.FeatBattleTrainingGiants)) ac += RI("DEFENSIVE_TRAINING_MODIFIER", 4);
        return ac + defending + ForkManeuvers.ArmorModifier(_w, a) + ForkShooting.CoverArmor(_w, a);
    }

    /// <summary>
    /// Miss chance: the best of the target's concealment (EffectConcealment versus the attacker and this kind of
    /// attack, Epic Self-Concealment, being unseen) and the attacker's own miss chance (EffectMissChance, blindness).
    /// </summary>
    public int Concealment(AttackContext a)
    {
        // A seeking weapon's arrows veer to their target.
        if (SoulbowRules.IgnoresConcealment(a) || KensaiRules.Seeks(a) || a.LivingArrow) return 0;   // and a living arrow (request 243)
        int kind = a.Ranged ? CombatK.MissVsRanged : CombatK.MissVsMelee;
        int best = 0;
        bool steadfast = ForkPsiSenses.SteadfastSight(a.Attacker);           // 接口 175: illusions don't mislead it
        foreach (var e in a.Target.Effects)
            if (e.Type == CombatK.EffectConcealment && (e.Ints[1] == CombatK.MissNormal || e.Ints[1] == kind) && EffectQueries.AppliesVersus(e, a.Attacker)
                && !(steadfast && ForkPsiSenses.IllusionConcealment(_w, e)))
                best = Math.Max(best, e.Ints[0]);
        if (a.Target is Creature t)
            for (int f = CombatK.FeatEpicSelfConcealment50; f >= CombatK.FeatEpicSelfConcealment10; f--)
                if (Has(t, f)) { int n = (f - CombatK.FeatEpicSelfConcealment10 + 1) * 10; best = Math.Max(best, RI($"EPIC_SELF_CONCEALMENT_{n}", n)); break; }
        // Request 626 item 3 (tabletop rules): concealment that depends on how far the attacker stands: OW_CONCEAL_FAR (percent) against one more than 5 feet away, OW_CONCEAL_NEAR against one within 5 feet.
        if (a.Target is Creature misty && ForkClassRules.Pnp(_w))
            best = Math.Max(best, misty.Locals.Ints.GetValueOrDefault(a.Distance > AdjacentMetres ? ConcealFarLocal : ConcealNearLocal));
        // Request 771: one who averts its eyes from a gaze attacker sees it poorly.
        if (a.Target is Creature stared && ForkGaze.IsGazer(stared) && ForkGaze.Guard(_w, a.Attacker) == ForkGaze.Avert) best = Math.Max(best, ForkGaze.AvertConcealment);
        if (ForkAquatic.Conceals(_w, a.Target)) best = Math.Max(best, RI("INK_CLOUD_CONCEALMENT", 50));   // request 374
        if (a.Target is Creature shy) best = Math.Max(best, Math.Max(ForkFeatConceal.Of(_w, shy), LegacyAbilities.Concealment(shy)));   // request 609: a feat's concealment in poor light
        if (a.Target is Creature walker) best = Math.Max(best, ForkCloudWalk.Cover(_w, walker));   // a cloud walker is still in the fog it stands on (request 446)
        if (a.Target is Creature dusty) best = Math.Max(best, _w.System<ForkWhirlwind>().Dust(dusty));   // a whirlwind's cloud of dust (request 424)
        if (a.Target is Creature sandy) best = Math.Max(best, _w.System<ForkVortex>().Sand(sandy));   // a whirlpool's cloud of sand (request 424)
        if (a.TargetUnseen)
            best = Math.Max(best, HasEffect(a.Attacker, CombatK.EffectBlindness) || HasEffect(a.Attacker, CombatK.EffectDarkness)
                ? RI("BLIND_MISS_CHANCE", 50) : RI("INVISIBILITY_CONCEALMENT_CHANCE", 50));
        foreach (var e in a.Attacker.Effects)
            if (e.Type == CombatK.EffectMissChance && (e.Ints[1] == CombatK.MissNormal || e.Ints[1] == kind) && EffectQueries.AppliesVersus(e, a.Target))
                best = Math.Max(best, e.Ints[0]);
        // Improved Precise Shot and its like: concealment short of total doesn't count.
        if (best is > 0 and < 50 && ForkShooting.IgnoresConcealment(_w, a)) best = 0;
        return Math.Clamp(best, 0, 100);
    }

    public const string NaturalCritLocal = "OW_NATURAL_CRIT", NaturalCritMultLocal = "OW_NATURAL_CRITMULT";

    /// <summary>Request 626 item 5: creature local int, a sum of bits: 1 doubles the threat range of its melee weapons, 2 that of its natural attacks and bare hands; one doubling only, never on top of Keen or Improved Critical. Tabletop rules only.</summary>
    public const string CritDoubleLocal = "OW_CRIT_DOUBLE";

    /// <summary>Request 626 item 3: creature local ints, percent concealment against attackers more than 5 feet away / within 5 feet (the soul meld's Mist Robe). Centre to centre, 2.3 m is the line between the two.</summary>
    public const string ConcealFarLocal = "OW_CONCEAL_FAR", ConcealNearLocal = "OW_CONCEAL_NEAR";
    const float AdjacentMetres = 2.3f;

    /// <summary>
    /// Threat range (baseitems CritThreat, plus as much again for Improved Critical and again for Keen: they stack in
    /// the original; +2 with Ki Critical on the weapon of choice) and multiplier (baseitems CritHitMult, +1 with
    /// Increased Multiplier on the weapon of choice).
    /// </summary>
    public (int Threat, int Multiplier) Critical(AttackContext a)
    {
        var s = ForkWeaponEnds.Of(a, Stats(a.Weapon));
        var c = a.Attacker;
        // Request 442: a creature's own weapon (creature weapon, bare hands) with a threat roll (OW_NATURAL_CRIT, 19 = 19-20) and multiplier (OW_NATURAL_CRITMULT) of its own.
        if ((s.Creature || s.Unarmed) && c.Locals.Ints.GetValueOrDefault(NaturalCritLocal) is > 1 and var natural)
            s = s with { CritThreat = Math.Max(s.CritThreat, 21 - Math.Min(natural, 20)), CritMult = Math.Max(s.CritMult, c.Locals.Ints.GetValueOrDefault(NaturalCritMultLocal)) };
        int range = s.CritThreat;
        bool keen = Props(a, a.Weapon).Any(p => p.Type == CombatK.IpKeen) || Rules.ForkRelicEffects.Keen(_w, a);   // request 598
        // Tabletop: a keen arrow, bolt or bullet widens the shot's range as a keen weapon does (Psionic Keen Edge on ammunition).
        keen |= a.Ranged && !a.Thrown && ForkClassRules.Pnp(_w) && Props(a.Ammo).Any(p => p.Type == CombatK.IpKeen);
        bool improved = HasWeaponFeat(c, s, WeaponFeat.ImprovedCritical)
            || ManAtArmsRules.MasterCritical(_w, c, HasWeaponFeat(c, s, WeaponFeat.Focus));   // Man-at-Arms: Master Critical
        if (RulesToggles.PnpCritNoStack)
        {
            // 3.5：锐锋 / 冲击武器 / 精通重击都是「范围翻倍」，彼此不叠加，只保留一次
            range += keen || improved ? s.CritThreat : 0;
        }
        else
        {
            range += (keen ? s.CritThreat : 0) + (improved ? s.CritThreat : 0);
        }
        if (ForkClassRules.Pnp(_w) && !(keen || improved) && c.Locals.Ints.GetValueOrDefault(CritDoubleLocal) is > 0 and var doubling
            && ((doubling & 1) != 0 && !s.Ranged && !s.Creature && !s.Unarmed || (doubling & 2) != 0 && (s.Creature || s.Unarmed))) range += s.CritThreat;   // 626-5
        int mult = s.CritMult;
        if (WeaponOfChoice(c, s))
        {
            if (Has(c, CombatK.FeatKiCritical)) range += RI("KI_CRITICAL_BONUS", 2);
            if (Has(c, CombatK.FeatIncreaseMultiplier)) mult += 1;
        }
        range += ForkBonuses.ToCritThreat(_w, c);   // request 396: OW_Grant "CritThreat", added once whatever else widens it
        int threat = Math.Clamp(21 - range, 2, 20);
        if (c.Overrides is { } o)
        {
            // Script adjustments (NWNX_Creature critical settings) for all attacks, this hand, this base item
            // (gloves for an unarmed strike) or both: modifiers add up, the most specific override wins.
            int hand = a.OffHand ? 2 : 1, item = a.Weapon?.BaseItem ?? CombatK.BaseGloves;
            threat += CritSum(o.CritRangeModifier, hand, item);
            if (CritPick(o.CritRangeOverride, hand, item) is int minRoll) threat = minRoll;
            mult += CritSum(o.CritMultiplierModifier, hand, item);
            if (CritPick(o.CritMultiplierOverride, hand, item) is int m) mult = m;
            threat = Math.Clamp(threat, 1, 21);
            mult = Math.Max(1, mult);
        }
        return (threat, mult);
    }

    static int CritSum(Dictionary<(int, int), int> d, int hand, int item) =>
        d.GetValueOrDefault((0, -1)) + d.GetValueOrDefault((hand, -1)) + d.GetValueOrDefault((0, item)) + d.GetValueOrDefault((hand, item));

    static int? CritPick(Dictionary<(int, int), int> d, int hand, int item) =>
        d.TryGetValue((hand, item), out int v) || d.TryGetValue((0, item), out v) || d.TryGetValue((hand, -1), out v) || d.TryGetValue((0, -1), out v) ? v : null;

    /// <summary>Undead, constructs and objects ignore critical hits, as does anything with the critical hit immunity.</summary>
    public bool IsCriticalImmune(AttackContext a) => CriticalImmuneCore(a) || a.WardCrit;

    bool CriticalImmuneCore(AttackContext a) => a.Target is not Creature t || a.Fortified
        || t.Race is CombatK.RaceUndead or CombatK.RaceConstruct
        || CreatureRules.IsImmune(_w, t, NwRules.ImmunityCriticalHit, a.Attacker);

    /// <summary>
    /// Undead, constructs and objects ignore sneak attacks, as does anything immune to sneak attacks or, as in the
    /// original, to critical hits, and a plot creature (stealthself: "Bandit : Immune to Sneak Attacks." on a plot dummy).
    /// </summary>
    public bool IsSneakImmune(AttackContext a) =>
        a.Target is not Creature t || a.Target.Plot || a.Fortified || a.WardSneak
        || CreatureRules.IsImmune(_w, t, NwRules.ImmunitySneakAttack, a.Attacker)
        || CriticalImmuneCore(a) && !Nwnx.Plugins.NwnxTweaks.Of(_w).SneakAttackIgnoreCritImmunity && !ForkSneak.Overrides(_w, a.Attacker, t);
}
