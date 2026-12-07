using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 609 (where a feat lets a creature hide in plain sight, tabletop rules only): fork_hide_rule.2da, Feat, Place, optional MinHD.
/// Place: Any (anywhere, no natural surroundings needed: shadow shaper's Hide in Plain Sight), Natural (outdoors, above ground, in a
/// natural area: the ranger's), Urban (in a place that is not a natural one: the hidden stalker's), Dim (in a dim or dark place,
/// see <see cref="ForkLightLevel"/>). A row that fits lets the creature slip into stealth in view as one with the feat Hide in Plain
/// Sight does (what the stealth mode asks for).
/// </summary>
public static class ForkHideRule
{
    public const string Table = "fork_hide_rule";

    public static bool HidesInPlainSight(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || c.Area is not { } area || !Combat.ForkClassRules.Pnp(w)) return false;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!CreatureRules.HasFeat(w, c, t.GetInt(r, "Feat", -1), ignoreUses: true) || c.TotalLevel < t.GetInt(r, "MinHD", 0)) continue;
            bool fits = t.Get(r, "Place").Trim().ToUpperInvariant() switch
            {
                "ANY" => true,
                "NATURAL" => area is { IsNatural: true, IsInterior: false, IsUnderground: false },
                "URBAN" => !area.IsNatural,
                "DIM" => ForkLightLevel.Dimly(w, c),
                _ => false,
            };
            if (fits) return true;
        }
        return false;
    }
}
