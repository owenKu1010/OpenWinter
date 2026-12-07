using OpenWinter.Game.Combat;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 735-4: natural attacks that take no slot.</summary>
public class ForkGraft735Tests
{
    [Fact]
    public void ExtraNaturalAttacksJoinASlotRound()
    {
        using var s = new Scene();
        var foe = s.Foe(1, 0);
        Assert.Empty(NaturalWeapons.ExtraSpecs(foe));
        foe.Locals.Strings[NaturalWeapons.ExtraLocal] = "69,2,1d4;bad;70,1,1d6,secondary";
        var specs = NaturalWeapons.ExtraSpecs(foe);
        Assert.Equal(2, specs.Count);
        Assert.True(specs[1].Secondary);
        var list = new List<PlannedAttack>();
        NaturalWeapons.BesideSlots(s.W, foe, list);
        Assert.Equal(3, list.Count);
        Assert.True(NaturalWeapons.CountsAs(list[0].Weapon));
        Assert.Equal(NaturalWeapons.SecondaryPenalty, list[2].Penalty);
    }
}
