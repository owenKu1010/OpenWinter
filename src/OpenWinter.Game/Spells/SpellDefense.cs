using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Spell resistance, spell immunity and spell absorption (globes, mantles), and evasion-adjusted
/// reflex damage. ResistSpell checks immunity first (2), then unlimited absorption (2, globes),
/// then limited absorption (3, mantles, which lose the absorbed levels), then spell resistance (1).
/// </summary>
public static class SpellDefense
{
    public const int NotResisted = 0, ResistedBySR = 1, ResistedByImmunity = 2, ResistedByAbsorption = 3;

    // EFFECT_TYPE_*, ITEM_PROPERTY_*, FEAT_*
    const int EffectSpellLevelAbsorption = 68, EffectSpellImmunity = 73;
    const int IpImmunitySpecificSpell = 53, IpImmunitySpellSchool = 54, IpImmunitySpellsByLevel = 78;
    const int FeatEvasion = 206, FeatImprovedEvasion = 212, FeatSpellPenetration = 36, FeatGreaterSpellPenetration = 401,
        FeatEpicSpellPenetration = 618;

    /// <summary>
    /// The spell a resistance check is about: the area of effect's spell when the check runs in that AoE's
    /// script (or the caster is an AoE), else the caster's current or last spell.
    /// </summary>
    public static SpellCastInfo? InfoFor(GameObject? self, GameObject caster)
    {
        if (self is AreaOfEffect aoe && aoe.Creator == caster.Id) return aoe.LastSpell ?? FromAoe(aoe);
        if (caster is AreaOfEffect a) return a.LastSpell ?? FromAoe(a);
        return caster.LastSpell;
    }

    static SpellCastInfo FromAoe(AreaOfEffect aoe) => new() { SpellId = aoe.SpellId, CasterLevel = aoe.CasterLevel };

    /// <summary>The level a spell counts as for absorption and immunity by level.</summary>
    public static int LevelOf(World w, SpellCastInfo? info, int spell)
    {
        if (Rules.ForkEpicSpells.IsEpic(w, spell)) return Rules.ForkEpicSpells.BookLevel;
        if (info != null && info.SpellId == spell && info.SpellLevel >= 0) return info.SpellLevel;
        if (info != null && info.SpellId == spell && info.ClassType != NwRules.ClassInvalid)
        {
            int l = CreatureRules.SpellLevelForClass(w, info.ClassType, spell);
            if (l >= 0) return l;
        }
        return spell >= 0 ? SpellTable.Innate(w, spell) : 0;
    }

    /// <summary>ResistSpell: 0 not resisted, 1 spell resistance, 2 immunity or globe, 3 mantle.</summary>
    public static int Resist(World w, GameObject caster, GameObject target, SpellCastInfo? info)
    {
        int result = ResistInner(w, caster, target, info);
        if (result != NotResisted) ForkSpellHit.Resisted(info, target);   // request 404
        return result;
    }

    static int ResistInner(World w, GameObject caster, GameObject target, SpellCastInfo? info)
    {
        // Outside a spell (the caster never cast one) nothing resists, like the original.
        if (info == null) return NotResisted;
        int spell = info.SpellId;
        int school = spell >= 0 ? SpellTable.School(w, spell) : SpellTable.SchoolGeneral;
        int level = LevelOf(w, info, spell);
        if (spell >= 0 && Immune(w, target, caster, spell, school, level, feedback: true)) return ResistedByImmunity;
        if (spell >= 0 && Absorb(w, target, caster, spell, school, level, limited: false, removeLevels: false, feedback: true)) return ResistedByImmunity;
        if (spell >= 0 && Absorb(w, target, caster, spell, school, level, limited: true, removeLevels: true, feedback: true)) return ResistedByAbsorption;
        // Inside a place where magic doesn't work no spell touches the creature (PHB Antimagic Field; Rules.NullField).
        if (spell >= 0 && target is Creature nulled && Rules.NullField.Magic(w, nulled)) return ResistedByImmunity;
        // Request 440: spell immunity of a creature by the book (golems): no spell that allows spell resistance gets through, but those on its exception list.
        if (spell >= 0 && MagicImmune(w, target, caster, spell, info.CasterLevel)) return ResistedByImmunity;
        if (spell >= 0 && Rules.ForkPsiImmune.Immune(w, target, spell)) return ResistedByImmunity;   // request 665: immunity to psionics
        int savant = Combat.SavantRules.Penetration(w, caster is AreaOfEffect cloud ? w.Get(cloud.Creator) : caster, spell);   // Energy Penetration
        if (ResistanceRoll(w, target, caster, info.CasterLevel + savant, -1, feedback: true, spellLevel: level, spell: spell)) return ResistedBySR;
        if (ForkLanguageEffects.Shrugs(w, caster, target, spell)) return ResistedByImmunity;   // request 348 L1: no save of its own
        return NotResisted;
    }

    /// <summary>OW_SPELL_IMMUNE (request 440, tabletop rules): the creature is immune to every spell that allows spell resistance, but those whose numbers OW_SPELL_IMMUNE_EXC (string, "," between) lists.</summary>
    public static bool MagicImmune(World w, GameObject target, GameObject? caster, int spell, int casterLevel = 0)
    {
        if (target is not Creature c || c.Locals.Ints.GetValueOrDefault(SpellImmuneLocal) == 0 || !Rules.ForkRaceGaps.Tabletop(w)) return false;
        if (Rules.ForkTemplates.DefencesOpen(w, c)) return false;   // request 780
        if (Rules.ForkTemplates.ImmuneAct(w, c, spell)) return true;
        if (Rules.ForkGrisgol.SpellEffect(w, c, caster, spell, casterLevel)) return true;   // request 438: a spell that does something else to it (Erase hurts the book golem, Secret Page hides it)
        if (c.Locals.Strings.GetValueOrDefault(SpellImmuneExceptLocal) is { Length: > 0 } list
            && list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(t => int.TryParse(t, out int n) && n == spell)) return false;
        if (Rules.ForkSpellDescriptors.Excepts(w, c, caster, spell)) return false;   // OW_SPELL_IMMUNE_DESC: spells of those descriptors work as on anything
        string spellName = w.Resources.TlkString((uint)SpellTable.Table(w).GetInt(spell, "Name", 0));
        Feedback(w, target, caster, Tlk(w, ImmuneTo, Name(w, target), spellName));
        Feedback(w, target, caster, Tlk(w, AttemptsToResist, Name(w, target), w.Resources.TlkString(MagicImmunity)));
        return true;
    }

    public const string SpellImmuneLocal = "OW_SPELL_IMMUNE", SpellImmuneExceptLocal = "OW_SPELL_IMMUNE_EXC";

    /// <summary>EffectSpellImmunity (this spell or all spells) and item immunity to the spell, its school, or its level.</summary>
    public static bool Immune(World w, GameObject target, GameObject? caster, int spell, int school, int level, bool feedback)
    {
        bool immune = target.Effects.Any(e => e.Type == EffectSpellImmunity && (e.Ints[0] == spell || e.Ints[0] == -1))
            || CreatureRules.WrongTypeForSpell(w, target, spell)       // Charm Person on what isn't a humanoid
            || target is Creature templated && Rules.ForkTemplates.ImmuneToSpell(w, templated, spell)   // request 649
            || ForkNondetection.StopsSpell(w, target, caster, school, caster?.LastSpell?.CasterLevel ?? 0);
        if (!immune && target is Creature c)
        {
            foreach (var (_, _, p) in CreatureRules.EquippedProperties(c))
            {
                if (p.Type == IpImmunitySpecificSpell
                    && w.Resources.TwoDA("iprp_spellcost").GetInt(p.CostTableValue, "SpellIndex", -2) == spell) immune = true;
                else if (p.Type == IpImmunitySpellSchool
                    && SpellTable.SchoolOfLetter(w.Resources.TwoDA("iprp_spellshl").Get(p.SubType, "Letter")) == school && school != SpellTable.SchoolGeneral) immune = true;
                else if (p.Type == IpImmunitySpellsByLevel && p.CostTableValue > 0 && level <= p.CostTableValue) immune = true;
                if (immune) break;
            }
        }
        if (immune && feedback)
        {
            // Measured (visual scene conditionai): "Goblin : Immune to Magic Missile", then "Goblin attempts to resist
            // spell : magic immunity" (dialog.tlk 52971, 8342 with 8344).
            string spellName = w.Resources.TlkString((uint)SpellTable.Table(w).GetInt(spell, "Name", 0));
            Feedback(w, target, caster, Tlk(w, ImmuneTo, Name(w, target), spellName));
            Feedback(w, target, caster, Tlk(w, AttemptsToResist, Name(w, target), w.Resources.TlkString(MagicImmunity)));
        }
        return immune;
    }

    /// <summary>
    /// Spell level absorption: unlimited (globes, total 0) or limited (mantles). A limited effect loses the
    /// absorbed levels when <paramref name="removeLevels"/>, and goes when none remain.
    /// </summary>
    public static bool Absorb(World w, GameObject target, GameObject? caster, int spell, int school, int level, bool limited, bool removeLevels, bool feedback)
    {
        foreach (var e in target.Effects.Where(e => e.Type == EffectSpellLevelAbsorption).ToList())
        {
            int max = e.Ints[0] < 0 ? 9 : e.Ints[0];
            bool isLimited = e.Ints[1] > 0;
            if (isLimited != limited || level > max) continue;
            if (e.Ints[2] != SpellTable.SchoolGeneral && e.Ints[2] != school) continue;
            if (limited && removeLevels)
            {
                e.Ints[1] -= level;
                if (e.Ints[1] <= 0) w.System<EffectSystem>().Remove(target, e);
            }
            // A globe (unlimited) reads like immunity (measured: "Goblin attempts to resist spell : magic immunity");
            // a mantle's line, "spell absorbed" (8345), is not measured.
            if (feedback) Feedback(w, target, caster, Tlk(w, AttemptsToResist, Name(w, target), w.Resources.TlkString(limited ? SpellAbsorbed : MagicImmunity)));
            return true;
        }
        return false;
    }

    /// <summary>Spell penetration bonus to beat spell resistance (best of the three feats).</summary>
    public static int Penetration(World w, Creature c)
    {
        if (CreatureRules.HasFeat(w, c, FeatEpicSpellPenetration, ignoreUses: true)) return Ruleset.Int(w, "FEAT_EPIC_SPELL_PENETRATION_LEVEL_BONUS", 6);
        if (CreatureRules.HasFeat(w, c, FeatGreaterSpellPenetration, ignoreUses: true)) return Ruleset.Int(w, "FEAT_GREATER_SPELL_PENETRATION_LEVEL_BONUS", 4);
        if (CreatureRules.HasFeat(w, c, FeatSpellPenetration, ignoreUses: true)) return Ruleset.Int(w, "FEAT_SPELL_PENETRATION_LEVEL_BONUS", 2);
        return 0;
    }

    /// <summary>Raised on a creature whose own spell resistance stopped a spell (request 696): SPELL (-1 unknown), SPELL_LEVEL (-1 unknown), CASTER.</summary>
    public const string SpellResistedEvent = "OW_ON_SR_RESIST";

    /// <summary>
    /// SpellResistanceCheck: d20 + caster level + penetration against the target's spell resistance.
    /// True when the target resists. No spell resistance means no roll.
    /// </summary>
    public static bool ResistanceRoll(World w, GameObject target, GameObject caster, int casterLevel, int spellResistance, bool feedback, Func<int, int>? random = null, int spellLevel = -1, int spell = -1)
    {
        if (spell >= 0 && Rules.ForkPsiImmune.Immune(w, target, spell)) return true;   // request 665
        int sr = spellResistance >= 0 ? spellResistance : target is Creature tc
            ? Rules.ForkPowerResistance.Answers(w, spell) ? Rules.ForkPowerResistance.Value(w, tc) : CreatureRules.SpellResistance(w, tc, Rules.ForkDescriptorResistance.Descriptors(w, caster is AreaOfEffect cloud ? w.Get(cloud.Creator) : caster, spell)) : 0;
        if (spellResistance < 0 && target is Creature warded) sr = Math.Max(sr, Rules.ForkTemplates.SpellResistanceAgainst(w, warded, spell));   // request 696: SRVsSpells
        if (sr <= 0) return false;
        var by = caster is AreaOfEffect aoe ? w.Get(aoe.Creator) : caster;
        int bonus = casterLevel + (by is Creature cc
            ? Penetration(w, cc) + ForkRaceWords.Penetration(w, cc) + Combat.ForkClassRules.FoeSpellPenBonus(w, cc, target)
              + Rules.ForkPsionics.PenetrationBonus(w, cc) + Rules.ForkBonuses.ToPenetration(w, cc, target) : 0);   // request 396: OW_Grant "Penetration"
        if (by is Creature next) bonus += Rules.ForkOnceBonus.TakeNext(w, next, "SPELLRESISTANCE", target);   // request 345
        int roll = Rules.ForkBonuses.CasterLevelTake10(w, by) ? 10 : (random ?? (n => Random.Shared.Next(n)))(20) + 1;   // request 628: Arcane Mastery takes 10
        bool resisted = roll + bonus < sr;
        // Request 736-4: luck on a failed caster or manifester level check.
        if (resisted && by is Creature lucky && Rules.ForkLuckFeats.Take(w, lucky, Rules.ForkPowerResistance.Answers(w, spell) ? "manifester" : "caster"))
            resisted = (random ?? (n => Random.Shared.Next(n)))(20) + 1 + bonus < sr;
        // Measured: "Goblin attempts to resist spell : spell resisted" (8342 with 8343), no roll shown. dialog.tlk has
        // no line for spell resistance that fails, so none is printed (not measured).
        if (feedback && resisted)
            Feedback(w, target, by, Tlk(w, AttemptsToResist, Name(w, target), w.Resources.TlkString(SpellResisted)));
        // A resistance that drinks what it stops (Rules.ForkAbsorbSR): the creature's own, not one a script named.
        if (resisted && spellResistance < 0 && target is Creature drinker) {
            Rules.ForkAbsorbSR.Resisted(w, drinker, sr, spellLevel, by);
            Nwnx.NwnxEvent.Begin(w, SpellResistedEvent, drinker)?.Add("SPELL", spell).Add("SPELL_LEVEL", spellLevel).Add("CASTER", by).After();   // request 696
        }
        return resisted;
    }

    /// <summary>
    /// GetReflexAdjustedDamage: a reflex save halves the damage; Evasion makes a successful save take none,
    /// Improved Evasion (or improved cover) also halves it on a failed save. Immunity to the save type takes no damage.
    /// </summary>
    public static int ReflexAdjustedDamage(World w, int damage, GameObject target, int dc, int saveType, GameObject? versus, int spell = -1, SpellCastInfo? cast = null)
    {
        int result = CreatureRules.RollSpellSave(w, target, NwRules.SaveReflex, dc, saveType, versus, spell, cast: cast);
        if (result == CreatureRules.SaveImmune) return 0;
        bool saved = result == CreatureRules.SaveSucceeded;
        if (target is Creature c)
        {
            // Request 378: a variant that lets it step out of the area it saved against (the script moves it).
            if (saved && Progression.ForkVariantEffects.LeavesOnSave(w, c))
                Nwnx.NwnxEvent.Begin(w, Progression.ForkVariantEffects.LeaveEvent, c)?.Add("SPELL", cast?.SpellId ?? spell).Add("CASTER", versus).After();
            int raging = Rules.ForkRage.EvasionWhileRaging(w, c);   // request 416 (1): fork_rage Evasion
            if (raging >= 2 || CreatureRules.HasFeat(w, c, FeatImprovedEvasion, ignoreUses: true)
                || Combat.ForkShooting.CoverSave(w, c, versus, cast) >= 4) return saved ? 0 : damage / 2;   // improved cover (PHB p.151)
            if (raging == 1 || CreatureRules.HasFeat(w, c, FeatEvasion, ignoreUses: true)) return saved ? 0 : damage;
        }
        return saved ? damage / 2 : damage;
    }

    static string Name(World w, GameObject o) => o.Name.Resolve(w.Resources.Talk);

    // dialog.tlk: "<CUSTOM0> attempts to resist spell : <CUSTOM1>", its endings, and "<CUSTOM0> : Immune to <CUSTOM1>".
    const uint AttemptsToResist = 8342, SpellResisted = 8343, MagicImmunity = 8344, SpellAbsorbed = 8345, ImmuneTo = 52971;

    static string Tlk(World w, uint strref, string custom0, string custom1) =>
        w.Resources.TlkString(strref).Replace("<CUSTOM0>", custom0).Replace("<CUSTOM1>", custom1);

    /// <summary>Combat-log line for the players involved.</summary>
    public static void Feedback(World w, GameObject target, GameObject? other, string text)
    {
        if (w.Output == null) return;
        if (target is Creature { HasPlayer: true } pc) w.Output.SendFeedback(pc, text, FeedbackKind.SpellResistance);
        if (other is Creature { HasPlayer: true } opc && opc != target) w.Output.SendFeedback(opc, text, FeedbackKind.SpellResistance);
    }
}
