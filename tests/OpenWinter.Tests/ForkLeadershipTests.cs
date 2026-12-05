using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 434: the Leadership feat's cohort and followers as a sub-rule that is off unless chosen.</summary>
public class ForkLeadershipTests
{
    [Fact]
    public void TheTableIsTheBook()
    {
        Assert.Equal(7, ForkLeadership.CohortLevel(10));
        Assert.Equal(0, ForkLeadership.CohortLevel(1));
        Assert.Equal(17, ForkLeadership.CohortLevel(30));
        Assert.Equal(5, ForkLeadership.FollowerSlots(10, 1));
        Assert.Equal(0, ForkLeadership.FollowerSlots(10, 2));
        Assert.Equal(135, ForkLeadership.FollowerSlots(25, 1));
        Assert.Equal(7, ForkLeadership.FollowerSlots(25, 3));
        Assert.Equal(1, ForkLeadership.FollowerSlots(13, 2));
    }

    static Creature Hench(World w, Creature pc, int level)
    {
        var h = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(h, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        CreatureRules.CreatureSize(w, h);
        h.Classes[0].Level = level;
        return h;
    }

    [DataFact]
    public void ACohortAndFollowersByTheTableWhenTheRuleIsPlayed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Leader");
        var w = f.Server.World; var pc = session.Creature!;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        CreatureRules.CreatureSize(w, pc);
        pc.Classes[0].Level = 8;
        pc.Locals.Ints[ForkLeadership.FeatLocal] = 1;
        int cha = CreatureRules.AbilityModifier(w, pc, NwRules.AbilityCha);
        // the score is level + Charisma modifier
        Assert.Equal(8 + cha, ForkLeadership.Score(w, pc));
        Assert.False(ForkLeadership.Applies(w, pc));                            // off unless chosen
        (int off, int off2) = World.PnpWith(w.PnpOff, w.PnpOff2, PnpRule.PartyLeadership, leftOut: false);
        w.Module.Locals.Ints[World.PnpOffVariable] = off; w.Module.Locals.Ints[World.PnpOff2Variable] = off2;
        Assert.True(w.Pnp(PnpRule.PartyLeadership));
        Assert.Equal(61, (int)PnpRule.PartyLeadership);                         // 60 is PartyCarry on zh
        Assert.Equal(1 << 29, w.PnpOff2 & (1 << 29));                            // its bit in OW_PNP_OFF2 is set to play it
        Assert.Equal(0, w.PnpOff2 & (1 << 28));
        Assert.True(ForkLeadership.Applies(w, pc));
        pc.Locals.Ints.Remove(ForkLeadership.FeatLocal);
        Assert.False(ForkLeadership.Applies(w, pc));                            // no feat
        pc.Locals.Ints[ForkLeadership.FeatLocal] = 1;

        // fix the score at 10 whatever the Charisma: level 8 with +2
        pc.Classes[0].Level = 10 - cha;
        Assert.Equal(10, ForkLeadership.Score(w, pc));
        var big = Hench(w, pc, 8);
        Assert.False(ForkLeadership.Admit(w, pc, big));                         // above the cohort level 7 and above level 5 for a follower
        var cohort = Hench(w, pc, 7);
        Assert.True(ForkLeadership.Admit(w, pc, cohort));
        AssociateService.Add(w, pc, cohort, AssociateService.Henchman);
        Assert.False(ForkLeadership.IsFollower(cohort));
        var followers = new List<Creature>();
        for (int i = 0; i < 5; i++)
        {
            var h = Hench(w, pc, 1);
            Assert.True(ForkLeadership.Admit(w, pc, h));
            Assert.True(ForkLeadership.IsFollower(h));
            AssociateService.Add(w, pc, h, AssociateService.Henchman);
            followers.Add(h);
        }
        Assert.False(ForkLeadership.Admit(w, pc, Hench(w, pc, 1)));            // the sixth level 1 follower
        Assert.Equal(0, HenchmanLevels.LevelUp(w, followers[0], HenchmanLevels.ClassInvalid, false, 0));   // followers gain no levels

        w.Module.Locals.Ints[ForkLeadership.MaxLocal] = 3;
        Assert.False(ForkLeadership.Admit(w, pc, Hench(w, pc, 1)));            // the company is already larger than 3
    }
}
