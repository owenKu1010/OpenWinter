using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A race's level adjustment under each rule set (a fork addition, request 208). The engine keeps no ECL of its own: PRC's
/// scripts read ecl.2da's LA column for a race (inc_ecl GetTotalLA through Get2DACache). Under tabletop rules a race whose
/// racialtypes row fills ForkPnpLA has that number instead: the script command Get2DAString("ecl", "LA", race) answers it,
/// so every script that counts experience or ECL from ecl.2da gets the book's number (Fiend Folio p.138 shyft +3, where
/// PRC8's ecl.2da has 1). Classic rules, and a race with an empty ForkPnpLA, keep ecl.2da's. A race laid over the
/// character (OW_RACE_OVERLAY) changes nothing: it is the character's own race row that is read, as before.
/// </summary>
public static class ForkLevelAdjustment
{
    public const string Column = "ForkPnpLA";

    /// <summary>The tabletop number for the race, if this is tabletop play and its row fills ForkPnpLA.</summary>
    static int? Pnp(World w, int race) =>
        race >= 0 && ForkRaceGaps.Tabletop(w) && int.TryParse(w.Resources.TwoDA("racialtypes").Get(race, Column).Trim(), out int la) ? la : null;

    /// <summary>Whether the race's number comes from ForkPnpLA (tabletop play, the column filled).</summary>
    public static bool UsesPnp(World w, int race) => Pnp(w, race) != null;

    /// <summary>The race's level adjustment under the rules in play: ForkPnpLA (tabletop, when filled), else ecl.2da's LA.</summary>
    public static int OfRace(World w, int race) => Pnp(w, race) ?? w.Resources.TwoDA("ecl").GetInt(race, "LA", 0);

    /// <summary>The creature's race's level adjustment (its own race row, and what its race picks add, request 457; templates and buy-offs are PRC's to add).</summary>
    public static int Of(World w, Creature c) => (DragonAge(w, c) ?? OfRace(w, c.Race)) + ForkRaceChoice.ExtraLA(w, c);   // 478: a true dragon's age; 457: a pick finished with none

    /// <summary>Request 478: a true dragon's level adjustment at its present age (fork_dragon.2da LA, tabletop rules only), null when it has none.</summary>
    static int? DragonAge(World w, Creature c) => ForkRaceGaps.Tabletop(w) ? ForkDragons.StepLA(w, c) ?? ForkDragons.AgeLA(w, c) : null;   // 671: table 3-21 over the age's

    /// <summary>What Get2DAString answers in place of the file for ecl.2da's LA under tabletop rules; null to read the file.</summary>
    public static string? TwoDAOverride(World w, string table, string column, int row) =>
        string.Equals(table, "ecl", StringComparison.OrdinalIgnoreCase) && string.Equals(column, "LA", StringComparison.OrdinalIgnoreCase)
        && Pnp(w, row) is { } la ? la.ToString() : null;
}
