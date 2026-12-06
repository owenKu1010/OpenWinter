using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Wind and the state of the water (a fork addition, tabletop rules; flight and swimming each read it under their own sub-rule).
/// The engine has no weather of its own, so a script or the module's designer says how hard it blows, with ints:
/// <list type="bullet">
/// <item>OW_WIND: the wind in miles an hour. On a trigger it marks that ground, on an area that area, on the module every open-sky area
/// (not an interior or underground one); a greater dust storm (OW_DUST) is a severe wind of at least 31;</item>
/// <item>OW_WIND_DIR: the way it blows, 1 to 360 degrees counter-clockwise from east (360 is east, 90 north), marked as OW_WIND is; without it
/// a fixed way for each area;</item>
/// <item>OW_WAVES: 1 calm, 2 rough, 3 stormy water, marked the same way; without it a strong wind (21 mph) makes the water rough and a
/// severe one (31 mph) stormy.</item>
/// </list>
/// The d20 SRD (Weather: Table: Wind Effects) gives a wind's force, the save against it and what it does to a creature of each size; a flier
/// counts as one size smaller. The Swim skill's DC is 10 in calm water, 15 in rough and 20 in stormy (SRD, Skills: Swim). Ground creatures,
/// and a tornado's funnel, are <see cref="ForkWindSystem"/>'s; ranged attacks take <see cref="RangedModifier"/>. Flames and listening are not kept.
/// </summary>
public static class ForkWind
{
    public const string WindLocal = "OW_WIND", DirectionLocal = "OW_WIND_DIR", WavesLocal = "OW_WAVES";

    /// <summary>Wind forces, by the SRD's miles an hour: 0-10 light, 11-20 moderate, 21-30 strong, 31-50 severe, 51-74 windstorm, 75-174 hurricane, 175 and up tornado.</summary>
    public const int Light = 0, Moderate = 1, Strong = 2, Severe = 3, Windstorm = 4, Hurricane = 5, Tornado = 6;
    /// <summary>What a wind does to a flier: nothing, checked (blown back 1d6x5 feet), knocked down (1d6x10 feet), blown away (2d6x10 feet and 2d6 nonlethal damage).</summary>
    public const int None = 0, Checked = 1, KnockedDown = 2, BlownAway = 3;
    public const int CalmWater = 1, RoughWater = 2, StormyWater = 3;
    public const int DustStormMph = 31;

    public static int Force(int mph) => mph switch
    {
        <= 10 => Light, <= 20 => Moderate, <= 30 => Strong, <= 50 => Severe, <= 74 => Windstorm, <= 174 => Hurricane, _ => Tornado,
    };

    public static string ForceName(int force) => force switch
    {
        Light => "light", Moderate => "moderate", Strong => "strong", Severe => "severe", Windstorm => "a windstorm", Hurricane => "a hurricane", _ => "a tornado",
    };

    /// <summary>The Fortitude save against the wind (SRD): none under a strong wind.</summary>
    public static int SaveDc(int force) => force switch { Strong => 10, Severe => 15, Windstorm => 18, Hurricane => 20, Tornado => 30, _ => 0 };

    /// <summary>
    /// What a wind of this force does to a creature of this size (CREATURE_SIZE_*: 1 tiny, 2 small, 3 medium, 4 large, 5 huge, 6 and up gargantuan
    /// and colossal); a flier counts as one size smaller, so a size 0 is smaller than tiny.
    /// </summary>
    public static int Effect(int force, int size, bool flying)
    {
        int s = Math.Max(0, flying ? size - 1 : size);
        // The biggest size each effect reaches: blown away, knocked down, checked.
        (int Away, int Down, int Check) = force switch
        {
            Strong => (-1, 1, 1),
            Severe => (1, 2, 3),
            Windstorm => (2, 3, 5),
            Hurricane => (3, 4, 5),
            Tornado => (4, 5, 99),
            _ => (-1, -1, -1),
        };
        return s <= Away ? BlownAway : s <= Down ? KnockedDown : s <= Check ? Checked : None;
    }

    /// <summary>The wind (mph) at a place; 0 in calm air.</summary>
    public static int Speed(World w, Area area, Vector3 at)
    {
        bool roofed = area.IsInterior || area.IsUnderground;
        int mph = ForkTerrain.Marked(area, at, WindLocal);
        if (mph == 0 && !roofed) mph = w.Module.Locals.Ints.GetValueOrDefault(WindLocal);
        if (mph == 0 && !roofed && w.RandomWind) mph = Weather(w, area, 0);
        if (!roofed && ForkTerrain.Marked(area, at, ForkWeatherSystem.DustLocal) > 0) mph = Math.Max(mph, DustStormMph);
        return Math.Max(0, mph);
    }

    /// <summary>
    /// The wind of the optional weather (<see cref="PnpRule.Wind"/>): a fixed roll for each area and each three hours of game time, so it holds for a
    /// while (six minutes at the usual clock) and then changes. A part of a hundred: 40 calm to light (0-10 mph), 35 moderate (11-20), 17 strong (21-30),
    /// 7 severe (31-50), 1 a windstorm (51-60). The spread is ours; the SRD gives only the forces. <paramref name="part"/> 0 is the speed, 1 the way
    /// (a number to take modulo 360).
    /// </summary>
    static int Weather(World w, Area area, int part)
    {
        uint h = unchecked((uint)(area.Id * 2654435761u) ^ (uint)(w.Clock.TotalHours / 3) * 40503u ^ (uint)part * 97u);
        h ^= h >> 15; h = unchecked(h * 2246822519u); h ^= h >> 13; h = unchecked(h * 3266489917u); h ^= h >> 16;
        if (part != 0) return (int)(h % 360u);
        int roll = (int)(h % 100u), spread = (int)(h / 100u % 10u);
        return roll switch { < 40 => spread, < 75 => 11 + spread, < 92 => 21 + spread, < 99 => 31 + spread * 2, _ => 51 + spread };
    }

    /// <summary>The way the wind blows at a place, as a unit vector on the ground.</summary>
    public static Vector2 Direction(World w, Area area, Vector3 at)
    {
        int degrees = ForkTerrain.Marked(area, at, DirectionLocal);
        if (degrees == 0) degrees = w.Module.Locals.Ints.GetValueOrDefault(DirectionLocal);
        if (degrees == 0 && !(area.IsInterior || area.IsUnderground) && w.RandomWind) degrees = 1 + Weather(w, area, 1) % 360;
        if (degrees == 0) degrees = 1 + (int)(area.Id * 137u % 360u);
        float rad = degrees * MathF.PI / 180f;
        return new Vector2(MathF.Cos(rad), MathF.Sin(rad));
    }

    /// <summary>
    /// What the wind does to a ranged attack from where the attacker stands (SRD Table: Wind Effects, normal weapons): -2 in a strong wind, -4 in a
    /// severe one, impossible from a windstorm on (a -20 here, so only a natural 20 hits).
    /// </summary>
    public static int RangedModifier(World w, Creature c)
    {
        if (c.Area is not { } area || !ForkRaceGaps.Tabletop(w)) return 0;
        return Force(Speed(w, area, c.Position)) switch { Strong => -2, Severe => -4, >= Windstorm => -20, _ => 0 };
    }

    /// <summary>
    /// Moves a creature <paramref name="length"/> metres from <paramref name="from"/> the way of <paramref name="dir"/> over the ground it walks (or flies)
    /// on; false, and nothing moved, where there is no ground or a wall or a closed door is in the way.
    /// </summary>
    public static bool Shift(World w, Creature c, Vector3 from, Vector2 dir, float length)
    {
        if (c.Area is not { } area) return false;
        var ground = CreatureRules.GroundFor(w, c);
        var to = new Vector3(from.X + dir.X * length, from.Y + dir.Y * length, c.Position.Z);
        if (ground.GroundHeight(to.X, to.Y, to.Z) is not { } h) return false;
        to.Z = h;
        if (ground.ClosedDoorBetween(from, to, CreatureRules.FlyStep) != 0 || ground.Trace(from, to, CreatureRules.FlyStep) < 0.999f) return false;
        c.Position = to;
        area.CreatureGrid.Update(c);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>The water where a creature is: 1 calm, 2 rough, 3 stormy.</summary>
    public static int WaterState(World w, Creature c)
    {
        if (c.Area is not { } area) return CalmWater;
        int set = ForkTerrain.Marked(area, c.Position, WavesLocal);
        if (set is >= CalmWater and <= StormyWater) return set;
        int mph = Speed(w, area, c.Position);
        return mph >= DustStormMph ? StormyWater : mph > 20 ? RoughWater : CalmWater;
    }

    /// <summary>The Swim skill's DC for water in this state (SRD): 10, 15 or 20.</summary>
    public static int WaterDc(int state) => state switch { RoughWater => 15, StormyWater => 20, _ => CreatureRules.SwimDc };

    public static int WaterDc(World w, Creature c) => WaterDc(WaterState(w, c));
}
