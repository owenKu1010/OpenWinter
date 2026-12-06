using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Moving fast on ice asks for a Balance check, or the creature falls (request 91 and 124).</summary>
public class ForkIceBalanceTests
{
    static (World, Creature) Make(string tileset = "tti01")
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var a = new Area { ResRef = "ice", Tileset = tileset };
        w.Register(a);
        w.Areas.Add(a);
        var c = new Creature { Race = 6 };
        c.Abilities[NwRules.AbilityCon] = 10;
        c.BaseHitPoints = c.MaxHitPoints = c.CurrentHitPoints = 50;
        c.RunRate = 4f; c.WalkRate = 2f;
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        CreatureRules.SyncHitPoints(w, c);
        c.Speed = 4f;
        return (w, c);
    }

    [DataFact]
    public void RunningOnIceFailsTheCheckAndFalls()
    {
        var (w, c) = Make();
        var ice = w.System<ForkIceBalance>();
        Assert.Equal(0, ice.Check(c, _ => 0));   // 1 + rank < 10
        Assert.True(ForkProne.Prone(c));
    }

    [DataFact]
    public void ARollThatBeatsTheDcKeepsItsFeetAndTheDcCanBeMoved()
    {
        var (w, c) = Make();
        var ice = w.System<ForkIceBalance>();
        Assert.Equal(1, ice.Check(c, _ => 19));
        Assert.False(ForkProne.Prone(c));
        w.Module.Locals.Ints[ForkIceBalance.DcLocal] = 30;
        Assert.Equal(0, ice.Check(c, _ => 19));
    }

    [DataFact]
    public void IceWalkWalkingOtherGroundAndClassicNeedNoCheck()
    {
        var (w, c) = Make();
        var ice = w.System<ForkIceBalance>();
        c.Locals.Ints[ForkIceBalance.WalkLocal] = 1;
        Assert.Equal(-1, ice.Check(c, _ => 0));
        c.Locals.Ints[ForkIceBalance.WalkLocal] = 0;
        c.WalkRequested = true;
        Assert.Equal(-1, ice.Check(c, _ => 0));   // at most half speed
        c.WalkRequested = false;
        c.Speed = 0;
        Assert.Equal(-1, ice.Check(c, _ => 0));   // standing
        c.Speed = 4f;
        var (w2, d) = Make("ttd01");
        Assert.Equal(-1, w2.System<ForkIceBalance>().Check(d, _ => 0));   // desert
        Assert.False(ForkProne.Prone(d));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(-1, ice.Check(c, _ => 0));
    }
}
