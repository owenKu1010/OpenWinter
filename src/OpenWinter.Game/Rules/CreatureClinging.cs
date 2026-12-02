using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A spider climber on the ceiling (a fork addition). A script asks for it with <c>OW_CEILING</c> and the engine decides:
/// only under a roof (an interior or underground area). Up there the creature hangs <see cref="CeilingHeight"/> over the
/// floor as a flier does, over water, pits and whatever stands below, its model upside down; under the tabletop rules
/// that height counts for reach. It comes down when the local is cleared, to fight what it can reach on foot, or when it
/// can no longer hold on, and then it falls (1d6 under the tabletop rules). <c>OW_CLINGING</c> says whether it is up now.
/// </summary>
public static partial class CreatureRules
{
    public const string CeilingLocal = "OW_CEILING", ClingingLocal = "OW_CLINGING";
    /// <summary>How far over the floor the ceiling is (m) where nothing says: the height of the walls in most tilesets, which have no ceilings themselves.</summary>
    public const float CeilingHeight = 3f;
    /// <summary>
    /// The area's own ceiling (request 58): its local float (or int) OW_CEILING_M in metres, else fork_ceiling.2da
    /// (columns Tileset and Meters) by its tileset, else <see cref="CeilingHeight"/>. OW_CLING_HEIGHT on a clinging
    /// creature is the height it hangs at, in tenths of a metre.
    /// </summary>
    public const string CeilingMetresLocal = "OW_CEILING_M", ClingHeightLocal = "OW_CLING_HEIGHT", CeilingTable = "fork_ceiling";
    const float LowestCeiling = 1.5f, HighestCeiling = 60f;

    /// <summary>How far over the floor the ceiling of an area is (m).</summary>
    public static float CeilingMetres(World world, Areas.Area? area)
    {
        if (area == null) return CeilingHeight;
        float own = area.Locals.Floats.GetValueOrDefault(CeilingMetresLocal);
        if (own <= 0) own = area.Locals.Ints.GetValueOrDefault(CeilingMetresLocal);
        if (own <= 0 && area.Tileset.Length > 0)
        {
            var table = world.Resources.TwoDA(CeilingTable);
            for (int r = 0; r < table.RowCount && own <= 0; r++)
                if (table.Get(r, "Tileset").Equals(area.Tileset, StringComparison.OrdinalIgnoreCase)) own = table.GetFloat(r, "Meters", 0f);
        }
        return own > 0 ? Math.Clamp(own, LowestCeiling, HighestCeiling) : CeilingHeight;
    }

    /// <summary>The height a clinging creature hangs at (m): what was measured when it went up, 3 m in a game saved before that.</summary>
    static float ClingHeight(Creature c) =>
        c.Locals.Ints.GetValueOrDefault(ClingHeightLocal) is > 0 and var tenths ? tenths / 10f : CeilingHeight;
    const int Bludgeoning = 1;

    public static bool IsClinging(Creature c) => c.Locals.Ints.GetValueOrDefault(ClingingLocal) != 0 && IsClimber(c);

    static bool HasCeiling(Creature c) => c.Area is { } area && (area.IsInterior || area.IsUnderground);

    /// <summary>It can't hold on: helpless, or knocked off its feet.</summary>
    static bool LostGrip(Creature c) => CombatVision.Helpless(c) || CombatVision.Has(c, CombatK.EffectKnockdown);

    /// <summary>Takes a climber up to the ceiling or down from it, as it has asked or as it must.</summary>
    public static void StepCling(World world, Creature c)
    {
        var ints = c.Locals.Ints;
        bool up = ints.GetValueOrDefault(ClingingLocal) != 0;
        if (!up && !ints.ContainsKey(CeilingLocal)) return;
        bool may = IsClimber(c) && !IsBurrowing(c) && HasCeiling(c), grip = !LostGrip(c);
        if (ints.GetValueOrDefault(CeilingLocal) != 0 && may && grip && !ToGrips(world, c))
        {
            ints[ClingHeightLocal] = (int)MathF.Round(CeilingMetres(world, c.Area) * 10);
            if (up) return;
            ints[ClingingLocal] = 1;
            Pose(world, c, RotateX, 180f);
            world.MarkChanged(c);
            return;
        }
        ints.Remove(CeilingLocal);
        if (!up) return;
        bool falls = may && !grip && c.FlightAltitude > ClingHeight(c) / 2;
        ints.Remove(ClingingLocal);
        ints.Remove(ClingHeightLocal);
        Pose(world, c, RotateX, 0f);
        if (!IsFlying(c) && c.Area?.Walkmesh is { } walk && walk.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
            && walk.NearestWalkable(c.Position) is { } open)
        {
            c.Position = open;
            c.Area!.CreatureGrid.Update(c);
        }
        world.MarkChanged(c);
        if (!falls) return;
        c.FlightAltitude = FlyHeight(c);
        if (ForkClassRules.Pnp(world) && !c.IsDead)
            HitPoints.Damage(world, c, GameObject.InvalidId, new Dictionary<int, int> { [Bludgeoning] = Random.Shared.Next(1, 7) }, 0, ignoreReductions: true);
    }

    /// <summary>A creature the rules play, with a foe to fight hand to hand right below it: it climbs down.</summary>
    static bool ToGrips(World world, Creature c)
    {
        if (c.IsPC || !ForkClassRules.Pnp(world)) return false;
        var combat = world.System<CombatSystem>();
        if (world.Get(combat.TargetOf(c)) is not Creature { IsDead: false } foe || foe.Area != c.Area || foe.FlightAltitude > CeilingMetres(world, c.Area) / 2) return false;
        if (combat.Shoots(c)) return false;
        var flat = new System.Numerics.Vector2(foe.Position.X - c.Position.X, foe.Position.Y - c.Position.Y);
        return flat.Length() <= combat.MeleeReach(c, foe);
    }
}
