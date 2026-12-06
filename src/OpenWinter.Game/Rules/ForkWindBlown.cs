using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 323 (XPH Astral/Ectoplasmic Form, PHB Gaseous Form; DMG 3.5 p.95 Table 3-24 Wind Effects): what a wind does to a
/// creature by its size, and creatures the wind takes as smaller than they are. Both rule sets.
/// <list type="bullet">
/// <item>The creature's int local <see cref="SizeLocal"/> (OW_WIND_SIZE): the wind takes it as that many sizes smaller.</item>
/// <item>The int local <see cref="BlownLocal"/> (OW_WIND_BLOWN) not 0: any wind strong or worse blows it away.</item>
/// </list>
/// <see cref="Effect"/> (OW_WindEffect) gives the table's result for a wind force: <see cref="None"/>,
/// <see cref="Checked"/>, <see cref="KnockedDown"/> or <see cref="BlownAway"/>, and <see cref="SaveDc"/> the Fortitude
/// DC against it. The engine itself goes by it for the howling wind of a plane (ForkPlaneHazards); a module's wind
/// (OW_AreaWind, a spell) asks it from a script. Saved with the creature.
/// </summary>
public static class ForkWindBlown
{
    public const string SizeLocal = "OW_WIND_SIZE", BlownLocal = "OW_WIND_BLOWN";
    /// <summary>DMG wind forces: light, moderate, strong, severe, windstorm, hurricane, tornado.</summary>
    public const int Light = 0, Moderate = 1, Strong = 2, Severe = 3, Windstorm = 4, Hurricane = 5, Tornado = 6;
    public const int None = 0, Checked = 1, KnockedDown = 2, BlownAway = 3;
    const int Tiny = 1, Small = 2, Medium = 3, Large = 4, Huge = 5;

    /// <summary>The size the wind takes the creature as (1 Tiny … 5 Huge, 6 and up larger; 0 and below smaller than Tiny).</summary>
    public static int Size(Creature c) => c.Size - Math.Max(0, c.Locals.Ints.GetValueOrDefault(SizeLocal));

    /// <summary>Whether the wind blows the creature away whatever its size.</summary>
    public static bool AlwaysBlown(Creature c) => c.Locals.Ints.GetValueOrDefault(BlownLocal) != 0;

    /// <summary>What a wind of <paramref name="force"/> does to the creature (Table 3-24).</summary>
    public static int Effect(Creature c, int force)
    {
        if (force < Strong) return None;
        if (AlwaysBlown(c)) return BlownAway;
        int size = Size(c);
        // The largest size blown away, knocked down and checked at each force (-1: none).
        var (blown, down, check) = Math.Min(force, Tornado) switch
        {
            Strong => (-1, Tiny, -1),
            Severe => (Tiny, Small, Medium),
            Windstorm => (Small, Medium, Huge),
            Hurricane => (Medium, Large, Huge),
            _ => (Large, Huge, int.MaxValue),
        };
        if (size <= blown) return BlownAway;
        if (size <= down) return KnockedDown;
        return size <= check ? Checked : None;
    }

    /// <summary>The Fortitude DC against a wind of <paramref name="force"/> (0 below strong).</summary>
    public static int SaveDc(int force) => force switch
    {
        < Strong => 0, Strong => 10, Severe => 15, Windstorm => 18, Hurricane => 20, _ => 30,
    };

    /// <summary>WindEffect (push the creature, the force 0-6; pops the Fortitude DC, then the result 0 none, 1 checked, 2 knocked down, 3 blown away).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "WindEffect")]
    static void WindEffectCall(Nwnx.NwnxCall n)
    {
        int force = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c != null ? Effect(c, force) : None);
        n.Push(c != null ? SaveDc(force) : 0);
    }
}
