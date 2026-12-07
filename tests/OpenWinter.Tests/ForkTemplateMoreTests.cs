using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 550, 571 and the rest of the fifth batch of fork_template columns (and the tables beside it): extra hit points, damage taken more of, ability minimums, integers set while the template is on.</summary>
public class ForkTemplateMoreTests
{
    internal static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string template, params (string Name, string Text)[] others)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Templates");
        var w = f.Server.World;
        var src = new MemorySource("template more");
        src.Set(ResKey.Of(ForkTemplates.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + template));
        foreach (var (name, text) in others) src.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    [DataFact]
    public void ASpellLikeMetamagicFeatHasItsOwnUsesAndALevelCut()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkSlaMeta.Table, "  Feat Meta PerDay LevelCut\n0 9600 Maximize 3 2\n1 9601 Quicken 3 4\n");
        Assert.Equal(4, ForkSlaMeta.MetaOf("Maximize"));
        Assert.Equal(8, ForkSlaMeta.MetaOf("quicken"));
        Assert.Equal(ForkMetaMagic.HeightenMeta(2), ForkSlaMeta.MetaOf("Heighten"));
        Assert.False(ForkSlaMeta.Choose(s.W, s.Pc, 9600, 5));                  // without the feat
        s.Pc.Feats.Add(9600);
        Assert.True(ForkSlaMeta.Choose(s.W, s.Pc, 9600, 5));
        Assert.Equal(5, ForkSlaMeta.Chosen(s.Pc, 9600));
        Assert.Equal(3, ForkSlaMeta.Left(s.W, s.Pc, 9600));
        Assert.False(ForkSlaMeta.Cast(s.W, s.Pc, 9600, null, default, 10, 4));  // level 4 over 10/2-2
        Assert.Equal(3, ForkSlaMeta.Left(s.W, s.Pc, 9600));                     // nothing spent
        Assert.False(ForkSlaMeta.Choose(s.W, s.Pc, 9999, 5));                   // no such row
    }

    [DataFact]
    public void ALeadershipScoreGivesACohortLevelAndSpiritEnergyHasARoom()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Locals.Ints[ForkFollowers.LeaderModLocal] = 30;                   // a very high score: held down by two levels under its own
        Assert.Equal(Math.Max(0, s.Pc.TotalLevel - 2), ForkFollowers.CohortMax(s.W, s.Pc));
        s.Pc.Locals.Ints[ForkFollowers.LeaderModLocal] = -50;
        Assert.Equal(0, ForkFollowers.CohortMax(s.W, s.Pc));
        var pet = s.Spawn(1, 0);
        Assert.False(ForkFollowers.Store(pet, 2));                              // no room set
        pet.Locals.Ints[ForkFollowers.SpiritCapLocal] = 3;
        Assert.True(ForkFollowers.Store(pet, 2));
        Assert.False(ForkFollowers.Store(pet, 2));                              // only 1 left
        Assert.True(ForkFollowers.Spend(pet, 2));
        Assert.False(ForkFollowers.Spend(pet, 1));
        Assert.Equal(-1, ForkFollowers.Breathe(s.W, pet, s.Pc.Position));      // no breath
    }

    [DataFact]
    public void ASongNeedsItsFeatAndRanksAndItsAuraIsOnOnlyWhileItIsSung()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkSong.Table, "  Label Feat Skill Rank Rounds\n0 Awe 9504 **** 0 2\n");
        Table(s.W, ForkAuraTable.Table, "  Label Song Radius Target Effect Param Period\n0 AweAura Awe 30 enemy shaken 3 round\n1 Shared **** 5 ally feat:9 0 round\n");
        var song = s.W.System<ForkSong>();
        Assert.False(ForkSong.Can(s.W, s.Pc, "Awe"));                    // no feat
        Assert.False(ForkSong.Can(s.W, s.Pc, "Nothing"));
        s.Pc.Feats.Add(9504);
        Assert.True(ForkSong.Can(s.W, s.Pc, "Awe"));
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));                   // not singing yet
        Assert.True(song.Begin(s.Pc, "Awe"));
        Assert.True(ForkSong.Singing(s.Pc, "awe"));
        Assert.True(ForkAuraTable.Has(s.W, s.Pc, 0));
        Assert.True(song.End(s.Pc));
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));
        Assert.False(song.End(s.Pc));
    }

    [DataFact]
    public void AnAuraCanGoWithACreatureIntegerAMeldSets()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkAuraTable.Table, "  Label Local Radius Target Effect Param Period\n0 Bluesteel OW_MELD_BLUESTEEL 30 ally ac 2 round\n");
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));
        s.Pc.Locals.Ints["OW_MELD_BLUESTEEL"] = 1;
        Assert.True(ForkAuraTable.Has(s.W, s.Pc, 0));
        s.Pc.Locals.Ints["OW_MELD_BLUESTEEL"] = 0;
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));
    }

    [DataFact]
    public void ALevelAdjustmentCanDependOnAScoreWhenTheTemplateIsLaidOn()
    {
        var (f, w, pc) = Setup("  Label LA Kind LAIf\n0 Mirage 3 2 Cha>18:+1;Str<5:+2\n\n");
        using var _ = f;
        pc.Abilities[NwRules.AbilityCha] = 16;
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Mirage"));
        Assert.Equal(3, ForkTemplates.TemplateLA(w, pc));                                 // not above 18
        ForkTemplates.Remove(w, pc, "Mirage");
        Assert.Equal(0, ForkTemplates.TemplateLA(w, pc));
        pc.Abilities[NwRules.AbilityCha] = 25;
        ForkTemplates.Refresh(w, pc);
        ForkTemplates.Apply(w, pc, "Mirage");
        Assert.Equal(4, ForkTemplates.TemplateLA(w, pc));                                 // above 18: one more
        pc.Abilities[NwRules.AbilityCha] = 10;
        ForkTemplates.Refresh(w, pc);
        Assert.Equal(4, ForkTemplates.TemplateLA(w, pc));                                 // measured when laid on, it stays
        ForkTemplates.Remove(w, pc, "Mirage");
        Assert.Equal(0, ForkTemplates.TemplateLA(w, pc));
    }

    [DataFact]
    public void ExtraHitPointsComeBySizeAndByHitDieAndGoWithTheTemplate()
    {
        var (f, w, pc) = Setup("  Label LA Kind HPBonus HPPerHD HPBySize HPPerHDCha\n0 Stone 0 2 3 2 1=0;2=10;3=20;4=30 ****\n\n");
        using var _ = f;
        pc.Size = 3;
        int before = CreatureRules.MaxHitPoints(w, pc), hd = Math.Max(1, pc.TotalLevel);

        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Stone"));
        Assert.Equal(3 + 2 * hd + 20, ForkTemplates.HitPoints(pc));
        Assert.Equal(before + 3 + 2 * hd + 20, CreatureRules.MaxHitPoints(w, pc));

        Assert.Equal(1, ForkTemplates.Remove(w, pc, "Stone"));
        Assert.Equal(before, CreatureRules.MaxHitPoints(w, pc));
    }

    [DataFact]
    public void ChaModifierPerHitDieIsAtLeastOneInAll()
    {
        var (f, w, pc) = Setup("  Label LA Kind HPPerHDCha\n0 Lich 0 2 1\n\n");
        using var _ = f;
        pc.Abilities[NwRules.AbilityCha] = 8;                                            // a modifier below zero
        ForkTemplates.Apply(w, pc, "Lich");
        Assert.Equal(1, ForkTemplates.HitPoints(pc));
        pc.Abilities[NwRules.AbilityCha] = 20;
        ForkTemplates.Refresh(w, pc);
        int hd = Math.Max(1, pc.TotalLevel);
        Assert.Equal(Math.Max(1, CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha) * hd), ForkTemplates.HitPoints(pc));
    }

    [DataFact]
    public void FireVulnerabilityIsADamageImmunityOfTheOtherSign()
    {
        var (f, w, pc) = Setup("  Label LA Kind Vuln\n0 Ice 0 2 fire:50\n\n");
        using var _ = f;
        var k = EffectConstants.Of(w);
        ForkTemplates.Apply(w, pc, "Ice");
        var e = pc.Effects.Single(x => x.Tag == ForkTemplates.EffectTagPrefix + "ICE" && x.Type == k["EFFECT_TYPE_DAMAGE_IMMUNITY_DECREASE"]);
        Assert.Equal(50, e.Ints[1]);
        ForkTemplates.Remove(w, pc, "Ice");
        Assert.DoesNotContain(pc.Effects, x => x.Tag == ForkTemplates.EffectTagPrefix + "ICE");
    }

    [DataFact]
    public void AnAbilityMinimumHoldsAfterEverythingIsAddedAndGoesWithTheTemplate()
    {
        var (f, w, pc) = Setup("  Label LA Kind Int AbilityMin\n0 Dread 0 2 -12 Int:6;Cha:3\n\n");
        using var _ = f;
        pc.Abilities[NwRules.AbilityInt] = 12;
        ForkTemplates.Apply(w, pc, "Dread");
        Assert.True(CreatureRules.AbilityScore(w, pc, NwRules.AbilityInt) >= 6);
        Assert.Equal(6, ForkTemplates.AbilityFloor(pc, NwRules.AbilityInt));
        ForkTemplates.Remove(w, pc, "Dread");
        Assert.Equal(0, ForkTemplates.AbilityFloor(pc, NwRules.AbilityInt));
    }

    [DataFact]
    public void LocalsAreSetWhileTheTemplateIsOnAndPutBackWhenItGoes()
    {
        var (f, w, pc) = Setup("  Label LA Kind Locals\n0 Bear 0 2 OW_RUN_FEAT=1;OW_RUN_CHECK=0;OW_NATURAL_STEP=1\n\n");
        using var _ = f;
        pc.Locals.Ints["OW_RUN_CHECK"] = 7;                                              // the creature had its own
        ForkTemplates.Apply(w, pc, "Bear");
        Assert.Equal(1, pc.Locals.Ints["OW_RUN_FEAT"]);
        Assert.Equal(0, pc.Locals.Ints["OW_RUN_CHECK"]);
        Assert.Equal(1, pc.Locals.Ints["OW_NATURAL_STEP"]);
        ForkTemplates.Refresh(w, pc);                                                    // again: nothing is noted twice
        ForkTemplates.Remove(w, pc, "Bear");
        Assert.False(pc.Locals.Ints.ContainsKey("OW_RUN_FEAT"));
        Assert.Equal(7, pc.Locals.Ints["OW_RUN_CHECK"]);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NATURAL_STEP"));
        Assert.False(pc.Locals.Strings.ContainsKey(ForkTemplates.LocalsSetLocal));
    }

    // ---------------------------------------------------------------- request 588: auras

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource("aura " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void AnAuraTestsTheFoesNearOnceAndLeavesTheOthersBe()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkAuraTable.Table, "  Label Feat Radius Target Save Effect Param Period\n0 Dread 9504 30 enemy **** shaken 3 enter\n");
        s.Pc.Feats.Add(9504);
        var near = s.Foe(3f, 0);
        var far = s.Foe(40f, 0);
        var friend = s.Spawn(-3f, 0);
        s.W.Factions.SetPersonal(s.Pc, friend, 100); s.W.Factions.SetPersonal(friend, s.Pc, 100);
        var aura = s.W.System<ForkAuraTable>();
        aura.Step(1f);
        Assert.Contains(near.Effects, e => e.Tag == ForkClassRules.ShakenTag);
        Assert.DoesNotContain(far.Effects, e => e.Tag == ForkClassRules.ShakenTag);
        Assert.DoesNotContain(friend.Effects, e => e.Tag == ForkClassRules.ShakenTag);
        int had = near.Effects.Count;
        aura.Step(1f);                                                                   // "enter": it is inside already
        Assert.Equal(had, near.Effects.Count);
        s.Pc.Feats.Remove(9504);
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));                                   // no feat, no aura
    }

    [DataFact]
    public void ASaveIsMadeAgainstTheCarriersDcAndOnlyAFailureHurts()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkAuraTable.Table, "  Label Feat Radius Target Save SaveType DC Effect Param Period\n0 Dread 9504 30 enemy Will fear 10+HD/2+Cha shaken 3 round\n");
        s.Pc.Feats.Add(9504);
        var foe = s.Foe(3f, 0);
        var aura = s.W.System<ForkAuraTable>();
        Assert.Equal(10 + s.Pc.TotalLevel / 2 + CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityCha), aura.Dc(s.Pc, "10+HD/2+Cha"));
        s.Roll(20, 20, 20, 20, 20, 20, 20, 20);                                          // a natural 20 saves
        aura.Step(1f);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == ForkClassRules.ShakenTag);
        Assert.True(aura.Test(s.W.Resources.TwoDA(ForkAuraTable.Table), 0, s.Pc, foe, "shaken") is false);   // saved again
        s.Roll(1, 1, 1, 1, 1, 1, 1, 1);
        Assert.True(aura.Test(s.W.Resources.TwoDA(ForkAuraTable.Table), 0, s.Pc, foe, "shaken"));
        Assert.Contains(foe.Effects, e => e.Tag == ForkClassRules.ShakenTag);
    }

    [DataFact]
    public void AnAllyInTheAuraHasTheBonusAndHealingForTheLivingAndHurtForTheUndead()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkAuraTable.Table, "  Label Feat Radius Target Effect Param Period\n0 Ward 9504 30 ally ac 2 round\n1 Light 9504 30 ally;living positive 4 round\n");
        s.Pc.Feats.Add(9504);
        var friend = s.Spawn(-3f, 0);
        s.W.Factions.SetPersonal(s.Pc, friend, 100); s.W.Factions.SetPersonal(friend, s.Pc, 100);
        CreatureRules.EnsureInit(s.W, friend);
        friend.CurrentHitPoints = Math.Max(1, friend.CurrentHitPoints - 3);
        int hp = friend.CurrentHitPoints;
        s.W.System<ForkAuraTable>().Step(1f);
        Assert.Contains(friend.Effects, e => e.Tag == ForkAuraTable.TagPrefix + "WARD_" + s.Pc.Id);
        Assert.True(friend.CurrentHitPoints > hp);
        s.W.System<ForkAuraTable>().Step(1f);                                            // a round has not passed: the bonus is not stacked
        Assert.Single(friend.Effects.Where(e => e.Tag == ForkAuraTable.TagPrefix + "WARD_" + s.Pc.Id));
    }

    [DataFact]
    public void ARowHoldsOnlyWhileItsConditionDoesAndANeedCostsAbilityWhenNotFed()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind\n0 Dune 0 2\n");
        Table(s.W, ForkTemplateCond.Table, "  Template Cond Kind Param Period Penalty\n0 Dune area:OW_TEST_SAND ac 4 **** ****\n1 Dune !area:OW_TEST_SAND ac -2 **** ****\n2 Dune **** cureblock **** **** ****\n3 Dune need:water **** **** 1 Con:3\n");
        ForkTemplates.Apply(s.W, s.Pc, "Dune");
        var cond = s.W.System<ForkTemplateCond>();
        string tag = ForkTemplateCond.TagPrefix + "DUNE";
        cond.Sync(s.Pc);
        Assert.Single(s.Pc.Effects.Where(e => e.Tag == tag));                            // the "!" row holds
        Assert.True(ForkTemplateCond.CureBlocked(s.Pc));
        s.Pc.Area!.Locals.Ints["OW_TEST_SAND"] = 1;
        cond.Sync(s.Pc);
        var held = s.Pc.Effects.Single(e => e.Tag == tag);
        Assert.Equal(4, held.Ints[0]);                                                   // the other one now
        s.Pc.Area.Locals.Ints.Remove("OW_TEST_SAND");

        s.Pc.Locals.Floats[ForkTemplateCond.FedPrefix + "WATER"] = -7300f;                // two hours without
        cond.Sync(s.Pc);
        Assert.Equal(2, s.Pc.Effects.Count(e => e.Tag == ForkTemplateCond.DamagePrefix + "DUNE"));
        int con = CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityCon);
        cond.Sync(s.Pc);
        Assert.Equal(con, CreatureRules.AbilityScore(s.W, s.Pc, NwRules.AbilityCon));    // the periods are paid once
        Assert.True(ForkTemplateCond.Fed(s.W, s.Pc, "water"));

        ForkTemplates.Remove(s.W, s.Pc, "Dune");
        cond.Sync(s.Pc);
        Assert.DoesNotContain(s.Pc.Effects, e => e.Tag == tag);
        Assert.False(ForkTemplateCond.CureBlocked(s.Pc));
    }

    [DataFact]
    public void SwimClimbAndBurrowSpeedsTakeTen_AndTheFlySpeedMultiplierAreTheTemplatesWhileItIsOn()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind SwimSpeed ClimbSpeed BurrowSpeed Amphibious Take10 FlySpeedMul SpeedMul\n0 Eel 0 2 30 half 10 1 Swim;Hide 200 ****\n");
        ForkTemplates.Apply(s.W, s.Pc, "Eel");
        Assert.Equal(30, s.Pc.Locals.Ints["OW_SWIM"]);
        Assert.Equal(10, s.Pc.Locals.Ints[CreatureRules.BurrowSpeedLocal]);
        Assert.Equal(CreatureRules.LandSpeedFeet(s.W, s.Pc) / 2, s.Pc.Locals.Ints[CreatureRules.ClimbSpeedLocal]);
        Assert.Equal(1, s.Pc.Locals.Ints["OW_WATERBREATH"]);
        Assert.Contains("Hide", s.Pc.Locals.Strings["OW_TAKE10"]);
        Assert.Equal(120, ForkTemplates.FlySpeedMul(s.Pc, 60));
        ForkTemplates.Remove(s.W, s.Pc, "Eel");
        Assert.False(s.Pc.Locals.Ints.ContainsKey("OW_SWIM"));
        Assert.False(s.Pc.Locals.Ints.ContainsKey("OW_WATERBREATH"));
        Assert.False(s.Pc.Locals.Strings.ContainsKey("OW_TAKE10"));
        Assert.Equal(60, ForkTemplates.FlySpeedMul(s.Pc, 60));
    }

    [DataFact]
    public void ATemplatesPickLaysTheRowChosenAndTakingTheTemplateTakesItBack()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind SkillMod\n0 Mage 0 2 ****\n1 MageSwift 0 4 Hide:4\n2 MageHide 0 4 Search:4\n");
        Table(s.W, ForkRaceChoice.Table, "  Race Template Group Feat Row Count Min Name\n0 **** Mage BREED **** MageSwift 1 1 Breed\n1 **** Mage BREED **** MageHide 1 1 Breed\n");
        ForkTemplates.Apply(s.W, s.Pc, "Mage");
        Assert.True(ForkTemplatePick.Open(s.W, s.Pc));
        Assert.Equal(ForkTemplatePick.Bad, ForkTemplatePick.Choose(s.W, s.Pc, "BREED", "Nothing"));
        Assert.Equal(ForkTemplatePick.TooFew, ForkTemplatePick.Choose(s.W, s.Pc, "BREED", ""));
        Assert.Equal(ForkTemplatePick.Done, ForkTemplatePick.Choose(s.W, s.Pc, "BREED", "MageHide"));
        Assert.True(ForkTemplates.Has(s.Pc, "MageHide"));
        Assert.False(ForkTemplates.Has(s.Pc, "MageSwift"));
        Assert.False(ForkTemplatePick.Open(s.W, s.Pc));
        Assert.Equal(ForkTemplatePick.Finished, ForkTemplatePick.Choose(s.W, s.Pc, "BREED", "MageSwift"));
        ForkTemplates.Remove(s.W, s.Pc, "Mage");
        Assert.False(ForkTemplates.Has(s.Pc, "MageHide"));
        Assert.Empty(ForkTemplatePick.Picked(s.Pc, "BREED"));
    }

    [DataFact]
    public void ACreatureThatIsNotAPlayersTakesTheFirstOptionByItself()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind\n0 Mage 0 2\n1 MageSwift 0 4\n2 MageHide 0 4\n");
        Table(s.W, ForkRaceChoice.Table, "  Race Template Group Feat Row Count Min\n0 **** Mage BREED **** MageSwift 1 1\n1 **** Mage BREED **** MageHide 1 1\n");
        var beast = s.Foe(3f, 0);
        ForkTemplates.Apply(s.W, beast, "Mage");
        ForkTemplates.Refresh(s.W, beast);
        Assert.True(ForkTemplates.Has(beast, "MageSwift"));
        Assert.False(ForkTemplates.Has(beast, "MageHide"));
    }

    [DataFact]
    public void AMasterIsTheOneThatLaidTheTemplateOnAndItsDeathRunsTheScriptAndEndsTheService()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind Master OnMasterDeath CommandLimit\n0 Thrall 0 2 creator **** 3\n");
        var slave = s.Spawn(3f, 0);
        ForkTemplates.Apply(s.W, slave, "Thrall", s.Pc);
        ForkTemplates.Refresh(s.W, slave);
        Assert.Equal(s.Pc.Id, slave.Master);
        Assert.Equal(s.Pc.Id, slave.Locals.Objects[ForkTemplates.MasterPrefix + "THRALL"]);
        s.Pc.CurrentHitPoints = -20; s.Pc.IsDead = true;
        ForkTemplates.Refresh(s.W, slave);
        Assert.Equal(GameObject.InvalidId, slave.Master);
        Assert.Equal(1, slave.Locals.Ints[ForkTemplates.DonePrefix + "THRALL"]);

        ForkTemplates.Remove(s.W, slave, "Thrall");
        Assert.False(slave.Locals.Objects.ContainsKey(ForkTemplates.MasterPrefix + "THRALL"));
    }

    [DataFact]
    public void MoreWordsThanTheLimitCanBeMisunderstood()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkTemplates.Table, "  Label LA Kind CommandLimit\n0 Thrall 0 2 3\n");
        ForkTemplates.Apply(s.W, s.Pc, "Thrall");
        Assert.True(ForkTemplates.Understands(s.W, s.Pc, 3));
        ForkTemplates.CommandDice = _ => 1;                                              // the worst roll
        try { Assert.False(ForkTemplates.Understands(s.W, s.Pc, 5)); Assert.True(ForkTemplates.Understands(s.W, s.Pc, 2)); }
        finally { ForkTemplates.CommandDice = sides => Random.Shared.Next(1, sides + 1); }
        ForkTemplates.CommandDice = _ => 100;
        try { Assert.True(ForkTemplates.Understands(s.W, s.Pc, 9)); }
        finally { ForkTemplates.CommandDice = sides => Random.Shared.Next(1, sides + 1); }
    }

    [DataFact]
    public void AnAuraCanComeFromAClassVariantAndGiveASaveAgainstOneKindOrASkill()
    {
        using var s = new ForkManeuversTests.Scene(false);
        Table(s.W, ForkAuraTable.Table, "  Label Variant Radius Target Effect Param Period\n0 Hold FakeVariant 30 ally save:mind 4 round\n1 Song FakeVariant 30 ally skill:Perform 2 round\n");
        Assert.False(ForkAuraTable.Has(s.W, s.Pc, 0));                                   // not taken
        var friend = s.Spawn(-3f, 0);
        s.W.Factions.SetPersonal(s.Pc, friend, 100); s.W.Factions.SetPersonal(friend, s.Pc, 100);
        s.W.System<ForkAuraTable>().Test(s.W.Resources.TwoDA(ForkAuraTable.Table), 0, s.Pc, friend, "save:mind");
        var e = friend.Effects.Single(x => x.Tag == ForkAuraTable.TagPrefix + "HOLD_" + s.Pc.Id);
        Assert.Equal(4, e.Ints[1]);
        Assert.NotEqual(NwRules.SaveTypeAll, e.Ints[2]);
    }
}
