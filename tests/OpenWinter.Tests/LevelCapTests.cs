using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Levels past 40: their experience, feats and the character sheet.</summary>
public class LevelCapTests
{
    const int Fighter = 4;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Epic");
        return (f, session.Creature!, f.Server.World);
    }

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataTheory]
    [InlineData(20, 190000)]
    [InlineData(21, 210000)]
    [InlineData(30, 435000)]
    [InlineData(40, 780000)]
    [InlineData(41, 820000)]
    [InlineData(100, 4950000)]
    [InlineData(CreatureRules.NoLevelCap, 2145556000)]
    public void ExperienceGoesOnByTheFormula(int level, int xp)
    {
        var (fx, _, w) = Setup(); using var _f = fx;
        Assert.Equal(xp, CreatureRules.XPForLevel(w, level));
        Assert.Equal(level, CreatureRules.LevelForXP(w, xp));
        Assert.Equal(level - 1, CreatureRules.LevelForXP(w, xp - 1));
    }

    [DataFact]
    public void TheTableCountsToLevelTwentyOnly()
    {
        var (fx, _, w) = Setup(); using var _f = fx;
        Table(w, "exptable", "   Level XP\n" + string.Concat(Enumerable.Range(1, 25).Select(l => $"{l - 1}  {l} {(l - 1) * 10}\n")) + "25 26 0xFFFFFFFF\n");
        Assert.Equal(190, CreatureRules.XPForLevel(w, 20));
        Assert.Equal(210000, CreatureRules.XPForLevel(w, 21));
        Assert.Equal(325000, CreatureRules.XPForLevel(w, 26));
        Assert.Equal(int.MaxValue, CreatureRules.XPForLevel(w, CreatureRules.NoLevelCap + 1));
        Table(w, "exptable", "   Level XP\n0 1 0\n1 2 1000\n2 3 0xFFFFFFFF\n");
        Assert.Equal(2, CreatureRules.LevelForXP(w, int.MaxValue));                          // a module's own low cap holds
    }

    [DataFact]
    public void AFighterTakesLevelsPastForty()
    {
        var (fx, pc, w) = Setup(); using var _f = fx;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = 40 });
        pc.Experience = 819999;
        Assert.False(CreatureRules.CanLevelUp(w, pc));
        pc.Experience = 820000;
        Assert.True(CreatureRules.CanLevelUp(w, pc));
        var plan = ProgressionRules.Plan(w, pc, new() { Class = Fighter });
        Assert.DoesNotContain(plan.Errors, e => e.Code == "class");
        Assert.Equal(41, plan.NewClassLevel);
        Assert.Equal(0, plan.GeneralFeatSlots);
        pc.Classes[0].Level = 41;
        Assert.Equal(1, ProgressionRules.Plan(w, pc, new() { Class = Fighter }).GeneralFeatSlots);
        pc.Classes[0].Level = 43;
        Assert.True(ProgressionRules.Plan(w, pc, new() { Class = Fighter }).AbilityIncrease);
    }

    [DataFact]
    public void BonusFeatsGoOnPastTheTable()
    {
        var (fx, _, w) = Setup(); using var _f = fx;
        var name = w.Resources.TwoDA("classes").Get(Fighter, "BonusFeatsTable").ToLowerInvariant();
        Table(w, name, "   Bonus\n" + string.Concat(Enumerable.Range(1, 40).Select(l => $"{l - 1}  {(l % 2 == 0 ? 1 : 0)}\n")));
        Assert.Equal([0, 1, 0, 1], new[] { 41, 42, 43, 100 }.Select(l => ProgressionRules.BonusFeatSlots(w, Fighter, l)));
        Table(w, name, "   Bonus\n" + string.Concat(Enumerable.Range(1, 20).Select(l => $"{l - 1}  {(l % 2 == 0 ? 1 : 0)}\n")));
        Assert.Equal(0, ProgressionRules.BonusFeatSlots(w, Fighter, 22));                    // a class of twenty levels
    }

    [DataFact]
    public void FeatsMarkedNeverAreNotEvenListedAsLocked()
    {
        var (fx, pc, w) = Setup(); using var _f = fx;
        const int DmTool = 1096;
        Assert.True(ProgressionRules.NeverTaken(w, DmTool));
        foreach (int level in new[] { 2, 98, 119 })
        {
            pc.Classes.Clear();
            pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
            var plan = ProgressionRules.Plan(w, pc, new() { Class = Fighter });
            Assert.DoesNotContain(plan.LockedFeatChoices, l => ProgressionRules.NeverTaken(w, l.Feat));
            Assert.DoesNotContain(DmTool, plan.GeneralFeatChoices);
            Assert.DoesNotContain(DmTool, plan.BonusFeatChoices);
        }
        Assert.NotEmpty(ProgressionRules.FeatPrerequisiteErrors(w, pc, DmTool, pc.Feats));
    }
}
