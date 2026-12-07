using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 732: regeneration by the book.</summary>
public class ForkRegen732Tests
{
    [Fact]
    public void MostDamageIsNonlethalAndWearsOffEachRound()
    {
        using var s = new Scene();
        var troll = s.Foe(1, 0);
        CreatureRules.EnsureInit(s.W, troll);
        troll.Locals.Ints[ForkRegeneration.Local] = 5;
        troll.Locals.Strings[ForkRegeneration.BypassLocal] = "fire;acid;silver";
        int hp = troll.CurrentHitPoints;

        HitPoints.Damage(s.W, troll, s.Pc.Id, new Dictionary<int, int> { [CombatK.DamageSlashing] = 8 }, 0, ignoreReductions: true);
        Assert.Equal(hp, troll.CurrentHitPoints);
        Assert.Equal(8, Nonlethal.Of(troll));

        HitPoints.Damage(s.W, troll, s.Pc.Id, new Dictionary<int, int> { [CombatK.DamageFire] = 2 }, 0);
        Assert.Equal(hp - 2, troll.CurrentHitPoints);
        Assert.Equal(8, Nonlethal.Of(troll));

        // A silver blow's physical damage stays lethal.
        Assert.Equal(0, ForkRegeneration.Nonlethal(s.W, troll, new Dictionary<int, int> { [CombatK.DamageSlashing] = 3 }, BlowTraits.Silver | BlowTraits.Slashing));
        Assert.Equal(3, ForkRegeneration.Nonlethal(s.W, troll, new Dictionary<int, int> { [CombatK.DamageSlashing] = 3 }, BlowTraits.Slashing));

        ForkRegeneration.Round(s.W, troll);
        Assert.Equal(3, Nonlethal.Of(troll));
    }
}
