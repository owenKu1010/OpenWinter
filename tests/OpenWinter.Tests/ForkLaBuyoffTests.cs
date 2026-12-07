using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Buying off level adjustment (<see cref="ForkLaBuyoff"/>; Unearthed Arcana).</summary>
public class ForkLaBuyoffTests
{
    [Theory]
    [InlineData(1, 0, 3)]
    [InlineData(2, 0, 6)]
    [InlineData(2, 1, 9)]
    [InlineData(3, 0, 9)]
    [InlineData(3, 1, 15)]
    [InlineData(3, 2, 18)]
    [InlineData(5, 4, 45)]
    public void TheStepsAreTheBooks(int start, int bought, int needed) => Assert.Equal(needed, ForkLaBuyoff.Needed(start, bought));

    static ForkManeuversTests.Scene Adjusted(int la, int level, int xp)
    {
        var s = new ForkManeuversTests.Scene(false);
        ForkTemplates.WritePrc(s.W, s.Pc, ForkTemplates.PrcLaName, la);
        s.Pc.Classes[0].Level = level;
        s.Pc.Experience = xp;
        return s;
    }

    [DataFact]
    public void BuyingSpendsTheExperienceAndLowersTheAdjustment()
    {
        // The book's gnoll: the third class level with two racial Hit Dice and +1 pays (6 - 1) x 1000; here 5 levels and +1.
        using var s = Adjusted(1, 5, 15000);
        var before = ForkLaBuyoff.Info(s.W, s.Pc);
        Assert.Equal((1, 3, 5000, ""), (before.La, before.Needed, before.Cost, before.Why));
        Assert.True(ForkLaBuyoff.Buy(s.W, s.Pc));
        Assert.Equal(10000, s.Pc.Experience);
        Assert.Equal(1, ForkTemplates.ReadPrc(s.W, s.Pc, ForkLaBuyoff.CountName));
        Assert.Equal(10000, ForkTemplates.ReadPrc(s.W, s.Pc, ForkLaBuyoff.LastXpName));
        Assert.Equal((0, ForkLaBuyoff.NoAdjustment), (ForkLaBuyoff.Info(s.W, s.Pc).La, ForkLaBuyoff.Info(s.W, s.Pc).Why));
        Assert.False(ForkLaBuyoff.Buy(s.W, s.Pc));
        Assert.Equal(10000, s.Pc.Experience);
    }

    [DataFact]
    public void TheSecondStepWaitsForMoreClassLevels()
    {
        using var s = Adjusted(2, 8, 100000);
        Assert.True(ForkLaBuyoff.Buy(s.W, s.Pc));
        var next = ForkLaBuyoff.Info(s.W, s.Pc);
        Assert.Equal((1, 9, ForkLaBuyoff.ShortLevels), (next.La, next.Needed, next.Why));
        s.Pc.Classes[0].Level = 9;
        Assert.True(ForkLaBuyoff.Buy(s.W, s.Pc));
    }

    [DataFact]
    public void TooLittleExperienceBuysNothing()
    {
        using var s = Adjusted(1, 3, 2999);
        Assert.Equal(ForkLaBuyoff.ShortXp, ForkLaBuyoff.Info(s.W, s.Pc).Why);
        Assert.False(ForkLaBuyoff.Buy(s.W, s.Pc));
        Assert.Equal(2999, s.Pc.Experience);
    }

    [DataFact]
    public void ThePrcVersionLeavesItToItsConversation()
    {
        using var s = Adjusted(1, 5, 15000);
        s.W.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.LaBuyoff)] = ForkSystems.Prc;
        Assert.Null(ForkLaBuyoff.Describe(s.W, s.Pc));
        Assert.False(ForkLaBuyoff.Buy(s.W, s.Pc));
        Assert.Equal(15000, s.Pc.Experience);
    }
}
