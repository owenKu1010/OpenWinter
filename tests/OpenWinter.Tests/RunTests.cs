using OpenWinter.Net;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The running mode (tabletop rules): speed, Dexterity, the Constitution limit and the rest after it.</summary>
public class RunTests
{
    [DataFact]
    public void RunningIsFasterLosesDexAndTires()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Runner");
        var pc = session.Creature!;
        pc.Feats.Remove(1);
        pc.Abilities[NwRules.AbilityCon] = 10;

        Assert.Equal(1f, ForkRun.SpeedFactor(w, pc));
        Assert.True(ForkRun.Set(w, pc, true));
        Assert.True(ForkRun.On(pc));
        int multiple = ForkRun.Multiple(w, pc);
        Assert.InRange(multiple, 3, 4);                                // four times, three in heavy armour
        Assert.Equal(multiple / 2f, ForkRun.SpeedFactor(w, pc));       // NWN's ordinary move is a double move
        pc.Mode = MovementMode.Run;
        Assert.True(ForkRun.LosesDex(w, pc));

        var source = new MemorySource("run");
        source.Set(ResKey.Of(ForkFeatGifts.Table, ResType.TwoDA),
            Encoding.UTF8.GetBytes("2DA V2.0||   Feat Run RunCheck|0 1 1 4|".Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Feats.Add(1);
        Assert.Equal(multiple + 1, ForkRun.Multiple(w, pc));           // Run: one more
        Assert.False(ForkRun.LosesDex(w, pc));
        pc.Feats.Remove(1);

        var dice = ForkRun.Dice;
        try
        {
            ForkRun.Dice = () => 1;
            int con = CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon);
            for (int r = 0; r < con; r++) ForkRun.Moved(w, pc, 6f, walking: false);  // as many rounds as the Constitution score
            Assert.True(ForkRun.On(pc));
            ForkRun.Moved(w, pc, 6f, walking: false);                                // then a check, failed
            Assert.False(ForkRun.On(pc));
            Assert.NotNull(ForkRun.Refusal(w, pc));                                  // a minute's rest
            Assert.False(ForkRun.Set(w, pc, true));
            pc.Locals.Floats.Remove(ForkRun.RestLocal);
            Assert.True(ForkRun.Set(w, pc, true));
            ForkRun.Stop(w, pc);
            Assert.False(ForkRun.On(pc));
        }
        finally { ForkRun.Dice = dice; }

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.NotNull(ForkRun.Refusal(w, pc));
        Assert.False(ForkRun.Set(w, pc, true));
    }
}
