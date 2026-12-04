using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The owner of a home turning, scaling and nudging their own furniture (request 394; requests in
/// <c>Requests/HomeFurnitureRequests.cs</c>). Only inside the player's own home and only a piece of furniture
/// (<see cref="ForkHomes.IsFurniture"/>). The change is the placeable's own state: its position and facing, and the
/// base-scope visual transforms of <see cref="ForkVisualGit"/> (rotate X and Y, scale, per-axis scale, lift). All of it
/// is written with the home (the area as a whole, see <see cref="ForkHomes.Save"/>) and read back with it.
/// </summary>
public static class ForkHomeFurniture
{
    /// <summary>The smallest and largest scale of a piece, uniform or per axis.</summary>
    public const float ScaleMin = 0.1f, ScaleMax = 4f;
    /// <summary>The most a piece moves in one request along an axis (metres), how far from the edge of the area it must stay, and how high or low a piece may be lifted.</summary>
    public const float MaxStep = 2f, EdgeMargin = 0.5f, MaxLift = 2f;

    /// <summary>What a player asks of a piece: absent values stay as they are.</summary>
    public sealed class Change
    {
        /// <summary>Degrees, absolute: tilt around X and Y (the visual rotation) and the facing around Z.</summary>
        public float? RotateX, RotateY, RotateZ;
        /// <summary>Scale, absolute: uniform, then per axis (the two multiply).</summary>
        public float? Scale, ScaleX, ScaleY, ScaleZ;
        /// <summary>Metres, relative to where it is: along the area's X and Y, and up (a lift, not a move of its place).</summary>
        public float MoveX, MoveY, MoveZ;
        /// <summary>Back to no tilt, scale 1 and no lift first (its place and facing stay).</summary>
        public bool Reset;
    }

    /// <summary>The player's own furniture with this id, or null with the reason: not-home, not-furniture.</summary>
    public static Placeable? Piece(World w, Creature c, uint id, out string why)
    {
        why = "";
        if (c.Area == null || !ForkHomes.Owns(w, c, c.Area)) { why = "not-home"; return null; }
        if (w.Get(id) is not Placeable { IsDestroyed: false } piece || piece.Area != c.Area || !ForkHomes.IsFurniture(piece)) { why = "not-furniture"; return null; }
        return piece;
    }

    /// <summary>Applies a change; the home is saved by <see cref="ForkHomes.Save"/> as usual (on leaving, or the player's confirmation).</summary>
    public static void Apply(World w, Placeable piece, Change a)
    {
        if (a.Reset)
            foreach (int t in new[] { 10, ForkVisualGit.ScaleX, ForkVisualGit.ScaleY, ForkVisualGit.ScaleZ, 21, 22, 33 })
                ForkVisualGit.Set(w, piece, t, VisualTransform.Default(t));
        if (a.RotateX is { } rx) ForkVisualGit.Set(w, piece, 21, Wrap(rx));
        if (a.RotateY is { } ry) ForkVisualGit.Set(w, piece, 22, Wrap(ry));
        if (a.RotateZ is { } rz) { piece.FacingDegrees = rz; w.MarkChanged(piece); }
        if (a.Scale is { } s) ForkVisualGit.Set(w, piece, 10, Math.Clamp(s, ScaleMin, ScaleMax));
        if (a.ScaleX is { } sx) ForkVisualGit.Set(w, piece, ForkVisualGit.ScaleX, Math.Clamp(sx, ScaleMin, ScaleMax));
        if (a.ScaleY is { } sy) ForkVisualGit.Set(w, piece, ForkVisualGit.ScaleY, Math.Clamp(sy, ScaleMin, ScaleMax));
        if (a.ScaleZ is { } sz) ForkVisualGit.Set(w, piece, ForkVisualGit.ScaleZ, Math.Clamp(sz, ScaleMin, ScaleMax));
        if (a.MoveZ != 0) ForkVisualGit.Set(w, piece, 33, Math.Clamp(ForkVisualGit.Get(piece, 33) + a.MoveZ, -MaxLift, MaxLift));
        if (a.MoveX != 0 || a.MoveY != 0)
        {
            var area = piece.Area!;
            float x = piece.Position.X + Math.Clamp(a.MoveX, -MaxStep, MaxStep), y = piece.Position.Y + Math.Clamp(a.MoveY, -MaxStep, MaxStep);
            // Never out of the area: its tiles are 10 m squares.
            x = Math.Clamp(x, EdgeMargin, Math.Max(EdgeMargin, area.Width * 10f - EdgeMargin));
            y = Math.Clamp(y, EdgeMargin, Math.Max(EdgeMargin, area.Height * 10f - EdgeMargin));
            piece.Position = new Vector3(x, y, piece.Position.Z);
            w.MarkChanged(piece);
        }
    }

    /// <summary>Degrees brought into -180 to 180.</summary>
    static float Wrap(float degrees)
    {
        if (!float.IsFinite(degrees)) return 0;
        float d = degrees % 360f;
        return d > 180f ? d - 360f : d < -180f ? d + 360f : d;
    }

    /// <summary>What the client shows of a piece: its place, facing, tilt, scales and lift.</summary>
    public static object View(Placeable piece) => new
    {
        id = piece.Id, tag = piece.Tag, name = piece.Name.FirstString,
        position = new[] { piece.Position.X, piece.Position.Y, piece.Position.Z },
        facing = piece.FacingDegrees,
        rotateX = ForkVisualGit.Get(piece, 21), rotateY = ForkVisualGit.Get(piece, 22),
        scale = ForkVisualGit.Get(piece, 10),
        scaleX = ForkVisualGit.Get(piece, ForkVisualGit.ScaleX), scaleY = ForkVisualGit.Get(piece, ForkVisualGit.ScaleY), scaleZ = ForkVisualGit.Get(piece, ForkVisualGit.ScaleZ),
        lift = ForkVisualGit.Get(piece, 33),
    };
}
