using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Requests 735-4 (more), 740 and 741.</summary>
public class ForkVariant740Tests
{
    [Fact]
    public void ExtraClawsOfColdWithAllTheStrengthAndNewResists()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        foe.Locals.Strings[NaturalWeapons.ExtraLocal] = "69,2,1d4,full,cold";
        var spec = Assert.Single(NaturalWeapons.ExtraSpecs(foe));
        Assert.Equal(CombatK.DamageCold, spec.AllEnergy);
        Assert.Equal(2, spec.StrHalves);
        Assert.False(spec.Secondary);
        Assert.Equal(ForkBonuses.Result.Done, ForkBonuses.Grant(s.W, foe, "stand", "Resist:Sunder", "untyped", 4, "Session"));
        Assert.Equal(4, ForkBonuses.ToResist(s.W, foe, ForkBonuses.SunderMove));
        Assert.Equal(5, ForkLuckFeats.SpellDice(s.W, foe, 0, 6, 4, 5, () => 24));   // no feat: the roll stands
    }
}
