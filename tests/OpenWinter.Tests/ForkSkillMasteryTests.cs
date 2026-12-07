using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 605: Skill Mastery the player picks (fork_skillmastery).</summary>
public class ForkSkillMasteryTests
{
    const int Feat = 39071, DelverFeat = 39072;

    [DataFact]
    public void ThePlayerPicksThreePlusIntSkillsAndTakesTenOnThem()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Mastermind").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r605m");
        source.Set(ResKey.Of(ForkSkillMastery.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Count AddInt ClassOnly Prefix\r\n0  {Feat} 3 1 0 ****\r\n1  {DelverFeat} 2 0 0 OW_MASTER_SKILL_\r\n"));
        w.Resources.AddFirst(source);
        pc.Abilities[3] = 14;                                                             // +2
        Assert.Equal(0, ForkSkillMastery.Allowed(w, pc, Feat));                          // no feat yet
        pc.Feats.Add(Feat);
        Assert.Equal(5, ForkSkillMastery.Allowed(w, pc, Feat));
        Assert.Contains((Feat, 5), ForkSkillMastery.Owed(w, pc));
        Assert.True(ForkSkillMastery.Ask(w, pc));                                        // a window opened
        Assert.True(ForkSkillMastery.Pick(w, pc, Feat, 4));
        Assert.False(ForkSkillMastery.Pick(w, pc, Feat, 4));                             // not twice
        Assert.True(ForkSkillMastery.Takes(w, pc, 4));
        Assert.False(ForkSkillMastery.Takes(w, pc, 5));
        Assert.True(ForkSkillIf.TakesTen(w, pc, 4));
        Assert.Contains((Feat, 4), ForkSkillMastery.Owed(w, pc));
        for (int s = 5; s < 9; s++) Assert.True(ForkSkillMastery.Pick(w, pc, Feat, s));
        Assert.False(ForkSkillMastery.Pick(w, pc, Feat, 9));                             // all five are made
        Assert.Empty(ForkSkillMastery.Owed(w, pc));
        pc.Feats.Remove(Feat);
        Assert.False(ForkSkillMastery.Takes(w, pc, 4));                                  // the feat goes, the take-10 goes
    }

    [DataFact]
    public void APrefixRowAlsoSetsTheDelversOwnLocal()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Delver").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r605d");
        source.Set(ResKey.Of(ForkSkillMastery.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Count AddInt ClassOnly Prefix\r\n0  {DelverFeat} 2 0 0 OW_MASTER_SKILL_\r\n"));
        w.Resources.AddFirst(source);
        pc.Feats.Add(DelverFeat);
        Assert.True(ForkSkillMastery.Pick(w, pc, DelverFeat, 7));
        Assert.Equal(1, pc.Locals.Ints["OW_MASTER_SKILL_7"]);
    }
}
