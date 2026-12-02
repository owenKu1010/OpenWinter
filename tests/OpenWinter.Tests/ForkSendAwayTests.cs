using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>World.SendAway (request 93): a creature away for a while, unseen and unharmed, and back when it is up.</summary>
public class ForkSendAwayTests
{
    static (World W, Area A) Make()
    {
        var w = new World(new ResMan(new GamePaths("", "")));
        var a = new Area { ResRef = "away", Tag = "AWAY", Width = 3, Height = 3 };
        w.Register(a);
        w.Areas.Add(a);
        a.Walkmesh.Add(new(0, 0, 0), new(30, 0, 0), new(30, 30, 0), 4, true);
        a.Walkmesh.Add(new(0, 0, 0), new(30, 30, 0), new(0, 30, 0), 4, true);
        return (w, a);
    }

    static Creature Npc(World w, Area a)
    {
        var c = new Creature { Template = new GffStruct(), CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(c);
        w.AddToArea(c, a, new Vector3(15, 15, 0), 0);
        return c;
    }

    static void Run(World w, float seconds)
    {
        var s = w.System<ForkSendAwaySystem>();
        for (float t = 0; t < seconds; t += 0.25f) s.Step(0.25f);
    }

    [Fact]
    public void AwayForAWhileThenBackWhereItStood()
    {
        var (w, a) = Make();
        var c = Npc(w, a);
        Assert.True(w.SendAway(c, 3));
        Assert.True(c.SentAway);
        Assert.True(c.Plot);
        Assert.Same(a, c.Area);
        Run(w, 2);
        Assert.True(c.SentAway);
        Assert.InRange(ForkSendAwaySystem.Left(c), 0.5f, 1.5f);
        Run(w, 1.5f);
        Assert.False(c.SentAway);
        Assert.False(c.Plot);                                    // put back as it was
        Assert.Equal(0, ForkSendAwaySystem.Left(c));
        Assert.Equal(new Vector3(15, 15, 0), c.Position);
    }

    [Fact]
    public void APlotCreatureStaysPlotAndComeBackEndsItEarly()
    {
        var (w, a) = Make();
        var c = Npc(w, a);
        c.Plot = true;
        w.SendAway(c, 60);
        w.SendAway(c, 90);                                       // again: the time is set anew
        Assert.Equal(90, ForkSendAwaySystem.Left(c));
        var s = w.System<ForkSendAwaySystem>();
        Assert.True(s.Return(c));
        Assert.False(s.Return(c));
        Assert.True(c.Plot);
        Assert.False(c.SentAway);
    }

    [Fact]
    public void NotTheDeadNorWithoutTime()
    {
        var (w, a) = Make();
        var c = Npc(w, a);
        Assert.False(w.SendAway(c, 0));
        Assert.False(w.SendAway(a, 5));
        c.CurrentHitPoints = -20;
        c.IsDead = true;
        Assert.False(w.SendAway(c, 5));
    }

    /// <summary>A creature away in a saved game (or a player's character) is away again as it comes in, for the rest of the time.</summary>
    [Fact]
    public void AwayIsKeptInTheCreaturesVariables()
    {
        var (w, a) = Make();
        var c = Npc(w, a);
        c.Locals.Floats[ForkSendAwaySystem.LeftLocal] = 2;
        c.Locals.Ints["OW_AWAY_PLOT"] = 1;                       // internal: not plot before
        c.Plot = true;
        Assert.False(c.SentAway);
        Run(w, 0.5f);                                            // the scan finds it
        Assert.True(c.SentAway);
        Run(w, 2);
        Assert.False(c.SentAway);
        Assert.False(c.Plot);
    }

    [Fact]
    public void ItCantActWhileAway()
    {
        var (w, a) = Make();
        var c = Npc(w, a);
        w.SendAway(c, 5);
        c.MoveDirection = new Vector3(1, 0, 0);
        Run(w, 0.25f);
        Assert.Equal(Vector3.Zero, c.MoveDirection);
    }
}
