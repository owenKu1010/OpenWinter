using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_spellaction.2da (E57): the action type casting takes for a caster with a feat, in place of the standard action (or the
/// swift one of a quickened spell). Columns: Feat (needed), Spell (optional spells.2da row) and School (optional letter) to
/// narrow the spells (neither: every spell), Cost (Standard, Move, Swift, Immediate, Free or FullRound, as fork_feataction).
/// The first row the caster qualifies for counts. Tabletop rules only.
/// </summary>
public static class ForkSpellActions
{
    public const string Table = "fork_spellaction";

    /// <summary>The turn cost casting the spell takes this caster, or <see cref="TurnEconomy.None"/> when the table has no row for it.</summary>
    public static int Cost(World w, Creature c, int spell)
    {
        if (!Combat.ForkClassRules.Pnp(w) || spell < 0) return TurnEconomy.None;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) is >= 0 and var only && only != spell) continue;
            if (t.Get(r, "School").Trim() is { Length: > 0 } school && school != "****"
                && !SpellTable.SchoolLetter(w, spell, c).Equals(school, StringComparison.OrdinalIgnoreCase)) continue;
            if (!CreatureRules.HasFeat(w, c, t.GetInt(r, "Feat", -1), ignoreUses: true)) continue;
            if (ForkFeatActions.CostNamed(t.Get(r, "Cost")) is not TurnEconomy.None and var cost) return cost;
        }
        return TurnEconomy.None;
    }
}
