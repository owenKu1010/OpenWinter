using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 13 (PHB Shadow Walk, p.279, and the psionic version of the Shadow mantle; tabletop rules): what the engine knows of
/// the spell. It can be used only in an area of dim light or darker (<see cref="Ready"/>); in the Plane of Shadow the
/// travellers go 50 miles an hour (the module's script waits that long: <see cref="MilesPerHour"/>); when it ends they stand off the
/// place aimed at (<see cref="Land"/>): 1d10 x 100 feet in a random horizontal direction; if that is not open ground, another 1d10 x 1000 feet the same way;
/// if that is still no good, the nearest open ground to the place aimed at, and every traveller is fatigued (the module's script does that:
/// <see cref="TiredLocal"/> says so). Creatures that were separated from the leader wander the Plane of Shadow or fall back to the Material
/// Plane, half the time each (<see cref="Stray"/>). An unwilling traveller's Will save is the script's. Both rule sets alike.
/// </summary>
public static class ForkShadowWalk
{
    public const int MilesPerHour = 50;
    /// <summary>Creature int the last <see cref="Land"/> left: 1 when no open place was found at either distance.</summary>
    public const string TiredLocal = "OW_SHADOW_TIRED";
    const float Foot = 0.3048f;

    /// <summary>Whether the creature stands where the spell can be used: dim light or darker.</summary>
    public static bool Ready(World w, Creature c) => c.Area != null && ForkLightLevel.Dimly(w, c);

    /// <summary>
    /// Where the travellers stand when the spell ends, aimed at <paramref name="target"/> in <paramref name="area"/>. The position and
    /// whether no open place was found (the nearest one is returned then).
    /// </summary>
    public static (Vector3 Position, bool Tired) Land(Area area, Vector3 target, IDice dice)
    {
        double angle = (dice.Roll(360) - 1) * Math.PI / 180;
        var way = new Vector3((float)Math.Sin(angle), (float)Math.Cos(angle), 0);
        var first = target + way * (dice.Roll(10) * 100 * Foot);
        if (Open(area, first, target.Z) is { } a) return (a, false);
        var second = first + way * (dice.Roll(10) * 1000 * Foot);
        if (Open(area, second, target.Z) is { } b) return (b, false);
        return (area.Walkmesh.NearestWalkable(target, 100f) ?? target, true);
    }

    static Vector3? Open(Area area, Vector3 at, float nearZ) =>
        area.Walkmesh.GroundHeight(at.X, at.Y, nearZ) is { } z ? new Vector3(at.X, at.Y, z) : null;

    /// <summary>What a traveller that lost the leader does: 1 wanders the Plane of Shadow, 2 falls back to the Material Plane, half the time each.</summary>
    public static int Stray(IDice dice) => dice.Roll(2);
}
