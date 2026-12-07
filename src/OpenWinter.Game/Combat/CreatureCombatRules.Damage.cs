using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>Damage of a hit.</summary>
public sealed partial class CreatureCombatRules
{
    /// <summary>
    /// Damage of a hit by DAMAGE_TYPE_*. The weapon's dice, Strength, enhancement, specialisation, Power Attack,
    /// favoured enemy, the weapon's (or ammunition's, or gloves') damage properties (under the tabletop rules only
    /// their fixed amounts; their dice once) and damage effects are rolled once per critical multiplier; sneak attack, massive criticals, overwhelming critical, Bane of Enemies and
    /// Dirty Fighting are not multiplied. Penalties come off last and a hit always deals at least 1.
    /// </summary>
    public DamageRoll Damage(AttackContext a, bool critical)
    {
        var rolled = BlowDamage(a, critical);
        // request 706-4: a natural weapon whose damage is all one energy
        if (ForkClassRules.Pnp(_w) && (a.CreatureWeapon || NaturalWeapons.CountsAs(a.Weapon)) && rolled.ByType.Count > 0)
        {
            int energy = a.Weapon?.Locals.Ints.GetValueOrDefault(NaturalWeapons.ItemEnergyLocal) ?? 0;
            if (energy <= 0) energy = a.Attacker.Locals.Ints.GetValueOrDefault(NaturalWeapons.CreatureEnergyLocal);
            if (energy > 0)
            {
                int all = rolled.ByType.Values.Sum();
                rolled.ByType.Clear();
                rolled.Unresisted.Clear();
                rolled.ByType[energy] = all;
            }
        }
        return rolled;
    }

    DamageRoll BlowDamage(AttackContext a, bool critical)
    {
        var c = a.Attacker;
        var s = ForkWeaponEnds.Of(a, Stats(a.Weapon));
        var d = new DamageRoll();
        if (a.Thrown && a.Weapon != null && NetWeapon.IsNet(_w, a.Weapon.BaseItem)) return d;   // a net only entangles
        if (KensaiRules.HarmsNothing(a)) return d;                // brilliant energy against undead, constructs, objects
        int mult = AlagharRules.Multiplier(a, (critical ? Math.Max(1, Critical(a).Multiplier) : 1) + ForkFlight.DiveExtra(a) + (a.ViciousStrike ? 1 : 0) + (a.SetAgainstCharge ? 1 : 0) + a.MountedCharge + ForkNextAttack.DoubleDamage(c, a.Target, _w));
        // request 684: a blade of energy deals only that (a critical multiplies it, sneak attack still adds, as to any weaponlike spell)
        if (!a.Ranged && ForkTouchWeapon.IsBlade(_w, a.Weapon) && ForkTouchWeapon.Damage(a.Weapon!) is { Count: > 0 } energy)
        {
            for (int m = 0; m < mult; m++)
                foreach (var (type, count, faces, flat) in energy)
                {
                    int rolled = (count > 0 ? a.Dice.Roll(count, faces) : 0) + flat;
                    d.WeaponRoll += rolled;
                    d.Add(type, rolled);
                }
            SneakAttack(a, d, energy[0].Type);
            return d;
        }
        int baseType = PhysicalType(a, s);
        // A spiked shield bashes with its spikes (SRD "Shield, Spiked"): the blow is piercing rather than bludgeoning.
        if (s.Wield == ForkShieldBash.WieldShield && a.Weapon is { } spikedShield && OpenWinter.Game.Rules.ForkGear.Spiked(spikedShield))
            baseType = CombatK.DamagePiercing;
        // Request 565 item 4: ammunition marked OW_FORCE_AMMO turns into pure force when it is loosed (Ethereal Volley), tabletop rules only.
        if (a.Ranged && !a.Thrown && a.Ammo != null && ForkClassRules.Pnp(_w) && a.Ammo.Locals.Ints.GetValueOrDefault(ForkWeaponMarks.ForceAmmoLocal) != 0) baseType = CombatK.DamageMagical;
        var source = DamageSource(a);

        // A launcher's enhancement doesn't add damage (only damage power); melee and thrown weapons' does.
        int perRoll = StrengthDamage(a, s) + (a.Ranged && !a.Thrown ? 0 : Math.Max(0, Enhancement(a))) + SpecializationDamage(c, s)
            + ModeDamage(a) + FavoredEnemyDamage(a) + EnchantArrow(a) + SmiteDamage(a)
            + (IsCriticalImmune(a) ? 0 : ForkClassRules.FoeDamageBonus(_w, c, a.Target, a.Ranged, a.Distance)) + Math.Max(a.Insight, ForkAttune.Bonus(_w, a)) + ForkBonuses.ToDamage(_w, c, a) + a.ExtraDamage + ForkClassRules.ConsecratedPenalty(_w, c)
            + DervishRules.DanceBonus(_w, a, s) + ForkRaceWords.DamageBonus(_w, this, a, s) + KensaiRules.LauncherDamage(a, Enhancement(a))
            + SoulbowRules.ArrowDamage(a, Enhancement(a), StrengthDamage(a, s))
            + HunterOfTheDeadRules.SmiteDamage(a) + Prc35Rules.SniperDamage(a) + AntiPaladinRules.Slaughter(a) + SavantForm.Mastery(a)
            + ManAtArmsRules.Prowess(a) + ManAtArmsRules.FocusedStrike(a, PowerAttackPenalty(a)) + HookDamage(a, critical);
        perRoll += a.Weapon?.Locals.Ints.GetValueOrDefault(NaturalWeapons.FlatDamageLocal) ?? 0;   // request 780
        if (a.Ranged && Has(c, CombatK.FeatPointBlankShot) && a.Distance <= RF("POINT_BLANK_SHOT_MAX_RANGE", 5f))
            perRoll += RI("POINT_BLANK_SHOT_DAMAGE_BONUS", 1);

        int bonusTotal = 0;
        bool pnp = ForkClassRules.Pnp(_w);
        // Ki Damage: the weapon of choice deals the most its dice can.
        bool ki = a.SpecialFeat == ForkDeadFeats.FeatKiDamage && !a.Ranged && WeaponOfChoice(c, s);
        bool halved = pnp && a.Weapon?.Locals.Ints.GetValueOrDefault(NaturalWeapons.SaveHalfLocal) == 1 && a.Target is Creature saver
            && _w.System<CombatSystem>().SavingThrow(saver, NwRules.SaveWill, 10 + c.TotalLevel / 2 + Rules.CreatureRules.AbilityModifier(_w, c, NwRules.AbilityCha), NwRules.SaveTypeNegative, c) != 0;
        for (int m = 0; m < mult; m++)
        {
            int rolled = DifficultyDice(a, s);
            // Request 736-4: luck on a low weapon damage roll.
            if (m == 0 && a.Dice is not FixedDice && WeaponDiceOf(a, s) is var (dice, faces) && rolled * 2 < dice * (faces + 1) && ForkLuckFeats.Take(_w, c, "damage"))
                rolled = DifficultyDice(a, s);
            if (ki && WeaponDiceOf(a, s) is var (count, faces2)) rolled = count * faces2;
            d.WeaponRoll += rolled;
            d.Add(baseType, halved ? Math.Max(1, (rolled + perRoll) / 2) : rolled + perRoll);
            foreach (var (typed, amount) in ForkBonuses.TypedDamage(_w, c, a, a.Dice)) d.Add(typed, amount);   // request 451: "Damage|Melee,As:Fire"
            if (m == 0)
                foreach (var (type, amount) in ForkNaturalEnergy.Hit(_w, c, a.Weapon, a.CreatureWeapon, a.Dice, a.Target as Creature)) d.Add(type, amount);   // request 643
            // Tabletop rules (DMG p.224): a property's extra dice (flaming's 1d6) are rolled once, not per multiplier;
            // its flat amounts still multiply. The classic rules roll them all again, as the original does.
            bool flatOnly = pnp && m > 0;
            foreach (var (type, amount) in ItemDamageBonuses(source, a, baseType, flatOnly)) d.Add(type, amount);
            if (KensaiRules.Launcher(a) is { } launcher)
                foreach (var (type, amount) in ItemDamageBonuses(launcher, a, baseType, flatOnly)) d.Add(type, amount);
            if (SoulbowRules.IsShot(a))
                foreach (var (type, amount) in ItemDamageBonuses(a.Weapon, a, baseType, flatOnly)) d.Add(type, amount);
            bonusTotal += EffectDamage(a, d, baseType, _w.Limits.DamageBonus - bonusTotal);
        }

        // Not multiplied.
        if (critical)
        {
            foreach (var p in Props(a, WeaponItem(a)))
                if (p.Type == CombatK.IpMassiveCriticals) d.Add(baseType, RollDamageCost(a.Dice, p.CostTableValue));
            SoulbowRules.BurstDamage(a, d);
            SoulknifeRules.BurstDamage(a, d);
            if (HasWeaponFeat(c, s, WeaponFeat.OverwhelmingCritical)) d.Add(baseType, a.Dice.Roll(Math.Max(1, mult - 1), 6));
        }
        ForkPsiSenses.AddStrike(a, d, critical, critical ? Critical(a).Multiplier : 1);   // 接口 175: an energized natural weapon
        if (Has(c, CombatK.FeatEpicBaneOfEnemies) && FavoredEnemy(c, a.Target))
            d.Add(baseType, a.Dice.Roll(RI("EPIC_BANE_OF_ENEMIES_DAMAGE_DICE", 2), RI("EPIC_BANE_OF_ENEMIES_DAMAGE_DIE", 6)));
        if (DirtyFightingActive(c)) d.Add(baseType, a.Dice.Roll(1, RI("DIRTY_FIGHTING_BONUS_DICE", 4)));
        SneakAttack(a, d, baseType);
        SoulknifeRules.StrikeDamage(a, d);
        if (a.Mighty > 0) d.Add(baseType, a.Dice.Roll(a.Mighty, 6));
        if (a.ExtraDice != null) foreach (var (count, die) in a.ExtraDice) d.Add(baseType, a.Dice.Roll(count, die));
        if (a.ExtraFlat > 0) d.Add(baseType, a.ExtraFlat);
        if (ForkRelicEffects.Retribution(_w, a) is > 0 and var owed) d.Add(baseType, critical ? owed * Math.Max(1, Critical(a).Multiplier) : owed);   // request 598
        if (ForkRaceWords.ExtraDice(_w, this, a) is > 0 and var wordDice) d.Add(baseType, a.Dice.Roll(wordDice, 6));
        bool precise = d.Sneak > 0;
        foreach (var (count, faces, type) in ForkPrecision.Dice(_w, this, a)) { d.Add(type != 0 ? type : baseType, a.Dice.Roll(count, faces)); precise = true; }   // request 393 (E23)
        if (precise && ForkBonuses.Extra(_w, c, "PrecisionDamage") is > 0 and var keen) d.Add(baseType, keen);   // request 630: once a blow
        if (OccultSlayerRules.BondStrikes(_w, a)) d.Add(baseType, a.Dice.Roll(1, 6));
        KensaiRules.ExtraDamage(a, d, baseType, critical, critical ? Math.Max(1, Critical(a).Multiplier) : 1);

        // Penalties.
        int penalty = 0;
        foreach (var p in Props(a, source)) if (p.Type == CombatK.IpDecreasedDamage) penalty += Math.Abs(Value(p));
        penalty += OpenWinter.Game.Rules.ForkMaterial.DamageCut(_w, source);   // request 532: alchemical silver
        penalty -= OpenWinter.Game.Rules.ForkMaterial.DmgMod(_w, source) + OpenWinter.Game.Rules.ForkElemBound.Ground(_w, source, a.Attacker, a.Target).Damage
            + OpenWinter.Game.Rules.ForkElemBound.Water(_w, source, a.Attacker, a.Target).Damage;   // request 581: bronze, bone, stone ... DmgMod (negative takes damage off)
        foreach (var extra in OpenWinter.Game.Rules.ForkMaterial.DmgAdd(_w, source, baseType))   // requests 580, 581: DmgAdd (blue ice slashing +1, hellfrost 1d6 cold ...)
            d.Add((extra.Type & CombatK.PhysicalDamage) != 0 ? baseType : extra.Type, extra.Dice > 0 ? a.Dice.Roll(extra.Dice, extra.Faces) : extra.Flat);
        foreach (var extra in OpenWinter.Game.Rules.ForkElemBound.DmgAdd(_w, source, baseType))   // request 582: the flaming of a burning weapon
            d.Add((extra.Type & CombatK.PhysicalDamage) != 0 ? baseType : extra.Type, extra.Dice > 0 ? a.Dice.Roll(extra.Dice, extra.Faces) : extra.Flat);
        // Request 636: a dragonfang weapon's point of its dragon's energy, unless the weapon already deals that energy.
        if (OpenWinter.Game.Rules.ForkDragonCraft.FangEnergy(_w, source) is > 0 and var fang && !d.ByType.ContainsKey(fang)) d.Add(fang, 1);
        Reduce(d, baseType, penalty);
        foreach (var e in c.Effects)
            if (e.Type == CombatK.EffectDamageDecrease && EffectQueries.AppliesVersus(e, a.Target))
                Reduce(d, e.Ints[1] == CombatK.DamageBaseWeapon || e.Ints[1] == 0 ? baseType : e.Ints[1], Math.Max(0, e.Ints[0]));

        foreach (var k in d.ByType.Where(kv => kv.Value <= 0).Select(kv => kv.Key).ToList()) d.ByType.Remove(k);
        if (d.Total <= 0) { d.ByType.Clear(); d.ByType[baseType] = 1; }
        foreach (var k in d.Unresisted.Keys.ToList()) d.Unresisted[k] = Math.Min(d.Unresisted[k], d.ByType.GetValueOrDefault(k));
        d.Power = DamagePower(a, s);
        d.Traits = ForkReduction.Traits(_w, this, a, s);
        return d;
    }

    static void Reduce(DamageRoll d, int type, int amount)
    {
        if (amount <= 0) return;
        if (d.ByType.TryGetValue(type, out int have)) { int take = Math.Min(have, amount); d.ByType[type] = have - take; amount -= take; }
        // Whatever is left comes off the physical damage.
        foreach (var k in d.ByType.Keys.Where(k => (k & CombatK.PhysicalDamage) != 0).ToList())
        {
            if (amount <= 0) break;
            int take = Math.Min(d.ByType[k], amount);
            d.ByType[k] -= take;
            amount -= take;
        }
    }

    /// <summary>
    /// The physical type a hit deals. Weapons with two types (WeaponType 4 and 5) and Extra Melee/Ranged Damage
    /// Type properties use whichever the target resists least.
    /// </summary>
    public int PhysicalType(AttackContext a, WeaponStats s)
    {
        if (ForkWeaponMarks.ForcedPhysicalType(_w, a.Weapon) is var forced and not 0) return forced;   // 597-19
        int bits = WeaponDamageBits(s);
        foreach (var p in Props(a, a.Weapon))
            if ((p.Type == CombatK.IpExtraMeleeDamageType && !a.Ranged) || (p.Type == CombatK.IpExtraRangedDamageType && a.Ranged))
                bits |= p.SubType switch { 0 => CombatK.DamageBludgeoning, 1 => CombatK.DamagePiercing, 2 => CombatK.DamageSlashing, _ => 0 };
        int best = 0, bestScore = int.MaxValue;
        foreach (int t in new[] { CombatK.DamageBludgeoning, CombatK.DamagePiercing, CombatK.DamageSlashing })
        {
            if ((bits & t) == 0) continue;
            int score = Resistance(a.Target, t, a.Attacker);
            if (score < bestScore) { best = t; bestScore = score; }
        }
        return best == 0 ? CombatK.DamageBludgeoning : best;
    }

    /// <summary>How much a target resists a damage type (immunity percent, then resistance), to pick between a weapon's types.</summary>
    int Resistance(GameObject target, int type, GameObject attacker)
    {
        var k = EffectConstants.Of(_w);
        int pct = ItemPropertyRules.ItemDamageImmunity(_w, target, type);
        foreach (var e in EffectQueries.Active(target, k.DamageImmunityIncrease, attacker)) if ((e.Ints[0] & type) != 0) pct += e.Ints[1];
        foreach (var e in EffectQueries.Active(target, k.DamageImmunityDecrease, attacker)) if ((e.Ints[0] & type) != 0) pct -= e.Ints[1];
        int resist = ItemPropertyRules.ItemDamageResistance(_w, target, type);
        foreach (var e in EffectQueries.Active(target, k.DamageResistance, attacker)) if ((e.Ints[0] & type) != 0) resist = Math.Max(resist, e.Ints[1]);
        return pct * 1000 + resist;
    }

    /// <summary>The item whose damage properties a hit uses: the ammunition for launchers, else the weapon (gloves when unarmed).</summary>
    public Item? DamageSource(AttackContext a) => a.Ranged && !a.Thrown ? a.Ammo : WeaponItem(a);

    /// <summary>
    /// The weapon's dice as the game difficulty has them (<see cref="Difficulty.ScaleWeaponDice"/>): rolled, then topped
    /// up when a player hits a creature that isn't one, or cut or raised when such a creature hits a player, by the
    /// diffsettings.2da percentages; nothing else of the hit changes (visual scene diffscale, docs/DIFFICULTY.md).
    /// </summary>
    int DifficultyDice(AttackContext a, WeaponStats s)
    {
        var (count, die) = WeaponDiceOf(a, s);
        int roll = a.Dice.Roll(count, die);
        return Difficulty.ScaleWeaponDice(_w, a.Attacker, a.Target, roll, count * die, a.Dice);
    }

    /// <summary>Base dice: the weapon's (baseitems NumDice/DieToRoll), Monster Damage on creature weapons, monk or plain unarmed damage.</summary>
    public int WeaponDice(AttackContext a, WeaponStats s)
    {
        var (count, die) = WeaponDiceOf(a, s);
        return a.Dice.Roll(count, die);
    }

    /// <summary>How many dice of what size a hit rolls for the weapon.</summary>
    public (int Count, int Die) WeaponDiceOf(AttackContext a, WeaponStats s)
    {
        var (count, die) = OwnWeaponDiceOf(a, s);
        return a.Attacker.SizeShift == 0 ? (count, die) : ForkSizeChange.Dice(count, die, a.Attacker.SizeShift);
    }

    /// <summary>Creature local string such as 1d8: the dice of its unarmed strike, in place of the usual or the monk's (a size change still moves them).</summary>
    public const string UnarmedDiceLocal = "OW_UNARMED_DICE";

    (int Count, int Die) OwnWeaponDiceOf(AttackContext a, WeaponStats s)
    {
        var c = a.Attacker;
        if (s.Unarmed)
        {
            if (c.Locals.Strings.GetValueOrDefault(UnarmedDiceLocal) is { Length: > 0 } cell && ForkAging.Dice(cell) is { } given) return (given.Count, given.Faces);
            bool small = c.WieldSize <= 2;
            int monk = ForkRelicEffects.AbilityLevel(_w, c, NwRules.ClassMonk);   // request 598
            if (monk > 0)
            {
                string[] tiers = { "ZERO", "ONE", "TWO", "THREE", "FOUR" };
                int tier = 0;
                if (monk >= RI("MONK_DAMAGE_TIER_FOUR_THRESHHOLD", 16)) tier = 4;
                else if (monk >= RI("MONK_DAMAGE_TIER_THREE_THRESHHOLD", 12)) tier = 3;
                else if (monk >= RI("MONK_DAMAGE_TIER_TWO_THRESHHOLD", 8)) tier = 2;
                else if (monk >= RI("MONK_DAMAGE_TIER_ONE_THRESHHOLD", 4)) tier = 1;
                int[] dieDefault = small ? new[] { 4, 6, 8, 10, 6 } : new[] { 6, 8, 10, 12, 20 };
                int[] diceDefault = small ? new[] { 1, 1, 1, 1, 2 } : new[] { 1, 1, 1, 1, 1 };
                int die = RI($"MONK_DAMAGE_TIER_{tiers[tier]}_{(small ? "S" : "")}DAMAGE_DIE", dieDefault[tier]);
                int dice = small ? RI($"MONK_DAMAGE_TIER_{tiers[tier]}_SDAMAGE_DICE", diceDefault[tier]) : RI("MONK_DAMAGE_TIER_DICE", 1);
                return BrawlerRules.Better(_w, c, (dice, die));
            }
            return BrawlerRules.Better(_w, c, (RI("UNARMED_DAMAGE_DICE", 1), small ? RI("UNARMED_SDAMAGE_DIE", 2) : RI("UNARMED_DAMAGE_DIE", 3)));
        }
        if (s.Creature)
        {
            // PRC8's unarmed strike is the unarmed strike: the dice a script gave it, and a brawler's fists if better (tabletop rules).
            bool fist = a.Weapon != null && ForkClassRules.Pnp(_w) && KensaiRules.PrcUnarmed(a.Weapon);
            if (fist && c.Locals.Strings.GetValueOrDefault(UnarmedDiceLocal) is { Length: > 0 } said && ForkAging.Dice(said) is { } saidDice) return (saidDice.Count, saidDice.Faces);
            // request 409: a natural weapon of fork_natural says its own dice (a table row of the book, not just what iprp_monstcost lists)
            if (a.Weapon?.Locals.Strings.GetValueOrDefault(NaturalWeapons.DiceLocal) is { Length: > 0 } own && ForkAging.Dice(own) is { } ownDice) return (ownDice.Count, ownDice.Faces);
            int best = 0;
            ItemProperty? pick = null;
            foreach (var p in Props(a.Weapon))
            {
                if (p.Type != CombatK.IpMonsterDamage) continue;
                var t = _w.Resources.TwoDA("iprp_monstcost");
                int avg = t.GetInt(p.CostTableValue, "NumDice") * (t.GetInt(p.CostTableValue, "Die") + 1);
                if (avg > best) { best = avg; pick = p; }
            }
            if (pick != null)
            {
                var t = _w.Resources.TwoDA("iprp_monstcost");
                var own2 = (Count: t.GetInt(pick.CostTableValue, "NumDice"), Die: t.GetInt(pick.CostTableValue, "Die"));
                if (fist) return BrawlerRules.Better(_w, c, own2);
                // Improved Natural Attack on a creature weapon of the slots (the virtual ones were made with it).
                if (a.Weapon != null && !NaturalWeapons.Is(a.Weapon) && ForkClassRules.Pnp(_w)
                    && NaturalWeapons.StepUp(_w, c, a.Weapon.Locals.Strings.GetValueOrDefault(ForkTemplates.HitKindLocal) ?? "") is not 0 and var up)
                    return ForkSizeChange.Dice(own2.Count, own2.Die, up);
                return own2;
            }
        }
        // Shield spikes make the bash one die larger (PHB table 7-5: light spiked shield 1d4, heavy 1d6 for a Medium wielder).
        if (s.Wield == ForkShieldBash.WieldShield && s.NumDice == 1)
            return ForkShieldBash.Dice(s.Die, c.Size + (OpenWinter.Game.Rules.ForkGear.Spiked(a.Weapon) ? 1 : 0));
        return (s.NumDice, s.Die);
    }

    /// <summary>
    /// Strength to damage: full, 1.5x two-handed, half off-hand; thrown weapons full; launchers only up to their Mighty
    /// rating, though bows and slings take a Strength penalty in full (crossbows don't). A melee weapon given
    /// one-and-a-half Strength adds half the bonus again, two-handed too (parity suite nwnx_weapon).
    /// </summary>
    public int StrengthDamage(AttackContext a, WeaponStats s)
    {
        int str = BaseStrengthDamage(a, s);
        if (!a.Ranged && !a.OffHand && a.Weapon != null && OneHalfStrength(a.Weapon))
        {
            int mod = Mod(a.Attacker, NwRules.AbilityStr);
            if (mod > 0) str += mod / 2;
        }
        return str;
    }

    /// <summary>The item has the one-and-a-half Strength flag (kept with the object, or saved with the item).</summary>
    public bool OneHalfStrength(Item item) => Overrides.OneHalfStrength.Contains(item.Id) || item.Template.GetInt(OneHalfStrengthField) != 0;

    /// <summary>The item field that carries a saved one-and-a-half Strength flag.</summary>
    public const string OneHalfStrengthField = "NWNX_WEAPON_ONEHALFSTR";

    int BaseStrengthDamage(AttackContext a, WeaponStats s)
    {
        var c = a.Attacker;
        int str = StrMod(a);
        if (a.Ranged)
        {
            if (a.Thrown) return str;
            if (str < 0) return s.IsCrossbow ? 0 : str;
            int mighty = 0;
            foreach (var p in Props(a, a.Weapon)) if (p.Type == CombatK.IpMighty) mighty = Math.Max(mighty, Value(p));
            mighty = Math.Max(mighty, ForkWeapons.CompositeRating(_w, a.Weapon));   // request 522: a composite bow's own Strength rating
            return Math.Min(str, mighty + Prc35Rules.BloodBow(a));
        }
        if (NaturalWeapons.Strength(a.Weapon, str) is { } natural) return natural;
        if (str <= 0) return str;
        if (a.Secondary) return str / 2;
        if (a.OffHand) return str / 2;
        if (!s.Unarmed && !s.Creature && a.Weapon != null && Weapons(c) is var (_, offHand, _) && ForkClassRules.UncannyBlow(_w, c, a.Weapon, offHand)) return str * 2;
        if (SoulknifeRules.TwoHanded(_w, c, a.Weapon) is { } blade) return blade ? str * 3 / 2 : str;   // a mind blade is its wielder's size
        if (!s.Unarmed && !s.Creature && !s.IsDouble && TwoHandedWeapons.NeedsBothHands(_w, s.BaseItem, c.WieldSize, TwoHandedWeapons.UsesMonkeyGrip(_w, c))) return str * 3 / 2;
        // 接口 680 (PHB p.113): a one-handed weapon held in both hands, the same test Power Attack uses; a rapier never.
        if (ForkClassRules.Pnp(_w) && s.BaseItem != Rapier && !s.IsDouble && UsesTwoHands(c, s)) return str * 3 / 2;
        return str;
    }

    const int Rapier = 51;

    internal int SpecializationDamage(Creature c, WeaponStats s)
    {
        int b = 0;
        if (HasWeaponFeat(c, s, WeaponFeat.Specialization)) b += RI("WEAPON_SPECIALIZATION_BONUS", 2);
        if (HasWeaponFeat(c, s, WeaponFeat.EpicSpecialization)) b += RI("EPIC_WEAPON_SPECIALIZATION_BONUS", 4);
        if (HasWeaponFeat(c, s, WeaponFeat.GreaterSpecialization)) b += Overrides.GreaterSpecializationDamageBonus;
        return b;
    }

    /// <summary>轻型武器：D&amp;D 3.5 的猛力攻击对它不加伤害。</summary>
    bool IsLightWeapon(Creature c, WeaponStats s) =>
        !s.Unarmed && !s.Creature && TwoHandedWeapons.Light(_w.Resources.TwoDA("baseitems"), s.BaseItem, c.WieldSize);

    /// <summary>
    /// 是否「双手持用」：双手武器 / 双头武器 / 比体型大的武器，
    /// 或者单手武器而另一手空着（两用武器两手握，-1 也换 +2）。
    /// </summary>
    bool UsesTwoHands(Creature c, WeaponStats s)
    {
        if (s.Unarmed || s.Creature) return false;
        if (TwoHandedWeapons.NeedsBothHands(_w, s.BaseItem, c.WieldSize, TwoHandedWeapons.UsesMonkeyGrip(_w, c))) return true;
        if (!TwoHandedWeapons.OneHanded(_w.Resources.TwoDA("baseitems"), s.BaseItem, c.WieldSize)) return false;
        var off = c.Equipment.GetValueOrDefault(EquipSlot.LeftHand);
        if (off == null) return true;
        // 另一手拿盾（baseitems BaseAC > 0）→ 不算双手持用
        if (off.BaseItem >= 0 && _w.Resources.TwoDA("baseitems").GetInt(off.BaseItem, "BaseAC") > 0) return false;
        var leftStats = off != null ? Stats(off) : null;
        return leftStats == null || leftStats.Unarmed || leftStats.Type == 0;
    }

    /// <summary>What Power Attack takes off this melee attack roll (0 when it isn't on); Focused Strike reads it.</summary>
    internal int PowerAttackPenalty(AttackContext a)
    {
        var c = a.Attacker;
        if (a.Ranged || !c.HasPlayer) return 0;
        int paStep = RulesToggles.PnpPowerAttack ? RulesToggles.PowerAttackStep(c) : 0;
        if (paStep > 0) return paStep;
        if (InMode(c, CombatK.ModeImprovedPowerAttack) && Has(c, CombatK.FeatImprovedPowerAttack)) return -RI("IMPROVED_POWER_ATTACK_TO_HIT_MODIFIER", -10);
        if (InMode(c, CombatK.ModePowerAttack) && Has(c, CombatK.FeatPowerAttack)) return -RI("POWER_ATTACK_TO_HIT_MODIFIER", -5);
        return 0;
    }

    /// <summary>Request 630: granted damage that depends on how the blow is struck.</summary>
    int HookDamage(AttackContext a, bool critical)
    {
        var c = a.Attacker;
        int n = critical ? ForkBonuses.ToBlow(_w, ForkBonuses.CritDamageItem, a) : 0;
        if (a.SpecialFeat == CombatK.FeatStunningFist) n += ForkBonuses.Extra(_w, c, "StunDamage");
        if (SmiteDamage(a) > 0 || HunterOfTheDeadRules.SmiteDamage(a) > 0) n += ForkBonuses.Extra(_w, c, "SmiteDamage");
        if (PowerAttackPenalty(a) is > 0 and var taken) n += Math.Min(taken, ForkBonuses.Extra(_w, c, "PowerAttackDamage"));
        return n;
    }

    internal int ModeDamage(AttackContext a)
    {
        var c = a.Attacker;
        if (a.Ranged || !c.HasPlayer) return 0;
        // DND3R：猛力攻击挡位 → 伤害 +N（双手 / 两用双手 +2N，轻型武器 +0）
        int paStep = RulesToggles.PnpPowerAttack ? RulesToggles.PowerAttackStep(c) : 0;
        if (paStep > 0)
        {
            var st = Stats(a.Weapon);
            if (IsLightWeapon(c, st) || DervishRules.LightScimitar(_w, c, st)) return 0;
            return paStep * (UsesTwoHands(c, st) ? 2 : 1);
        }
        if (InMode(c, CombatK.ModeImprovedPowerAttack) && Has(c, CombatK.FeatImprovedPowerAttack)) return RI("IMPROVED_POWER_ATTACK_DAMAGE_MODIFIER", 10);
        if (InMode(c, CombatK.ModePowerAttack) && Has(c, CombatK.FeatPowerAttack)) return RI("POWER_ATTACK_DAMAGE_MODIFIER", 5);
        return 0;
    }

    /// <summary>Favoured enemy: +1, and +1 more per five ranger levels; by the book each enemy has its own.</summary>
    public int FavoredEnemyBonus(Creature attacker, GameObject target)
    {
        int ranger = ForkClassRules.Pnp(_w) ? ForkFavoredEnemy.Bonus(_w, attacker, target)
            : FavoredEnemy(attacker, target) ? 1 + CreatureRules.EffectiveClassLevel(attacker, NwRules.ClassRanger) / 5 : 0;
        // the Ultimate Ranger's own bonus, the same under both rules, where it is the better one
        return ranger > 0 ? Math.Max(ranger, UltimateRangerRules.FoeBonus(_w, attacker)) : 0;
    }

    /// <summary>The favoured enemy bonus on a weapon hit, with Improved Favored Enemy and Favored Power Attack.</summary>
    internal int FavoredEnemyDamage(AttackContext a) =>
        FavoredEnemyBonus(a.Attacker, a.Target) is > 0 and var bonus ? UltimateRangerRules.FoeDamage(a, bonus, PowerAttackPenalty(a)) : 0;

    /// <summary>classes.2da row of the Champion of Bane (PRC 3.5 port), whose levels add to a blackguard's against the good.</summary>
    const int ClassChampionBane = 523;

    /// <summary>Smite: paladin (evil) or blackguard and champion of Bane (good) levels, multiplied by Epic Great Smiting.</summary>
    int SmiteDamage(AttackContext a) => SmiteApplies(a) ? SmiteAmount(a) : 0;

    /// <summary>What a smite with the context's feat adds, whoever it is against (the sheet lists it with its condition).</summary>
    internal int SmiteAmount(AttackContext a)
    {
        var c = a.Attacker;
        int level = a.SpecialFeat == AntiPaladinRules.FeatSmite ? AntiPaladinRules.SmiteLevel(a)
            : Math.Max(1, a.SpecialFeat == NwRules.FeatSmiteEvil ? CreatureRules.EffectiveClassLevel(c, NwRules.ClassPaladin)
                : CreatureRules.EffectiveClassLevel(c, NwRules.ClassBlackguard) + CreatureRules.EffectiveClassLevel(c, ClassChampionBane));
        for (int f = CombatK.FeatEpicGreatSmiting10; f >= CombatK.FeatEpicGreatSmiting1; f--)
            if (Has(c, f)) return level * RI($"EPIC_GREAT_SMITING_{f - CombatK.FeatEpicGreatSmiting1 + 1}", f - CombatK.FeatEpicGreatSmiting1 + 2);
        return level;
    }

    /// <summary>Rolls an iprp_damagecost.2da row (DAMAGE_BONUS_*): dice, or a flat amount when NumDice is 0.</summary>
    public int RollDamageCost(IDice dice, int row)
    {
        var t = _w.Resources.TwoDA("iprp_damagecost");
        int n = t.GetInt(row, "NumDice", 0), die = t.GetInt(row, "Die", 0);
        return n <= 0 ? die : dice.Roll(n, die);
    }

    /// <summary>
    /// Damage bonus properties of an item that apply against the target, by type (the best of each type). With
    /// <paramref name="flatOnly"/>, only those of a fixed amount (iprp_damagecost NumDice 0).
    /// </summary>
    public Dictionary<int, int> ItemDamageBonuses(Item? item, AttackContext a, int baseType, bool flatOnly = false)
    {
        var result = new Dictionary<int, int>();
        void Take(int typeRow, int costRow)
        {
            int bits = ItemPropertyRules.DamageTypeBits(typeRow);
            if (bits == 0) return;
            if (flatOnly && _w.Resources.TwoDA("iprp_damagecost").GetInt(costRow, "NumDice", 0) > 0) return;
            if (a.CreatureWeapon && (bits & CombatK.DamageFire) != 0 && ForkRodFlame.Out(_w, a.Attacker)) return;   // a rod of flame extinguishing holds its flames down
            if ((bits & CombatK.PhysicalDamage) == CombatK.PhysicalDamage) bits = baseType; // "physical"
            int amount = RollDamageCost(a.Dice, costRow);
            result[bits] = Math.Max(result.GetValueOrDefault(bits), amount);
        }
        foreach (var p in Props(a, item))
        {
            int typeRow;
            switch (p.Type)
            {
                case CombatK.IpDamageBonus: typeRow = p.SubType; break;
                case CombatK.IpDamageVsAlignGroup or CombatK.IpDamageVsRace or CombatK.IpDamageVsAlign:
                    if (!ItemPropertyVersus.Applies(_w, p, a.Target)) continue;
                    typeRow = p.Param1Value;
                    break;
                default: continue;
            }
            Take(typeRow, p.CostTableValue);
        }
        return result;
    }

    /// <summary>
    /// EffectDamageIncrease (DAMAGE_BONUS_* amounts, by type, versus the target) up to <paramref name="limit"/>; returns
    /// what was added. As in the original, physical bonuses join the weapon's own damage, and other types get past
    /// immunity and resistance.
    /// </summary>
    int EffectDamage(AttackContext a, DamageRoll d, int baseType, int limit)
    {
        int added = 0;
        // Request 76: damage bonuses with a type (a marked effect, a spell in fork_bonus_type) count the largest of a type, by kind of damage.
        Dictionary<int, ForkBonusTypes.Pool>? typed = null;
        bool typing = ForkBonusTypes.NewPool(_w, penalty: false, ruled: false) != null;
        foreach (var e in a.Attacker.Effects)
        {
            if (e.Type != CombatK.EffectDamageIncrease || !EffectQueries.AppliesVersus(e, a.Target) || !ForkNextAttack.Fits(e, a.Target, _w)) continue;
            if (OpenWinter.Game.Rules.ForkDivineGift.NotForThis(e, a)) continue;
            if (added >= limit) break;
            if (ForkBonusTypes.Calmed(_w, a.Attacker, e, ForkBonusTypes.Damage)) continue;
            int type = e.Ints[1];
            if (typing && ForkBonusTypes.OfEffect(_w, e, ForkBonusTypes.Damage) is { } btype)
            {
                typed ??= new();
                if (!typed.TryGetValue(type, out var pool)) typed[type] = pool = new();
                pool.Add(btype, ForkBonusTypes.SourceOf(e), RollDamageCost(a.Dice, e.Ints[0]));
                continue;
            }
            Put(type, Math.Min(RollDamageCost(a.Dice, e.Ints[0]), limit - added));
        }
        if (typed != null)
            foreach (var (type, pool) in typed) if (Math.Min(pool.Total, limit - added) is > 0 and var amount) Put(type, amount);
        return added;

        void Put(int type, int amount)
        {
            bool physical = type == CombatK.DamageBaseWeapon || type == 0 || (type & CombatK.PhysicalDamage) != 0;
            if (physical) d.Add(baseType, amount);
            else
            {
                d.Add(type, amount);
                d.Unresisted[type] = d.Unresisted.GetValueOrDefault(type) + amount;
            }
            added += amount;
        }
    }

    /// <summary>Sneak attack dice the attacker has (the best feat of each chain), and death attack dice.</summary>
    public (int Sneak, int Death) SneakDice(Creature c, Item? weapon = null)
    {
        // Feats owned outright: feat.2da chains them by SUCCESSOR, and Death Attack 20's successor is Sneak Attack 10,
        // so following successors would give every rogue with Sneak Attack 10 twenty death attack dice.
        var owned = c.Feats.Concat(CreatureRules.BonusFeats(_w, c)).ToHashSet();
        int sneak = 0;
        foreach (var chain in CombatK.SneakAttackChains)
        {
            int dice = 0;
            for (int i = chain.Length - 1; i >= 0 && dice == 0; i--)
                if (owned.Contains(chain[i])) dice = i + 1;
            if (dice > 0 && chain == CombatK.SneakAttackChains[0]) dice = Rules.ForkSpellthief.SneakDice(_w, c, dice);   // stacks with the other classes'
            sneak += dice;
        }
        sneak += ForkClassRules.DaggerSneakDice(_w, c, weapon) + Prc35Rules.SneakDice(_w, c, weapon);
        int death = 0;
        for (int i = CombatK.DeathAttackChain.Length - 1; i >= 0; i--)
            if (owned.Contains(CombatK.DeathAttackChain[i])) { death = i + 1; break; }
        return (sneak, death);
    }

    /// <summary>
    /// Sneak attack against a flat-footed or flanked target, or one denied its Dexterity bonus (ranged only up to
    /// MAX_RANGED_SNEAK_ATTACK_DISTANCE); death attack dice only against flat-footed targets or ones denied Dexterity.
    /// </summary>
    void SneakAttack(AttackContext a, DamageRoll d, int baseType)
    {
        if (!SneakAttackApplies(a, out int sneak, out int death)) return;
        // Bleeding Wound: one die less sneak damage, a wound that bleeds after the blow.
        if (sneak + death > 1 && ForkClassRules.BleedingChosen(_w, a.Attacker, a.Weapon)) { sneak--; d.Bleed = true; }
        // Spellthief: sneak dice given up to steal from the target when the blow lands.
        var (steal, cost) = Rules.ForkSpellthief.Armed(_w, a.Attacker, a.Target, sneak);
        if (steal != 0) { sneak -= cost; d.Steal = steal; }
        // Request 617 Breathstealer: sneak dice given up to put off a dragon's next breath.
        if (ForkBreathSteal.Dice(_w, a.Attacker, a.Target, sneak) is > 0 and var given) { sneak -= given; ForkBreathSteal.Delay(_w, (Creature)a.Target, given); }
        sneak = ForkSneak.Dice(_w, a.Attacker, sneak, a.Target, a.Ranged);
        int per = ForkSneak.PerDie(_w, a.Attacker, a.Target);   // request 450: a fixed number of points a die
        int amount = per > 0 ? sneak * per + (death > 0 ? a.Dice.Roll(death, 6) : 0) : a.Dice.Roll(sneak + death, 6);
        d.Add(ForkSneak.Of(_w, a.Attacker, a.Target).Type is > 0 and var energy && ForkClassRules.Pnp(_w) ? energy : baseType, amount);
        d.Sneak = amount;
        d.DeathAttack = death > 0;
    }

    /// <summary>Whether this attack would be a sneak (or death) attack, and with how many dice of each.</summary>
    public bool SneakAttackApplies(AttackContext a, out int sneak, out int death) =>
        SneakSituation(a, out sneak, out death) && !IsSneakImmune(a);

    /// <summary>The attack would be a sneak attack but the target is immune to it.</summary>
    public bool SneakAttackBlocked(AttackContext a) => SneakSituation(a, out _, out _) && IsSneakImmune(a);

    internal bool SneakSituation(AttackContext a, out int sneak, out int death)
    {
        sneak = death = 0;
        if (a.NoPrecision) return false;
        if (!(a.TargetDeniedDex || a.FlatFooted || a.Flanked) || a.Target is not Creature) return false;
        if (a.Ranged && a.Distance > RF("MAX_RANGED_SNEAK_ATTACK_DISTANCE", 10f)) return false;
        (sneak, death) = SneakDice(a.Attacker, a.Weapon);
        if (!(a.TargetDeniedDex || a.FlatFooted)) death = 0;
        return sneak + death > 0;
    }

    /// <summary>DAMAGE_POWER_* of a hit: the weapon's (or launcher's) enhancement, Ki Strike for monks, Enchant Arrow.</summary>
    public int DamagePower(AttackContext a, WeaponStats s)
    {
        int e = Math.Max(Math.Max(Enhancement(a), EnchantArrow(a)), AntiPaladinRules.ProfanePower(a));
        if (s.Unarmed || a.Unarmed || KensaiRules.KiFocused(a))
        {
            var c = a.Attacker;
            int ki = Has(c, CombatK.FeatEpicKiStrike5) ? 5 : Has(c, CombatK.FeatEpicKiStrike4) ? 4 : Has(c, CombatK.FeatKiStrike3) ? 3
                : Has(c, CombatK.FeatKiStrike2) ? 2 : Has(c, CombatK.FeatKiStrike) ? 1 : 0;
            e = Math.Max(e, ki);
            if (s.Unarmed || a.Unarmed) e = Math.Max(e, BrawlerRules.FistPower(_w, c));
            // By the book a 16th-level monk's fists are adamantine: a golem's damage reduction (its hide is +5 to +7) doesn't stop them.
            if (_w.Pnp(PnpRule.AdamantineFists) && Has(c, CombatK.FeatKiStrike3) && a.Target is Creature { Race: CombatK.RaceConstruct }) e = Math.Max(e, 7);
        }
        e = SoulknifeRules.DamagePower(a, SoulbowRules.DamagePower(a, e));
        if (e < 1 && (a.CreatureWeapon || NaturalWeapons.CountsAs(a.Weapon)) && Rules.ForkTemplates.MagicNatural(_w, a.Attacker)) e = 1;   // request 696
        return e <= 0 ? 0 : e <= 5 ? e : e + 1;
    }
}
