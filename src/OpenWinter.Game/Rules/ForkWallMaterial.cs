using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 706 item 8: what the walls and stone of a place are made of. A string local OW_WALL_MATERIAL on a trigger, else on the
/// area, else on the module: ROCK, EARTH or WORKED (dressed stone, masonry and anything else that was built). Nothing said means
/// natural: rock. Two things read it: a climber held to rock and earth (OW_CLIMB_EARTH, XPH earth walk) loses its hold on
/// anything else, and a bonus to Search among stonework (OW_STONEWORK_SEARCH) counts where the stone is worked.
/// </summary>
public static class ForkWallMaterial
{
    public const string MaterialLocal = "OW_WALL_MATERIAL", EarthOnlyLocal = "OW_CLIMB_EARTH", StoneworkLocal = "OW_STONEWORK_SEARCH";
    public const string Rock = "ROCK", Earth = "EARTH", Worked = "WORKED";

    /// <summary>The material at the point, upper case; "" when nothing is said.</summary>
    public static string Material(World w, Area area, Vector3 at)
    {
        string said = ForkTerrain.MarkedText(area, at, MaterialLocal);
        if (said.Length == 0) said = w.Module.Locals.Strings.GetValueOrDefault(MaterialLocal) ?? "";
        return said.Trim().ToUpperInvariant();
    }

    /// <summary>A climber held to rock and earth is on a face of something else.</summary>
    public static bool Slips(World w, Creature c) =>
        c.Locals.Ints.Count != 0 && c.Locals.Ints.GetValueOrDefault(EarthOnlyLocal) != 0 && c.Area is { } area
        && Material(w, area, c.Position) is not ("" or Rock or Earth) && (CreatureRules.IsClinging(c) || CreatureRules.IsClimbing(w, c));

    /// <summary>It has no hold there: down it comes (once a round at most), and it makes no headway. The factor on its movement.</summary>
    public static float Slip(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(ForkClimb.RoundLocal, -1) != (int)(w.Time / Combat.CombatSystem.RoundSeconds)) ForkClimb.Fall(w, c);
        return 0f;
    }

    /// <summary>
    /// OW_STONEWORK_SEARCH on the creature, added to Search where it stands among stonework: marked WORKED, or nothing marked
    /// underground (where stonecunning counts too).
    /// </summary>
    public static int SkillBonus(World w, Creature c, int skill)
    {
        if (skill != Skills.SkillIds.Search || c.Locals.Ints.Count == 0 || c.Locals.Ints.GetValueOrDefault(StoneworkLocal) is not (not 0 and var bonus)
            || c.Area is not { } area) return 0;
        string material = Material(w, area, c.Position);
        return material == Worked || material.Length == 0 && area.IsUnderground ? bonus : 0;
    }
}
