using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 665: the shared life pool of linked constructs.</summary>
public class ForkRequest665Tests
{
    [DataFact]
    public void LinkedCreaturesSplitDamageAndDieTogether()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Pool");
        var w = f.Server.World;
        var pc = session.Creature!;
        var a = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(a, pc.Area!, pc.Position, 0);
        var b = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(b, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        foreach (var c in new[] { a, b })
        {
            CreatureRules.EnsureInit(w, c);
            c.Locals.Strings[ForkConstructTricks.PoolLocal] = "scourge";
            c.MaxHitPoints = c.CurrentHitPoints = 20;
        }
        Assert.Equal(15, ForkConstructTricks.Share(w, a, 10, pc.Id));
        Assert.Equal(15, b.CurrentHitPoints);
        a.CurrentHitPoints = 15;
        Assert.True(ForkConstructTricks.Share(w, a, 40, pc.Id) <= 0);
        w.Step(0.1f);
        Assert.True(b.IsDead);
    }
}
