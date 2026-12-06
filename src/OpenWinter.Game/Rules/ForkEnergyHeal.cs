using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_energyheal.2da (E63): a creature with a feat that is healed by an energy instead of hurt by it. Columns: Feat, Type (the
/// DAMAGE_TYPE_* number, or the sum of several), Mult (hit points healed for each point of that damage after the target's
/// defences, 1 when empty; a fraction rounds down); optional CureSlow (1: what it heals from also ends any slow on it: the ironwyrm golem and fire, request 469); optional Uses (1: each blow healed from spends a daily use of the Feat, none left = harms as usual), and an empty Type reads the creature's own integer OW_ENERGY_CHOICE (the DAMAGE_TYPE_* it chose). Damage of that type does no harm and heals instead. Not under the classic rules.
/// </summary>
public static class ForkEnergyHeal
{
    public const string Table = "fork_energyheal", ChoiceLocal = "OW_ENERGY_CHOICE";

    /// <summary>Turns the damage the creature would take into healing where a row says so: the healed hit points, with those types in <paramref name="dealt"/> set to 0.</summary>
    public static int Convert(World w, GameObject target, Dictionary<int, int> dealt)
    {
        if (target is not Creature c || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return 0;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return 0;
        int heal = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1);
            int mask = t.GetInt(r, "Type", 0);
            if (mask <= 0 && t.Get(r, "Type") is "" or "****") mask = c.Locals.Ints.GetValueOrDefault(ChoiceLocal);   // request 456, 9: no Type = the energy the creature chose
            if (mask <= 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            bool uses = t.GetInt(r, "Uses", 0) > 0;
            if (uses && CreatureRules.RemainingFeatUses(w, c, feat) <= 0) continue;
            float mult = t.Get(r, "Mult").Length > 0 ? t.GetFloat(r, "Mult", 1f) : 1f;
            bool spent = false;
            foreach (int type in dealt.Keys.ToList())
                if (dealt[type] > 0 && (type & mask) == type && type != 0)
                {
                    if (uses && !spent) { CreatureRules.AdjustFeatUses(w, c, feat, -1); spent = true; }   // one use for one blow, whatever it carried of that energy
                    heal += (int)(dealt[type] * Math.Max(0f, mult));
                    dealt[type] = 0;
                    if (t.GetInt(r, "CureSlow", 0) != 0) w.System<EffectSystem>().RemoveWhere(c, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_SLOW"]);
                }
        }
        return heal;
    }
}
