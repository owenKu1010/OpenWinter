using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 566: Consecrate Spell and Purify Spell.</summary>
public class ForkExaltedMetaTests
{
    [Fact]
    public void TheTwoMetamagicAreOneBitWithAKindAndDontMixWithSculpt()
    {
        Assert.Equal(1, ForkMetaMagic.ExaltedKind(ForkMetaMagic.Consecrate));
        Assert.Equal(2, ForkMetaMagic.ExaltedKind(ForkMetaMagic.Purify | NwRules.MetaEmpower));
        Assert.Equal(0, ForkMetaMagic.ExaltedKind(ForkMetaMagic.SculptMeta(3)));
        Assert.Equal(0, ForkMetaMagic.SculptShape(ForkMetaMagic.Consecrate | ForkMetaMagic.Sculpt));
        Assert.Contains(ForkMetaMagic.Purify, ForkMetaMagic.Components(ForkMetaMagic.Purify | NwRules.MetaExtend));
        Assert.Contains(NwRules.MetaExtend, ForkMetaMagic.Components(ForkMetaMagic.Purify | NwRules.MetaExtend));
    }

    [DataFact]
    public void ConsecrateSplitsTheDamageAndPurifyFollowsTheTargetsAlignment()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Exalter");
        var w = f.Server.World;
        var pc = session.Creature!;
        var sp = w.System<SpellSystem>();
        var k = EffectConstants.Of(w);
        const int spell = 100;
        Effect Hit(int amount, int type) { var e = new Effect { Type = k.Damage, SubType = k.Magical, Creator = pc.Id, SpellId = spell }; e.Ints[0] = amount; e.Ints[1] = type; return e; }

        sp.PushContext(pc.Id, spell, false, false, 1);
        var half = sp.AdjustDamage(Hit(25, OpenWinter.Game.Combat.CombatK.DamageFire), pc);
        Assert.Equal(13, half.Ints[0]);                         // the rest, 12, goes as divine damage after the cast

        sp.PushContext(pc.Id, spell, false, false, 2);
        pc.GoodEvil = 100;
        Assert.Equal(0, sp.AdjustDamage(Hit(20, OpenWinter.Game.Combat.CombatK.DamageFire), pc).Ints[0]);
        pc.GoodEvil = 50;
        Assert.Equal(10, sp.AdjustDamage(Hit(20, OpenWinter.Game.Combat.CombatK.DamageFire), pc).Ints[0]);
        pc.GoodEvil = 0;
        Assert.Equal(20, sp.AdjustDamage(Hit(20, OpenWinter.Game.Combat.CombatK.DamageFire), pc).Ints[0]);    // evil, but not an outsider
    }
}
