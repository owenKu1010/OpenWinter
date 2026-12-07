using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>Server settings for character creation and levelling (set by the host from ServerOptions).</summary>
public sealed class ProgressionSystem : IWorldSystem
{
    public ProgressionSystem(World world) { }

    /// <summary>Every level gets the full hit die (otherwise levels above ruleset MIN_LEVEL_FOR_MAX_HP roll).</summary>
    public bool AlwaysMaxHitPoints;
    /// <summary>Uploaded local-vault characters are checked against the rules (ELC).</summary>
    public bool EnforceLegalCharacters;
    /// <summary>Players may create new characters.</summary>
    public bool AllowCharacterCreation = true;
    public Random Random = Random.Shared;

    public void Step(float dt) { }
}

/// <summary>Applies a validated level to a creature, recording it in the level history (LvlStatList) like the original.</summary>
public static class LevelApplier
{
    /// <summary>
    /// Hit points for a level: the full hit die up to ruleset MIN_LEVEL_FOR_MAX_HP (or always, by
    /// server setting); above it a roll from half the die to the die (observed in original
    /// level histories: a d6 class rolled 3-6 from level 4 on).
    /// </summary>
    public static int HitPointsForLevel(World w, int newCharacterLevel, int die, bool alwaysMax, Random rng)
    {
        if (die <= 0) return 0;
        if (alwaysMax || newCharacterLevel <= Ruleset.Int(w, "MIN_LEVEL_FOR_MAX_HP", 3)) return die;
        int low = Math.Max(1, die / 2);
        return low + rng.Next(die - low + 1);
    }

    /// <summary>What <see cref="HitPointsForLevel"/> gives on average (rounded down): the full die up to MIN_LEVEL_FOR_MAX_HP, else the middle of half the die to the die. For a plan, which does not roll.</summary>
    public static int ExpectedHitPoints(World w, int newCharacterLevel, int die)
    {
        if (die <= 0) return 0;
        if (newCharacterLevel <= Ruleset.Int(w, "MIN_LEVEL_FOR_MAX_HP", 3)) return die;
        return (Math.Max(1, die / 2) + die) / 2;
    }

    /// <summary>
    /// Takes the level: class, ability, stat gains, skills, feats, spells, class options, hit points and
    /// the LvlStatList entry. The plan must come from <see cref="ProgressionRules.Plan"/> for the same
    /// creature and choice (call it right before). Returns the hit points gained.
    /// </summary>
    public static int Apply(World w, Creature c, LevelChoice ch, LevelPlan plan, int? hitDie = null)
    {
        CreatureRules.EnsureInit(w, c);
        if (plan.LaOnly) { Rules.ForkDragons.TakeStarStep(w, c); return 0; }   // request 671
        // A blueprint creature's history starts with its first level (CreatureRules.LevelHistory).
        CreatureRules.LevelHistory(w, c);
        var opts = w.System<ProgressionSystem>();
        int cls = ch.Class;
        Rules.ForkSystems.Remember(w, c, cls);
        if (ch.SubLevel.Length > 0 || ch.Variants.Count > 0)
            ForkVariants.TakeChosen(w, c, cls, ch);      // chosen as the level is taken: Choose reads the class level before it
        var cc = c.Classes.FirstOrDefault(x => x.Class == cls);
        if (cc == null) c.Classes.Add(cc = new CreatureClass { Class = cls });
        cc.Level++;
        Rules.ForkExtraCasterLevels.MoveToSorcerer(w, c);
        Rules.ForkRaceCast.Sync(w, c);
        if (cc.Level == 1 && plan.PickDomains) { cc.Domain1 = ch.Domain1; cc.Domain2 = plan.DomainCount == 1 ? -1 : ch.Domain2; }
        if (cc.Level == 1 && plan.PickSchool)
        {
            cc.School = ch.School;
            cc.Barred.Clear();
            if (plan.BarredSchools > 0) cc.Barred.AddRange(ch.Barred);
        }
        int level = c.TotalLevel;

        bool raised = plan.AbilityIncrease && ch.Ability is >= 0 and <= 5;
        if (raised) c.Abilities[ch.Ability]++;
        ProgressionRules.ApplyStatGain(w, c, cls, cc.Level);

        int rows = w.Resources.TwoDA("skills").RowCount;
        if (c.Skills.Length < rows) Array.Resize(ref c.Skills, rows);
        foreach (var (sk, ranks) in ch.Skills)
            if (sk >= 0 && sk < c.Skills.Length && ranks > 0) c.Skills[sk] += ranks;

        var gained = new List<int>();
        foreach (var f in plan.GrantedFeats.Concat(ch.Feats))
            if (!gained.Contains(f) && !c.Feats.Contains(f)) gained.Add(f);
        // The level's history lists the chosen feats, then every feat the class grants at the level, also one the
        // creature had already (nwserver nwnx_creature_levels: a rogue level lists Light Armour Proficiency again).
        // Request 699: a repeat pick is counted, and listed apart so that taking the level back leaves the feat held before.
        var listed = ch.Feats.Concat(plan.AllGrantedFeats).Distinct()
            .Where(f => !(plan.RepeatPicks.Contains(f) && c.Feats.Contains(f))).ToList();
        foreach (int f in plan.RepeatPicks) ForkPickGroups.AddRepeat(c, f, 1);
        c.Feats.AddRange(gained);
        GreatAbilities.Gain(c, gained);

        var learnt = new Dictionary<int, List<int>>();
        foreach (var pick in plan.Spells.Where(p => p.Class == cls && !p.PrcPowers && p.PrcKnown == null))
        {
            var into = pick.LearnInto >= 0 ? c.Classes.First(k => k.Class == pick.LearnInto) : cc;
            foreach (var (lvl, list) in pick.Granted) Learn(into, lvl, list);
            foreach (var (lvl, list) in ch.Spells) Learn(into, lvl, list.Where(sp => pick.Choices.GetValueOrDefault(lvl)?.Contains(sp) == true));
        }
        if (plan.Spells.Any(p => p.Class == cls && p.PrcPowers))
            Rules.PrcPsionicLearning.Learn(w, c, cls, ch.Spells.Values.SelectMany(l => l).ToList());
        if (plan.Spells.Any(p => p.Class == cls && p.PrcKnown != null))
        {
            Rules.PrcKnownLearning.Learn(w, c, cls, ch.Spells.Values.SelectMany(l => l).ToList());
            Rules.PrcKnownLearning.OfferPathBonus(w, c);   // a path completed: its bonus feat (shd_pathconv)
        }
        // 自发施法换法术（术士等）：忘掉一个、学会同环的另一个；忘掉的记账，免得 PRC 的旧数据合并回来
        int swapLevel = -1;
        if (plan.CanSwapSpells && ch.SpellSwapForget >= 0 && ch.SpellSwapLearn >= 0)
            swapLevel = Rules.PrcKnownLearning.SystemOf(plan.SpellSwapClass) == Rules.PrcKnownSystem.Invocation
                ? Rules.PrcKnownLearning.Replace(w, c, plan.SpellSwapClass, ch.SpellSwapForget, ch.SpellSwapLearn)
                : Rules.SpontaneousLearning.ApplySwap(w, c, plan.SpellSwapClass, ch.SpellSwapForget, ch.SpellSwapLearn);
        // 炽念使 8、15 级互换主次灵域（request 356）：只改记在角色上的主要灵域
        bool mantleSwapped = plan.CanSwapMantles && ch.MantleSwapPrimary >= 0 && ch.MantleSwapSecondary >= 0
            && Rules.ForkMantles.Swap(w, c, plan.MantleSwapClass, ch.MantleSwapPrimary, ch.MantleSwapSecondary) == null;
        // 换招式：先把旧招式换成新的（不占名额）
        if (ch.ManeuverSwapForget >= 0 && ch.ManeuverSwapLearn >= 0 && Rules.ManeuverLearning.Applies(w, cls))
            Rules.ManeuverLearning.ApplySwap(w, c, cls, ch.ManeuverSwapForget, ch.ManeuverSwapLearn);

        // Extra spells known from a filtered list and extra slots at chosen levels (fork_spellpick, fork_extraslot).
        var extras = ProgressionRules.ApplyExtras(w, c, ch, plan, (into, lvl, sp) => Learn(into, lvl, new[] { sp }));

        Rules.ManeuverFeats.Migrate(w, c);
        Combat.SoulknifeRules.Migrate(w, c);

        void Learn(CreatureClass cc, int lvl, IEnumerable<int> spells)
        {
            foreach (var sp in spells)
            {
                if (cc.KnownSpells[lvl].Contains(sp)) continue;
                cc.KnownSpells[lvl].Add(sp);
                Rules.SpontaneousLearning.ClearForgotten(c, cc.Class, sp);
                (learnt.TryGetValue(lvl, out var l) ? l : learnt[lvl] = new List<int>()).Add(sp);
            }
        }

        var t = c.Template;
        // A later level that offers the associate again keeps it unless another is chosen.
        bool hadFamiliar = c.Feats.Contains(NwRules.FeatSummonFamiliar) && !gained.Contains(NwRules.FeatSummonFamiliar);
        bool hadCompanion = c.Feats.Contains(NwRules.FeatAnimalCompanion) && !gained.Contains(NwRules.FeatAnimalCompanion);
        if (plan.PickFamiliar)
        {
            bool pnp = hadFamiliar ? FamiliarTables.IsPnp(w, c) : FamiliarTables.NewRule(w, ch);
            c.Locals.Ints[FamiliarTables.PnpLocal] = pnp ? 1 : 0;
            c.FamiliarType = ch.Familiar >= 0 ? ch.Familiar : hadFamiliar ? c.FamiliarType : DefaultAssociate(w, c, ch, cls, pnp);
            if (c.FamiliarType < 0 || c.FamiliarType == 255 || !FamiliarTables.Valid(w, pnp, c.FamiliarType))
                c.FamiliarType = FamiliarTables.Default(w, pnp);
            if (ch.FamiliarName.Length > 0) c.FamiliarName = ch.FamiliarName;
            t.SetInt("FamiliarType", c.FamiliarType);
            t.SetString("FamiliarName", c.FamiliarName);
        }
        if (plan.PickCompanion)
        {
            int fixedRow = ForkVariantEffects.CompanionRow(w, c);          // request 379: a variant fixes the kind
            var limited = fixedRow >= 0 ? new List<int>() : ForkVariantEffects.CompanionList(w, c).Where(k => Rules.ForkCompanionTables.Valid(w, k)).ToList();
            c.CompanionType = fixedRow >= 0 && Rules.ForkCompanionTables.Valid(w, fixedRow) ? fixedRow : ch.Companion >= 0 ? ch.Companion :
                limited.Count > 0 && !(hadCompanion && limited.Contains(c.CompanionType)) ? limited.FirstOrDefault(k => Rules.ForkCompanionTables.Allowed(w, k, Rules.CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion)), limited[0]) : hadCompanion ? c.CompanionType : DefaultCompanion(w, c, ch, cls);
            if (ch.CompanionName.Length > 0) c.CompanionName = ch.CompanionName;
            t.SetInt("CompanionType", c.CompanionType);
            t.SetString("CompanionName", c.CompanionName);
        }

        int hd = hitDie ?? HitPointsForLevel(w, level, plan.HitDie, opts.AlwaysMaxHitPoints, opts.Random);
        c.BaseHitPoints += hd;
        SetShort(t, "HitPoints", c.BaseHitPoints);
        SetWord(t, "SkillPoints", Math.Max(0, plan.SkillPointsLeft));

        // Level history, laid out as the original writes it.
        GffStruct? entry = null;
        var history = t.GetList("LvlStatList");
        if (!t.Has("LvlStatList")) t.SetList("LvlStatList", history);
        if (history.Count == level - 1)
        {
            var e = new GffStruct();
            if (raised) e.SetByte("LvlStatAbility", ch.Ability);
            e.SetByte("LvlStatHitDie", hd);
            e.SetRowId("LvlStatClass", cls);
            e.SetByte("EpicLevel", level > 20 ? 1 : 0);
            foreach (var (lvl, list) in learnt.OrderBy(k => k.Key))
                e.SetList($"KnownList{lvl}", list.Select(sp => new GffStruct().SetWord("Spell", sp)).ToList());
            // Invocations, utterances, mysteries learnt at this level: taken back from the known spells when it is lost.
            if (plan.Spells.Any(p => p.Class == cls && p.PrcKnown != null) && ch.Spells.Values.SelectMany(l => l).Any())
                e.SetList(Rules.PrcKnownLearning.LevelField, ch.Spells.Values.SelectMany(l => l).Distinct().Select(sp => new GffStruct().SetWord("Spell", sp)).ToList());
            // The spellcasting class this level raised by choice (CreatureRules.CastAdvances).
            if (plan.CastAdvance >= 0) e.SetWord(CreatureRules.CastAdvanceField, plan.CastAdvance);
            if (plan.CastAdvanceDivine >= 0) e.SetWord(CreatureRules.CastAdvanceDivineField, plan.CastAdvanceDivine);
            if (plan.ClassAdvance >= 0) e.SetWord(Rules.ForkClassAdvance.Field, plan.ClassAdvance);   // request 693
            // 学进别的职业（进阶职业推高本职）：降级时要从那个职业拿掉
            if (plan.Spells.FirstOrDefault(p => p.Class == cls && p.LearnInto >= 0) is { } learnPick && learnt.Count > 0)
                e.SetInt("OwLearnInto", learnPick.LearnInto);
            if (plan.Spells.FirstOrDefault(p => p.Class == cls && p.Expanded > 0) is { } wider && learnt.Count > 0)
                e.SetInt(Rules.ForkPsionics.ExpandedField, wider.Expanded);
            // 换法术：原版的 KnownRemoveList 记忘掉的；换进来的单独记，不进 KnownList（合法性检查重放时不当新学的）
            if (swapLevel >= 0)
            {
                e.SetList($"KnownRemoveList{swapLevel}", new List<GffStruct> { new GffStruct().SetWord("Spell", ch.SpellSwapForget) });
                e.SetInt("OwSpSwapClass", plan.SpellSwapClass);
                e.SetInt("OwSpSwapLevel", swapLevel);
                e.SetInt("OwSpSwapForget", ch.SpellSwapForget);
                e.SetInt("OwSpSwapLearn", ch.SpellSwapLearn);
            }
            if (mantleSwapped)
            {
                e.SetInt("OwMantleSwapClass", plan.MantleSwapClass);
                e.SetInt("OwMantleSwapPrimary", ch.MantleSwapPrimary);
                e.SetInt("OwMantleSwapSecondary", ch.MantleSwapSecondary);
            }
            extras.Write(e);
            e.SetWord("SkillPoints", Math.Max(0, plan.SkillPointsLeft));
            e.SetList("SkillList", Enumerable.Range(0, rows).Select(sk => new GffStruct().SetByte("Rank", Math.Max(0, ch.Skills.GetValueOrDefault(sk)))).ToList());
            e.SetList("FeatList", listed.Select(f => new GffStruct().SetWord("Feat", f)).ToList());
            GreatAbilities.Mark(e);
            if (plan.RepeatPicks.Count > 0)
                e.SetList(ForkPickGroups.RepeatField, plan.RepeatPicks.Select(f => new GffStruct().SetWord("Feat", f)).ToList());
            history.Add(e);
            entry = e;
            foreach (var k in c.Classes) k.CastAdvance = null;
            Rules.ForkClassAdvance.Forget(c);
        }

        int ownSlots = plan.BonusFeatSlots - plan.OwedBonusFeats;
        ForkClassExtend.Levelled(w, c, cls, cc.Level, Math.Min(plan.OwedBonusFeats, Math.Max(0, plan.BonusFeatsUsed - ownSlots)), entry);
        ForkPickGroups.Levelled(w, c, cls, cc.Level, entry);
        ForkVariants.Levelled(w, c, cls, entry);
        ForkVariantEffects.SetLocals(w, c);              // fork_variant SetLocal (request 418)
        Rules.ForkTemplateClass.Sync(w, c);              // a template class lays its stage (request 549)
        if (c.IsPC && Rules.ForkTemplatePick.Open(w, c)) Requests.RacePickRequests.Notify(w, c);   // request 696: a pick may grow with Hit Dice
        Rules.ForkSpellLists.GrantKnown(w, c);          // fork_spelllist Known 1 (request 380: E43)
        if (ch.SubLevel.Length > 0 || ch.Variants.Count > 0)
            ForkVariantEffects.Taken(w, c, cls, ch.Variants.Concat(ch.SubLevel.Length > 0 ? [ch.SubLevel] : []));   // OW_ON_VARIANT_<label> (request 367)
        CreatureRules.SyncHitPoints(w, c);
        Combat.ForkStack.LevelGained(w, c);
        Rules.ForkCompanionTables.LevelGained(w, c);
        Rules.ForkLegacyCost.Update(w, c);               // request 697: a level's price is paid at once
        Rules.LegacyAbilities.ApplyLater(w, c);          // request 694: PRC8 hands its legacy abilities out again at a level
        w.MarkChanged(c);
        return hd;
    }

    /// <summary>The package's associate (packages.2da Associate), else the first usable row.</summary>
    static int DefaultAssociate(World w, Creature c, LevelChoice ch, int cls, bool pnp)
    {
        var packages = w.Resources.TwoDA("packages");
        int pkg = ch.Package >= 0 ? ch.Package : c.StartingPackage != 255 ? c.StartingPackage : -1;
        if (PackageBuilder.Fits(w, pkg, cls) && packages.GetInt(pkg, "Associate", -1) is int a and >= 0
            && FamiliarTables.Valid(w, pnp, a))
            return a;
        return FamiliarTables.Default(w, pnp);
    }

    /// <summary>The package's companion when this master may have it, else the first anyone may.</summary>
    static int DefaultCompanion(World w, Creature c, LevelChoice ch, int cls)
    {
        var packages = w.Resources.TwoDA("packages");
        int pkg = ch.Package >= 0 ? ch.Package : c.StartingPackage != 255 ? c.StartingPackage : -1;
        var variantOnly = ForkVariantEffects.VariantOnlyCompanions(w);      // F8-74: not a variant's own companion
        variantOnly.ExceptWith(ForkVariantEffects.CompanionsAdded(w, c));    // request 507: unless this master took that variant
        return PackageBuilder.Fits(w, pkg, cls) && packages.GetInt(pkg, "Associate", -1) is int a and >= 0 && !variantOnly.Contains(a)
            && Rules.ForkCompanionTables.Allowed(w, a, Rules.CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion))
            ? a : Rules.ForkCompanionTables.Default(w, r => !variantOnly.Contains(r));
    }

    static void SetShort(GffStruct s, string label, int v)
    {
        if (s.Field(label) is { } f && f.Type is GffType.Word or GffType.Int or GffType.DWord)
            f.Value = f.Type switch { GffType.Word => (object)(ushort)v, GffType.DWord => (uint)v, _ => v };
        else s.SetShort(label, v);
    }

    static void SetWord(GffStruct s, string label, int v)
    {
        if (s.Field(label) is { } f && f.Type is GffType.Short or GffType.Int or GffType.Byte)
            f.Value = f.Type switch { GffType.Short => (object)(short)v, GffType.Byte => (byte)Math.Min(255, v), _ => v };
        else s.SetWord(label, v);
    }
}
