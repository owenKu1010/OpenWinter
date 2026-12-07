using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.Skills;
using Xunit;
using W = OpenWinter.Game.Rules.ForkRandomWeather.Weather;

namespace OpenWinter.Tests;

/// <summary>Random weather and wind (接口 506): DMG Table 3-23 and 3-24, written into the area's own ints.</summary>
public class ForkRandomWeatherTests
{
    static (World W, Area Area, ForkRandomWeather Weather) Start(ModuleTransitionTests.Fixture f, int climate = ForkRandomWeather.Temperate, int month = 6)
    {
        var (session, _) = f.Join("Traveller");
        var w = f.Server.World;
        var area = session.Creature!.Area!;
        w.Clock.Month = month;
        if (climate != ForkRandomWeather.Temperate) area.Locals.Ints[ForkRandomWeather.ClimateLocal] = climate;
        var weather = w.System<ForkRandomWeather>();
        return (w, area, weather);
    }

    static int Int(Area a, string name) => a.Locals.Ints.GetValueOrDefault(name);
    /// <summary>A die that gives d% the next number of the list (then 100), a d4 the given one, and 1 anywhere else.</summary>
    static Func<int, int> Dice(IEnumerable<int> d100, int d4 = 1, int d10 = 1, int d2 = 1)
    {
        var q = new Queue<int>(d100);
        return sides => sides == 100 ? (q.Count > 0 ? q.Dequeue() : 100) : sides == 4 ? d4 : sides == 10 ? d10 : sides == 2 ? d2 : 1;
    }
    /// <summary>One hour of the game and the real second the system waits for between looks.</summary>
    static void Hour(World w, ForkRandomWeather weather, int hours = 1)
    {
        w.Clock.AddHours(hours);
        weather.Step(1.1f);
    }

    [DataFact]
    public void TheTableGivesEachClimateItsWeather()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f, month: 6);                        // summer: nothing freezes
        int Pick(int climate, int d4, params int[] rolls) => PickWith(climate, d4, 1, rolls);
        int PickWith(int climate, int d4, int d2, int[] rolls)
        {
            if (climate == ForkRandomWeather.Temperate) area.Locals.Ints.Remove(ForkRandomWeather.ClimateLocal);
            else area.Locals.Ints[ForkRandomWeather.ClimateLocal] = climate;
            wx.Dice = Dice(rolls, d4, d2: d2);
            return wx.Pick(area);
        }
        const int Cold = ForkRandomWeather.Cold, Temp = ForkRandomWeather.Temperate, Desert = ForkRandomWeather.Desert;
        foreach (var climate in new[] { Cold, Temp, Desert }) Assert.Equal(W.Normal, Pick(climate, 1, 1)); // 01-70
        foreach (var climate in new[] { Cold, Temp, Desert }) Assert.Equal(W.Normal, Pick(climate, 1, 70));
        Assert.Equal(W.HeatWave, Pick(Cold, 1, 71, 30));               // 71-80: heat wave 01-30, cold snap 31-100
        Assert.Equal(W.ColdSnap, Pick(Cold, 1, 80, 31));
        Assert.Equal(W.HeatWave, Pick(Temp, 1, 75, 50));               // temperate 01-50
        Assert.Equal(W.ColdSnap, Pick(Temp, 1, 75, 51));
        Assert.Equal(W.Windy, Pick(Desert, 1, 75));
        Assert.Equal(W.Precipitation, Pick(Cold, 1, 81));              // 81-90
        Assert.Equal(W.Precipitation, Pick(Temp, 1, 90));
        Assert.Equal(W.Windy, Pick(Desert, 1, 85));
        Assert.Equal(W.SleetStorm, Pick(Cold, 1, 91));                 // 91-99 storm
        Assert.Equal(W.Thunderstorm, Pick(Temp, 1, 95));
        Assert.Equal(W.DustStorm, Pick(Desert, 1, 99));
        Assert.Equal(W.Blizzard, Pick(Cold, 1, 100));                  // 100 powerful storm
        Assert.Equal(W.Downpour, Pick(Desert, 1, 100));
        Assert.Equal(W.Windstorm, Pick(Temp, 1, 100));
        Assert.Equal(W.Windstorm, Pick(Temp, 2, 100));                 // a blizzard needs freezing, and summer doesn't
        Assert.Equal(W.Hurricane, Pick(Temp, 3, 100));
        Assert.Equal(W.Tornado, Pick(Temp, 4, 100));
        w.Clock.Month = 1;                                             // winter: it freezes in the temperate lands
        Assert.Equal(W.Blizzard, Pick(Temp, 2, 100));
        Assert.Equal(W.SleetStorm, PickWith(Temp, 1, 2, [95]));        // thunderstorm or sleet storm: the sleet storm only where it freezes
        w.Clock.Month = 6;
        Assert.Equal(W.Thunderstorm, PickWith(Temp, 1, 2, [95]));
    }

    [DataFact]
    public void ARollWritesTheWindItsDirectionTheSeaAndWhatItIs()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        wx.Dice = sides => sides == 100 ? 95 : sides == 4 ? 4 : sides == 10 ? 5 : 1;
        wx.Step(1.1f);
        Assert.Equal(W.Thunderstorm, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.Equal(31, Int(area, "OW_WIND"));                        // severe: 31-50, here the lowest
        Assert.Equal(2, Int(area, "OW_WAVES"));
        Assert.Equal(1, Int(area, "OW_WIND_DIR"));                     // no direction yet: one is rolled
        Assert.Equal(0, Int(area, "OW_DUST"));
        // the storm lasts its hours: a calm roll doesn't end it, only the wind and its direction turn (-45 degrees here)
        wx.Dice = _ => 1;
        Hour(w, wx);
        Assert.Equal(W.Thunderstorm, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.Equal(316, Int(area, "OW_WIND_DIR"));
        Hour(w, wx, 5);
        Assert.Equal(W.Thunderstorm, Int(area, ForkRandomWeather.WeatherLocal));   // 6 hours gone of 7
        Hour(w, wx);
        Assert.Equal(0, Int(area, ForkRandomWeather.WeatherLocal));    // blown out: calm again
        Assert.True(Int(area, "OW_WIND") <= 10);
        Assert.True(Int(area, "OW_WAVES") <= 1);
    }

    [DataFact]
    public void ADustStormIsTheDesertsAndTakesItsDustWithIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f, ForkRandomWeather.Desert);
        wx.Dice = Dice([95], d4: 1);                                   // 2d4-1 = 1 hour
        wx.Step(1.1f);
        Assert.Equal(W.DustStorm, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.Equal(1, Int(area, "OW_DUST"));
        Assert.InRange(Int(area, "OW_WIND"), 31, 50);
        wx.Dice = _ => 1;
        Hour(w, wx);
        Assert.Equal(0, Int(area, "OW_DUST"));
        // somebody else's sandstorm is none of this system's to put out
        area.Locals.Ints["OW_DUST"] = 1;
        wx.Dice = Dice([99, 99, 99]); Hour(w, wx);
        wx.Dice = _ => 1; Hour(w, wx, 3);
        Assert.Equal(1, Int(area, "OW_DUST"));
    }

    [DataFact]
    public void TheBigStormsAreAsLongAsTheBookSaysAndBlowAsHardAsTable324()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        void Roll(int d4, int die)
        {
            wx.Dice = sides => sides == 100 ? 100 : sides == 4 ? d4 : die;
            w.Clock.AddHours(24 * 30); wx.Step(1.1f);                  // far past the last storm: roll again
        }
        wx.Dice = _ => 1;
        Roll(1, 6);                                                     // a windstorm: 1d6 = 6 hours, 51-74 mph (here 51 + 5 = 56 with every die at 6)
        Assert.Equal(W.Windstorm, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.InRange(Int(area, "OW_WIND"), 51, 74); Assert.Equal(3, Int(area, "OW_WAVES"));
        Roll(3, 1);
        Assert.Equal(W.Hurricane, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.InRange(Int(area, "OW_WIND"), 75, 174);
        Roll(4, 6);
        Assert.Equal(W.Tornado, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.InRange(Int(area, "OW_WIND"), 175, 300);
        // a tornado is 1d6x10 minutes (here 60): then the wind drops to the calm of the next roll
        w.Clock.AddMilliseconds(61 * (w.Clock.HourMs / 60)); wx.Dice = _ => 1; wx.Step(1.1f);
        Assert.Equal(W.Normal, Int(area, ForkRandomWeather.WeatherLocal));
        // a hurricane takes 24-48 hours: 1 -> 24 here, held through 23 of them
        Roll(3, 1);
        wx.Dice = _ => 1;
        Hour(w, wx, 23);
        Assert.Equal(W.Hurricane, Int(area, ForkRandomWeather.WeatherLocal));
        Hour(w, wx, 2);
        Assert.NotEqual(W.Hurricane, Int(area, ForkRandomWeather.WeatherLocal));
    }

    [DataFact]
    public void ATornadoHasAFunnelThatGoesWithTheWindAndLeavesWhenItIsOver()          // 接口 542
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        wx.Dice = sides => sides == 100 ? 100 : sides == 4 ? 4 : sides == 1000 ? 500 : 1;     // a powerful storm, a tornado of 10 minutes, the middle of the area
        wx.Step(1.1f);
        Assert.Equal(W.Tornado, Int(area, ForkRandomWeather.WeatherLocal));
        var funnel = Assert.IsType<OpenWinter.Game.Objects.Placeable>(ForkRandomWeather.FunnelOf(area));
        Assert.Equal("OW_TORNADO", funnel.Tag);
        Assert.False(funnel.Locals.Floats.ContainsKey(ForkRandomWeather.PullLocal));        // no table: ForkWindSystem's own reach
        Assert.Equal(funnel, ForkRandomWeather.FunnelOf(area));                              // one only, however often it is looked at
        wx.Step(1.1f);
        Assert.Single(area.Objects.Where(o => o.Tag == "OW_TORNADO"));
        // it goes the way the wind blows (here 1 degree: east) at 30 mph
        area.Locals.Ints[ForkRandomWeather.WindDirLocal] = 360;
        var from = funnel.Position;
        wx.Step(0.5f);
        float moved = System.Numerics.Vector2.Distance(new(from.X, from.Y), new(funnel.Position.X, funnel.Position.Y));
        Assert.InRange(moved, 6.2f, 7.2f);
        Assert.True(funnel.Position.X > from.X || funnel.Position.X < from.X - 5);           // east, or round to the west side
        // when the tornado is over the funnel goes
        w.Clock.AddMilliseconds(11 * (w.Clock.HourMs / 60)); wx.Dice = _ => 1; wx.Step(1.1f);
        Assert.NotEqual(W.Tornado, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.Null(ForkRandomWeather.FunnelOf(area));
    }

    [DataFact]
    public void OneThunderstormInTenBringsATornadoOfItsOwnForItsTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        wx.Dice = sides => sides == 100 ? 95 : sides == 4 ? 4 : sides == 10 ? 1 : 1;     // the d10 of 1: a tornado, early in the storm
        wx.Step(1.1f);
        Assert.Equal(W.Thunderstorm, Int(area, ForkRandomWeather.WeatherLocal));
        Assert.Equal(31, Int(area, "OW_WIND"));
        long minute = w.Clock.HourMs / 60;
        w.Clock.AddMilliseconds(2000); wx.Dice = _ => 1; wx.Step(1.1f);
        Assert.InRange(Int(area, "OW_WIND"), 175, 300);               // inside the tornado's ten minutes
        w.Clock.AddMilliseconds(11 * minute); wx.Step(1.1f);
        Assert.Equal(31, Int(area, "OW_WIND"));                        // and the storm's own wind again
        Assert.Equal(W.Thunderstorm, Int(area, ForkRandomWeather.WeatherLocal));
        // a thunderstorm without the d10 of 1 has none
        w.Clock.AddHours(24); wx.Dice = sides => sides == 100 ? 95 : sides == 10 ? 7 : 1; wx.Step(1.1f);
        w.Clock.AddMilliseconds(5 * minute); wx.Step(1.1f);
        Assert.Equal(31, Int(area, "OW_WIND"));
    }

    [DataFact]
    public void FogRainSnowAndSleetFollowTheSeason()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f, month: 6);
        void Rain(int d100b)
        {
            wx.Dice = Dice([85, d100b], d4: 1);                        // 81-90 inclement, then the kind of it
            w.Clock.AddHours(24 * 30); wx.Step(1.1f);
        }
        Rain(10); Assert.Equal((W.Precipitation, ForkRandomWeather.Fog), (Int(area, "OW_WEATHER"), Int(area, "OW_WEATHER_PRECIP")));   // fog 01-30
        Rain(60); Assert.Equal(ForkRandomWeather.Rain, Int(area, "OW_WEATHER_PRECIP"));                                                 // rain 31-90
        Rain(95); Assert.Equal(ForkRandomWeather.Rain, Int(area, "OW_WEATHER_PRECIP"));                                                 // sleet only where it freezes
        w.Clock.Month = 12;
        Rain(60); Assert.Equal(ForkRandomWeather.Snow, Int(area, "OW_WEATHER_PRECIP"));
        Rain(95); Assert.Equal(ForkRandomWeather.Sleet, Int(area, "OW_WEATHER_PRECIP"));
        // gone with the precipitation
        wx.Dice = _ => 1; w.Clock.AddHours(24 * 30); wx.Step(1.1f);
        Assert.Equal(0, Int(area, "OW_WEATHER_PRECIP"));
    }

    [DataFact]
    public void OnlyOutdoorAreasUnderTabletopRulesAndNotTheDesignersOwn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        wx.Dice = Dice([95], d4: 4);
        // fixed by the designer
        area.Locals.Ints["OW_WEATHER_FIXED"] = 1; area.Locals.Ints["OW_WIND"] = 12;
        wx.Step(1.1f);
        Assert.Equal(12, Int(area, "OW_WIND")); Assert.Equal(0, Int(area, "OW_WEATHER"));
        area.Locals.Ints.Remove("OW_WEATHER_FIXED");
        // an interior, and underground
        var flags = area.Are.GetInt("Flags");
        foreach (int bit in new[] { 1, 2 })
        {
            area.Are.SetInt("Flags", (int)flags | bit);
            wx.Dice = Dice([95], d4: 4); w.Clock.AddHours(24 * 30); wx.Step(1.1f);
            Assert.Equal(12, Int(area, "OW_WIND"));
        }
        area.Are.SetInt("Flags", (int)flags);
        // the classic rules play none of it
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        wx.Dice = Dice([95], d4: 4); w.Clock.AddHours(24 * 30); wx.Step(1.1f);
        Assert.Equal(12, Int(area, "OW_WIND"));
        w.Module.Locals.Ints.Remove(SkillSystem.ClassicRulesVariable);
        // the module can switch it off (-1), and spaces the rolls out in game hours
        w.Module.Locals.Ints["OW_WEATHER_HOURS"] = -1;
        wx.Dice = Dice([95], d4: 4); w.Clock.AddHours(24 * 30); wx.Step(1.1f);
        Assert.Equal(12, Int(area, "OW_WIND"));
        w.Module.Locals.Ints["OW_WEATHER_HOURS"] = 3;
        Assert.Equal(3, ForkRandomWeather.Hours(w));
        wx.Dice = Dice([95], d4: 1); wx.Step(1.1f);                    // rolls (a storm of 1 hour)
        Assert.Equal(W.Thunderstorm, Int(area, "OW_WEATHER"));
        wx.Dice = _ => 1; Hour(w, wx, 2);                              // not due for 3 hours: the storm is over, but the roll waits
        Assert.Equal(0, Int(area, "OW_WEATHER"));
    }

    [DataFact]
    public void TheWindGrowsTheSeaAsTable324DoesAndTheStormInProgressIsSaved()
    {
        Assert.Equal(new[] { 1, 1, 2, 2, 2, 3, 3 }, new[] { 0, 20, 21, 30, 50, 51, 300 }.Select(ForkRandomWeather.WavesOf));
        using var f = new ModuleTransitionTests.Fixture();
        var (w, area, wx) = Start(f);
        wx.Dice = sides => sides == 100 ? 95 : sides == 4 ? 4 : sides == 10 ? 5 : 1;
        wx.Step(1.1f);
        var snapshot = WorldSnapshot.Capture(w, out _);
        using var rm = OpenWinter.Aurora.Resources.ResMan.ForModule(w.Resources.Paths, f.Module("source"));
        var loaded = new World(rm); loaded.EnableScripts(); loaded.LoadModule();
        WorldSnapshot.Apply(loaded, snapshot);
        var area2 = loaded.Areas.First(a => a.ResRef == area.ResRef);
        Assert.Equal(W.Thunderstorm, Int(area2, "OW_WEATHER"));
        var wx2 = loaded.System<ForkRandomWeather>();
        wx2.Dice = _ => 1;
        loaded.Clock.AddHours(1); wx2.Step(1.1f);
        Assert.Equal(W.Thunderstorm, Int(area2, "OW_WEATHER"));        // still in it: no new roll took it away
    }
}
