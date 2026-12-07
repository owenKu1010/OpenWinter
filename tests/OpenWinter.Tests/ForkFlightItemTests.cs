using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 583: a worn item gives a fly speed, and more of it in the area that is the item's manifest zone.</summary>
public class ForkFlightItemTests
{
    [DataFact]
    public void AWornItemGivesAFlySpeedAndItsManifestZoneMoreOfIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Flier").Item1.Creature!;
        var w = f.Server.World;
        Assert.Equal(0, ForkFlight.WingSpeed(w, pc));
        Assert.False(ForkFlight.HasWings(w, pc));

        var boots = new Item { BaseItem = 24, StackSize = 1, ResRef = "t", Tag = "t" };
        w.Register(boots);
        boots.Locals.Ints[ForkFlight.ItemSpeedLocal] = 60;
        boots.Locals.Ints[ForkFlight.ItemManeuverLocal] = ForkFlight.Good;
        boots.Locals.Strings[ForkFlight.ItemZoneLocal] = "Sharn";
        Assert.Equal(0, ForkFlight.WingSpeed(w, pc));                                // carried, not worn
        pc.Equipment[EquipSlot.Bit(1)] = boots;
        Assert.Equal(60, ForkFlight.WingSpeed(w, pc));
        Assert.True(ForkFlight.HasWings(w, pc));
        Assert.Equal(ForkFlight.Good, ForkFlight.Maneuver(w, pc));

        pc.Area!.Locals.Strings[ForkFlight.ZoneLocal] = "Sharn";
        Assert.Equal(90, ForkFlight.WingSpeed(w, pc));                               // 150 percent in its zone
        boots.Locals.Ints[ForkFlight.ItemZonePctLocal] = 200;
        Assert.Equal(120, ForkFlight.WingSpeed(w, pc));
        pc.Area.Locals.Strings[ForkFlight.ZoneLocal] = "Xen'drik";
        Assert.Equal(60, ForkFlight.WingSpeed(w, pc));                               // another zone: the plain speed

        pc.Locals.Ints[ForkFlight.SpeedLocal] = 80;                                  // its own wings are faster: the best counts
        pc.Locals.Ints[ForkFlight.ManeuverLocal] = ForkFlight.Poor;
        Assert.Equal(80, ForkFlight.WingSpeed(w, pc));
        Assert.Equal(ForkFlight.Poor, ForkFlight.Maneuver(w, pc));
        pc.Equipment.Remove(EquipSlot.Bit(1));
        pc.Locals.Ints.Remove(ForkFlight.SpeedLocal);
        Assert.Equal(0, ForkFlight.WingSpeed(w, pc));                                // taken off: gone
    }
}
