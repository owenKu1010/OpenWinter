using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 219: a save bonus and a critical confirmation each kept for once while they last (Soul of War).</summary>
public class ForkOnceEffectTests
{
    static (World W, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, pc);
    }

    [DataFact]
    public void TheSaveBonusIsUsedOnceOnASaveItMakes()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        int dc = 10 + CreatureRules.SavingThrow(w, pc, NwRules.SaveWill) + 5;     // a roll of 10 falls 5 short
        int Roll() => CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc, random: _ => 9);
        fx.Apply(ForkOnceEffect.SaveOnce(w, 3), k.Temporary, pc, 60);
        Assert.Equal(CreatureRules.SaveFailed, Roll());                            // 3 isn't enough: kept
        Assert.Single(pc.Effects);
        fx.Apply(ForkOnceEffect.SaveOnce(w, 10), k.Temporary, pc, 60);
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc, random: _ => 0));   // natural 1
        Assert.Equal(CreatureRules.SaveSucceeded, Roll());
        Assert.Single(pc.Effects);                                                  // the 10 went, the 3 stays
        Assert.Equal(CreatureRules.SaveFailed, Roll());
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc - 3, random: _ => 9));
        Assert.Empty(pc.Effects);
    }

    [DataFact]
    public void TheyGoWhenTheirTimeIsUp()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        fx.Apply(ForkOnceEffect.SaveOnce(w, 10), k.Temporary, pc, 6);
        fx.Apply(ForkOnceEffect.ConfirmOnce(w), k.Temporary, pc, 6);
        for (int i = 0; i < 8; i++) w.Step(1f);
        Assert.Equal(0, ForkOnceEffect.TakeSave(w, pc, 1));
        Assert.False(ForkOnceEffect.TakeConfirm(w, pc));
    }

    [DataFact]
    public void AnAbilityCheckTheEngineThrowsAsksTheKeptRerollAndBonus()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        Assert.True(ForkOnceEffect.CheckPasses(w, pc, 10, 0, 10, out int roll));
        Assert.False(ForkOnceEffect.CheckPasses(w, pc, 5, 0, 10, out roll));
        fx.Apply(ForkOnceEffect.RerollOnce(w, ForkOnceBonus.Check), k.Temporary, pc, 60);
        Assert.True(ForkOnceEffect.CheckPasses(w, pc, 10, 0, 10, out roll));        // passed: kept
        Assert.Single(pc.Effects);
        Assert.True(ForkOnceEffect.CheckPasses(w, pc, 5, 0, 10, out roll, () => 15));
        Assert.Equal(15, roll);
        Assert.Empty(pc.Effects);
        fx.Apply(ForkOnceEffect.BonusOnce(w, 5, ForkOnceBonus.Check), k.Temporary, pc, 60);
        Assert.True(ForkOnceEffect.CheckPasses(w, pc, 5, 0, 10, out roll));
        Assert.Empty(pc.Effects);
    }

    [DataFact]
    public void TheConfirmationIsUsedOnce()
    {
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(ForkOnceEffect.ConfirmOnce(w), k.Temporary, pc, 60);
        Assert.True(ForkOnceEffect.TakeConfirm(w, pc));
        Assert.Empty(pc.Effects);
        Assert.False(ForkOnceEffect.TakeConfirm(w, pc));
    }

    [DataFact]
    public void ARerollOrBonusCoveringSeveralKindsGoesWithTheFirstFailureOfOne()
    {
        // 接口 293
        var (w, pc) = Make();
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        int dc = 10 + CreatureRules.SavingThrow(w, pc, NwRules.SaveWill) + 5;
        fx.Apply(ForkOnceEffect.RerollOnce(w, ForkOnceBonus.Attack | ForkOnceBonus.Check), k.Temporary, pc, 60);
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc, random: _ => 9));   // saves aren't covered
        Assert.Single(pc.Effects);
        Assert.False(ForkOnceEffect.TakeReroll(w, pc, ForkOnceBonus.Skill));
        Assert.True(ForkOnceEffect.TakeReroll(w, pc, ForkOnceBonus.Check));
        Assert.Empty(pc.Effects);

        fx.Apply(ForkOnceEffect.RerollOnce(w, ForkOnceBonus.Save | ForkOnceBonus.Skill), k.Temporary, pc, 60);
        var dice = new Queue<int>(new[] { 9, 19 });
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc, random: _ => dice.Dequeue()));
        Assert.Empty(pc.Effects);

        fx.Apply(ForkOnceEffect.RerollOnce(w, ForkOnceBonus.Skill), k.Temporary, pc, 60);
        dice = new Queue<int>(new[] { 0, 19 });
        Assert.True(CreatureRules.SkillCheck(w, pc, 12, 15, random: _ => dice.Dequeue()));
        Assert.Empty(pc.Effects);

        fx.Apply(ForkOnceEffect.BonusOnce(w, 4, ForkOnceBonus.Skill | ForkOnceBonus.Check), k.Temporary, pc, 60);
        Assert.Equal(0, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Check, 5));      // not enough: kept
        Assert.Equal(0, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Save, 2));       // not covered
        Assert.Equal(4, ForkOnceEffect.TakeBonus(w, pc, ForkOnceBonus.Check, 3));
        Assert.Empty(pc.Effects);
        Assert.Equal(0, ForkOnceEffect.TakeSave(w, pc, 1));
    }
}
