using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 719: a singular enemy, a mind link, extra limbs.</summary>
public sealed class ForkSole719Tests
{
    [Fact]
    public void OnlyTheSingularEnemyHarmsIt()
    {
        using var s = new Scene();
        var aleax = s.Foe(1, 0);
        var other = s.Foe(2, 0);
        aleax.Locals.Objects[ForkSoleFoe.Local] = s.Pc.Id;
        int before = aleax.CurrentHitPoints;
        Assert.Equal(0, HitPoints.Damage(s.W, aleax, other.Id, 8, 3));
        Assert.Equal(before, aleax.CurrentHitPoints);
        Assert.True(HitPoints.Damage(s.W, aleax, s.Pc.Id, 8, 3) > 0);
    }

    [Fact]
    public void LinkedMindsShareTheirWatch()
    {
        using var s = new Scene();
        var a = s.Foe(1, 0);
        var b = s.Foe(2, 0);
        var combat = s.W.System<CombatSystem>();
        Assert.True(combat.IsFlatFooted(a));
        a.Locals.Strings[ForkSharedWatch.Local] = "pure";
        b.Locals.Strings[ForkSharedWatch.Local] = "pure";
        Assert.Single(ForkSharedWatch.Others(s.W, a));
        Assert.True(combat.IsFlatFooted(a));
    }

    [Fact]
    public void ABarredCreatureCannotAttackItsMark()
    {
        using var s = new Scene();
        var mark = s.Foe(1, 0);
        var combat = s.W.System<CombatSystem>();
        Assert.True(ForkCannotTarget.Set(s.W, s.Pc, mark, 60));
        combat.Attack(s.Pc, mark);
        Assert.NotEqual(mark.Id, combat.TargetOf(s.Pc));
        Assert.True(ForkCannotTarget.Set(s.W, s.Pc, mark, 0));
        Assert.False(ForkCannotTarget.Barred(mark, s.Pc));
    }

    [Fact]
    public void ExtraLimbsStrikeAsTheClawDoes()
    {
        using var s = new Scene();
        var c = s.Foe(1, 0);
        var claw = s.Make(69);
        var list = new List<PlannedAttack> { new() { Weapon = claw, Penalty = 5 } };
        NaturalWeapons.Limbs(s.W, c, list);
        Assert.Single(list);
        c.Locals.Ints[NaturalWeapons.ExtraLimbsLocal] = 4;
        NaturalWeapons.Limbs(s.W, c, list);
        Assert.Equal(5, list.Count);
        Assert.All(list, p => Assert.Equal(5, p.Penalty));
    }
}
