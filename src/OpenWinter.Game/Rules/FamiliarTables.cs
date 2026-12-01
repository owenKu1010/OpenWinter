using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Familiar tables: NWN's classic hen_familiar vs PRC's PnP 3.5 prc_familiar.
/// The row ids are table-local; the creature stores which table it came from in the
/// "PnpFamiliar" local so a later toggle does not turn a bat into a panther.
/// </summary>
public static class FamiliarTables
{
    public const string Classic = "hen_familiar";
    public const string Pnp = "prc_familiar";
    public const string PnpLocal = "PnpFamiliar";

    public static bool PnpAvailable(World w) => w.Resources.TwoDA(Pnp).RowCount > 0;

    /// <summary>The table to use for a new pick: PnP only when asked for and the module has it.</summary>
    public static string Resolve(World w, bool pnp) => pnp && PnpAvailable(w) ? Pnp : Classic;

    /// <summary>Whether this creature was created with the PnP table (and that table still exists).</summary>
    public static bool IsPnp(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(PnpLocal) != 0 && PnpAvailable(w);

    /// <summary>
    /// The rule for the familiar a level gives: a character that already has one keeps the rule it was taken under
    /// (the rows of the two tables are different animals); a new one follows the host's (<see cref="PnpRule.Familiars"/>).
    /// </summary>
    /// <param name="before">The character before the level.</param>
    public static bool Rule(World w, Creature before) =>
        before.Feats.Contains(NwRules.FeatSummonFamiliar) ? IsPnp(w, before) : ForNew(w);

    /// <summary>Whether new familiars are the 3.5 ones.</summary>
    public static bool ForNew(World w) => w.Pnp(PnpRule.Familiars) && PnpAvailable(w);

    public static string For(World w, Creature c) => IsPnp(w, c) ? Pnp : Classic;

    /// <summary>A row with a blueprint; rows 9-10 of PRC's table (lizard, toad) have none.</summary>
    public static bool Valid(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount && t.Get(row, "BASERESREF").Length > 0;
    }

    /// <summary>First usable row (0 for the classic table, 1 for PRC's; its row 0 is blank).</summary>
    public static int Default(World w, bool pnp)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "BASERESREF").Length > 0) return r;
        return 0;
    }

    public static string BaseResRef(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount ? t.Get(row, "BASERESREF").ToLowerInvariant() : "";
    }
}
