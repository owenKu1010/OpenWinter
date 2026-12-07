using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Precision damage from feats (request 393, E23; tabletop rules only; PHB 3.5 p.50 "Sneak Attack": extra damage dealt by precise
/// strikes isn't multiplied on a critical hit, and a creature that can't be critically hit or sneak attacked doesn't take it). Rows of
/// fork_precision.2da: Feat (the attacker has it), Dice (such as 2d6), Cond (blank = every blow that hurts; Sneak = only a blow that
/// would be a sneak attack; Melee; Ranged). The dice of all the rows the attacker has add up.
/// </summary>
public static class ForkPrecision
{
    public const string Table = "fork_precision";

    /// <summary>The dice of precision damage this blow adds: how many of what die.</summary>
    public static IEnumerable<(int Count, int Faces, int Type)> Dice(World w, CreatureCombatRules rules, AttackContext a)
    {
        if (!ForkClassRules.Pnp(w) || a.Target is not Creature || rules.IsSneakImmune(a)) yield break;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!CreatureRules.HasFeat(w, a.Attacker, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            if (ForkAging.Dice(t.Get(i, "Dice")) is not { } dice) continue;
            bool ok = true;
            foreach (var word in t.Get(i, "Cond").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                ok &= word.ToUpperInvariant() switch
                {
                    "SNEAK" => rules.SneakAttackApplies(a, out _, out _),
                    "MELEE" => !a.Ranged,
                    "RANGED" => a.Ranged,
                    _ => ForkBonuses.BlowMeets(w, word, a),   // request 606: Unarmed, Natural, Weapon, Charge, VsHurt, VsAttacker, Align:Evil, Race:row, Type:name, Subtype:name
                };
            if (ok) yield return (dice.Count, dice.Faces, t.ColumnIndex("Energy") >= 0 ? ForkSneak.Type(t.Get(i, "Energy")) : 0);
        }
    }
}
