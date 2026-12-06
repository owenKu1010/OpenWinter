using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Forced racial Hit Dice (F8, 2026-12-06; the user: "也加入強制HD的開關"). Monster Manual 3.5 p.290–291, "Monsters as
/// Races": a monster played as a character has all of its racial Hit Dice from the start, and its effective character
/// level is those Hit Dice plus its level adjustment. With the module local int <see cref="Variable"/> = 1 (or 2 and the
/// tabletop rules played: <see cref="TabletopOnly"/>, a new game's default since the user's "桌面如果是的話就預設吧") a character
/// whose race has racial Hit Dice (ecl.2da RaceClass, RaceHD, as PRC8 fills them) takes every one of them in that
/// racial class before any other class, the first level included; on entering the game it is given the experience for
/// all of them, so it goes up through them at once in the level-up window, choosing its own feats and skills.
/// Unlike Savage Species' monster classes (<see cref="ForkMonsterClass"/>, a level at a time, some levels without a
/// Hit Die, other classes only after it is finished, and the race's powers coming level by level), the race's Hit Dice
/// come whole: a race with a monster class takes its racial class instead while this is on, and the monster class's
/// table then gives it all it has at that many Hit Dice. It replaces PRC8's PRC_XP_USE_SIMPLE_RACIAL_HD (and its _NO_FREE_XP, _NO_SELECTION).
/// </summary>
public static class ForkRacialHitDice
{
    public const string Variable = "OW_RACIAL_HD_FORCED";
    /// <summary>Creature local int: the experience for the racial Hit Dice was given (once a character).</summary>
    public const string GivenLocal = "OW_RACIAL_HD_XP";

    /// <summary>The value of <see cref="Variable"/> that forces them only while the tabletop rules are played.</summary>
    public const int TabletopOnly = 2;

    public static bool On(World w) => w.Module.Locals.Ints.GetValueOrDefault(Variable) switch
    {
        0 => false,
        TabletopOnly => ForkRaceGaps.Tabletop(w),
        _ => true,
    };

    /// <summary>The race's racial class and Hit Dice (ecl.2da RaceClass, RaceHD), or (-1, 0).</summary>
    public static (int Class, int Dice) OfRace(World w, int race)
    {
        if (race < 0) return (-1, 0);
        var t = w.Resources.TwoDA("ecl");
        int cls = t.GetInt(race, "RaceClass", -1), dice = t.GetInt(race, "RaceHD", 0);
        return cls >= 0 && dice > 0 ? (cls, dice) : (-1, 0);
    }

    /// <summary>The racial class the creature must still take levels in, and how many; (-1, 0) when none (or the switch is off).</summary>
    public static (int Class, int Owed) Owed(World w, Creature c)
    {
        if (!On(w)) return (-1, 0);
        var (cls, dice) = OfRace(w, c.Race);
        if (cls < 0) return (-1, 0);
        int owed = dice - CreatureRules.ClassLevel(c, cls);
        return owed > 0 ? (cls, owed) : (-1, 0);
    }

    /// <summary>Whether the switch is on and the creature's race has racial Hit Dice.</summary>
    public static bool Applies(World w, Creature c) => On(w) && OfRace(w, c.Race).Class >= 0;

    /// <summary>Why the creature can't take a level in the class, or null.</summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        var (owedClass, owed) = Owed(w, c);
        if (owedClass < 0 || cls == owedClass) return null;
        string name = Progression.ProgressionRules.ClassName(w, owedClass);
        return $"Your race's Hit Dice come first: {owed} more level(s) of {name}.";
    }

    /// <summary>Whether the creature takes that class as its race's Hit Dice now (the class's own player and table limits are then waived).</summary>
    public static bool Taking(World w, Creature c, int cls) => Owed(w, c).Class is >= 0 and var owed && owed == cls;

    /// <summary>
    /// On entering: a character still owed its racial Hit Dice, and never given them, gets the experience for its
    /// level plus those (a character with no levels yet is built first in the character creation, as level 1).
    /// </summary>
    public static void Grant(World w, Creature c)
    {
        if (!c.IsPC || c.TotalLevel <= 0 || c.Locals.Ints.GetValueOrDefault(GivenLocal) != 0) return;
        var (_, owed) = Owed(w, c);
        if (owed <= 0) return;
        c.Locals.Ints[GivenLocal] = 1;
        int need = CreatureRules.XPForLevel(w, c.TotalLevel + owed);
        if (need < int.MaxValue && c.Experience < need) CreatureRules.SetXP(w, c, need);
    }
}
