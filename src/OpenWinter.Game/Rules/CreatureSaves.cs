using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Saving throw rolls, immunities and skill checks. Spells and traps reuse these.</summary>
public static partial class CreatureRules
{
    public const int SaveFailed = 0, SaveSucceeded = 1, SaveImmune = 2;

    /// <summary>The immunity that makes a save of this SAVING_THROW_TYPE_* automatic (IMMUNITY_TYPE_*), or 0.</summary>
    public static int ImmunityForSaveType(int saveType) => saveType switch
    {
        NwRules.SaveTypeMind => NwRules.ImmunityMind,
        NwRules.SaveTypePoison => NwRules.ImmunityPoison,
        NwRules.SaveTypeDisease => NwRules.ImmunityDisease,
        NwRules.SaveTypeFear => NwRules.ImmunityFear,
        NwRules.SaveTypeTrap => NwRules.ImmunityTrap,
        NwRules.SaveTypeParalysis => NwRules.ImmunityParalysis,
        // Death immunity doesn't make death saves automatic: spell scripts check it themselves.
        _ => NwRules.ImmunityNone,
    };

    /// <summary>iprp_immunity.2da row to the IMMUNITY_TYPE_* values it grants.</summary>
    static readonly int[][] ItemImmunities =
    {
        new[] { NwRules.ImmunitySneakAttack },
        new[] { NwRules.ImmunityNegativeLevel, NwRules.ImmunityAbilityDecrease },
        new[] { NwRules.ImmunityMind },
        new[] { NwRules.ImmunityPoison },
        new[] { NwRules.ImmunityDisease },
        new[] { NwRules.ImmunityFear },
        new[] { NwRules.ImmunityKnockdown },
        new[] { NwRules.ImmunityParalysis },
        new[] { NwRules.ImmunityCriticalHit },
        new[] { NwRules.ImmunityDeath },
    };

    /// <summary>Immunities from class and racial feats.</summary>
    static readonly (int Feat, int Immunity)[] FeatImmunities =
    {
        (NwRules.FeatImmunityToSleep, NwRules.ImmunitySleep),
        (NwRules.FeatPurityOfBody, NwRules.ImmunityDisease),
        (NwRules.FeatDivineHealth, NwRules.ImmunityDisease),
        (NwRules.FeatDiamondBody, NwRules.ImmunityPoison),
        (NwRules.FeatVenomImmunity, NwRules.ImmunityPoison),
        (NwRules.FeatAuraOfCourage, NwRules.ImmunityFear),
    };

    /// <summary>GetIsImmune: immunity effects, item properties (immunity, mind blank, freedom) and feats.</summary>
    public static bool IsImmune(World w, Creature c, int immunity, GameObject? versus = null)
    {
        bool immune = IsImmuneByRules(w, c, immunity, versus);
        if (c.Overrides == null && (versus as Creature)?.Overrides == null) return immune;
        return BypassImmunity(w, c, immunity, versus as Creature, immune);
    }

    /// <summary>
    /// A chance to bypass an immunity (NWNX_Creature_SetBypassEffectImmunity): the source's outgoing chance and the
    /// target's incoming one each roll; positive makes the target not immune, negative immune. Outcomes that disagree
    /// cancel out and the immunity stands as the rules have it.
    /// </summary>
    internal static bool BypassImmunity(World w, Creature c, int immunity, Creature? versus, bool immune)
    {
        static int? Chance(CreatureOverrides? o, int key, int all) =>
            o == null ? null : o.BypassImmunity.TryGetValue(key, out int v) || o.BypassImmunity.TryGetValue(all, out v) ? v : null;
        var dice = w.System<Combat.CombatSystem>().Dice;
        bool? Roll(int? chance) => chance is int ch && ch != 0 && dice.Roll(100) <= Math.Abs(ch) ? ch < 0 : null;
        var outgoing = Roll(Chance(versus?.Overrides, immunity, 255));
        var incoming = Roll(Chance(c.Overrides, -immunity, -255));
        if (outgoing is bool a && incoming is bool b) return a == b ? a : immune;
        return outgoing ?? incoming ?? immune;
    }

    internal static bool IsImmuneByRules(World w, Creature c, int immunity, GameObject? versus)
    {
        if (immunity <= NwRules.ImmunityNone) return false;
        if (Combat.ForkClassRules.CerebralImmunity(w, c, immunity) || ForkDragons.Immune(w, c, immunity)
            || Combat.HunterOfTheDeadRules.Immune(w, c, immunity) || Combat.OccultSlayerRules.Immune(c, immunity)
            || Combat.SavantRules.Immune(w, c, immunity) || Combat.AntiPaladinRules.Immune(w, c, immunity)) return true;
        if (immunity == NwRules.ImmunityPoison && ForkMonsterClass.PoisonImmune(w, c)) return true;
        if (ForkElementals.Immune(w, c, immunity)) return true;   // request 424: OW_IMM_SLEEP, OW_IMM_STUN
        if (ForkPlantTraits.Immune(w, c, immunity)) return true;   // MM plant type: mind, poison, sleep, paralysis, stun, crits, sneak attacks
        if (ForkFeatImmunity.Immune(w, c, immunity)) return true;   // request 426: fork_feat_immune
        if (ForkDeadFeats.Immune(w, c, immunity)) return true;
        if (ForkBonuses.Immune(w, c, immunity)) return true;   // request 455: OW_Grant "Immune:Confusion" (with the condition Focus)
        // Immunities versus a race or alignment only count against a matching object.
        foreach (var e in Effects(c))
            if (e.Type == NwRules.EffectImmunity && e.Ints[0] == immunity && EffectQueries.AppliesVersus(e, versus)) return true;
        foreach (var (_, _, p) in EquippedProperties(c))
        {
            switch (p.Type)
            {
                case NwRules.IpImmunityMisc when p.SubType >= 0 && p.SubType < ItemImmunities.Length && ItemImmunities[p.SubType].Contains(immunity):
                case NwRules.IpMindBlank when immunity == NwRules.ImmunityMind:
                case NwRules.IpFreedomOfMovement when immunity is NwRules.ImmunityParalysis or NwRules.ImmunityEntangle or NwRules.ImmunitySlow or NwRules.ImmunityMovementSpeedDecrease:
                    return true;
            }
        }
        foreach (var (feat, imm) in FeatImmunities)
            if (imm == immunity && HasFeat(w, c, feat, ignoreUses: true)) return true;
        return false;
    }

    const int FeatHardinessIllusions = 241;

    /// <summary>
    /// Save bonus that depends on the spell's school: Hardiness vs. Illusions (gnomes) against illusion spells.
    /// A fork addition: neither upstream's save rules nor the spell scripts looked at this feat.
    /// </summary>
    public static int SchoolSaveBonus(World w, Creature c, int spell) =>
        spell >= 0 && HasFeat(w, c, FeatHardinessIllusions, ignoreUses: true) && w.Resources.TwoDA("spells").Get(spell, "School") == "I"
            ? Ruleset.Int(w, "HARDINESS_SAVE_BONUS", 2) : 0;

    public const int FeatLucidBuffer = 27070;

    /// <summary>The Illithid Slayer's Lucid Buffer: +4 against whatever compels or affects the mind, spell or not, under both rules.</summary>
    static int LucidBuffer(World w, GameObject target, bool mind) => mind && target is Creature c && HasFeat(w, c, FeatLucidBuffer, ignoreUses: true) ? 4 : 0;

    static bool AffectsMind(World w, int spell)
    {
        var t = w.Resources.TwoDA("prc_spells");
        return spell >= 0 && spell < t.RowCount && (Hex(t.Get(spell, "Descriptor")) & 0x10000) != 0;
    }

    /// <summary>Everything a saving throw gains or loses because of which spell it is against, and who cast it.</summary>
    public static int SpellSaveBonus(World w, Creature c, int spell, GameObject? versus = null, int save = 0, int saveType = 0, SpellCastInfo? cast = null) =>
        SchoolSaveBonus(w, c, spell) + ForkDeadFeats.SchoolSave(w, c, spell) + ForkDeadFeats.FeySave(w, c, CasterOf(w, versus))
        + (saveType is not (NwRules.SaveTypeMind or NwRules.SaveTypeFear) && AffectsMind(w, spell) ? ForkDeadFeats.MindSave(w, c) : 0)
        + ForkTemplates.SchoolSaveMod(w, c, spell) + ForkMagicBonus(w, c, MagicSave, spell, versus, save: save) + PartySaveBonus(w, c, spell) + FeatSaveBonusFor(w, c, 0, spell)
        + Combat.ForkCompanion.ForceSaveBonus(w, c, spell) + Combat.OccultSlayerRules.SaveBonus(w, c, spell)
        + ForkFamiliar.MasterSaveBonus(w, c, spell, saveType == NwRules.SaveTypeMind) + ForkMetaconcert.SaveBonus(w, c, spell) + ForkSpellthief.Spellgrace(w, c)
        + (spell >= 0 ? Combat.UltimateRangerRules.SaveAgainst(w, c, versus) : 0) + ForkSaveVersus.Bonus(w, c, spell, save, cast);   // request 596 item 2

    /// <summary>
    /// Spellcraft's save bonus: the classic rules give +1 to saves against spells per 5 base ranks, as NWN does;
    /// by the book (the default rules) there is none. Only spell saves get it (see <see cref="RollSpellSave"/>).
    /// </summary>
    public static int SpellcraftSaveBonus(World w, Creature c)
    {
        if (w.Pnp(PnpRule.Spellcraft)) return 0;
        return SkillRankBase(c, Skills.SkillIds.Spellcraft) / SkillBonusStep(w, "SPELLCRAFT_NUM_RANKS_PER_SAVE_BONUS");
    }

    /// <summary>
    /// Saves against spells that a party member's feat gives the whole party (fork_party_save.2da: Feat, Bonus; the Arcane Scholar of
    /// Candlekeep's Spell Knowledge). Only the best one in the party counts; a creature outside a party has only its own.
    /// </summary>
    public static int PartySaveBonus(World w, Creature c, int spell)
    {
        if (spell < 0 || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return 0;
        var t = w.Resources.TwoDA("fork_party_save");
        if (t.RowCount == 0) return 0;
        IEnumerable<Creature> members = c.IsPC ? Society.PartyService.Of(w).PartyOf(c).Append(c) : new[] { c };
        int best = 0;
        foreach (var m in members.Distinct())
            for (int r = 0; r < t.RowCount; r++)
                if (t.GetInt(r, "Bonus", 0) > best && t.GetInt(r, "Feat", -1) is >= 0 and var feat && HasFeat(w, m, feat, ignoreUses: true)) best = t.GetInt(r, "Bonus", 0);
        return best;
    }

    /// <summary>
    /// What feats add to saving throws of one type (fork_feat_save.2da: Feat, SaveType a SAVING_THROW_TYPE_* number, Bonus,
    /// Pnp, and optionally Type, Cond, Spells, School): Cold Endurance's +2 against cold. A row without a SaveType is for saves against spells: the ones Spells lists (1;2;3) or of the School (a spells.2da letter). Cond names a creature local that must not be 0. Type names the bonus (sacred, morale): under tabletop rules only the highest of a type counts. Pnp 0 gives it under either rules, anything else (and nothing) under tabletop
    /// rules only. Rows add up; a throw of no type (0) gets none. The weather's own checks aren't thrown here and don't count.
    /// </summary>
    public static int FeatSaveBonus(World w, Creature c, int saveType) => FeatSaveBonusFor(w, c, saveType, -1);

    static string CasterAlign(OpenWinter.Aurora.Formats.TwoDA t, int row) => t.ColumnIndex("CasterAlign") >= 0 && t.Get(row, "CasterAlign") is var a && a != "****" ? a.Trim() : "";

    /// <summary>
    /// Request 637 item 3 (Complete Mage p.43, Fiendish heritage): the fork_feat_save rows with a CasterAlign column (Good, Evil, Lawful, Chaotic) add
    /// their Bonus to any saving throw against what a creature of that alignment does (tabletop rules; SaveType, Spells and School of such a row are ignored).
    /// </summary>
    public static int FeatSaveVersus(World w, Creature c, GameObject? versus)
    {
        if (versus is not Creature source || !ForkRaceGaps.Tabletop(w)) return 0;
        var t = w.Resources.TwoDA("fork_feat_save");
        int total = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int align = CasterAlign(t, r).ToLowerInvariant() switch { "good" => NwRules.AlignGood, "evil" => NwRules.AlignEvil, "lawful" => NwRules.AlignLawful, "chaotic" => NwRules.AlignChaotic, _ => 0 };
            if (align != 0 && t.GetInt(r, "Feat", -1) is >= 0 and var feat && HasFeat(w, c, feat, ignoreUses: true) && Combat.CombatSystem.OfAlignment(source, align))
                total += t.GetInt(r, "Bonus", 0);
        }
        return total;
    }

    /// <summary>The fork_feat_save rows for a kind of saving throw, or (spell 0 or more) the ones for saves against that spell.</summary>
    public static int FeatSaveBonusFor(World w, Creature c, int saveType, int spell)
    {
        if (saveType <= 0 && spell < 0) return 0;
        var t = w.Resources.TwoDA("fork_feat_save");
        if (t.RowCount == 0) return 0;
        bool tabletop = ForkRaceGaps.Tabletop(w);
        int total = 0;
        Dictionary<string, int>? typed = null;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!tabletop && t.GetInt(r, "Pnp", 1) != 0) continue;
            if (CasterAlign(t, r).Length > 0) continue;   // request 637: those go by who the save is against (FeatSaveVersus)
            // a row is for a kind of saving throw, or else for spells (a list of them, or a school)
            int type = t.GetInt(r, "SaveType", -1);
            if (type >= 0) { if (spell >= 0 || type != saveType) continue; }
            else
            {
                if (spell < 0) continue;
                string spells = t.Get(r, "Spells"), school = t.Get(r, "School"), effect = t.Get(r, "Effect");
                if (effect is "****") effect = "";
                if (spells.Length == 0 && school.Length == 0 && effect.Length == 0) continue;
                // request 416 (2): the kind of effect the spell works (fork_spell_effect.2da): paralysis, sleep, stasis, stun...
                if (effect.Length > 0 && !SpellEffects(w, spell).Overlaps(effect.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))) continue;
                if (spells.Length > 0 && !spells.Split(';', StringSplitOptions.TrimEntries).Contains(spell.ToString())) continue;
                if (school.Length > 0 && !w.Resources.TwoDA("spells").Get(spell, "School").Equals(school, StringComparison.OrdinalIgnoreCase)) continue;
            }
            if (t.GetInt(r, "Feat", -1) is not (>= 0 and var feat) || !HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (t.Get(r, "Cond") is { Length: > 0 } cond && c.Locals.Ints.GetValueOrDefault(cond) == 0) continue;
            int bonus = t.GetInt(r, "Bonus", 0);
            // bonuses of one named type don't add up by the book: the highest counts (penalties and nameless ones add)
            if (tabletop && bonus > 0 && t.Get(r, "Type") is { Length: > 0 } name)
            {
                typed ??= new(StringComparer.OrdinalIgnoreCase);
                typed[name] = Math.Max(typed.GetValueOrDefault(name), bonus);
            }
            else total += bonus;
        }
        if (typed != null) foreach (int best in typed.Values) total += best;
        return total;
    }

    /// <summary>
    /// Request 416 (2): the effect kinds a spell works, from fork_spell_effect.2da (Spell, Effect: kind names split by ';', such as PARALYSIS, SLEEP,
    /// STASIS, STUN; several rows for one spell add up). What a fork_feat_save row's Effect column is matched against; empty for a spell the table does not list.
    /// </summary>
    public static HashSet<string> SpellEffects(World w, int spell)
    {
        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var t = w.Resources.TwoDA("fork_spell_effect");
        if (spell < 0 || t.RowCount == 0) return kinds;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell)
                foreach (var k in t.Get(r, "Effect").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) if (k != "****") kinds.Add(k);
        return kinds;
    }

    /// <summary><see cref="RollSave"/> against a spell: its bonuses, and the immunity a spell can meet.</summary>
    public static int RollSpellSave(World w, GameObject target, int save, int dc, int saveType, GameObject? versus, int spell, int bonus = 0, SpellCastInfo? cast = null)
    {
        dc += ForkTemplates.BreathDcShift(w, versus, spell);   // request 696: a breath DC by another ability
        if (target is not Creature c) return RollSave(w, target, save, dc, saveType, versus, extra: bonus);
        if (ForkCreatureKind.Immune(w, c, spell))   // request 597 item 5: held breath
        {
            Feedback(w, target, versus, $"{Name(w, target)} : 闭息 : *immune*");
            return SaveImmune;
        }
        var resonance = Resonance(w, c, spell, versus);
        if (resonance is { Immune: true })
        {
            Feedback(w, target, versus, $"{Name(w, target)} : 刻文共鸣 : *immune*");
            return SaveImmune;
        }
        if (CasterOf(w, versus) is { } caster) dc += ForkMetaMagic.SaveDcBonus(w, caster, spell) + Combat.SavantRules.SaveDcBonus(w, caster, spell)   // Cooperative and Sanctum Spell
            + ForkOnceEffect.TakeAimed(w, caster, ForkOnceEffect.Difficulty, c, spell)   // request 706-2
            + ForkBonuses.ToSpellDcAgainst(w, caster, c, spell);   // request 777: SpellDC against a kind of creature
        int extra = SpellSaveBonus(w, c, spell, versus, save, saveType, cast) + SpellcraftSaveBonus(w, c) + (resonance?.Penalty ?? 0)
            + LucidBuffer(w, c, saveType != NwRules.SaveTypeMind && AffectsMind(w, spell)) + bonus
            + ForkLanguageEffects.TakeSaveBonus(w, c, versus, spell)   // request 348 L1
            + (save == NwRules.SaveReflex ? Combat.ForkShooting.CoverSave(w, c, versus, cast) : 0);   // cover, PHB p.151
        if (Combat.KensaiRules.Withstand(w, c, save, dc, saveType, versus, spell, extra) is { } withstood) return withstood;
        int result = RollSave(w, target, save, dc, saveType, versus, extra: extra);
        w.System<ForkRollLog>().Against(target, spell);   // 689
        // Absorb Spell: a Spellthief that saved against a spell aimed at it may take the spell instead of its effect.
        if (result == SaveSucceeded && ForkSpellthief.Absorb(w, c, CasterOf(w, versus), spell, cast)) return SaveImmune;
        if (result == SaveSucceeded) Combat.ForkPsiClassRules.Withstood(w, c, save, dc, versus, spell);
        else if (result == SaveFailed) ForkSlipperyMind.Failed(w, c, save, dc, saveType, versus, spell);   // request 675
        return result;
    }

    /// <summary>The name of a SAVING_THROW_TYPE_* number ("Fear"), or empty.</summary>
    internal static string SaveTypeLabel(int saveType) => saveType > 0 && saveType < SaveTypeNames.Length ? SaveTypeNames[saveType] : "";

    static readonly string[] SaveNames = { "", "Fortitude", "Reflex", "Will" };
    static readonly string[] SaveTypeNames =
    {
        "", "Mind Affecting", "Poison", "Disease", "Fear", "Sonic", "Acid", "Fire", "Electricity", "Positive", "Negative",
        "Death", "Cold", "Divine", "Traps", "Spells", "Good", "Evil", "Law", "Chaos", "Paralysis",
    };

    /// <summary>
    /// Rolls a saving throw (FortitudeSave/ReflexSave/WillSave): 2 if immune to the save type,
    /// else d20 + save vs DC with natural 1 failing and natural 20 succeeding. Players involved
    /// get the roll in their combat log. <paramref name="reason"/> is added to the log line's label and <paramref name="rolled"/>
    /// gets the last die and the bonus (not called for an immune target).
    /// </summary>
    public static int RollSave(World w, GameObject target, int save, int dc, int saveType = NwRules.SaveTypeAll, GameObject? versus = null, Func<int, int>? random = null, int extra = 0,
        string? reason = null, Action<int, int>? rolled = null)
    {
        if (save < 1 || save > 3) return SaveFailed;
        string label = SaveNames[save] + " Save" + (saveType > 0 && saveType < SaveTypeNames.Length ? " vs. " + SaveTypeNames[saveType] : "") + (string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")");
        // 没有生命值/静态装饰物不做豁免播报（它们本来就不该被打扰）
        bool silent = Rules.HitPoints.Indestructible(target);
        if (target is Creature c && ImmunityForSaveType(saveType) is int imm && imm != 0 && IsImmune(w, c, imm, versus))
        {
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *immune*");
            if (saveType == NwRules.SaveTypeFear) ForkRelicEffects.FearSave(w, c, made: true);   // request 651
            return SaveImmune;
        }
        if (save == NwRules.SaveFort && target is Creature dead && ForkUndeadTraits.Has(dead, ForkUndeadTraits.Fortitude))   // 接口 222
        {
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *immune*");
            return SaveImmune;
        }
        if (target is Creature brave && IgnoresDragonFear(w, brave, saveType, versus))
        {
            Feedback(w, target, versus, $"{Name(w, target)} : {label} : *immune*");
            return SaveImmune;
        }
        dc = Math.Clamp(dc, 1, 255);
        int bonus = SavingThrow(w, target, save, saveType, versus) + extra + Combat.ForkClassRules.ConsecratedPenalty(w, target)
            + Combat.HunterOfTheDeadRules.SaveBonus(w, target, versus) + LucidBuffer(w, target, saveType == NwRules.SaveTypeMind) + (saveType == NwRules.SaveTypeMind && target is Creature mastered ? ForkFamiliar.MasterSaveBonus(w, mastered, -1, mindSave: true) : 0) + Combat.AntiPaladinRules.FearSavePenalty(w, target, saveType);
        if (target is Creature warned) bonus += ForkLanguageExtras.TakeSave(w, warned, versus);   // request 349 X1
        if (target is Creature lucky) bonus += ForkOnceBonus.TakeNext(w, lucky, "SAVE", versus);   // request 470 item 6: OW_NEXT_ROLL_BONUS_SAVE, added to the next save and spent
        bonus += ForkOnceEffect.TakeNextSave(w, target, save, saveType);   // request 624: the next save's bonus or penalty, spent win or lose
        bonus += ForkOnceEffect.TakeAlways(w, target, ForkOnceBonus.Save);   // request 642: a bonus used at once
        if (target is Creature saver) bonus += ForkLuck.TakeLuck(w, saver, ForkLuck.Save) + ForkRaceWords.SaveBonus(w, saver, save) + ForkRaceFeats.TakeFavor(w, saver, ForkRaceFeats.FavorSave) + ForkMonsterClass.SaveBonus(w, saver, saveType) + FeatSaveBonus(w, saver, saveType) + FeatSaveVersus(w, saver, versus);
        if (target is Creature faithful) bonus += ForkRelicEffects.SaveVs(w, faithful, saveType);   // request 651: a relic's Props
        int roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
        bool ok = roll == 20 || (roll != 1 && roll + bonus >= dc);
        if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *{(ok ? "success" : "failure")}* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        if (!ok && target is Creature unlucky && (TakeReroll(w, unlucky) || ForkOnceEffect.TakeReroll(w, unlucky, ForkOnceBonus.Save)))   // 接口 293
        {
            roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
            ok = roll == 20 || (roll != 1 && roll + bonus >= dc);
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} 重掷 : *{(ok ? "success" : "failure")}* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        }
        if (!ok && roll != 1 && target is Creature insight && ForkOnceBonus.TakeAfter(w, insight, ForkOnceBonus.Save, dc - roll - bonus) is var after and > 0)
        {
            bonus += after;
            ok = true;
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *success* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        }
        // 接口 219: a save bonus kept for once while it lasts (Soul of War), used when it makes this save.
        if (!ok && roll != 1 && ForkOnceEffect.TakeSave(w, target, dc - roll - bonus) is var kept and > 0)
        {
            bonus += kept;
            ok = true;
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *success* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        }
        if (!ok && roll != 1 && target is Creature covered && ForkOnceEffect.TakeBonus(w, covered, ForkOnceBonus.Save, dc - roll - bonus) is var insightful and > 0)
        {
            bonus += insightful;
            ok = true;
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} : *success* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        }
        // Request 100, Fate's Proof: a failed save rolled again; the new roll stands.
        if (!ok && target is Creature fated && ForkLuck.TakeFate(w, fated, ForkLuck.FateSave, dc, versus, Math.Max(0, dc - roll - bonus)))
        {
            roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
            ok = roll == 20 || (roll != 1 && roll + bonus >= dc);
            if (!silent) Feedback(w, target, versus, $"{Name(w, target)} : {label} 命运之证 : *{(ok ? "success" : "failure")}* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})");
        }
        if (!ok && saveType == NwRules.SaveTypeFear && target is Creature shaken) ok = w.System<Skills.SkillSystem>().ResistFear(shaken, dc);
        if (saveType == NwRules.SaveTypeFear && target is Creature tested) ForkRelicEffects.FearSave(w, tested, ok);   // request 651
        w.System<ForkRollLog>().Saved(target, versus, save, roll, bonus, dc, ok);   // 689
        if (target is Creature spent) CreatureRules.UseUpNextSave(w, spent);   // request 768
        // Request 744: a structured record of the save, for the players it concerns.
        if (!silent && w.Output is { } output)
        {
            var record = new { creature = target.Id, versus = versus?.Id ?? GameObject.InvalidId, save, saveType, roll, bonus, total = roll + bonus, dc, success = ok, pnp = Combat.ForkClassRules.Pnp(w) };
            if (target is Creature { HasPlayer: true } own) output.Notify("saving-throw", target, record, own);
            if (versus is Creature { HasPlayer: true } other && other != target) output.Notify("saving-throw", target, record, other);
        }
        rolled?.Invoke(roll, bonus);   // request 491: what the check came to (a request for one wants the numbers)
        if (!ok) Combat.ForkDeedTable.SaveFailed(w, target, saveType);   // request 551
        return ok ? SaveSucceeded : SaveFailed;
    }

    /// <summary>GetIsSkillSuccessful: d20 + skill rank &gt;= DC (always fails if the creature can't use the skill).</summary>
    public static bool SkillCheck(World w, Creature c, int skill, int dc, Func<int, int>? random = null, GameObject? versus = null)
    {
        int rank = SkillRank(w, c, skill);
        if (rank == -1 && !HasSkill(w, c, skill)) return false;
        rank += ForkRaceFeats.TakeFavor(w, c, ForkRaceFeats.FavorCheck);
        rank += ForkRaceGaps.SkillVersus(w, c, skill, versus) + Combat.SavantForm.CharismaBonus(w, c, versus, skill);
        rank += ForkTemplates.SkillVs(w, c, skill, versus);   // request 704
        rank += ForkVersusCreature.SkillBonus(w, c, skill, versus) + ForkFeatTables.SkillVersus(w, c, skill, versus);   // 接口 261, request 416
        rank += Combat.KensaiRules.DoubtPenalty(w, c, versus, skill) + ForkDragonCraft.Intimidate(w, c, versus, skill);   // 278, 636
        rank += ForkLanguageEffects.TakeSkillPenalty(w, c, versus, skill);   // request 348 L2-L4
        rank += w.System<Combat.CombatSystem>().SkillAidBonus(c, skill);
        rank += versus is Item ? ForkRaceSkill.Bonus(w, c, skill, versus) : 0;
        rank += ForkLuck.TakeLuck(w, c, ForkLuck.Skill);   // request 100
        if (versus != c) rank += Combat.ForkClassRules.FoeSkillBonus(w, c, versus, skill);
        rank += ForkOnceEffect.TakeAlways(w, c, ForkOnceBonus.Skill);   // request 642
        int roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
        bool ok = roll + rank >= dc;
        if (!ok && (TakeReroll(w, c) || ForkOnceEffect.TakeReroll(w, c, ForkOnceBonus.Skill)))   // OW_REROLL, 接口 293
        {
            roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
            ok = roll + rank >= dc;
        }
        if (!ok && ForkLuckFeats.Take(w, c, "skill", skill))   // requests 702, 736
        {
            roll = (random ?? (n => Random.Shared.Next(n)))(20) + 1;
            ok = roll + rank >= dc;
        }
        if (!ok && ForkOnceEffect.TakeBonus(w, c, ForkOnceBonus.Skill, dc - roll - rank) is var insight and > 0)
        {
            rank += insight;
            ok = true;
        }
        var skills = w.Resources.TwoDA("skills");
        string name = uint.TryParse(skills.Get(skill, "Name"), out var strref) ? w.Resources.TlkString(strref) : skills.Get(skill, "Label");
        if (name.Length == 0) name = skills.Get(skill, "Label");
        Feedback(w, c, null, $"{Name(w, c)} : {name} : *{(ok ? "success" : "failure")}* : ({roll} + {rank} = {roll + rank} vs. DC: {dc})");
        return ok;
    }

    static string Name(World w, GameObject o) => o.Name.Resolve(w.Resources.Talk);

    static void Feedback(World w, GameObject target, GameObject? versus, string text)
    {
        if (w.Output == null) return;
        if (target is Creature { HasPlayer: true } pc) w.Output.SendFeedback(pc, text, FeedbackKind.SavingThrow);
        if (versus is Creature { HasPlayer: true } other && other != target) w.Output.SendFeedback(other, text, FeedbackKind.SavingThrow);
    }
}
