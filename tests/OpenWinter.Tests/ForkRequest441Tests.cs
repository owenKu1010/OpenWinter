using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 441 and 442: the law and chaos axes of a ward, IsArtifact, InAntimagic, a creature's own critical range.</summary>
public class ForkRequest441Tests
{
    [DataFact]
    public void AWardCanBarTheChaoticOrTheLawful()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var owner = s.Spawn(5, 0);
        var foe = s.Spawn(1, 0);
        foe.LawfulChaotic = 10;
        foreach (var (align, bars) in new[] { (ForkWards.Chaotic, true), (ForkWards.Lawful, false), (ForkWards.NotLawful, true), (ForkWards.NotChaotic, false) })
            Assert.Equal(bars, new ForkWards.Ward { Align = align }.Bars(s.W, owner, foe));
        foe.LawfulChaotic = 90;
        foreach (var (align, bars) in new[] { (ForkWards.Chaotic, false), (ForkWards.Lawful, true), (ForkWards.NotLawful, false), (ForkWards.NotChaotic, true) })
            Assert.Equal(bars, new ForkWards.Ward { Align = align }.Bars(s.W, owner, foe));
    }

    [DataFact]
    public void AnItemIsAnArtifactByItsLocalAndAnObjectIsInAntimagicInsideAField()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var item = s.W.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));
        s.W.Register(item);
        Assert.False(ForkItemMagic.IsArtifact(s.W, item));
        item.Locals.Ints[ForkItemMagic.ArtifactLocal] = 1;
        Assert.True(ForkItemMagic.IsArtifact(s.W, item));

        var near = s.Spawn(1, 0);
        var far = s.Spawn(60, 0);
        Assert.False(ForkItemMagic.InAntimagic(s.W, near));
        NullField.Set(s.W, s.Pc, NullField.KindMagic, 10);
        Assert.True(ForkItemMagic.InAntimagic(s.W, near));
        Assert.False(ForkItemMagic.InAntimagic(s.W, far));
        item.Possessor = near.Id;
        Assert.True(ForkItemMagic.InAntimagic(s.W, item));                      // it lies where its carrier stands
        item.Possessor = far.Id;
        Assert.False(ForkItemMagic.InAntimagic(s.W, item));
    }

    [DataFact]
    public void ACreaturesOwnBlowsTakeTheCriticalRangeItGives()
    {
        using var s = new ForkManeuversTests.Scene(false);
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s.Combat)!;
        var foe = s.Spawn(1, 0);
        AttackContext Ctx() => rules.Context(s.Pc, foe, null, false, new ScriptedDice(1, Enumerable.Repeat(1, 20).ToArray()));
        var plain = rules.Critical(Ctx());
        Assert.Equal(20, plain.Threat);
        s.Pc.Locals.Ints[CreatureCombatRules.NaturalCritLocal] = 19;
        s.Pc.Locals.Ints[CreatureCombatRules.NaturalCritMultLocal] = 3;
        Assert.Equal((19, 3), rules.Critical(Ctx()));
        s.Pc.Locals.Ints[CreatureCombatRules.NaturalCritLocal] = 20;      // never narrower than what the weapon has
        Assert.Equal(20, rules.Critical(Ctx()).Threat);
    }
}
