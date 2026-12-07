using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 742: fork_form SizeStep and SpeedFeet, a maneuver betterment from Specials, changing shape while polymorphed.</summary>
public class ForkForm742RaceTests
{
    [DataFact]
    public void AFormGrowsAndSetsTheSpeed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Shifter").Item1.Creature!;
        var src = new OpenWinter.Game.Persistence.MemorySource("forms742");
        src.Set(OpenWinter.Aurora.Resources.ResKey.Of(ForkForms.Table, OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Label Mode Poly SizeStep SpeedFeet Specials Spell",
                "0 Beast keep **** 1 50 OW_HAS_ImprovedOverrun=1;OW_REACH=5 77", "1 Element poly 0 2 **** **** 78", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        CreatureRules.EnsureInit(w, pc);
        int own = pc.Size, feet = CreatureRules.LandSpeedFeet(w, pc);
        Assert.True(ForkForms.Switches(w, 77));
        Assert.False(ForkForms.Switches(w, 5));
        Assert.False(ForkManeuvers.Has(w, pc, ForkManeuvers.Kind.ImprovedOverrun));

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Beast"));
        Assert.Equal(own + 1, pc.Size);
        Assert.Equal(1, pc.SizeShift);
        Assert.Equal(own, pc.WieldSize);
        Assert.Equal(50, CreatureRules.LandSpeedFeet(w, pc));
        Assert.True(ForkManeuvers.Has(w, pc, ForkManeuvers.Kind.ImprovedOverrun));
        ForkSizeChange.Sync(w, pc);
        Assert.Equal(own + 1, pc.Size);

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, "Element"));     // from one shape to the other
        Assert.NotNull(pc.PolymorphForm);
        Assert.Equal(own + 2, pc.Size);                                      // from its own size, not the shape's
        Assert.Equal(own, pc.WieldSize);
        ForkSizeChange.Sync(w, pc);
        Assert.Equal(own + 2, pc.Size);

        Assert.Equal(ForkForms.Done, ForkForms.Shift(w, pc, ""));
        Assert.Equal(own, pc.Size);
        Assert.Equal(0, pc.SizeShift);
        Assert.Equal(feet, CreatureRules.LandSpeedFeet(w, pc));
        Assert.False(ForkManeuvers.Has(w, pc, ForkManeuvers.Kind.ImprovedOverrun));
    }
}
