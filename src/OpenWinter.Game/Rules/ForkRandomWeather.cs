using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Random weather and wind (接口 506; a fork addition, tabletop rules: it follows <see cref="PnpRule.Environment"/>, terrain and
/// weather; classic rules leave the wind to the designer). DMG ch. 3 "Weather", Table 3-23 (random weather), Table 3-24 (wind effects)
/// and the entries on wind and storms: every outdoor area (not an interior, not underground) rolls d% on the table for its
/// climate, once every game hour (the module int <see cref="HoursVariable"/>: another number of hours, or -1 for none at all), and
/// the area's own ints say what came out: <see cref="WindLocal"/> (miles an hour), <see cref="WindDirLocal"/> (1-360 degrees, it turns
/// a little each roll), <see cref="WavesLocal"/> (1 calm, 2 rough, 3 storm sea), <see cref="DustLocal"/> in a sandstorm, and for
/// scripts <see cref="WeatherLocal"/> (one of <see cref="Weather"/>) and <see cref="PrecipLocal"/>. The climate is the area's int
/// <see cref="ClimateLocal"/> (1 cold, 2 temperate, none is temperate, 3 desert). An area whose <see cref="FixedLocal"/> is not 0 is
/// left to its designer, and so is every area where this wasn't started by an hour's roll. What is written is the area's variables,
/// which a saved game keeps (the state of a storm in progress goes with this system); a game from before any is calm until the first roll.
///
/// The table (cold / temperate / desert): 01-70 normal (calm; calm; hot and calm), 71-80 abnormal (heat wave 01-30 or cold snap
/// 31-100; heat wave 01-50 or cold snap 51-100; windy), 81-90 inclement (precipitation: fog 01-30, rain or snow 31-90, sleet 91-100,
/// snow and sleet only where it freezes; windy), 91-99 storm (sleet storm; thunderstorm or sleet storm; dust storm), 100 powerful
/// storm (blizzard; windstorm, blizzard, hurricane or tornado; downpour). Winds: calm 0-10 mph, windy 11-30, storm 31-50 (severe),
/// windstorm, blizzard 51-74, hurricane 75-174, tornado 175-300. Durations: precipitation and downpour 2d4 hours, the storms 2d4-1
/// hours, windstorm 1d6 hours, blizzard 1d3 days, hurricane 24 to 48 hours (the time it bears on a place), tornado 1d6x10 minutes; one
/// thunderstorm in ten brings a tornado of its own for that long. While one lasts no new roll replaces it (the wind in it changes
/// with each roll). The book gives no cold or snow for the open ground of a temperate area by itself; freezing is a cold climate, or
/// a temperate one in the months of winter (month 12, 1 and 2). Temperature (heat wave, cold snap) is left to the designer, who
/// reads <see cref="WeatherLocal"/>.
/// 接口 542: while a tornado lasts (the weather itself, or the one a thunderstorm brings) the area holds a funnel: a placeable tagged
/// <see cref="FunnelTag"/> (what ForkWindSystem's pulling and tossing look for) at a random place, which goes the way the wind blows at
/// about 30 miles an hour (SRD Weather) for as long as the tornado lasts, and is taken away when it ends. Its pulling and
/// whirling reaches (<see cref="PullLocal"/>, <see cref="RadiusLocal"/>), speed and look come from the first row of fork_tornado.2da
/// (Pull, Radius in metres; Speed in metres a second; Appearance, a placeables.2da row, the invisible one until there is a model).
/// </summary>
public sealed class ForkRandomWeather : IWorldSystem
{
    /// <summary>The module int: game hours between rolls (default 1), -1 none.</summary>
    public const string HoursVariable = "OW_WEATHER_HOURS";
    /// <summary>Area ints that say what the weather is (the first four are read by flight, swimming and the dust rules).</summary>
    public const string WindLocal = "OW_WIND", WindDirLocal = "OW_WIND_DIR", WavesLocal = "OW_WAVES", DustLocal = "OW_DUST";
    /// <summary>Area ints that tell what it is (<see cref="Weather"/>, and 1 fog, 2 rain, 3 snow, 4 sleet).</summary>
    public const string WeatherLocal = "OW_WEATHER", PrecipLocal = "OW_WEATHER_PRECIP";
    /// <summary>Area int: 1 cold, 2 temperate (also none), 3 desert. An area int: not 0, the designer's own, left alone.</summary>
    public const string ClimateLocal = "OW_CLIMATE", FixedLocal = "OW_WEATHER_FIXED";
    public const int Cold = 1, Temperate = 2, Desert = 3;
    /// <summary>接口 542: the funnel's tag, its reach locals (ForkWindSystem reads them), the local that marks it as the weather's own, and the table that tunes it.</summary>
    public const string FunnelTag = "OW_TORNADO", PullLocal = "OW_TORNADO_PULL", RadiusLocal = "OW_TORNADO_RADIUS", FunnelLocal = "OW_TORNADO_WEATHER", FunnelTable = "fork_tornado";
    /// <summary>30 miles an hour in metres a second, and the placeable look of nothing (placeables.2da InvisObj) a funnel has until a model is given.</summary>
    public const float FunnelSpeed = 13.4112f;
    public const int FunnelAppearance = 157;
    const float TileMetres = 10f;

    /// <summary>What the weather is, as <see cref="WeatherLocal"/> has it.</summary>
    public static class Weather
    {
        public const int Normal = 0, HeatWave = 1, ColdSnap = 2, Windy = 3, Precipitation = 4, Thunderstorm = 5, SleetStorm = 6,
            DustStorm = 7, Windstorm = 8, Blizzard = 9, Hurricane = 10, Tornado = 11, Downpour = 12;
    }

    public const int Fog = 1, Rain = 2, Snow = 3, Sleet = 4;

    /// <summary>What an area has been dealt: a saved game keeps it with the world.</summary>
    sealed class State
    {
        public int Kind, Wind, TornadoWind;
        public long EndsMs, NextMs, TornadoFrom, TornadoTo;
        public bool DustMine;
    }

    readonly World _world;
    readonly Dictionary<uint, State> _states = new();
    float _wait;

    /// <summary>Rolls a die: returns 1..sides. Tests replace this.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public ForkRandomWeather(World world) => _world = world;

    int Roll(int lo, int hi) => lo + Dice(hi - lo + 1) - 1;
    /// <summary>The sum of <paramref name="dice"/> dice of <paramref name="sides"/> sides, and <paramref name="plus"/>.</summary>
    int Sum(int dice, int sides, int plus = 0) { int sum = plus; for (int i = 0; i < dice; i++) sum += Dice(sides); return sum; }

    /// <summary>Game hours between rolls; 0 when there are none.</summary>
    public static int Hours(World w)
    {
        int h = w.Module.Locals.Ints.GetValueOrDefault(HoursVariable);
        return h < 0 ? 0 : h == 0 ? 1 : h;
    }

    public static bool Outdoors(Area a) => !a.IsInterior && !a.IsUnderground;

    public static int Climate(Area a)
    {
        int c = a.Locals.Ints.GetValueOrDefault(ClimateLocal);
        return c == Cold || c == Desert ? c : Temperate;
    }

    /// <summary>The wind a kind of weather brings, in miles an hour.</summary>
    public int WindOf(int kind) => kind switch
    {
        Weather.Windy => Roll(11, 30),
        Weather.Thunderstorm or Weather.SleetStorm or Weather.DustStorm => Roll(31, 50),
        Weather.Windstorm or Weather.Blizzard => Roll(51, 74),
        Weather.Hurricane => Roll(75, 174),
        Weather.Tornado => Roll(175, 300),
        _ => Roll(0, 10),
    };

    /// <summary>The wind that Table 3-24 gives for it, as the sea sees it: 1 calm (to 20 mph), 2 rough (strong and severe), 3 storm.</summary>
    public static int WavesOf(int wind) => wind > 50 ? 3 : wind > 20 ? 2 : 1;

    bool Freezing(Area a) => Climate(a) == Cold || Climate(a) == Temperate && _world.Clock.Month is 12 or 1 or 2;

    float _move;

    public void Step(float dt)
    {
        if ((_move += dt) >= 0.5f) { float moved = _move; _move = 0; MoveFunnels(moved); }
        if ((_wait += dt) < 1) return;
        _wait = 0;
        int hours = Hours(_world);
        if (hours == 0 || !_world.Pnp(PnpRule.Environment)) return;
        long now = _world.Clock.TotalMs, hourMs = _world.Clock.HourMs;
        foreach (var area in _world.Areas.ToList())
        {
            if (!Outdoors(area) || area.Locals.Ints.GetValueOrDefault(FixedLocal) != 0) continue;
            if (!_states.TryGetValue(area.Id, out var s)) { s = new State(); _states[area.Id] = s; }
            long step = hours * hourMs;
            if (s.NextMs == 0 || s.NextMs - now > step) s.NextMs = now;       // never rolled, or the clock was set back
            if (now >= s.NextMs)
            {
                s.NextMs += step;
                if (s.NextMs <= now) s.NextMs = now + step;                   // the clock jumped on: one roll, not one for each hour
                if (now < s.EndsMs) Turn(area, s, s.Kind);                    // a storm goes on: its wind and direction change
                else Begin(area, s, Pick(area), now);
            }
            else if (s.EndsMs != 0 && now >= s.EndsMs) Begin(area, s, Weather.Normal, now);   // it blew itself out
            else if (s.TornadoTo != 0) Write(area, s);
            Funnel(area, s, now);
        }
    }

    /// <summary>接口 542: the funnel of the area's tornado, or null.</summary>
    public static Placeable? FunnelOf(Area area) =>
        area.Objects.OfType<Placeable>().FirstOrDefault(p => p.Tag == FunnelTag && p.Locals.Ints.GetValueOrDefault(FunnelLocal) != 0 && !p.IsDestroyed);

    /// <summary>Puts the funnel in the area while a tornado lasts and takes it away when it is over.</summary>
    void Funnel(Area area, State s, long now)
    {
        bool tornado = s.Kind == Weather.Tornado && now < s.EndsMs || TornadoNow(s);
        var funnel = FunnelOf(area);
        if (!tornado) { if (funnel != null) { _world.Destroy(funnel); } return; }
        if (funnel != null) return;
        var table = _world.Resources.TwoDA(FunnelTable);
        bool has = table.RowCount > 0;
        float width = Math.Max(1, area.Width) * TileMetres, height = Math.Max(1, area.Height) * TileMetres;
        Vector3 at = new(width / 2, height / 2, 0);
        for (int tries = 0; tries < 30; tries++)
        {
            float x = Dice(1000) / 1000f * width, y = Dice(1000) / 1000f * height;
            if (area.Walkmesh.HighestGround(x, y) is { } z) { at = new Vector3(x, y, z); break; }
        }
        var p = new Placeable { Tag = FunnelTag, Name = new LocString("Tornado"), Appearance = has ? table.GetInt(0, "Appearance", FunnelAppearance) : FunnelAppearance, Static = false };
        p.Template.SetInt("Appearance", p.Appearance);
        p.Locals.Ints[FunnelLocal] = 1;
        if (has && table.GetFloat(0, "Pull", 0) is > 0 and var pull) p.Locals.Floats[PullLocal] = pull;
        if (has && table.GetFloat(0, "Radius", 0) is > 0 and var radius) p.Locals.Floats[RadiusLocal] = radius;
        _world.Register(p);
        _world.AddToArea(p, area, at, 0f, exact: true, enterEvent: false);
    }

    /// <summary>The funnel goes the way the wind blows (OW_WIND_DIR, 1-360 degrees from east counter-clockwise), at its speed; past the edge of the area it comes in on the other side.</summary>
    void MoveFunnels(float dt)
    {
        foreach (var area in _world.Areas)
        {
            if (FunnelOf(area) is not { } funnel) continue;
            float speed = _world.Resources.TwoDA(FunnelTable) is { RowCount: > 0 } t && t.GetFloat(0, "Speed", 0) is > 0 and var s ? s : FunnelSpeed;
            float a = area.Locals.Ints.GetValueOrDefault(WindDirLocal) * MathF.PI / 180f;
            float width = Math.Max(1, area.Width) * TileMetres, height = Math.Max(1, area.Height) * TileMetres;
            float x = funnel.Position.X + MathF.Cos(a) * speed * dt, y = funnel.Position.Y + MathF.Sin(a) * speed * dt;
            x = (x % width + width) % width; y = (y % height + height) % height;
            float z = area.Walkmesh.HighestGround(x, y) ?? funnel.Position.Z;
            _world.Jump(funnel, new Location(area.Id, new Vector3(x, y, z), funnel.FacingDegrees), teleport: false);
        }
    }

    bool TornadoNow(State s) => s.TornadoTo != 0 && _world.Clock.TotalMs >= s.TornadoFrom && _world.Clock.TotalMs < s.TornadoTo;

    /// <summary>One roll on Table 3-23 for the area's climate (the weather itself; durations are <see cref="Begin"/>'s).</summary>
    public int Pick(Area area)
    {
        int climate = Climate(area), r = Dice(100);
        if (r <= 70) return Weather.Normal;
        if (r <= 80) return climate == Desert ? Weather.Windy : Dice(100) <= (climate == Cold ? 30 : 50) ? Weather.HeatWave : Weather.ColdSnap;
        if (r <= 90) return climate == Desert ? Weather.Windy : Weather.Precipitation;
        if (r <= 99)
            return climate == Desert ? Weather.DustStorm
                : climate == Cold || Dice(2) == 2 && Freezing(area) ? Weather.SleetStorm : Weather.Thunderstorm;
        if (climate == Desert) return Weather.Downpour;
        if (climate == Cold) return Weather.Blizzard;
        return Dice(4) switch { 1 => Weather.Windstorm, 2 => Freezing(area) ? Weather.Blizzard : Weather.Windstorm, 3 => Weather.Hurricane, _ => Weather.Tornado };
    }

    /// <summary>Starts a kind of weather in an area, with the time the book gives it.</summary>
    void Begin(Area area, State s, int kind, long now)
    {
        long hour = _world.Clock.HourMs, minute = hour / 60;
        s.Kind = kind;
        s.TornadoFrom = s.TornadoTo = 0;
        s.EndsMs = kind switch
        {
            Weather.Precipitation or Weather.Downpour => now + Sum(2, 4) * hour,
            Weather.Thunderstorm or Weather.SleetStorm or Weather.DustStorm => now + Sum(2, 4, -1) * hour,
            Weather.Windstorm => now + Sum(1, 6) * hour,
            Weather.Blizzard => now + Sum(1, 3) * 24 * hour,
            Weather.Hurricane => now + Roll(24, 48) * hour,
            Weather.Tornado => now + Sum(1, 6) * 10 * minute,
            _ => 0,
        };
        // One thunderstorm in ten brings a tornado, somewhere in its time.
        if (kind == Weather.Thunderstorm && Dice(10) == 1)
        {
            long last = Sum(1, 6) * 10 * minute, room = Math.Max(0, s.EndsMs - now - last);
            s.TornadoFrom = now + (long)(Dice(1000) / 1000.0 * room) + 1;
            s.TornadoTo = s.TornadoFrom + last;
            s.TornadoWind = Roll(175, 300);
        }
        if (kind == Weather.Precipitation) area.Locals.Ints[PrecipLocal] = Precipitation(area);
        else area.Locals.Ints.Remove(PrecipLocal);
        area.Locals.Touch(PrecipLocal);
        Turn(area, s, kind);
    }

    int Precipitation(Area area)
    {
        int r = Dice(100);
        bool freezing = Freezing(area);
        return r <= 30 ? Fog : r <= 90 ? freezing ? Snow : Rain : freezing ? Sleet : Rain;
    }

    /// <summary>A roll that changes the wind inside the same weather, and turns it a little: up to 45 degrees either way.</summary>
    void Turn(Area area, State s, int kind)
    {
        int dir = area.Locals.Ints.GetValueOrDefault(WindDirLocal);
        dir = dir is < 1 or > 360 ? Roll(1, 360) : (dir - 1 + Roll(-45, 45) + 360) % 360 + 1;
        area.Locals.Ints[WindDirLocal] = dir;
        area.Locals.Touch(WindDirLocal);
        s.Wind = WindOf(kind);
        Write(area, s);
    }

    /// <summary>Puts the state in the area's variables (only what changed is touched).</summary>
    void Write(Area area, State s)
    {
        int wind = TornadoNow(s) ? s.TornadoWind : s.Wind;
        void Set(string name, int value)
        {
            if (value == 0 ? area.Locals.Ints.Remove(name) : area.Locals.Ints.GetValueOrDefault(name) != value)
            {
                if (value != 0) area.Locals.Ints[name] = value;
                area.Locals.Touch(name);
            }
        }
        Set(WindLocal, wind);
        Set(WavesLocal, WavesOf(wind));
        Set(WeatherLocal, s.Kind);
        // Dust is the storm's, and goes with it; a sandstorm somebody else started is left alone.
        bool dust = s.Kind == Weather.DustStorm;
        if (dust && area.Locals.Ints.GetValueOrDefault(DustLocal) == 0) { s.DustMine = true; Set(DustLocal, 1); }
        else if (!dust && s.DustMine) { s.DustMine = false; Set(DustLocal, 0); }
    }
}
