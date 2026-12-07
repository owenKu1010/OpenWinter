using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 662 and 663: a C# take-over of a PRC conversation, and the zombie template's columns.</summary>
public class ForkRequest662Tests
{
    [DataFact]
    public void ARegisteredPrcConversationIsTakenOverWhileItsSystemIsOn()
    {
        var (f, w, pc) = ForkTemplateMoreTests.Setup("  Label Kind\n0 Nothing 2\n");
        using var _ = f;
        int called = 0;
        ForkPrcConvs.Register(ForkSystems.Templates, "test_conv_662", (_, _) => called++);
        try
        {
            pc.Locals.Strings[PrcRites.ScriptLocal] = "test_conv_662";
            w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.Prc;
            Assert.False(ForkPrcConvs.Intercept(w, pc));
            w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.Templates)] = ForkSystems.New;
            Assert.True(ForkPrcConvs.Intercept(w, pc));
            Assert.Equal(1, called);
            Assert.False(pc.Locals.Strings.ContainsKey(PrcRites.ScriptLocal));
        }
        finally { ForkPrcConvs.Unregister("test_conv_662"); }
    }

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
