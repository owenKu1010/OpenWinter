using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Immunities a feat gives (request 426; tabletop rules only): fork_feat_immune.2da, Feat, Immunity (an IMMUNITY_TYPE_ name
/// without the prefix, as PARALYSIS, SLEEP, STUN, POISON, or the number) and MinHD (Hit Dice at least; **** none). The same
/// immunity an effect or an item gives: the effect stays off and the "Immune to ..." line shows. A creature immune to magic
/// sleep through its own OW_IMM_SLEEP does not need a row.
/// </summary>
public static class ForkFeatImmunity
{
    public const string Table = "fork_feat_immune";

    public static bool Immune(World w, Creature c, int immunity)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !ForkRaceGaps.Tabletop(w)) return false;
        EffectConstants? k = null;
        for (int r = 0; r < t.RowCount; r++)
        {
            string name = t.Get(r, "Immunity").Trim();
            if (name.Length == 0 || name == "****") continue;
            int value = int.TryParse(name, out int n) ? n : (k ??= EffectConstants.Of(w))["IMMUNITY_TYPE_" + name.ToUpperInvariant()];
            if (value != immunity || value <= 0) continue;
            int feat = t.GetInt(r, "Feat", -1);
            if (feat < 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            int min = t.GetInt(r, "MinHD", 0);
            if (min > 0 && Math.Max(c.TotalLevel, ForkMonsterClass.HitDice(w, c)) < min) continue;
            return true;
        }
        return false;
    }
}
