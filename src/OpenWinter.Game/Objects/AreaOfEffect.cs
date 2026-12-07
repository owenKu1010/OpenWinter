using System.Numerics;

namespace OpenWinter.Game.Objects;

/// <summary>
/// A persistent area of effect (EffectAreaOfEffect): a circle or rectangle from
/// vfx_persistent.2da that runs OnObjEnter / OnObjExit / OnHeartbeat scripts for
/// the creatures inside it. Created and ticked by <see cref="Rules.EffectSystem"/>.
/// Event script fields: "OnObjEnter", "OnObjExit", "OnHeartbeat", "OnUserDefined".
/// </summary>
public sealed partial class AreaOfEffect : GameObject
{
    public override ObjectType Type => ObjectType.AreaOfEffect;

    /// <summary>vfx_persistent.2da row (AOE_PER_* / VFX_PER_* constant).</summary>
    public int AoeId;
    /// <summary>'C' circle, 'R' rectangle, or 'G' a set of squares (<see cref="Cells"/>, 接口 140).</summary>
    public char Shape = 'C';
    public float Radius, Width, Length;
    /// <summary>Shape 'G': the squares, Width on a side, in squares from the centre (x along the facing, y across it).</summary>
    public readonly List<Vector2> Cells = new();
    /// <summary>接口 142: the Search DC that finds it (0: in plain sight). Players see it only once their side found it.</summary>
    public int HideDC;
    /// <summary>Who found it (or made it) while hidden.</summary>
    public readonly HashSet<uint> FoundBy = new();
    /// <summary>When each searcher may next try (game time).</summary>
    internal readonly Dictionary<uint, double> NextSearch = new();
    /// <summary>接口 153: the shared pool of damage from outside it still soaks up (0: not a shield).</summary>
    public int AbsorbLeft;
    /// <summary>The effect that placed it at a location (null when attached to an object): saved with the area so it comes back on load.</summary>
    public Scripting.Effect? PlacedBy;
    /// <summary>What the clients were told when it was made (sent again to whoever finds it later).</summary>
    internal object? CreatedData;

    /// <summary>Flat distance from a point to the shape's edge (0 inside).</summary>
    public float EdgeDistance(Vector3 p)
    {
        var d = new Vector2(p.X - Position.X, p.Y - Position.Y);
        if (Shape is not ('R' or 'G')) return MathF.Max(0, d.Length() - Radius);
        float c = MathF.Cos(Facing), s = MathF.Sin(Facing);
        var local = new Vector2(d.X * c + d.Y * s, -d.X * s + d.Y * c);
        static float Box(Vector2 q, Vector2 centre, Vector2 half) =>
            Vector2.Max(Vector2.Abs(q - centre) - half, Vector2.Zero).Length();
        if (Shape == 'R') return Box(local, Vector2.Zero, new Vector2(Length / 2, Width / 2));
        float best = float.MaxValue;
        foreach (var cell in Cells) best = MathF.Min(best, Box(local, cell * Width, new Vector2(Width / 2)));
        return best;
    }
    /// <summary>The object that applied the effect (GetAreaOfEffectCreator).</summary>
    public uint Creator = InvalidId;
    /// <summary>Object the AoE follows when applied with ApplyEffectToObject (InvalidId when placed at a location).</summary>
    public uint AttachedTo = InvalidId;
    /// <summary>The effect that created it (UniqueId of the applied effect on <see cref="AttachedTo"/>, 0 for location effects).</summary>
    public long EffectId;
    public int SpellId = -1;
    public int CasterLevel;
    /// <summary>The Sculpt and Widen Spell bits of the cast that made it (<see cref="Rules.ForkMetaMagic.ReachBits"/>).</summary>
    public int ReachMeta;
    /// <summary>The energy its damage has instead (Energy Substitution on the spell that made it); 0: none.</summary>
    public int SwapEnergy;
    /// <summary>The spell cast that made it, when that cast changes what it does.</summary>
    internal Spells.SpellSystem.ImpactCtx? Cast;
    /// <summary>Game time it disappears (temporary effects); 0 = permanent.</summary>
    public double ExpiresAt;
    /// <summary>Objects currently inside, in entry order (GetFirst/NextInPersistentObject).</summary>
    public readonly List<uint> Inside = new();
    /// <summary>Object types the AoE tracks (OBJECT_TYPE_* bits). Creatures by default.</summary>
    public ObjectType Tracks = ObjectType.Creature;

    /// <summary>Where each object in the area stood at the last membership update (only movers are tested again).</summary>
    internal readonly Dictionary<uint, Vector3> LastSeen = new();
    /// <summary>Where the area of effect stood at the last membership update.</summary>
    internal Vector3? LastPosition;
    /// <summary>The cloud walkers standing on it (<see cref="Rules.ForkCloudWalk"/>); they are not inside it as far as its scripts go.</summary>
    internal readonly HashSet<uint> CloudWalkers = new();

    /// <summary>
    /// Whether a point is inside the shape: a circle is a sphere (3-D distance, measured by parity suite
    /// aoe_subarea: a fog laid 4 m up took in creatures 4.47 m away and not 5.05 m away, and walkers entered 5 m out
    /// in a straight line); a rectangle is tested flat.
    /// </summary>
    public bool Contains(Vector3 p)
    {
        var d = new Vector2(p.X - Position.X, p.Y - Position.Y);
        if (Shape is not ('R' or 'G')) return Vector3.DistanceSquared(p, Position) <= Radius * Radius;
        // Rectangle: Length runs along the facing, Width across it.
        float c = MathF.Cos(Facing), s = MathF.Sin(Facing);
        float along = d.X * c + d.Y * s, across = -d.X * s + d.Y * c;
        if (Shape == 'G')
        {
            // A set of squares, tested flat like a rectangle.
            if (Width <= 0) return false;
            foreach (var cell in Cells)
                if (MathF.Abs(along / Width - cell.X) <= .5f && MathF.Abs(across / Width - cell.Y) <= .5f) return true;
            return false;
        }
        return MathF.Abs(along) <= Length / 2 && MathF.Abs(across) <= Width / 2;
    }
}
