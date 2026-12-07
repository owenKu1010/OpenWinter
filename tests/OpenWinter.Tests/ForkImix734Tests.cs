using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 734-4 and 7.</summary>
public class ForkImix734Tests
{
    [Fact]
    public void FireSpellsDealMoreOnceOnEachTarget()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        Assert.Equal(0, ForkSpellEnergyBonus.Extra(s.W, s.Pc.Id, 58, foe.Id, CombatK.DamageFire, 1));
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, s.Pc, "imix", "SpellDamageFire", "untyped", 4, "Session"));
        Assert.Equal(0, ForkSpellEnergyBonus.Extra(s.W, s.Pc.Id, 58, foe.Id, CombatK.DamageCold, 1));
        Assert.Equal(4, ForkSpellEnergyBonus.Extra(s.W, s.Pc.Id, 58, foe.Id, CombatK.DamageFire, 1));
        Assert.Equal(0, ForkSpellEnergyBonus.Extra(s.W, s.Pc.Id, 58, foe.Id, CombatK.DamageFire, 1));
        Assert.Equal(4, ForkSpellEnergyBonus.Extra(s.W, s.Pc.Id, 58, s.Pc.Id, CombatK.DamageFire, 1));
    }
}
