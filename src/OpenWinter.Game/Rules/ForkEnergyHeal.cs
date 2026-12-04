using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_energyheal.2da (E63): a creature with a feat that is healed by an energy instead of hurt by it. Columns: Feat, Type (the
/// DAMAGE_TYPE_* number, or the sum of several), Mult (hit points healed for each point of that damage after the target's
/// defences, 1 when empty; a fraction rounds down). Damage of that type does no harm and heals instead. Not under the classic rules.
/// </summary>
public static class ForkEnergyHeal
{
    public const string Table = "fork_energyheal";

    /// <summary>Turns the damage the creature would take into healing where a row says so: the healed hit points, with those types in <paramref name="dealt"/> set to 0.</summary>
    public static int Convert(World w, GameObject target, Dictionary<int, int> dealt)
    {
        if (target is not Creature c || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return 0;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return 0;
        int heal = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int mask = t.GetInt(r, "Type", 0);
            if (mask <= 0 || !CreatureRules.HasFeat(w, c, t.GetInt(r, "Feat", -1), ignoreUses: true)) continue;
            float mult = t.Get(r, "Mult").Length > 0 ? t.GetFloat(r, "Mult", 1f) : 1f;
            foreach (int type in dealt.Keys.ToList())
                if (dealt[type] > 0 && (type & mask) == type && type != 0)
                {
                    heal += (int)(dealt[type] * Math.Max(0f, mult));
                    dealt[type] = 0;
                }
        }
        return heal;
    }
}
