using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 609 (a feat's concealment, tabletop rules only): fork_feat_conceal.2da, Feat, Percent (the miss chance), Light (where it
/// holds: Any, Dim = a place that is dim or dark, see <see cref="ForkLightLevel"/>, Dark = a dark one only), optional MinHD (the hit
/// dice it needs). Tiefling incarnate soul radiance: 20% concealment wherever the light is not bright. The best row counts; it
/// stands next to the concealment of effects and joins their best, as any other source of the miss chance does.
/// </summary>
public static class ForkFeatConceal
{
    public const string Table = "fork_feat_conceal";

    public static int Of(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !Combat.ForkClassRules.Pnp(w)) return 0;
        int best = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int percent = t.GetInt(r, "Percent", 0);
            if (percent <= best || !CreatureRules.HasFeat(w, c, t.GetInt(r, "Feat", -1), ignoreUses: true) || c.TotalLevel < t.GetInt(r, "MinHD", 0)) continue;
            int level = ForkLightLevel.Of(w, c);
            string where = t.Get(r, "Light").Trim();
            if (where.Equals("Dark", StringComparison.OrdinalIgnoreCase) ? level > ForkLightLevel.Dark
                : where.Equals("Dim", StringComparison.OrdinalIgnoreCase) && level > ForkLightLevel.Dim) continue;
            best = percent;
        }
        return best;
    }
}
