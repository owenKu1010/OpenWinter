using System.Reflection;
using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 446: a silver dragon's cloud walking (OW_CLOUD_WALK).</summary>
public class ForkCloudWalkTests
{
    static void Pass(EffectSystem fx, AreaOfEffect aoe, World w) =>
        typeof(EffectSystem).GetMethod("StepAreaOfEffect", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(fx, [aoe, w.Time, false]);

    static (World W, Creature Pc, Creature Other, AreaOfEffect Cloud, EffectSystem Fx) Cloud(ModuleTransitionTests.Fixture f, int row = 2)
    {
        var (session, _) = f.Join("Walker");
        var w = f.Server.World; var pc = session.Creature!;
        CreatureRules.EnsureInit(w, pc);
        var other = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(other, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        fx.ApplyAtLocation(new Effect { Type = k.AreaOfEffect, Ints = [row], Creator = pc.Id }, k.Temporary, pc.Location, 60);
        var aoe = pc.Area!.Objects.OfType<AreaOfEffect>().Single();
        return (w, pc, other, aoe, fx);
    }

    [DataFact]
    public void ACloudWalkerStandsOnACloudAndIsNotInIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, other, aoe, fx) = Cloud(f);
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        Assert.True(ForkCloudWalk.IsCloud(w, aoe));                              // VFX_PER_FOGSTINK
        pc.Locals.Ints[ForkCloudWalk.Local] = 1;
        Pass(fx, aoe, w);
        Assert.DoesNotContain(pc.Id, aoe.Inside);                                // none of its scripts see it
        Assert.Contains(other.Id, aoe.Inside);                                   // anyone else is in it
        Assert.True(ForkCloudWalk.Standing(pc));
        Assert.True(CreatureRules.IsFlying(pc));                                 // a foot over what is under the cloud
        Assert.False(ForkCloudWalk.Standing(other));
        pc.Locals.Ints[ForkCloudWalk.Local] = 0;                                 // switched off at will
        Pass(fx, aoe, w);
        Assert.False(ForkCloudWalk.Standing(pc));
        Assert.False(CreatureRules.IsFlying(pc));
        pc.Locals.Ints[ForkCloudWalk.Local] = 1;
        Pass(fx, aoe, w);
        Assert.True(ForkCloudWalk.Standing(pc));
        w.Destroy(aoe);                                                          // the cloud goes: it stands on the ground again
        Assert.False(ForkCloudWalk.Standing(pc));
    }

    [DataFact]
    public void ACloudWalkerIsStillHiddenByTheFogItStandsOnButNotByAPoisonousCloud()
    {
        using var f = new ModuleTransitionTests.Fixture();
        using var g = new ModuleTransitionTests.Fixture();
        var t = f.Server.World.Resources.TwoDA("vfx_persistent");
        int fog = Enumerable.Range(0, t.RowCount).FirstOrDefault(r => t.Get(r, "LABEL") is var l && (l.Contains("MIST", StringComparison.OrdinalIgnoreCase) || l.Contains("FOG", StringComparison.OrdinalIgnoreCase)) && !l.Contains("STINK", StringComparison.OrdinalIgnoreCase) && !l.Contains("DEATH", StringComparison.OrdinalIgnoreCase) && !l.Contains("POISON", StringComparison.OrdinalIgnoreCase), -1);
        Assert.True(fog >= 0, string.Join(",", Enumerable.Range(0, t.RowCount).Select(r => t.Get(r, "LABEL"))));
        var (w, pc, _, aoe, fx) = Cloud(f, fog);
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        pc.Locals.Ints[ForkCloudWalk.Local] = 1;
        Pass(fx, aoe, w);
        Assert.True(ForkCloudWalk.IsCloud(w, aoe));
        Assert.True(ForkCloudWalk.Standing(pc), $"row {fog} {t.Get(fog, "LABEL")}");
        Assert.InRange(ForkCloudWalk.Cover(w, pc), 20, 50);                      // it treads on the mist, and is in it to the eye
        pc.Locals.Ints[ForkCloudWalk.Local] = 0;
        Pass(fx, aoe, w);
        Assert.Equal(0, ForkCloudWalk.Cover(w, pc));                             // anyone else is concealed by the cloud's own effect, not this
        var (w2, pc2, _, aoe2, fx2) = Cloud(g, 2);                               // the stinking cloud
        w2.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        pc2.Locals.Ints[ForkCloudWalk.Local] = 1;
        Pass(fx2, aoe2, w2);
        Assert.Equal(0, ForkCloudWalk.Cover(w2, pc2));
    }

    [DataFact]
    public void OnlyCloudsAreWalkedOnAndTheClassicRulesChangeNothing()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _, aoe, fx) = Cloud(f);
        pc.Locals.Ints[ForkCloudWalk.Local] = 1;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Pass(fx, aoe, w);
        Assert.False(ForkCloudWalk.Standing(pc));                                // classic: nothing new
        Assert.Contains(pc.Id, aoe.Inside);
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        var src = new OpenWinter.Game.Persistence.MemorySource("cloud446");
        var table = w.Resources.TwoDA("vfx_persistent");
        Assert.False(ForkCloudWalk.IsCloud(w, new AreaOfEffect { AoeId = -1 }));
        // a row not named a cloud, then marked one by the Cloud column
        int plain = Enumerable.Range(0, table.RowCount).First(r => table.Get(r, "LABEL").Length > 0 && !new[] { "FOG", "CLOUD", "MIST", "SMOKE" }.Any(x => table.Get(r, "LABEL").Contains(x, StringComparison.OrdinalIgnoreCase)));
        Assert.False(ForkCloudWalk.IsCloud(w, new AreaOfEffect { AoeId = plain }));
    }
}
