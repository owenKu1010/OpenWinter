using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The alignment-lapse switch (<see cref="PnpRule.ExClassAlignment"/>, <see cref="ForkFallen.OutOfAlignment"/>).</summary>
public class ForkExClassTests
{
    static void Play(World w, bool on) =>
        w.PnpOff3Choice = World.PnpWith3(0, 0, 0, PnpRule.ExClassAlignment, leftOut: !on).Off3;

    static void Align(Creature c, int lawChaos, int goodEvil)
    {
        c.LawfulChaotic = lawChaos;
        c.GoodEvil = goodEvil;
    }

    [DataFact]
    public void AnExPaladinAndExDruidFallUntilTheAlignmentComesBack()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassPaladin, Level = 3 });
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassDruid, Level = 1 });
        Align(s.Pc, 100, 0);   // lawful evil
        Play(s.W, false);
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Play(s.W, true);
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassDruid));
        Align(s.Pc, 100, 100);   // lawful good: the paladin is whole, the druid still not
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassPaladin));
        Assert.True(ForkFallen.Is(s.W, s.Pc, NwRules.ClassDruid));
    }

    [DataFact]
    public void ALawfulBarbarianLosesRageButHasNotFallen()
    {
        using var s = new ForkManeuversTests.Scene(false);
        s.Pc.Classes.Add(new CreatureClass { Class = NwRules.ClassBarbarian, Level = 3 });
        s.Pc.Feats.Add(ForkClassRules.FeatBarbarianRage);
        Align(s.Pc, 100, 50);
        Play(s.W, true);
        Assert.False(CreatureRules.HasFeat(s.W, s.Pc, ForkClassRules.FeatBarbarianRage, ignoreUses: true));
        Assert.False(ForkFallen.Is(s.W, s.Pc, NwRules.ClassBarbarian));
        Align(s.Pc, 50, 50);
        Assert.True(CreatureRules.HasFeat(s.W, s.Pc, ForkClassRules.FeatBarbarianRage, ignoreUses: true));
    }
}
