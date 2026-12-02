using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC's druid wild shape with the module switch PRC_DRUID_USES_SHIFTING runs through the shifter code
/// (nw_s2_wildshape → ShiftIntoResRef) and ends only when its hours run out: the true-form feat (2914, spell 1903
/// pnp_shft_true → UnShift) goes to shifters alone, and the cancel-spell dialog does not see a shift. A druid who
/// can wild shape gets the true-form feat as a bonus feat while the switch is on, so the shape can be ended at will
/// (pnp_shft_true checks no class; out of shape it only says it failed). It also ends an ordinary wild shape, as
/// UnShift removes polymorph effects.
/// </summary>
public static class PrcDruidShifting
{
    public const string Switch = "PRC_DRUID_USES_SHIFTING";
    public const int FeatTrueForm = 2914;
    /// <summary>Wild Shape and its uses-per-day ranks (feat.2da 305, 335–339).</summary>
    static readonly int[] WildShape = [305, 335, 336, 337, 338, 339];

    public static bool GrantsTrueForm(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault(Switch) != 0
        && !c.Feats.Contains(FeatTrueForm)
        && WildShape.Any(c.Feats.Contains);
}
