using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 763: the way to the legendary locations that every module has.</summary>
public class ForkLegendTravelTests
{
    [DataFact]
    public void TravelTakesThemIntoTheEnginesSceneAndBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("leg763");
        src.Set(ResKey.Of("fork_legendloc", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Id Label Name MinLevel Prereq Method Hours Minutes Check NoTake10 Charge Grant Duration Cap Trial\n" +
            "0 spire Spire **** 1 **** script **** **** **** 0 none bonus:Skill.12:2 **** 0 chance:2:99\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Climber").Item1.Creature!;
        var legends = w.System<ForkLegendLoc>();
        var home = pc.Area!;

        Assert.Equal("unknown", legends.Travel(pc, "nowhere"));
        Assert.Equal("not-inside", legends.Return(pc));
        Assert.Equal("", legends.Travel(pc, "spire"));
        Assert.Equal("spire", ForkLegendLoc.Inside(pc));
        Assert.NotSame(home, pc.Area);
        Assert.Equal("inside", legends.TravelWhy(pc, "spire"));
        Assert.True(legends.Trial(pc));                          // a die of 2 never shows 99: passed
        Assert.True(ForkLegendLoc.Earned(w, pc, "spire"));
        Assert.False(legends.TrialOpen(pc));
        Assert.Equal("", legends.Return(pc));
        Assert.Equal("", ForkLegendLoc.Inside(pc));
        Assert.Same(home, pc.Area);
    }

    [DataFact]
    public void TheEnginesNineScenesLoadWithTheirEntry()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        ForkLegendLoc.EnsureScenes(w);
        foreach (var name in new[] { "buss", "crown", "thief", "frog", "heward", "spire", "wyrm", "shell", "otyugh" })
        {
            var area = AreaInstancing.Create(w, "ow_leg_" + name, "T_" + name, name);
            Assert.NotNull(area);
            Assert.Contains(area!.Objects, o => o.Tag == ForkLegendLoc.EntryTag);
            AreaInstancing.Destroy(w, area);
        }
    }
}
