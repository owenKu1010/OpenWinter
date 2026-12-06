using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 402, tabletop rules only: fork_spellcl.2da (Feat, Amount, Spell). A caster who has Feat casts Spell at a caster level
/// raised by Amount (may be negative); Spell empty (or ****) = every spell of that feat's fork_spelllist rows. Counts in the
/// cast's caster level, so range, duration, damage dice, spell penetration and dispel checks follow. Several rows add up.
/// Not applied to item, feat or power casts.
/// </summary>
public static class ForkSpellCl
{
    public const string Table = "fork_spellcl";

    public static int Amount(World w, Creature c, int spell)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !Combat.ForkClassRules.Pnp(w)) return 0;
        int sum = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), amount = t.GetInt(r, "Amount", 0);
            if (feat < 0 || amount == 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            string s = t.Get(r, "Spell").Trim();
            if (s.Length == 0 || s == "****" ? ForkSpellLists.IsFeatSpell(w, feat, spell) : int.TryParse(s, out int row) && row == spell) sum += amount;
        }
        return sum;
    }
}
