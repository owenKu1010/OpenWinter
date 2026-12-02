using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 256: acting first next round, and turning an area back a round.</summary>
public class ForkTimeRewindTests
{
    [Fact]
    public void OneMovedToTheFrontActsFirstFromTheNextRoundOn()
    {
        var o = new ForkTurnOrder();
        o.Start(new[] { (1u, 0, true), (2u, 5, true), (3u, 2, true) }, new ScriptedDice(1, 12, 10, 18));   // 12, 15, 20: 3, 2, 1
        Assert.Equal(3u, o.NextTurn()!.Id);
        o.EndTurn();
        Assert.Equal(2u, o.NextTurn()!.Id);
        o.EndTurn();
        Assert.Equal(1u, o.NextTurn(id => id == 1)!.Id);   // the rest of this round goes as it was
        o.EndTurn();
        Assert.Equal(1u, o.NextTurn(id => id == 1)!.Id);   // a new round: it is at the head
        Assert.True(o.Find(1)!.Total > o.Find(3)!.Total);
        o.EndTurn();
        Assert.Equal(3u, o.NextTurn()!.Id);
        o.EndTurn();
        Assert.Equal(2u, o.NextTurn()!.Id);
        o.EndTurn();
        Assert.Equal(1u, o.NextTurn()!.Id);                // and stays there
    }

    [DataFact]
    public void TheLocalIsTakenWhenANewRoundBegins()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Rewind");
        var w = f.Server.World;
        var c = session.Creature!;
        Assert.True(ForkTurnBased.ActNext(w, c));
        Assert.Equal(1, c.Locals.Ints[ForkTurnBased.ActNextLocal]);
        Assert.True(ForkTurnBased.ActNext(w, c, false));
        Assert.False(c.Locals.Ints.ContainsKey(ForkTurnBased.ActNextLocal));
    }

    [DataFact]
    public void AnAreaGoesBackToHowItWasARoundAgo()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Rewind");
        var w = f.Server.World;
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        var pc = session.Creature!;
        var foe = new Creature { MaxHitPoints = 20, CurrentHitPoints = 20 };
        CreatureRules.EnsureInit(w, foe);
        w.Register(foe);
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 20;
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Ints = { [0] = 2 }, Tag = "before" }, k.Temporary, foe, 60);
        var where = foe.Position;
        var rewind = w.System<ForkTimeRewind>();

        Assert.Equal(0, rewind.Rewind(pc.Area));           // nothing noted yet
        Assert.True(rewind.Snapshot(pc.Area));

        w.Jump(foe, new Location(pc.Area!.Id, pc.Position + new Vector3(8, 0, 0), 0));
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_AC_DECREASE"], Ints = { [0] = 2 }, Tag = "after" }, k.Permanent, foe, 0);
        foreach (var e in foe.Effects.Where(e => e.Tag == "before").ToList()) effects.RemoveOnly(foe, e);
        HitPoints.Damage(w, foe, GameObject.InvalidId, 50, k["DAMAGE_TYPE_MAGICAL"]);
        Assert.True(foe.IsDead);

        Assert.True(rewind.Rewind(pc.Area) >= 2);
        Assert.False(foe.IsDead);
        Assert.Equal(20, foe.CurrentHitPoints);
        Assert.True(Vector3.Distance(where, foe.Position) < 1.5f);
        Assert.Contains(foe.Effects, e => e.Tag == "before" && e.ExpiresAt > w.RuleTime + 50);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == "after");
    }
}
