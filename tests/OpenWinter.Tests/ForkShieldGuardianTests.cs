using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 431: the shield guardian and its amulet.</summary>
public class ForkShieldGuardianTests
{
    const int Amulet = 12, NeckSlot = 1;

    static (ForkManeuversTests.Scene S, Creature Golem, Item Amulet) Bound()
    {
        var s = new ForkManeuversTests.Scene();
        var golem = s.Foe(1.5f, 0);
        var amulet = s.Make(Amulet);
        s.W.Register(amulet);
        amulet.Locals.Ints[ForkShieldGuardian.GolemLocal] = (int)golem.Id;
        golem.Locals.Ints[ForkShieldGuardian.AmuletLocal] = (int)amulet.Id;
        return (s, golem, amulet);
    }

    [DataFact]
    public void TheWearerIsWhoWearsTheAmuletAndTheGuardianTakesHalfTheirDamage()
    {
        var (s, golem, amulet) = Bound();
        using var _ = s;
        Assert.Null(ForkShieldGuardian.WearerOf(s.W, golem));                       // not worn
        s.Give(s.Pc, NeckSlot, amulet);
        Assert.Same(s.Pc, ForkShieldGuardian.WearerOf(s.W, golem));
        golem.MaxHitPoints = golem.CurrentHitPoints = 100;
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 100;
        Assert.Equal(1, ForkShieldGuardian.Shield(s.W, golem, true));
        HitPoints.Damage(s.W, s.Pc, golem.Id, 20, 8 /* magical */);
        Assert.Equal(90, golem.CurrentHitPoints);                                    // half went to the guardian
        Assert.Equal(90, s.Pc.CurrentHitPoints);
        Assert.Equal(1, ForkShieldGuardian.Shield(s.W, golem, false));
        HitPoints.Damage(s.W, s.Pc, golem.Id, 20, 8);
        Assert.Equal(90, golem.CurrentHitPoints);
        Assert.Equal(70, s.Pc.CurrentHitPoints);
        s.Classic();
        Assert.Equal(-1, ForkShieldGuardian.Shield(s.W, golem, true));
    }

    [DataFact]
    public void ALostAmuletStopsTheGuardianAndANewOneStartsItAgain()
    {
        var (s, golem, amulet) = Bound();
        using var _ = s;
        var step = s.W.System<ForkShieldGuardian>();
        golem.Actions.Add(new MoveAction { Target = new System.Numerics.Vector3(5, 5, 0) });
        s.W.Destroy(amulet);
        step.Step(2f);
        Assert.Equal(1, golem.Locals.Ints.GetValueOrDefault(ForkShieldGuardian.StoppedLocal));
        Assert.Empty(golem.Actions);
        var fresh = s.Make(Amulet);
        s.W.Register(fresh);
        fresh.Locals.Ints[ForkShieldGuardian.GolemLocal] = (int)golem.Id;
        step.Step(2f);
        Assert.False(golem.Locals.Ints.ContainsKey(ForkShieldGuardian.StoppedLocal));
        Assert.Equal((int)fresh.Id, golem.Locals.Ints[ForkShieldGuardian.AmuletLocal]);
    }

    [DataFact]
    public void ItKeepsOneSpellOfFourthLevelOrLessAtATime()
    {
        var (s, golem, _) = Bound();
        using var _ = s;
        var spells = s.W.Resources.TwoDA("spells");
        int low = Enumerable.Range(0, spells.RowCount).First(i => spells.GetInt(i, "Innate", 99) is >= 1 and <= 4);
        int high = Enumerable.Range(0, spells.RowCount).First(i => spells.GetInt(i, "Innate", 0) >= 5);
        Assert.Equal(0, ForkShieldGuardian.Store(s.W, golem, high, 10, 14));
        Assert.Equal(1, ForkShieldGuardian.Store(s.W, golem, low, 10, 14));
        Assert.Equal(0, ForkShieldGuardian.Store(s.W, golem, low, 10, 14));        // it holds one
        Assert.Equal(0, ForkShieldGuardian.Release(s.W, golem, null));
        Assert.Equal(-2, ForkShieldGuardian.Store(s.W, s.Pc, low, 10, 14));       // not a guardian
    }
}
