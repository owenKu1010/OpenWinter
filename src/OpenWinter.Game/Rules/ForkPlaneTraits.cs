using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a plane's time and morphic traits do (DMG 3.5 p.148). Only with the tabletop rule PlaneTraits on, and only where
/// the area's plane (or the area's own OW_PLANE_TIME / OW_PLANE_MORPHIC) has the trait. Gravity is ForkGravity's (line J).
///
/// Timeless: no hunger or thirst, no secondary poison damage, no natural healing (nonlethal damage doesn't wear off and
/// rest restores no hit points; spells are still regained). The hunger and thirst come all at once on leaving.
/// Nothing here stops ageing: creatures age only when a script or a character's year says so, not as time passes.
///
/// Static: a visitor's spells don't affect the creatures native to the plane, and a visitor needs a Strength check
/// DC 16 to pick up an item lying there.
/// </summary>
public static class ForkPlaneTraits
{
    public const int TimeTimeless = 3, MorphicStatic = 4, StaticDc = 16;
    /// <summary>Game seconds a creature spent where time doesn't pass, to catch up on hunger and thirst on leaving.</summary>
    public const string OwedLocal = "OW_PLANE_TIMELESS_SECONDS";

    static int? Here(World w, Creature? c, int trait) =>
        c?.Area is { } area && w.Pnp(PnpRule.PlaneTraits) ? ForkPlaneSystem.TraitOf(w, area, trait) : null;

    /// <summary>Whether time doesn't pass where the creature is.</summary>
    public static bool Timeless(World w, Creature? c) => Here(w, c, ForkPlaneSystem.TraitTime) == TimeTimeless;

    /// <summary>Whether the creature is a visitor on a static plane.</summary>
    public static bool StaticVisitor(World w, Creature? c) =>
        c != null && Here(w, c, ForkPlaneSystem.TraitMorphic) == MorphicStatic && ForkPlanes.IsExtraplanar(w, c);

    /// <summary>Rolls the Strength check (DC 16) a visitor to a static plane needs to move what lies there; true elsewhere.</summary>
    public static bool CanMove(World w, Creature c)
    {
        if (!StaticVisitor(w, c)) return true;
        int roll = Dice(20) + CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, NwRules.AbilityStr))
            + ForkClassRules.AbilityCheckPenalty(c);
        return roll >= StaticDc;
    }

    /// <summary>The die the Strength check rolls (tests set it).</summary>
    public static Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>Whether a creature is native to a static plane the caster is visiting: the caster's spells pass it by.</summary>
    public static bool Shielded(World w, Creature caster, GameObject? target) =>
        target is Creature t && t != caster && t.Area == caster.Area && StaticVisitor(w, caster) && !ForkPlanes.IsExtraplanar(w, t);
}
