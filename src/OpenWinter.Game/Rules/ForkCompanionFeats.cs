using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 703 (feats that raise the effective druid level for an animal companion: Natural Bond, Complete Adventurer; tabletop rules only):
/// fork_companionfeat.2da: Feat (feat.2da row), Bonus (levels), CapCharLevel (1: the bonus does not carry the level past the creature's character level;
/// a level already past it is not lowered), Kind (ANIMAL, the only kind: animal companions, not familiars). The engine has one animal companion a master, the
/// one these count for.
/// </summary>
public static class ForkCompanionFeats
{
    public const string Table = "fork_companionfeat";

    public static int Apply(World w, Creature c, int level)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return level;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), bonus = t.GetInt(r, "Bonus", 0);
            if (feat < 0 || bonus == 0 || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if ((t.Get(r, "Kind") ?? "").Trim() is var kind && kind.Length > 0 && kind != "****" && !kind.Equals("ANIMAL", StringComparison.OrdinalIgnoreCase)) continue;
            int raised = level + bonus;
            if (t.GetInt(r, "CapCharLevel", 0) == 1) raised = Math.Max(level, Math.Min(raised, c.TotalLevel));
            level = raised;
        }
        return level;
    }
}
