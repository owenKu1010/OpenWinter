using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Enforce Legal Characters: replays an uploaded character's level history (LvlStatList) through
/// the creation and level-up rules and checks that the result is the character in the file.
/// Prerequisite variables (VAR rows) are not checked, since their values at the time are unknown.
/// </summary>
public static class LegalCharacterCheck
{
    public static List<RuleError> Check(World w, GffStruct bic)
    {
        try { return Replay(w, bic); }
        finally { w.SystemReplay = null; }
    }

    static List<RuleError> Replay(World w, GffStruct bic)
    {
        var errors = new List<RuleError>();
        // Load without the inventory so nothing is registered in the world.
        var template = bic.DeepClone();
        template.Remove("Equip_ItemList");
        template.Remove("ItemList");
        var c = w.Creatures.FromTemplate(template);
        CreatureRules.EnsureInit(w, c);
        w.SystemReplay = Rules.ForkSystems.Records(c);        // its levels are judged by the versions they were taken under
        var history = template.GetList("LvlStatList");
        var races = w.Resources.TwoDA("racialtypes");
        if (c.Race >= races.RowCount || races.GetInt(c.Race, "PlayerRace") != 1) errors.Add(new("race", "The race is not playable."));
        if (c.TotalLevel == 0) { errors.Add(new("class", "The character has no class levels.")); return errors; }
        if (history.Count != c.TotalLevel) { errors.Add(new("history", $"The level history has {history.Count} entries for {c.TotalLevel} levels.")); return errors; }

        // Starting scores: stored scores minus the increases, class stat gains and Great ability feats of later levels.
        GreatAbilities.Migrate(w, c);
        var start = GreatAbilities.StartingScores(w, c, history);
        foreach (int f in history.SelectMany(e => e.GetList("FeatList")).Select(f => (int)f.GetInt("Feat")).Distinct())
            if (GreatAbilities.Ability(f) is >= 0 and var great) start[great]--;
        int born = Rules.ForkReincarnate.Born(c);   // request 711: its levels were first taken in another body
        var first = new NewCharacter { Race = born, Abilities = start, Level = new LevelChoice { Class = (int)history[0].GetInt("LvlStatClass") } };
        errors.AddRange(CharacterFactory.AbilityErrors(w, first));

        var s = new Creature { Race = (ushort)born, LawfulChaotic = c.LawfulChaotic, GoodEvil = c.GoodEvil, RulesInitialised = true, Template = new GffStruct() };
        Array.Copy(start, s.Abilities, 6);
        s.Skills = new int[Math.Max(c.Skills.Length, w.Resources.TwoDA("skills").RowCount)];
        int carried = 0;
        var outside = ForkClassExtend.GivenOutsideLevels(c);   // caught up at login, owed picks
        // What templates raise counts in the replay too. The history doesn't say at which level a template came, so only what
        // raises is taken: a penalty would refuse levels taken before it.
        var raised = Enumerable.Range(0, 6).Select(a => Math.Max(0, Rules.ForkTemplates.AbilityBonus(w, c, a))).ToArray();
        for (int i = 0; i < history.Count; i++)
        {
            var e = history[i];
            int cls = (int)e.GetInt("LvlStatClass");
            var final = c.Classes.FirstOrDefault(x => x.Class == cls);
            var ch = new LevelChoice
            {
                Class = cls,
                Ability = e.Has("LvlStatAbility") ? (int)e.GetInt("LvlStatAbility") : -1,
                Domain1 = final?.Domain1 ?? -1, Domain2 = final?.Domain2 ?? -1, School = final?.School ?? -1,
                Barred = new(final?.Barred ?? []), NoBarred = final == null || final.Barred.Count == 0, AnyDomains = true,
            };
            var ranks = e.GetList("SkillList");
            for (int sk = 0; sk < ranks.Count; sk++) if (ranks[sk].GetInt("Rank") is > 0 and var r) ch.Skills[sk] = (int)r;
            // A level taken before fork_classextend replays without it; owed bonus feats it used are offered again.
            for (int a = 0; a < 6; a++)
            {
                if (raised[a] > 0) s.Locals.Ints[Rules.ForkTemplates.ReplayAbilityPrefix + a] = raised[a];
                if (Rules.ForkTemplates.AbilityFloor(c, a) is > 0 and var floor) s.Locals.Ints[Rules.ForkTemplates.AbilityMinPrefix + a] = floor;
            }
            s.Locals.Ints[ForkClassExtend.OffLocal] = e.GetInt(ForkClassExtend.MarkField) != 0 ? 0 : 1;
            foreach (var k in s.Locals.Ints.Keys.Where(k => k.StartsWith(ForkClassExtend.OwedLocal, StringComparison.Ordinal)).ToList()) s.Locals.Ints.Remove(k);
            if (e.GetInt(ForkClassExtend.OwedField) is > 0 and var owed) s.Locals.Ints[ForkClassExtend.OwedLocal + cls + "_" + ForkClassExtend.BonusFeat] = (int)owed;
            s.Locals.Ints[ForkPickGroups.OffLocal] = e.GetInt(ForkPickGroups.MarkField) != 0 ? 0 : 1;
            s.Locals.Ints[ForkVariants.OffLocal] = e.GetInt(ForkVariants.MarkField) != 0 ? 0 : 1;   // a level taken without variants replays without
            var probe = ProgressionRules.Plan(w, s, ch, player: true, carried, checkVariables: false);
            var gainedFeats = e.GetList("FeatList").Select(f => (int)f.GetInt("Feat")).ToList();
            // A level lists the class's feats again when the character had them already; those weren't chosen.
            ch.Feats = gainedFeats.Where(f => !probe.AllGrantedFeats.Contains(f)).ToList();
            ch.Feats.AddRange(e.GetList(ForkPickGroups.RepeatField).Select(f => (int)f.GetInt("Feat")));
            foreach (var g in probe.GrantedFeats.Where(f => !gainedFeats.Contains(f) && !outside.Contains(f) && !e.Has(CreatureRules.TemplateLevelField)))
                errors.Add(new("history", $"Level {i + 1}: the granted feat {ProgressionRules.FeatName(w, g)} is missing.", i + 1, g));
            var granted = probe.Spells.SelectMany(p => p.Granted.SelectMany(k => k.Value.Select(sp => (k.Key, sp)))).ToHashSet();
            for (int lvl = 0; lvl < 10; lvl++)
            {
                var learnt = e.GetList($"KnownList{lvl}").Select(k => (int)k.GetInt("Spell")).Where(sp => !granted.Contains((lvl, sp))).ToList();
                if (learnt.Count > 0) ch.Spells[lvl] = learnt;
            }
            ch.CastAdvance = e.Has(CreatureRules.CastAdvanceField) ? (int)e.GetInt(CreatureRules.CastAdvanceField)
                : e.Has(CreatureRules.CastAdvanceDivineField) ? -1 : LevelChoice.CastAdvanceOldWay;
            ch.CastAdvanceDivine = e.Has(CreatureRules.CastAdvanceDivineField) ? (int)e.GetInt(CreatureRules.CastAdvanceDivineField) : -1;
            ch.ClassAdvance = e.Has(Rules.ForkClassAdvance.Field) ? (int)e.GetInt(Rules.ForkClassAdvance.Field) : LevelChoice.CastAdvanceOldWay;
            if (e.Has("OwSpSwapForget")) { ch.SpellSwapForget = (int)e.GetInt("OwSpSwapForget"); ch.SpellSwapLearn = (int)e.GetInt("OwSpSwapLearn", -1); }
            if (e.Has("OwMantleSwapPrimary")) { ch.MantleSwapPrimary = (int)e.GetInt("OwMantleSwapPrimary"); ch.MantleSwapSecondary = (int)e.GetInt("OwMantleSwapSecondary", -1); }
            var plan = ProgressionRules.Plan(w, s, ch, player: true, carried, checkVariables: false);
            // Alignment may have shifted in play since the level was taken.
            // A level a template gave (CreatureRules.TemplateLevelField) wasn't chosen: it isn't held to the class's own entry rules.
            bool gave = e.Has(CreatureRules.TemplateLevelField);
            foreach (var err in plan.Errors.Where(x => x.Code != "alignment" && !gave)) errors.Add(err with { Message = $"Level {i + 1} ({ProgressionRules.ClassName(w, cls)}): {err.Message}", Level = i + 1 });
            if (e.GetInt("LvlStatHitDie") > Math.Max(plan.HitDie, Rules.ForkTemplates.HitDieOver(w, c, (int)e.GetInt("LvlStatClass")))) errors.Add(new("hitpoints", $"Level {i + 1}: {e.GetInt("LvlStatHitDie")} hit points from a d{plan.HitDie}.", i + 1));
            carried = Math.Max(0, plan.SkillPointsLeft);
            s = plan.After;
            s.RulesInitialised = true;
            s.Template = new GffStruct();
        }

        for (int a = 0; a < 6; a++)
            if (s.Abilities[a] != c.Abilities[a]) errors.Add(new("abilities", $"Ability {a} is {c.Abilities[a]}; the level history gives {s.Abilities[a]}."));
        foreach (var cc in c.Classes)
            if (CreatureRules.ClassLevel(s, cc.Class) != cc.Level) errors.Add(new("class", $"{ProgressionRules.ClassName(w, cc.Class)} level {cc.Level} doesn't match the level history."));
        for (int sk = 0; sk < c.Skills.Length; sk++)
            if (c.Skills[sk] != (sk < s.Skills.Length ? s.Skills[sk] : 0) + Rules.ForkFeatTables.InstantMastery(c, sk))
                errors.Add(new("skills", $"{ProgressionRules.SkillName(w, sk)} has {c.Skills[sk]} ranks; the level history gives {(sk < s.Skills.Length ? s.Skills[sk] : 0)}.", Skill: sk));
        var newBody = Rules.ForkReincarnate.Reincarnated(c) ? ProgressionRules.RaceFeats(w, c.Race) : [];
        foreach (var f in c.Feats.Distinct())
            if (!s.Feats.Contains(f) && !newBody.Contains(f) && !outside.Contains(f) && !Rules.ManeuverFeats.Known(w, s, f)) errors.Add(new("feats", $"The feat {ProgressionRules.FeatName(w, f)} wasn't gained by levelling.", Feat: f));
        foreach (var cc in c.Classes)
        {
            var replayed = s.Classes.FirstOrDefault(x => x.Class == cc.Class);
            // Wizards also learn spells from scrolls; their spellbooks may hold more than levelling gave.
            bool spellbook = ProgressionRules.HasSpellbook(w, cc.Class);
            for (int lvl = 0; lvl < 10; lvl++)
                foreach (var sp in cc.KnownSpells[lvl])
                    if (replayed?.KnownSpells[lvl].Contains(sp) != true
                        && !(spellbook && CreatureRules.SpellLevelFor(w, c, cc.Class, sp) == lvl)
                        // 武术职业的招式也是「已知法术」（存 spell id），没有 spells.2da 职业列，按招式目录认。
                        && !(Rules.PrcManeuvers.Exists(w, cc.Class) && Rules.ManeuverLearning.Entry(w, cc.Class, sp) is { } me && me.Level == lvl))
                        errors.Add(new("spells", $"{ProgressionRules.SpellName(w, sp)} wasn't learnt by levelling.", Spell: sp));
        }
        long hp = template.GetInt("HitPoints"), maxDice = history.Sum(e => Math.Max(ProgressionRules.HitDie(w, (int)e.GetInt("LvlStatClass")), Rules.ForkTemplates.HitDieOver(w, c, (int)e.GetInt("LvlStatClass"))));
        if (hp > maxDice) errors.Add(new("hitpoints", $"{hp} base hit points; the class hit dice allow {maxDice}."));
        return errors;
    }
}
