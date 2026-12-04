namespace OpenWinter.Game.Rules;

/// <summary>
/// The moon (request 363, lycanthropes): its phase and whether it is a full-moon day, from the campaign's game days (a month
/// is 28 days). A cycle is <see cref="CycleLocal"/> game days (module local int, default 28 = one game month); day 0 of the
/// cycle is the new moon, shifted by <see cref="OffsetLocal"/> days. The full moon lasts <see cref="FullDaysLocal"/> game
/// days (default 3, as the book has it), centred on the middle of the cycle; a whole game day counts, night and day. The
/// phase is one of eight: <see cref="New"/> 0, waxing crescent 1, first quarter 2, waxing gibbous 3, <see cref="Full"/> 4,
/// waning gibbous 5, last quarter 6, waning crescent 7 (every full-moon day is phase 4 under the defaults).
/// </summary>
public static class ForkMoon
{
    public const string CycleLocal = "OW_MOON_CYCLE", OffsetLocal = "OW_MOON_OFFSET", FullDaysLocal = "OW_MOON_FULL_DAYS";
    public const int New = 0, Full = 4, DefaultCycle = 28, DefaultFullDays = 3;

    public static int Cycle(World w) => Math.Clamp(w.Module.Locals.Ints.GetValueOrDefault(CycleLocal, DefaultCycle), 2, 4000);

    /// <summary>The day of the moon's cycle, 0 (new moon) to cycle - 1.</summary>
    public static int Day(World w) => DayOf(w, w.Clock.DayNumber);

    /// <summary>The day of the moon's cycle for a game day number.</summary>
    public static int DayOf(World w, long dayNumber)
    {
        int cycle = Cycle(w);
        long d = (dayNumber + w.Module.Locals.Ints.GetValueOrDefault(OffsetLocal)) % cycle;
        return (int)(d < 0 ? d + cycle : d);
    }

    /// <summary>The phase, 0 to 7.</summary>
    public static int Phase(World w)
    {
        int cycle = Cycle(w);
        return (Day(w) * 8 + cycle / 2) / cycle % 8;
    }

    /// <summary>Game days until the next full-moon day starts: 0 on one, -1 when the moon is never full.</summary>
    public static int DaysToFull(World w)
    {
        int cycle = Cycle(w);
        int days = Math.Clamp(w.Module.Locals.Ints.GetValueOrDefault(FullDaysLocal, DefaultFullDays), 0, cycle);
        if (days == 0) return -1;
        if (IsFull(w)) return 0;
        int start = cycle / 2 - (days - 1) / 2;
        return ((start - Day(w)) % cycle + cycle) % cycle;
    }

    /// <summary>Whether today is a full-moon day.</summary>
    public static bool IsFull(World w) => IsFullOn(w, w.Clock.DayNumber);

    /// <summary>Whether a game day number is a full-moon day.</summary>
    public static bool IsFullOn(World w, long dayNumber)
    {
        int cycle = Cycle(w);
        int days = Math.Clamp(w.Module.Locals.Ints.GetValueOrDefault(FullDaysLocal, DefaultFullDays), 0, cycle);
        int start = cycle / 2 - (days - 1) / 2, d = DayOf(w, dayNumber);
        return days > 0 && (d - start + cycle) % cycle < days;
    }

    /// <summary>
    /// Whether it is a full-moon night: after dusk until dawn (the module's dusk and dawn hours), the night belonging to the
    /// game day it starts on, so the small hours after midnight are still the night of the day before.
    /// </summary>
    public static bool IsFullNight(World w)
    {
        var clock = w.Clock;
        if (clock.Hour > clock.DuskHour) return IsFullOn(w, clock.DayNumber);
        return clock.Hour < clock.DawnHour && IsFullOn(w, clock.DayNumber - 1);
    }
}
