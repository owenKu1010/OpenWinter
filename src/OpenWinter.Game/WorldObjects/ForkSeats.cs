using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// Seats set by a placeable's own local variables (request 394), on top of ActionSit / <see cref="DoorService.Sit"/>:
/// OW_SIT (non-zero: using the placeable walks the user there and sits it down; using it again stands it up),
/// OW_SIT_X / _Y / _Z (where it sits, metres in the placeable's own frame), OW_SIT_FACE (degrees added to the
/// placeable's facing; when not set, the sitter faces the PWK "_use" dummy, falling back to +180°) and OW_SIT_ANIM
/// (chair, ground or lie). Any of these locals makes
/// ActionSit use them too; a placeable with none of them sits as it always did. The event OW_ON_SIT runs on the
/// placeable when someone sits down (STATE 1) or gets up (STATE 2).
/// </summary>
public static class ForkSeats
{
    public const string SitLocal = "OW_SIT", XLocal = "OW_SIT_X", YLocal = "OW_SIT_Y", ZLocal = "OW_SIT_Z",
        FaceLocal = "OW_SIT_FACE", AnimLocal = "OW_SIT_ANIM", Event = "OW_ON_SIT";

    public enum Kind { Chair, Ground, Lie }

    /// <summary>ANIMATION_LOOPING_SIT_CHAIR, SIT_CROSS and DEAD_BACK.</summary>
    public static int AnimationOf(Kind kind) => kind switch { Kind.Ground => 7, Kind.Lie => 17, _ => 6 };

    static readonly string[] All = [ForkFurniture.RestLocal, SitLocal, XLocal, YLocal, ZLocal, FaceLocal, AnimLocal];

    /// <summary>Using it sits the user down (OW_SIT is not 0).</summary>
    public static bool IsSeat(Placeable p) => Number(p, SitLocal, 0) != 0;

    /// <summary>Whether the placeable carries any of the seat locals.</summary>
    public static bool HasData(Placeable p)
    {
        foreach (var name in All)
            if (p.Locals.Ints.ContainsKey(name) || p.Locals.Floats.ContainsKey(name) || p.Locals.Strings.ContainsKey(name)) return true;
        return false;
    }

    static float Number(Placeable p, string name, float fallback) =>
        p.Locals.Floats.TryGetValue(name, out var f) ? f : p.Locals.Ints.TryGetValue(name, out var i) ? i : fallback;

    public static Kind KindOf(Placeable p) =>
        p.Locals.Strings.GetValueOrDefault(AnimLocal)?.Trim().ToLowerInvariant() switch
        {
            "ground" => Kind.Ground,
            "lie" => Kind.Lie,
            "chair" => Kind.Chair,
            // A bed (OW_REST, request 395) lies the user down unless OW_SIT_ANIM says otherwise.
            _ => ForkFurniture.IsBed(p) ? Kind.Lie : Kind.Chair,
        };

    /// <summary>Where the sitter ends up: the placeable's position, plus the seat offset turned with the placeable.</summary>
    public static Vector3 SeatPoint(Placeable chair)
    {
        if (!HasData(chair)) return chair.Position;
        var offset = new Vector3(Number(chair, XLocal, 0), Number(chair, YLocal, 0), Number(chair, ZLocal, 0));
        if (offset == Vector3.Zero) return chair.Position;
        return chair.Position + Vector3.Transform(offset, Matrix4x4.CreateRotationZ(chair.Facing));
    }

    /// <summary>
    /// The sitter's facing in degrees: the placeable's, turned by OW_SIT_FACE when set; otherwise the direction from
    /// the placeable's origin to its PWK "_use" dummy closest to the origin (ties take the last in file order),
    /// matching nwserver (regular chairs put use01 at -Y, Chair2/PLC_X0_CH2 at +Y). Falls back to +180° when the
    /// model has no PWK or no off-origin "_use" dummy.
    /// </summary>
    public static float FaceOf(Placeable chair, World? world = null)
    {
        if (chair.Locals.Floats.ContainsKey(FaceLocal) || chair.Locals.Ints.ContainsKey(FaceLocal))
            return chair.FacingDegrees + Number(chair, FaceLocal, 180f);
        if (world != null && UseFaceDegrees(world, chair) is { } useFace) return useFace;
        return chair.FacingDegrees + 180f;

        static float? UseFaceDegrees(World world, Placeable chair)
        {
            string model = world.Resources.TwoDA("placeables").Get(chair.Appearance, "ModelName");
            var walkmesh = world.Models.GetWalkmesh(model, Aurora.Resources.ResType.Pwk);
            if (walkmesh == null) return null;
            var globals = walkmesh.RestGlobals();
            Vector3? best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < walkmesh.Parts.Count; i++)
            {
                var part = walkmesh.Parts[i];
                if (part.Mesh != null || !part.Name.Contains("_use", StringComparison.OrdinalIgnoreCase)) continue;
                var local = globals[i].Translation;
                float distSq = local.X * local.X + local.Y * local.Y;
                if (distSq <= bestDistSq) { best = local; bestDistSq = distSq; }
            }
            if (best is not { } chosen || chosen.X * chosen.X + chosen.Y * chosen.Y < 1e-6f) return null;
            float deg = (chair.Facing + MathF.Atan2(chosen.Y, chosen.X)) * 180f / MathF.PI % 360f;
            return deg < 0 ? deg + 360f : deg;
        }
    }

    /// <summary>
    /// How far from the seat a creature stands up when the spot it sat down from is not known (a loaded game) or
    /// was nowhere near: a chair 0.6 m north (as the original), the ground seat 0.6 m ahead of the sitter, a bed 1 m to
    /// the sitter's right (off the side of the bed).
    /// </summary>
    public static Vector3 StandOffset(Placeable seat, Creature c)
    {
        switch (KindOf(seat))
        {
            case Kind.Ground:
                return new Vector3(MathF.Cos(c.Facing), MathF.Sin(c.Facing), 0) * 0.6f;
            case Kind.Lie:
                float side = c.Facing - MathF.PI / 2;
                return new Vector3(MathF.Cos(side), MathF.Sin(side), 0);
            default:
                return new Vector3(0, 0.6f, 0);
        }
    }

    /// <summary>OW_ON_SIT on the placeable: STATE 1 sat down, 2 stood up; SITTER (also OBJECT) is the creature.</summary>
    public static void Raise(World world, Placeable seat, Creature sitter, int state) =>
        Nwnx.NwnxEvent.Begin(world, Event, seat)?.Add("STATE", state).Add("SITTER", sitter).Add("OBJECT", sitter)
            .Add("KIND", KindOf(seat).ToString().ToLowerInvariant()).Fire();

    /// <summary>
    /// Using a seat (OW_SIT set): a creature already on it stands up, any other sits down once it is at the placeable
    /// (the sitting is queued as ActionSit would). Does nothing for a placeable that is not a seat or one that is taken.
    /// </summary>
    public static void Use(World world, Placeable p, Creature by)
    {
        if (!IsSeat(p) || p.IsDestroyed || ForkFurniture.IsBed(p)) return;   // a bed rests (ForkFurniture)
        if (by.SittingOn == p.Id) { DoorService.StandUp(world, by); return; }
        if (world.Get<Creature>(p.Sitter) is { } other && other != by && other.SittingOn == p.Id) return;
        by.Actions.Insert(Math.Min(1, by.Actions.Count), new SitAction { Target = p.Id, Run = false });
    }
}
