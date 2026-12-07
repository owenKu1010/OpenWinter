using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 663: the zombie template's columns.</summary>
public class ForkRequest663Tests
{
    [DataFact]
    public void ATemplateCanWorsenFlyingKeepAFeatAndHalveNaturalArmour()
    {
        var (f, w, pc) = ForkTemplateMoreTests.Setup("  Label Kind StripKind StripKeep NatACMul FlyManeuverStep\n0 Zombie 2 SU 901 50 -1\n",
            ("fork_featkind", "  Feat Kind\n0 900 SU\n1 901 SU\n"));
        using var _ = f;
        pc.NaturalAC = 7;
        pc.Feats.Add(900);
        pc.Feats.Add(901);
        int man = ForkFlight.Maneuver(w, pc);
        Assert.Equal(ForkTemplates.Done, ForkTemplates.Apply(w, pc, "Zombie"));
        ForkTemplates.Sync(w, pc);
        Assert.True(ForkTemplates.Strips(w, pc, 900));
        Assert.False(ForkTemplates.Strips(w, pc, 901));
        Assert.Contains(pc.Effects, e => e.Tag == "OW_TEMPLATE_ZOMBIE" && e.Ints[0] == 4);   // 7 less half of 7, rounded down
        Assert.Equal(Math.Max(1, man - 1), ForkFlight.Maneuver(w, pc));
        ForkTemplates.Remove(w, pc, "Zombie");
        Assert.Equal(man, ForkFlight.Maneuver(w, pc));
    }
}
