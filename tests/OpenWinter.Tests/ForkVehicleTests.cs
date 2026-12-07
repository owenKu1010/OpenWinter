using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 692: elemental vehicles.</summary>
public class ForkVehicleTests
{
    [DataFact]
    public void AVehicleGoesToKnownPlacesItCanReachAndTheClockMovesOn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var pc = session.Creature!;
        var here = pc.Area!;
        var there = OpenWinter.Game.WorldObjects.AreaInstancing.Create(w, here.ResRef, "far_shore", "")!;
        var spot = there.Walkmesh.NearestWalkable(new System.Numerics.Vector3(20, 20, 0), 100f)!.Value;
        Assert.True(ForkPlaces.Add(w, pc, "彼岸", new Location(there.Id, spot, 0)) >= 0);
        var ship = new Item { BaseItem = 24 };
        ship.Locals.Strings[ForkVehicles.Local] = "airship";
        var air = ForkVehicles.Of(ship)!;
        w.Module.Locals.Ints[ForkVehicles.DefaultMiles] = 90;
        var (index, hours) = Assert.Single(ForkVehicles.Destinations(w, pc, air));
        Assert.Equal(5, hours);                                       // 90 miles at 20 an hour

        var galleon = ForkVehicles.Kinds[1];
        Assert.Empty(ForkVehicles.Destinations(w, pc, galleon));
        here.Locals.Ints[ForkVehicles.WaterMark] = 1;
        there.Locals.Strings[ForkVehicles.WaterMark] = "harbour";
        Assert.Single(ForkVehicles.Destinations(w, pc, galleon));

        var rolls = new Queue<int>([1, 20, 20, 1]);
        var old = ForkVehicles.D20;
        ForkVehicles.D20 = () => rolls.Dequeue();
        try
        {
            Assert.False(ForkVehicles.Travel(w, pc, ship, index));    // the elemental refuses
            Assert.Same(here, pc.Area);
            long before = w.Clock.TotalMs;
            Assert.True(ForkVehicles.Travel(w, pc, ship, index));
            Assert.Same(there, pc.Area);
            Assert.True(w.Clock.TotalMs - before >= 5 * w.Clock.HourMs);
        }
        finally { ForkVehicles.D20 = old; }
    }
}
