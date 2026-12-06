using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_spellaction.2da (E57): the action type casting takes for a caster with a feat, in place of the standard action (or the
/// swift one of a quickened spell). Columns: Feat (needed), Spell (optional spells.2da row) and School (optional letter) to
/// narrow the spells (neither: every spell), Cost (Standard, Move, Swift, Immediate, Free or FullRound, as fork_feataction).
/// The first row the caster qualifies for counts. Tabletop rules only.
/// Request 429: a row with no Feat (empty, ****, -1) is the book's own casting time of the spell, for every caster, with no feat needed: a swift
/// spell, an immediate one (feather fall), a full-round one. Put those rows after the feat rows that bend them, as the first that fits counts.
/// Request 471: optional Uses (the row counts only while Feat has that many uses left today; casting by it spends them) and Local
/// (an integer local of the caster's that must not be 0). A row that counts for a psionic power stands in for fork_powers' Action
/// (a full-round power by a Standard row is a standard action, manifested in the shorter time).
/// </summary>
public static class ForkSpellActions
{
    public const string Table = "fork_spellaction";

    /// <summary>The turn cost casting the spell takes this caster, or <see cref="TurnEconomy.None"/> when the table has no row for it.</summary>
    public static int Cost(World w, Creature c, int spell) => Find(w, c, spell).Cost;

    /// <summary>
    /// Request 471: the row's uses are spent as the cast goes off (called when it is paid for): Uses (above 0) of the row's Feat,
    /// when the row that counts asks for them.
    /// </summary>
    public static void Spend(World w, Creature c, int spell)
    {
        var (row, cost) = Find(w, c, spell);
        if (row < 0 || cost == TurnEconomy.None) return;
        var t = w.Resources.TwoDA(Table);
        int uses = t.GetInt(row, "Uses", 0), feat = t.GetInt(row, "Feat", -1);
        if (uses > 0 && feat >= 0) CreatureRules.AdjustFeatUses(w, c, feat, -uses);
    }

    static (int Row, int Cost) Find(World w, Creature c, int spell)
    {
        if (!Combat.ForkClassRules.Pnp(w) || spell < 0) return (-1, TurnEconomy.None);
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) is >= 0 and var only && only != spell) continue;
            if (t.Get(r, "School").Trim() is { Length: > 0 } school && school != "****"
                && !SpellTable.SchoolLetter(w, spell, c).Equals(school, StringComparison.OrdinalIgnoreCase)) continue;
            int feat = t.GetInt(r, "Feat", -1);
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            // Request 471: Uses (the feat must have that many uses left today) and Local (an integer local of the caster's, not 0).
            if (t.GetInt(r, "Uses", 0) is > 0 and var uses && (feat < 0 || CreatureRules.RemainingFeatUses(w, c, feat) < uses)) continue;
            if (t.Get(r, "Local").Trim() is { Length: > 0 } local && local != "****" && c.Locals.Ints.GetValueOrDefault(local) == 0) continue;
            if (ForkFeatActions.CostNamed(t.Get(r, "Cost")) is not TurnEconomy.None and var cost) return (r, cost);
        }
        return (-1, TurnEconomy.None);
    }
}
