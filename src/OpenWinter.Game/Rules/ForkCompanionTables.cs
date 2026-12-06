using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 280: the animal companion of the Player's Handbook (p.35-36). Under the tabletop rules a module with
/// fork_companion.2da reads its companions from it instead of hen_companion.2da: the same columns (STRREF, NAME,
/// DESCRIPTION, BASERESREF) and LevelAdj, what a stronger companion takes off the master's companion level (3, 6, 9,
/// 12, 15; it can only be taken while at least 1 is left). A creature keeps just a row number, so the table's first
/// rows stand for the same animals as hen_companion's. With it the PnP companion also gets Multiattack from level 9
/// and its master's Share Spells. Without the table, and under the classic rules, nothing changes.
/// </summary>
public static class ForkCompanionTables
{
    public const string Table = "fork_companion", Classic = "hen_companion";
    /// <summary>Module string local: a script run on the companion at its master's side when the master gains a level.</summary>
    public const string LevelScriptLocal = "OW_ON_COMPANION_LEVEL";
    public const int MultiattackLevel = 9;

    /// <summary>Whether the PnP table is in force.</summary>
    public static bool Active(World w) => ForkClassRules.Pnp(w) && w.Resources.TwoDA(Table).RowCount > 0;

    public static string For(World w) => Active(w) ? Table : Classic;

    /// <summary>A row of the table in force with a blueprint.</summary>
    public static bool Valid(World w, int row)
    {
        var t = w.Resources.TwoDA(For(w));
        return row >= 0 && row < t.RowCount && t.Get(row, "BASERESREF").Length > 0;
    }

    /// <summary>What the row takes off the companion level (0 outside the PnP table).</summary>
    public static int LevelAdj(World w, int row) =>
        Active(w) && Valid(w, row) ? Math.Max(0, w.Resources.TwoDA(Table).GetInt(row, "LevelAdj", 0)) : 0;

    /// <summary>Whether a master whose companion level is <paramref name="level"/> (nothing taken off) may have this one.</summary>
    public static bool Allowed(World w, int row, int level) => Valid(w, row) && (LevelAdj(w, row) is var adj && (adj == 0 || level - adj >= 1));

    /// <summary>The first row anyone with a companion may have.</summary>
    public static int Default(World w) => Default(w, _ => true);

    /// <summary>The first row anyone with a companion may have among those <paramref name="offered"/> allows (F8-74: not a variant's own).</summary>
    public static int Default(World w, Func<int, bool> offered)
    {
        var t = w.Resources.TwoDA(For(w));
        for (int r = 0; r < t.RowCount; r++) if (Valid(w, r) && LevelAdj(w, r) == 0 && offered(r)) return r;
        for (int r = 0; r < t.RowCount; r++) if (Valid(w, r) && LevelAdj(w, r) == 0) return r;
        return 0;
    }

    /// <summary>
    /// A PnP companion called at <paramref name="level"/>: from 9th, with three or more natural attacks it has
    /// Multiattack, and with fewer its primary natural weapon attacks a second time at -5.
    /// </summary>
    public static void Equip(World w, Creature companion, int level)
    {
        if (!Active(w) || level < MultiattackLevel) return;
        int attacks = NaturalAttacks(w, companion);
        if (attacks >= 3) companion.Locals.Ints[NaturalWeapons.MultiattackLocal] = 1;
        else if (attacks > 0) companion.Locals.Ints[NaturalWeapons.AgainLocal] = 1;
    }

    /// <summary>How many natural attacks a routine of the creature's has: its creature weapons, else its race's.</summary>
    static int NaturalAttacks(World w, Creature c)
    {
        if (w.System<CombatSystem>().Rules is not CreatureCombatRules rules) return 0;
        var slots = rules.Weapons(c).CreatureWeapons;
        return slots.Count > 0
            ? slots.Sum(i => Math.Max(0, i.Locals.Ints.GetValueOrDefault(NaturalWeapons.CountLocal, 1)))
            : NaturalWeapons.Of(w, c).Sum(k => k.Count);
    }

    /// <summary>The master gained a level: the module's script hears of it, on the companion at their side.</summary>
    public static void LevelGained(World w, Creature master)
    {
        if (w.Module?.Locals.Strings.GetValueOrDefault(LevelScriptLocal) is not { Length: > 0 } script
            || ForkStack.CompanionOf(w, master) is not { } companion) return;
        w.Scripts?.Run(script, companion.Id);
    }
}
