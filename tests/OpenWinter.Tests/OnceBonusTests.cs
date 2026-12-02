using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>ForkOnceBonus (request 76): a bonus kept for after a failed roll, one declared for the next skill check, and an extra swift action.</summary>
public class OnceBonusTests
{
    static (World W, Creature C) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "once_area", Tag = "once_area" };
        w.Register(area);
        w.Areas.Add(area);
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = 4, Level = 3 });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 50;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        return (w, c);
    }

    static void Arm(Creature c, int n, int kinds)
    {
        c.Locals.Ints[ForkOnceBonus.AfterBonus] = n;
        c.Locals.Ints[ForkOnceBonus.AfterKinds] = kinds;
    }

    [DataFact]
    public void ABonusKeptForAfterTheRollIsSpentOnlyWhenItSavesTheRoll()
    {
        var (w, c) = Make();
        Func<int, int> ten = _ => 9, one = _ => 0;
        int dc = 1;
        while (CreatureRules.RollSave(w, c, 1, dc + 1, random: ten) == CreatureRules.SaveSucceeded) dc++;   // the highest a 10 makes
        Arm(c, 2, ForkOnceBonus.Save);
        // Three short: two more would not do, so it is kept.
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 3, random: ten));
        Assert.Equal(2, ForkOnceBonus.Armed(w, c, ForkOnceBonus.Save));
        // A natural 1 fails whatever is added.
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, 2, random: one));
        Assert.Equal(2, ForkOnceBonus.Armed(w, c, ForkOnceBonus.Save));
        // A roll that succeeds by itself does not use it.
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, c, 1, dc, random: ten));
        Assert.Equal(2, ForkOnceBonus.Armed(w, c, ForkOnceBonus.Save));
        // Two short: it makes the save, and is gone.
        Assert.Equal(CreatureRules.SaveSucceeded, CreatureRules.RollSave(w, c, 1, dc + 2, random: ten));
        Assert.Equal(0, ForkOnceBonus.Armed(w, c, ForkOnceBonus.Save));
        Assert.Equal(ForkOnceBonus.Save, c.Locals.Ints.GetValueOrDefault(ForkOnceBonus.Used));
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 2, random: ten));
        // Armed for attacks only, a save does not take it; under the classic rules nothing does.
        Arm(c, 2, ForkOnceBonus.Attack);
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 2, random: ten));
        Arm(c, 2, ForkOnceBonus.Save);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(CreatureRules.SaveFailed, CreatureRules.RollSave(w, c, 1, dc + 2, random: ten));
    }

    [DataFact]
    public void InitiativeAddsItOnceForOneEntryIntoCombat()
    {
        var (w, c) = Make();
        var combat = w.System<CombatSystem>();
        int plain = combat.InitiativeModifier(c);
        Arm(c, 2, ForkOnceBonus.Initiative | ForkOnceBonus.Attack);
        Assert.Equal(plain + 2, combat.InitiativeModifier(c));
        Assert.Equal(0, ForkOnceBonus.Armed(w, c, ForkOnceBonus.Attack));
        Assert.Equal(plain + 2, combat.InitiativeModifier(c));   // the same entry: the same number
        for (int i = 0; i < 15; i++) w.Step(0.1f);
        Assert.Equal(plain, combat.InitiativeModifier(c));
    }

    [DataFact]
    public void TheNextCheckOfANamedSkillGetsTheDeclaredBonus()
    {
        var (w, c) = Make();
        var skills = w.System<SkillSystem>();
        const int Lore = 7, Spot = 17;
        int lore = skills.Check(c, Lore, 0).Bonus;
        c.Locals.Ints[ForkOnceBonus.SkillBonus] = 2;
        c.Locals.Strings[ForkOnceBonus.SkillList] = "7, 14";
        int spot = skills.Check(c, Spot, 0).Bonus;
        Assert.Equal(2, c.Locals.Ints.GetValueOrDefault(ForkOnceBonus.SkillBonus));   // not one of the skills named
        Assert.Equal(lore + 2, skills.Check(c, Lore, 0).Bonus);
        Assert.Equal(lore, skills.Check(c, Lore, 0).Bonus);
        Assert.False(c.Locals.Strings.ContainsKey(ForkOnceBonus.SkillList));
        Assert.Equal(spot, skills.Check(c, Spot, 0).Bonus);
    }

    [DataFact]
    public void AnExtraSwiftActionLastsTheRound()
    {
        var (w, c) = Make();
        c.InCombat = true;
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        Assert.NotNull(TurnEconomy.Check(w, c, TurnEconomy.Swift, true));
        c.Locals.Ints[TurnEconomy.ExtraSwift] = 1;
        Assert.Null(TurnEconomy.Check(w, c, TurnEconomy.Swift, true));
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        Assert.Equal(1, c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraSwiftUsed));
        Assert.NotNull(TurnEconomy.Check(w, c, TurnEconomy.Swift, true));
        c.Locals.Ints[TurnEconomy.ExtraSwift] = 1;
        TurnEconomy.NewRound(c);
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraSwift));
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraSwiftUsed));
    }
}
