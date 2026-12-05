using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>需求 117 (teleport table, familiarity of places, plane shift miles) and 167 (a walkable edge that grows with the calendar).</summary>
public class ForkTeleportTests
{
    static ScriptedDice Dice(params int[] rolls) => new(1, rolls);

    [Theory]
    [InlineData(0, 97, ForkTeleport.OnTarget)]
    [InlineData(0, 98, ForkTeleport.OffTarget)]
    [InlineData(0, 100, ForkTeleport.SimilarArea)]
    [InlineData(1, 94, ForkTeleport.OnTarget)]
    [InlineData(1, 97, ForkTeleport.OffTarget)]
    [InlineData(1, 99, ForkTeleport.SimilarArea)]
    [InlineData(1, 100, ForkTeleport.Mishap)]
    [InlineData(2, 88, ForkTeleport.OnTarget)]
    [InlineData(2, 94, ForkTeleport.OffTarget)]
    [InlineData(2, 98, ForkTeleport.SimilarArea)]
    [InlineData(2, 99, ForkTeleport.Mishap)]
    [InlineData(3, 76, ForkTeleport.OnTarget)]
    [InlineData(3, 88, ForkTeleport.OffTarget)]
    [InlineData(3, 96, ForkTeleport.SimilarArea)]
    [InlineData(3, 97, ForkTeleport.Mishap)]
    public void TheTableIsThePlayersHandbooks(int familiarity, int roll, int outcome) =>
        Assert.Equal(outcome, ForkTeleport.Roll(Dice(roll), familiarity));

    [Fact]
    public void AFalseDestinationRollsADtwentyPlusEighty()
    {
        Assert.Equal(ForkTeleport.SimilarArea, ForkTeleport.Roll(Dice(12), ForkTeleport.FalseDestination));   // 92
        Assert.Equal(ForkTeleport.Mishap, ForkTeleport.Roll(Dice(13), ForkTeleport.FalseDestination));        // 93
    }

    [Fact]
    public void AMishapHurtsAndRollsAgainAsAFalseDestination()
    {
        // studied carefully: 100 is a mishap (d10 = 4 damage), then 1d20+80 = 85 a similar area
        var (outcome, mishaps, damage) = ForkTeleport.Settle(Dice(100, 4, 5), ForkTeleport.StudiedCarefully, classic: false);
        Assert.Equal((ForkTeleport.SimilarArea, 1, 4), (outcome, mishaps, damage));
        // twice: the false destination rolls 93+ again
        (outcome, mishaps, damage) = ForkTeleport.Settle(Dice(100, 3, 20, 6, 1), ForkTeleport.StudiedCarefully, classic: false);
        Assert.Equal((ForkTeleport.SimilarArea, 2, 9), (outcome, mishaps, damage));
    }

    [Fact]
    public void TheClassicRulesHaveNoTable() =>
        Assert.Equal((ForkTeleport.OnTarget, 0, 0), ForkTeleport.Settle(Dice(100), ForkTeleport.ViewedOnce, classic: true));

    [Fact]
    public void OffTargetIsTwoDiceMultipliedAsPercentOfTheTrip()
    {
        // the book's example: 120 miles, 5 and 3: 15 percent, 18 miles
        var (percent, miles) = ForkTeleport.OffTargetMiles(Dice(5, 3), 120);
        Assert.Equal(15, percent);
        Assert.Equal(18f, miles, 3);
        var (_, step) = ForkTeleport.OffTargetStep(Dice(5, 3, 3), 120);    // 3 on the d8: east
        Assert.Equal(18f * ForkTeleport.MetresPerMile, step.X, 1);
        Assert.Equal(0f, step.Y, 1);
        Assert.Equal(1f, ForkTeleport.Direction(Dice(1)).Y);               // 1: north
    }

    [Fact]
    public void PlaneShiftLandsFiveToFiveHundredMilesOff()
    {
        Assert.Equal(5, ForkTeleport.PlaneShiftMiles(Dice(1, 1, 1, 1, 1), false));
        Assert.Equal(500, ForkTeleport.PlaneShiftMiles(Dice(100, 100, 100, 100, 100), false));
        Assert.Equal(0, ForkTeleport.PlaneShiftMiles(Dice(100, 100, 100, 100, 100), true));
        Assert.Equal(700, ForkTeleport.RangeMiles(7));
        Assert.Equal(2, ForkTeleport.Companions(7));
    }

    [Fact]
    public void APlaceKeepsHowWellItIsKnown()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        var area = new Area { Width = 1, Height = 1 };
        w.Register(area);
        w.Areas.Add(area);
        var c = new Creature();
        Assert.Equal(0, ForkPlaces.Add(w, c, "Home", new Location(area.Id, new Vector3(1, 2, 0), 0)));
        Assert.Equal(1, ForkPlaces.Add(w, c, "Inn", new Location(area.Id, new Vector3(3, 4, 0), 0), familiarity: 2));
        Assert.Equal(0, ForkPlaces.Familiarity(c, 0));
        Assert.Equal(2, ForkPlaces.Familiarity(c, 1));
        Assert.Equal(3, ForkPlaces.Familiarity(c, 0, 3));
        Assert.Equal(-1, ForkPlaces.Familiarity(c, 5));
        var list = ForkPlaces.List(c);
        Assert.Equal(("Home", 3), (list[0].Name, list[0].Familiarity));
        Assert.Equal(("Inn", 2), (list[1].Name, list[1].Familiarity));
        // an older save: no familiarity in the string
        c.Locals.Strings["OW_PLACE_0"] = "r|1|2|3|0|Old";
        Assert.Equal(("Old", 0), (ForkPlaces.List(c)[0].Name, ForkPlaces.List(c)[0].Familiarity));
        ForkPlaces.Remove(c, 0);
        Assert.Equal("Inn", ForkPlaces.List(c)[0].Name);
        Assert.Equal(2, ForkPlaces.Familiarity(c, 0));
    }

    [Fact]
    public void TheRadiusGrowsFastToTheCapThenSlowly()
    {
        // Genesis in metres: 0.3048 a day to 54.864 (180 ft), then 0.3048 a week
        float day = 0.3048f, cap = 180 * 0.3048f;
        Assert.Equal(day * 10, AreaGrowth.RadiusAfter(0, day, cap, day / 7, 10), 3);
        Assert.Equal(cap, AreaGrowth.RadiusAfter(0, day, cap, day / 7, 180), 2);
        Assert.Equal(cap + day, AreaGrowth.RadiusAfter(0, day, cap, day / 7, 187), 2);
        Assert.Equal(5f, AreaGrowth.RadiusAfter(5, 0, 50, 0, 100));
    }

    [Fact]
    public void TheEdgeFollowsTheCalendarAndStopsAtTheAreasSide()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        var area = new Area { Width = 2, Height = 2 };                  // 20 m across, so 10 m from the middle to a side
        w.Areas.Add(area);
        AreaGrowth.Start(w, area, new Vector2(10, 10), 1f, 2f, 8f, 0.5f);
        Assert.Equal(1f, AreaBounds.Of(area)!.Value.Radius, 2);
        w.Clock.AddHours(48);                  // two game days: 5 m
        new AreaGrowth(w).Step(10);
        Assert.Equal(5f, AreaBounds.Of(area)!.Value.Radius, 1);
        Assert.Equal(0, area.Locals.Ints.GetValueOrDefault(AreaGrowth.LocalEdge));

        Assert.True(AreaGrowth.Extend(w, area, 4f));                      // cap 8 -> 12, keeps 5 m
        Assert.Equal(5f, AreaBounds.Of(area)!.Value.Radius, 1);
        w.Clock.AddHours(240);                 // would be 12 m: the side is at 10
        new AreaGrowth(w).Step(10);
        Assert.Equal(10f, AreaBounds.Of(area)!.Value.Radius, 2);
        Assert.Equal(1, area.Locals.Ints.GetValueOrDefault(AreaGrowth.LocalEdge));

        AreaGrowth.Start(w, area, new Vector2(10, 10), 0, 0, 0, 0);
        Assert.Null(AreaBounds.Of(area));
        Assert.False(AreaGrowth.Extend(w, area, 1f));
    }
}
