using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 671: a true dragon's steps that raise only its level adjustment.</summary>
public class ForkRequest671Tests
{
    [DataFact]
    public void AStarStepRaisesOnlyTheLevelAdjustment()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Wyrm");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("dragon la");
        source.Set(ResKey.Of(ForkDragons.LaTable, ResType.TwoDA), Encoding.ASCII.GetBytes(
            ($"2DA V2.0\n\n  Race Step HD LA Star Years\n0 {pc.Race} 0 4 3 0 0\n1 {pc.Race} 1 5 3 0 2\n2 {pc.Race} 2 5 4 1 4\n3 {pc.Race} 3 6 4 0 6\n").Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = ForkDragons.DragonClass, Level = 4 });
        Assert.Equal(3, ForkLevelAdjustment.Of(w, pc));
        Assert.False(ForkDragons.NextIsStar(w, pc));
        pc.Classes[0].Level = 5;
        Assert.True(ForkDragons.NextIsStar(w, pc));
        Assert.Equal(3, ForkLevelAdjustment.Of(w, pc));
        int before = CreatureRules.NextLevelXP(w, pc);
        var choice = new LevelChoice { Class = ForkDragons.DragonClass };
        var plan = ProgressionRules.Plan(w, pc, choice, player: false);
        Assert.True(plan.LaOnly);
        Assert.Equal(0, LevelApplier.Apply(w, pc, choice, plan));
        Assert.Equal(5, pc.Classes[0].Level);
        Assert.Equal(4, ForkLevelAdjustment.Of(w, pc));
        Assert.True(CreatureRules.NextLevelXP(w, pc) > before);
        Assert.False(ForkDragons.NextIsStar(w, pc));
        pc.Classes[0].Level = 9;
        Assert.Equal(4, ForkLevelAdjustment.Of(w, pc));      // past the table: the last one stays
    }
}
