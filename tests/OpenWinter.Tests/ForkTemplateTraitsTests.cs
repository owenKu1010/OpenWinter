using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 533a: what the Monster Manual's skeleton and zombie need of a template (MM, skeleton and zombie): no Constitution or
/// Intelligence, a Wisdom of 10 and a Charisma of 1; skill bonuses and no skills; natural armour by size; Hit Dice of d12 (doubled for
/// a zombie); only its own feats; single actions only.
/// </summary>
public class ForkTemplateTraitsTests
{
    const int Hide = 5, Search = 14, Wizard = 10;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string table)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Undead");
        var w = f.Server.World;
        var src = new MemorySource("template traits 533a");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + table));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    [DataFact]
    public void ATemplateTakesAnAbilityAwayOrSetsItToOneValue()
    {
        var (f, w, pc) = Setup("  Label LA Kind SetAbility\n0 Deadish 0 2 Con:none;Int:none;Wis:10;Cha:1\n");
        using var _ = f;
        pc.Abilities[NwRules.AbilityCon] = 16; pc.Abilities[NwRules.AbilityInt] = 14; pc.Abilities[NwRules.AbilityWis] = 8; pc.Abilities[NwRules.AbilityCha] = 12;
        int dex = CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex);

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Deadish"));
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon));            // no score: a modifier of 0
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon, baseOnly: true));
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt));
        Assert.Equal(10, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        Assert.Equal(1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityCha));             // not lifted to 3
        Assert.Equal(dex, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));           // the others are as they were

        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Deadish"));
        Assert.Equal(16, CreatureRules.BaseAbility(w, pc, NwRules.AbilityCon) - ProgressionRules.RacialAdjustment(w, pc.Race, NwRules.AbilityCon));
        Assert.Equal(12 + ProgressionRules.RacialAdjustment(w, pc.Race, NwRules.AbilityCha), CreatureRules.AbilityScore(w, pc, NwRules.AbilityCha));
    }

    [DataFact]
    public void SkillBonusesNoSkillsAndNaturalArmourBySize()
    {
        var (f, w, pc) = Setup("  Label LA Kind SkillMod NoSkills NatAC NatACBySize\n0 Deadish 0 2 Hide:8;Search:-2 1 **** 1=0;2=1;3=2;4=2;5=3;6=6;7=10\n");
        using var _ = f;
        pc.Skills[Search] = 6;
        pc.Size = 3;
        var k = EffectConstants.Of(w);
        var tag = ForkTemplates.EffectTagPrefix + "DEADISH";

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Deadish"));
        Assert.Equal(8, pc.Effects.Single(e => e.Tag == tag && e.Type == k["EFFECT_TYPE_SKILL_INCREASE"] && e.Ints[0] == Hide).Ints[1]);
        Assert.Equal(2, pc.Effects.Single(e => e.Tag == tag && e.Type == k["EFFECT_TYPE_SKILL_DECREASE"] && e.Ints[0] == Search).Ints[1]);
        Assert.Equal(0, CreatureRules.SkillRankBase(pc, Search));                          // no skills: the ranks don't count
        Assert.Equal(6, pc.Skills[Search]);                                                // but they are still written down
        Assert.Equal(2, pc.Effects.Single(e => e.Tag == tag && e.Type == k["EFFECT_TYPE_AC_INCREASE"]).Ints[0]);   // a medium one: +2
        pc.Size = 5;
        ForkTemplates.Refresh(w, pc);
        Assert.Equal(3, pc.Effects.Single(e => e.Tag == tag && e.Type == k["EFFECT_TYPE_AC_INCREASE"]).Ints[0]);   // grown to huge: +3, the +2 taken off

        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Deadish"));
        Assert.Equal(6, CreatureRules.SkillRankBase(pc, Search));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == tag);
        Assert.Equal(3, ForkTemplates.BySize("1=0;2=1;3=2;4=2;5=3;6=6;7=10", 5));
        Assert.Equal(0, ForkTemplates.BySize("2=1", 1));
    }

    [DataFact]
    public void FeatsReplaceLeavesOnlyTheTemplatesFeatsAndGivesTheOthersBack()
    {
        const int ImprovedInitiative = 11;
        var (f, w, pc) = Setup($"  Label LA Kind Feats FeatsReplace\n0 Skeletal 0 2 {ImprovedInitiative} 1\n");
        using var _ = f;
        pc.Feats.RemoveAll(x => x == ImprovedInitiative);
        pc.Feats.AddRange([200, 201]);
        var had = pc.Feats.Where(x => x != ImprovedInitiative).Distinct().ToList();

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Skeletal"));
        Assert.Equal([ImprovedInitiative], pc.Feats.Distinct().ToList());
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Skeletal"));
        Assert.DoesNotContain(ImprovedInitiative, pc.Feats);                               // the template's own went with it
        Assert.All(had, x => Assert.Contains(x, pc.Feats));
        Assert.False(pc.Locals.Strings.Keys.Any(n => n.StartsWith("OW_TEMPLATE_LOST_", StringComparison.Ordinal)));
    }

    [DataFact]
    public void AnNpcsHitDiceAreRebuiltAsD12AndTheZombiesAreDoubled()
    {
        var (f, w, pc) = Setup("  Label LA Kind HitDie HDDrop HDMult\n0 Zombielike 0 2 12 1 2\n");
        using var _ = f;
        var npc = w.Creatures.FromBlueprint("nw_hen_gal_01")!;
        w.AddToArea(npc, pc.Area!, pc.Position + new System.Numerics.Vector3(2, 0, 0), 0);
        CreatureRules.EnsureInit(w, npc);
        var classes = npc.Classes.Select(c => (c.Class, c.Level)).ToList();
        int hp = npc.BaseHitPoints;
        Assert.True(npc.TotalLevel > 1, "the henchman has levels in a player class");

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, npc, "Zombielike"));
        Assert.Equal(2, npc.TotalLevel);                                                   // all but one taken away, and what is left doubled
        Assert.Equal(LevelApplier.ExpectedHitPoints(w, 1, 12) + LevelApplier.ExpectedHitPoints(w, 2, 12), npc.BaseHitPoints);

        Assert.Equal(1, ForkTemplates.Remove(w, npc, "Zombielike"));
        Assert.Equal(classes, npc.Classes.Select(c => (c.Class, c.Level)).ToList());
        Assert.Equal(hp, npc.BaseHitPoints);
    }

    [DataFact]
    public void APlayerOnlyTakesTheDieForItsNewLevels()
    {
        var (f, w, pc) = Setup("  Label LA Kind HitDie\n0 Deadish 0 2 12\n");
        using var _ = f;
        int hp = pc.BaseHitPoints, level = pc.TotalLevel;
        Assert.Equal(0, ForkTemplates.HitDieOver(w, pc));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Deadish"));
        Assert.Equal(12, ForkTemplates.HitDieOver(w, pc));
        Assert.Equal(hp, pc.BaseHitPoints);                                                // what it had stays
        Assert.Equal(level, pc.TotalLevel);

        var plan = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Wizard }, player: true);
        Assert.Equal(12, plan.HitDie);                                                     // a wizard's d4 is a d12 now
        ForkTemplates.Remove(w, pc, "Deadish");
        Assert.Equal(0, ForkTemplates.HitDieOver(w, pc));
        Assert.Equal(4, ProgressionRules.Plan(w, pc, new LevelChoice { Class = Wizard }, player: true).HitDie);
    }

    [DataFact]
    public void SingleActionsOnlyLeaveOneMoveOrOneStandardActionARoundButAChargeStillGoes()
    {
        var (f, w, pc) = Setup("  Label LA Kind SingleAction\n0 Zombielike 0 2 1\n");
        using var _ = f;
        pc.InCombat = true;
        TurnEconomy.NewRound(pc);
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Move, true));                      // not a zombie yet
        TurnEconomy.Note(w, pc, TurnEconomy.Move);
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Standard, true));

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Zombielike"));
        Assert.True(ForkTemplates.SingleAction(pc));
        TurnEconomy.NewRound(pc);
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Move, true));
        TurnEconomy.Note(w, pc, TurnEconomy.Move);
        Assert.NotNull(TurnEconomy.Check(w, pc, TurnEconomy.Standard, true));              // the move was this round's one
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.Swift, true));                    // quick things are not actions of this kind
        TurnEconomy.NewRound(pc);
        Assert.Null(TurnEconomy.Check(w, pc, TurnEconomy.FullRound, true));                // a charge

        ForkTemplates.Remove(w, pc, "Zombielike");
        Assert.False(ForkTemplates.SingleAction(pc));
    }

    // ------------------------------------------------------------------ request 536

    [DataFact]
    public void FastHealingGoesByHitDiceAndDamageReductionBypassesByBand()
    {
        var (f, w, pc) = Setup("  Label LA Kind RegenPerHD RegenMax DR DRBypass\n0 Saintlike 0 2 0.5 10 5@4,10@12 magic@4,evil@8,evil@12\n");
        using var _ = f;
        var k = EffectConstants.Of(w);
        int Regen() => pc.Effects.Where(e => e.Tag == "OW_TEMPLATE_SAINTLIKE" && e.Type == k["EFFECT_TYPE_REGENERATE"]).Select(e => e.Ints[0]).FirstOrDefault();
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Saintlike"));
        pc.Classes[0].Level = 7;                                                       // 7 Hit Dice: 3 a round
        ForkTemplates.Refresh(w, pc);
        Assert.Equal(3, Regen());
        pc.Classes[0].Level = 30;                                                      // 15 a round, but no more than 10
        ForkTemplates.Refresh(w, pc);
        Assert.Equal(10, Regen());

        Assert.Equal("", ForkTemplates.BandedText("magic@4,evil@8,evil@12", 3));
        Assert.Equal("magic", ForkTemplates.BandedText("magic@4,evil@8,evil@12", 6));
        Assert.Equal("evil", ForkTemplates.BandedText("magic@4,evil@8,evil@12", 9));
        Assert.Equal("silver", ForkTemplates.BandedText("silver", 1));
    }

    [DataFact]
    public void ForceAlignMayFixEitherAxisAndGivesBackWhatItFound()
    {
        var (f, w, pc) = Setup("  Label LA Kind ForceAlign\n0 Curstlike 0 2 chaotic;neutral\n");
        using var _ = f;
        pc.GoodEvil = 80; pc.LawfulChaotic = 70;
        Assert.Equal((50, 0), (ForkTemplates.ForcedAxes("chaotic;neutral").GoodEvil, ForkTemplates.ForcedAxes("chaotic;neutral").LawChaos));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Curstlike"));
        Assert.Equal((50, 0), (pc.GoodEvil, pc.LawfulChaotic));                        // always chaotic neutral
        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Curstlike"));
        Assert.Equal((80, 70), (pc.GoodEvil, pc.LawfulChaotic));
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Curstlike"));
        pc.LawfulChaotic = 90;                                                         // moved since: not taken back
        ForkTemplates.Remove(w, pc, "Curstlike");
        Assert.Equal(90, pc.LawfulChaotic);
        Assert.Equal(80, pc.GoodEvil);
    }

    [DataFact]
    public void SpeedAddRendAndTheFormImmunitiesGoWithTheTemplate()
    {
        var (f, w, pc) = Setup("  Label LA Kind SpeedAdd Rend RendStr Immune\n0 Darkish 0 2 10 3=2d4;4=2d6 150 polymorph;petrify\n");
        using var _ = f;
        pc.Size = 3;
        int feet = CreatureRules.LandSpeedFeet(w, pc);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Darkish"));
        Assert.Equal(feet + 10, CreatureRules.LandSpeedFeet(w, pc));
        Assert.Equal("2d4", pc.Locals.Strings[CombatSystem.RendLocal]);
        Assert.Equal(150, pc.Locals.Ints[CombatSystem.RendStrLocal]);
        pc.Size = 4;
        ForkTemplates.Refresh(w, pc);
        Assert.Equal("2d6", pc.Locals.Strings[CombatSystem.RendLocal]);                // grown: the next size's
        Assert.Equal(2, pc.Locals.Ints[ForkDragons.KeepFormLocal]);                    // nothing polymorphs or petrifies it

        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Darkish"));
        Assert.Equal(feet, CreatureRules.LandSpeedFeet(w, pc));
        Assert.False(pc.Locals.Strings.ContainsKey(CombatSystem.RendLocal));
        Assert.False(pc.Locals.Ints.ContainsKey(CombatSystem.RendStrLocal));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkDragons.KeepFormLocal));
    }

    [DataFact]
    public void MadnessDazesTheCreatureWhoseWisdomIsLowAndOnlyThen()
    {
        var (f, w, pc) = Setup("  Label LA Kind SetAbility Madness\n0 Curstlike 0 2 Wis:2 Wis:2:5\n");
        using var _ = f;
        var sys = w.System<ForkTemplates>();
        sys.Dice = _ => 5;                                                             // the roll is 5: within 5 in 100
        bool Dazed() => pc.Effects.Any(e => e.Type == CombatK.EffectDazed);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Curstlike"));
        sys.Step(6.5f);
        Assert.True(Dazed());
        foreach (var e in pc.Effects.Where(e => e.Type == CombatK.EffectDazed).ToList()) w.System<EffectSystem>().RemoveOnly(pc, e);
        sys.Dice = _ => 6;                                                             // 6 is not
        sys.Step(6.5f);
        Assert.False(Dazed());
    }

    [DataFact]
    public void AMagicTakesATemplateOffOnlyByBeatingItsDifficultyClass()
    {
        var (f, w, pc) = Setup("  Label LA Kind RemoveDC\n0 Curstlike 0 2 10+HD\n1 Plain 0 2 ****\n");
        using var _ = f;
        Assert.Equal(-1, ForkTemplates.TryRemoveByMagic(w, pc, "Curstlike", 20, 20));  // not on it
        ForkTemplates.Apply(w, pc, "Curstlike");
        ForkTemplates.Apply(w, pc, "Plain");
        int dc = 10 + Math.Max(1, pc.TotalLevel);
        Assert.Equal(0, ForkTemplates.TryRemoveByMagic(w, pc, "Curstlike", dc - 6, 5)); // 5 + caster level: one short
        Assert.True(ForkTemplates.Has(pc, "Curstlike"));
        Assert.Equal(1, ForkTemplates.TryRemoveByMagic(w, pc, "Curstlike", dc - 5, 5)); // beats it
        Assert.False(ForkTemplates.Has(pc, "Curstlike"));
        Assert.Equal(-2, ForkTemplates.TryRemoveByMagic(w, pc, "Plain", 40, 20));      // no RemoveDC: not by magic
    }
}
