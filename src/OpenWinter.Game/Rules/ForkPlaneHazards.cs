using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What some planes do beyond the traits' table (DMG 3.5 p.157–167, each plane's page; tabletop rule PlaneTraits):
/// <list type="bullet">
/// <item>Limbo (Element "random"): raw Limbo is fire, water, air or earth by turns, a quarter each, and the regions drift
/// every round. Here each 12 m square of an area takes one of the four anew each round. A stable place (the area's local
/// int OW_PLANE_STABLE, or a trigger with that local int) is none of them, and its magic is not wild: Limbo's
/// permanent structures and stabilized regions (about half a mile across) work so.</item>
/// <item>Special "wild20": the wild magic check is DC 20 + spell level, not 15 (Limbo).</item>
/// <item>Special "wind" (Pandemonium): the howling winds give ranged attacks −2, and a Tiny or smaller creature makes
/// Fortitude DC 10 each round or is blown away (knocked down, here). Shelter (OW_PLANE_SHELTER) keeps the wind off.
/// The size is the one the wind takes it as (接口 323, ForkWindBlown: OW_WIND_SIZE, OW_WIND_BLOWN).</item>
/// <item>Special "trap" (Hades, Elysium): a creature that is not an outsider makes a Will save each week it stays, DC 10 +
/// the weeks it has been there in a row; failing, it is bound to the plane (local string OW_PLANE_TRAPPED = the plane) and
/// can't leave it by its own will: plane travel led by it goes nowhere, and it stays behind when its party goes. Only
/// wish or miracle frees it: cast on the creature, or on oneself (<see cref="Cast"/>); or bought as a spellcasting
/// service from a placeable with the local int OW_PLANE_UNBIND (<see cref="ForkPlanePortals"/>), so a lone character
/// has a way without a DM; a script does so by deleting the local. Leaving the plane starts the count again.</item>
/// <item>Outlands: the area's local int OW_PLANE_SPIRE_MILES is how far it is from the Spire. Closer in, spells of a level
/// and up are hindered (Spellcraft DC 35 or they fail), and nearer still restricted (they fail); within 500 miles nobody
/// reaches the Astral Plane. See <see cref="Hindered"/> and <see cref="Restricted"/>.</item>
/// </list>
/// </summary>
public sealed class ForkPlaneHazards(World world)
{
    public const string StableLocal = "OW_PLANE_STABLE", TrappedLocal = "OW_PLANE_TRAPPED", SpireLocal = "OW_PLANE_SPIRE_MILES";
    public const string TrapPlaneLocal = "OW_PLANE_TRAP_ON", TrapHoursLocal = "OW_PLANE_TRAP_HOURS";
    public const string Wild20 = "wild20", Wind = "wind", Trap = "trap";
    public const int ElementRandom = 6, ElementCold = 7;
    /// <summary>How big a drifting region of raw Limbo is (metres).</summary>
    public const float LimboCell = 12f;
    const int HoursPerWeek = 168, WindDc = 10;
    const double RoundSeconds = 6.0;
    const int RaceOutsider = 20;

    long _round = -1, _hour = long.MinValue;

    /// <summary>A die (1..sides). Tests set it.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>Whether a plane's (or the area's own) Special column names the word.</summary>
    public static bool Special(World w, Area area, string word) =>
        ForkPlanes.Trait(w, area, "Special").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(s => s.Equals(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a spot is stable ground in a changing plane: the area marked so, or a trigger there.</summary>
    public static bool Stable(Area area, Vector3 at) =>
        area.Locals.Ints.GetValueOrDefault(StableLocal) != 0 || ForkTerrain.Marked(area, at, StableLocal) > 0;

    /// <summary>The element a spot of raw Limbo is in this round: air, earth, fire or water (1–4), the same for a whole region.</summary>
    public static int LimboElement(Area area, Vector3 at, long round)
    {
        int cx = (int)MathF.Floor(at.X / LimboCell), cy = (int)MathF.Floor(at.Y / LimboCell);
        uint h = area.Id * 2654435761u ^ (uint)cx * 40503u ^ (uint)cy * 2246822519u ^ (uint)round * 3266489917u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
        return 1 + (int)(h % 4);
    }

    /// <summary>The round number the drifting regions go by.</summary>
    public long Round => (long)(world.Time / RoundSeconds);

    /// <summary>Whether the wind of the plane blows on the creature (rule on, no shelter).</summary>
    public static bool Windy(World w, Creature c) =>
        w.Pnp(PnpRule.PlaneHazards) && c.Area is { } area && Special(w, area, Wind)
        && ForkTerrain.Marked(area, c.Position, ForkPlaneEnergy.ShelterLocal) <= 0;

    /// <summary>The ranged attack penalty of the wind (DMG p.159).</summary>
    public static int RangedPenalty(World w, Creature attacker) => Windy(w, attacker) ? -2 : 0;

    /// <summary>The DC of the wild magic check where the creature is, before the spell's level.</summary>
    public static int WildDc(World w, Creature c) => c.Area is { } area && Special(w, area, Wild20) ? 20 : 15;

    /// <summary>The plane the creature is bound to, or null.</summary>
    public static string? TrappedOn(Creature c) =>
        c.Locals.Strings.GetValueOrDefault(TrappedLocal) is { Length: > 0 } plane ? plane.Trim().ToLowerInvariant() : null;

    /// <summary>Whether the creature is bound to the plane it is on, and so can't leave by its own will.</summary>
    public static bool HeldHere(World w, Creature c) => TrappedOn(c) is { } plane && plane == ForkPlanes.Of(w, c);

    /// <summary>Frees a creature bound to a plane (wish, miracle).</summary>
    public static void Free(Creature c)
    {
        foreach (string key in new[] { TrappedLocal, TrapPlaneLocal })
            if (c.Locals.Strings.Remove(key)) c.Locals.Touch(key);
        if (c.Locals.Ints.Remove(TrapHoursLocal)) c.Locals.Touch(TrapHoursLocal);
    }

    /// <summary>A spell being cast: wish or miracle frees the bound creature it is cast on, else the bound caster.</summary>
    public static void Cast(World w, Creature caster, int spell, GameObject? target)
    {
        if (!ForkSigil.IsWish(w, spell)) return;
        var who = target is Creature t && TrappedOn(t) != null ? t : caster;
        if (TrappedOn(who) == null) return;
        Free(who);
        if (who.IsPC) w.Output?.SendMessage(who, "The plane's hold on you is broken: you remember who you were.");
    }

    /// <summary>Miles from the Spire where the area is, or 0 when it doesn't say.</summary>
    public static int SpireMiles(Area area) => Math.Max(0, area.Locals.Ints.GetValueOrDefault(SpireLocal));

    /// <summary>The ring of the Outlands a distance falls in: the hundreds of miles, rounded up (1–11; 12 past the last ring; 0 none).</summary>
    static int Ring(int miles) => miles <= 0 ? 0 : Math.Min(12, (miles + 99) / 100);

    /// <summary>
    /// The lowest spell level hindered at that distance (Spellcraft DC 35): 9th within 1,100 miles, 8th within 1,000 and so
    /// on down to 2nd within 400; every spell within 300. 10 (none) farther out or with no distance.
    /// </summary>
    public static int Hindered(int miles) => Ring(miles) switch { 0 or 12 => 10, <= 3 => 0, var r => r - 2 };

    /// <summary>
    /// The lowest spell level that fails at that distance: 9th within 900 miles, 8th within 800 … 2nd within 200; every
    /// spell within 100. 10 (none) farther out or with no distance.
    /// </summary>
    public static int Restricted(int miles) => Ring(miles) switch { 0 or >= 10 => 10, 1 => 0, var r => r };

    /// <summary>Whether the Astral Plane can be reached from the area (not within 500 miles of the Spire).</summary>
    public static bool AstralCut(World w, Area area) => w.Pnp(PnpRule.PlaneHazards) && Ring(SpireMiles(area)) is > 0 and <= 5;

    public void Step()
    {
        if (!world.Pnp(PnpRule.PlaneHazards)) return;
        long round = Round;
        if (round != _round)
        {
            _round = round;
            foreach (var c in world.AllObjects.OfType<Creature>().Where(x => !x.IsDead && x.Area != null).ToList()) Blow(c);
        }
        long hour = world.Clock.TotalHours;
        if (_hour == long.MinValue) _hour = hour;
        if (hour == _hour) return;
        long passed = Math.Max(0, hour - _hour);
        _hour = hour;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => !x.IsDead && x.Area != null).ToList()) Stay(c, passed);
    }

    /// <summary>One round of the wind on a small creature.</summary>
    public void Blow(Creature c)
    {
        if (ForkWindBlown.Effect(c, ForkWindBlown.Strong) < ForkWindBlown.KnockedDown || !Windy(world, c) || ForkProne.Prone(c)) return;   // 接口 323
        if (CreatureRules.RollSave(world, c, NwRules.SaveFort, WindDc, NwRules.SaveTypeAll, null, n => Dice(n) - 1) != CreatureRules.SaveFailed) return;
        var k = EffectConstants.Of(world);
        var down = new Effect { Type = CombatK.EffectKnockdown, SubType = k.Extraordinary, Creator = c.Id };
        world.System<EffectSystem>().Apply(down, k.Temporary, c, (float)RoundSeconds);
        Tell(c, "The wind hurls you off your feet.");
    }

    /// <summary>Hours spent on a plane that binds: each full week a Will save, or bound to it.</summary>
    public void Stay(Creature c, long hours)
    {
        if (c.Area is not { } area) return;
        string plane = ForkPlanes.Of(world, c);
        bool binds = Special(world, area, Trap) && c.Race != RaceOutsider;
        if (!binds || TrappedOn(c) == plane)
        {
            if (!binds && c.Locals.Strings.ContainsKey(TrapPlaneLocal) && TrappedOn(c) == null) Free(c);
            return;
        }
        if (c.Locals.Strings.GetValueOrDefault(TrapPlaneLocal) != plane)
        {
            c.Locals.Strings[TrapPlaneLocal] = plane;
            c.Locals.Touch(TrapPlaneLocal);
            c.Locals.Ints[TrapHoursLocal] = 0;
        }
        int before = c.Locals.Ints.GetValueOrDefault(TrapHoursLocal);
        int now = (int)Math.Min(int.MaxValue, before + hours);
        c.Locals.Ints[TrapHoursLocal] = now;
        c.Locals.Touch(TrapHoursLocal);
        for (int week = before / HoursPerWeek + 1; week <= now / HoursPerWeek; week++)
        {
            if (CreatureRules.RollSave(world, c, NwRules.SaveWill, 10 + week, NwRules.SaveTypeAll, null, n => Dice(n) - 1) != CreatureRules.SaveFailed)
                continue;
            c.Locals.Strings[TrappedLocal] = plane;
            c.Locals.Touch(TrappedLocal);
            Tell(c, "This plane has its hold on you: you no longer wish to leave.");
            return;
        }
    }

    void Tell(Creature c, string text)
    {
        if (c.IsPC) world.Output?.SendMessage(c, text);
    }
}
