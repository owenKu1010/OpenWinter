using System.Numerics;

namespace OpenWinter.Game.Areas;

/// <summary>
/// An area's ground: walkable and blocking triangles (Z-up) bucketed into a
/// grid for fast point queries. Built from tile walkmeshes plus placeable and
/// door footprints.
/// </summary>
public sealed class Walkmesh
{
    public readonly struct Triangle
    {
        public readonly Vector3 A, B, C;
        public readonly int Surface;
        public readonly bool Walkable;
        public readonly int Owner;
        /// <summary>Water too deep to walk in (surfacemat IsWater, not Walk): ground only for swimmers.</summary>
        public readonly bool Swimmable;
        /// <summary>Ground a flier may cross though nobody can walk on it (lava, a bottomless pit; water too, see Swimmable).</summary>
        public readonly bool Flyable;

        /// <summary>A steep rock face nobody can walk up, that a spider climber can (a fork addition).</summary>
        public readonly bool Climbable;
        /// <summary>The flat top of a wall (a fork addition): a spider climber goes over it where there is sky above, see <see cref="OpenSky"/>.</summary>
        public readonly bool WallTop;
        /// <summary>Solid ground nobody can walk on (a wall's footing, rock) that a burrower can pass through (a fork addition).</summary>
        public readonly bool Diggable;

        // surfacemat rows: NotDefined, Obscuring, Nonwalk are the solid ones; water, lava and pits are neither.
        const int Obscuring = 2;
        static bool Solid(int surface) => surface is 0 or Obscuring or 7;

        public Triangle(Vector3 a, Vector3 b, Vector3 c, int surface, bool walkable, int owner, bool swimmable = false, bool flyable = false)
        {
            A = a; B = b; C = c; Surface = surface; Walkable = walkable; Owner = owner; Swimmable = swimmable; Flyable = flyable;
            bool solid = !walkable && !swimmable && !flyable && owner == 0 && Solid(surface);
            Diggable = solid;
            // Steep: between about 40 and 80 degrees from flat (a flat wall top and a sheer face stay shut).
            var n = Vector3.Cross(b - a, c - a);
            float flat = n.LengthSquared() > 1e-12f ? MathF.Abs(n.Z) / n.Length() : 1f;
            Climbable = solid && flat is < 0.77f and > 0.17f;
            WallTop = solid && surface == Obscuring && flat >= 0.77f;
        }

        /// <summary>Height of the triangle's plane at (x, y) if the point lies inside it in XY.</summary>
        public bool TryHeightAt(float x, float y, out float z)
        {
            z = 0;
            float d = (B.Y - C.Y) * (A.X - C.X) + (C.X - B.X) * (A.Y - C.Y);
            if (MathF.Abs(d) < 1e-9f) return false;
            float u = ((B.Y - C.Y) * (x - C.X) + (C.X - B.X) * (y - C.Y)) / d;
            float v = ((C.Y - A.Y) * (x - C.X) + (A.X - C.X) * (y - C.Y)) / d;
            float w = 1 - u - v;
            const float eps = -1e-4f;
            if (u < eps || v < eps || w < eps) return false;
            z = u * A.Z + v * B.Z + w * C.Z;
            return true;
        }
    }

    const float CellSize = 2.5f;
    readonly List<Triangle> _triangles;
    readonly Dictionary<long, List<int>> _cells;
    readonly HashSet<int> _disabledOwners;
    /// <summary>Owners whose footprints are placeables: flat, blocking at ground level, never switched off.</summary>
    readonly HashSet<int> _placeableOwners;
    readonly HashSet<int> _closedDoorOwners;
    /// <summary>
    /// Owners whose ground is a passage through walls and doors (a fork addition, request 92: passwall, phase door):
    /// where a creature stands on one, neither the tiles' walls nor closed doors are in its way (placeables still are).
    /// </summary>
    readonly HashSet<int> _passageOwners;
    public void SetPassageOwner(int owner) => (_land ?? this)._passageOwners.Add(owner);
    /// <summary>
    /// 接口 330: which owners are solid to the ethereal (force effects, things on the ethereal layer): in
    /// <see cref="Ethereal"/> they stop movement as a door does; every other owner and the tiles' walls let the ethereal
    /// through. The world supplies it (it knows the objects); none = nothing is.
    /// </summary>
    public Func<int, bool>? SolidToEthereal { get => (_land ?? this)._solidToEthereal; set => (_land ?? this)._solidToEthereal = value; }
    Func<int, bool>? _solidToEthereal;
    /// <summary>What is solid to the ethereal changed (an object's layer): caches of the ground rebuild.</summary>
    public void EtherealChanged() => (_land ?? this).Changed(null);
    bool Solid(int owner) => (_land ?? this)._solidToEthereal?.Invoke(owner) == true;
    /// <summary>Whether any triangle of <paramref name="owner"/> is in the mesh (a rebuild clears them all).</summary>
    public bool HasOwner(int owner) => owner != 0 && _ownerBounds.ContainsKey(owner);
    public void SetClosedDoorOwner(int owner) => _closedDoorOwners.Add(owner);
    /// <summary>The ground each owner covers (XY bounds), so switching one only invalidates that much.</summary>
    readonly Dictionary<int, (float MinX, float MinY, float MaxX, float MaxY)> _ownerBounds;
    /// <summary>Recent changes: the version they made and the XY box they touched (null: anywhere).</summary>
    readonly List<(int Version, (float MinX, float MinY, float MaxX, float MaxY)? Box)> _changes;

    /// <summary>The walking view this one is the swimmers' or fliers' view of (null on the walking view itself).</summary>
    readonly Walkmesh? _land;
    /// <summary>0 walking, 1 swimming, 2 flying, 3 spider climbing (and flying), 4 burrowing, 5 ethereal, 6 squeezing.</summary>
    readonly int _view;
    Walkmesh? _swimming, _flying, _climbing, _burrowing, _ethereal, _squeezing;
    /// <summary>564-10: the walking ground for one that squeezes through cracks: owners <see cref="Cracked"/> says leave one are not in its way.</summary>
    public Walkmesh Squeezing => _view == 6 ? this : (_land ?? this)._squeezing ??= new Walkmesh(_land ?? this, 6);
    public Func<int, bool>? Cracked { get => (_land ?? this)._cracked; set => (_land ?? this)._cracked = value; }
    Func<int, bool>? _cracked;
    /// <summary>The area has no roof: its walls have tops to climb over (indoors what a wall carries is solid to the ceiling).</summary>
    public bool OpenSky { get => _land?.OpenSky ?? _openSky; set { _openSky = value; Changed(null); } }
    bool _openSky;
    /// <summary>
    /// The ground a spider climber crosses (a fork addition): a flier's, steep rock faces, and wall tops under the open sky.
    /// Placeables still stand in its way, as in the walker's: a brazier, chest or table is not a rock face (a player may climb
    /// by the skill, and then every player is on this ground).
    /// </summary>
    public Walkmesh Climbing => _view == 3 ? this : (_land ?? this)._climbing ??= new Walkmesh(_land ?? this, 3);
    /// <summary>
    /// The ground as a burrower passes under it (a fork addition): solid rock and walls count, and nothing standing on the
    /// ground (placeables, closed doors) is in the way. Water, lava and pits still are.
    /// </summary>
    public Walkmesh Burrowing => _view == 4 ? this : (_land ?? this)._burrowing ??= new Walkmesh(_land ?? this, 4);
    /// <summary>The same ground as a swimmer sees it: deep water counts as ground. Shares all geometry and door state.</summary>
    public Walkmesh Swimming => _view == 1 ? this : (_land ?? this)._swimming ??= new Walkmesh(_land ?? this, 1);
    /// <summary>
    /// The same ground as a flier sees it (a fork addition): water, lava and pits count as ground too, and the footprints of
    /// placeables (flat, blocking at ground level) do not block; walls and closed doors still do. Heights are the ground's.
    /// </summary>
    public Walkmesh Flying => _view == 2 ? this : (_land ?? this)._flying ??= new Walkmesh(_land ?? this, 2);
    /// <summary>
    /// 接口 330: the area as a creature on the Ethereal Plane crosses it: it floats over water, lava and pits as a flier,
    /// and walls, closed doors and placeables are not in its way (it keeps its height through them). Only owners set
    /// <see cref="SolidToEthereal"/> (force effects, ethereal things) stop it; the edge of the map still does.
    /// </summary>
    public Walkmesh Ethereal => _view == 5 ? this : (_land ?? this)._ethereal ??= new Walkmesh(_land ?? this, 5);

    public Walkmesh()
    {
        _triangles = new(); _cells = new(); _disabledOwners = new(); _placeableOwners = new(); _closedDoorOwners = new();
        _passageOwners = new(); _ownerBounds = new(); _changes = new();
    }

    Walkmesh(Walkmesh land, int view)
    {
        _land = land; _view = view;
        _triangles = land._triangles; _cells = land._cells; _disabledOwners = land._disabledOwners;
        _placeableOwners = land._placeableOwners; _closedDoorOwners = land._closedDoorOwners;
        _passageOwners = land._passageOwners; _ownerBounds = land._ownerBounds; _changes = land._changes;
    }

    /// <summary>
    /// A circle (seen from above) nothing stands or moves outside of, in every view (a fork addition: the edge of a
    /// demiplane); null for none. It stays through <see cref="Clear"/>.
    /// </summary>
    public (float X, float Y, float Radius)? Limit
    {
        get => (_land ?? this)._limit;
        set { var land = _land ?? this; if (land._limit == value) return; land._limit = value; land.Changed(null); }
    }
    (float X, float Y, float Radius)? _limit;
    bool Outside(float x, float y)
    {
        var land = _land ?? this;
        if (land._limit is { } l && (x - l.X) * (x - l.X) + (y - l.Y) * (y - l.Y) > l.Radius * l.Radius) return true;
        foreach (var r in land._rings)
        {
            float d = MathF.Sqrt((x - r.X) * (x - r.X) + (y - r.Y) * (y - r.Y));
            if (MathF.Abs(d - r.Radius) <= RingHalfWidth) return true;
        }
        return false;
    }

    /// <summary>Half the thickness of the wall a ring (<see cref="Rings"/>) makes, in metres.</summary>
    public const float RingHalfWidth = 0.3f;

    /// <summary>
    /// Round walls inside the area (a fork addition, request 430: the edge of a zone): a thin band along each circle that nothing
    /// stands on or crosses, in every view, so nobody walks, flies or lands across the line either way. The ground on both sides
    /// is as it was. It stays through <see cref="Clear"/>.
    /// </summary>
    public IReadOnlyList<(float X, float Y, float Radius)> Rings
    {
        get => (_land ?? this)._rings;
        set
        {
            var land = _land ?? this;
            var now = value.ToArray();
            if (land._rings.AsSpan().SequenceEqual(now)) return;
            land._rings = now;
            land.Changed(null);
        }
    }
    (float X, float Y, float Radius)[] _rings = [];

    /// <summary>Ground in this view.</summary>
    bool Open(in Triangle t) => t.Walkable || (_view is 1 or 2 or 3 or 5 && t.Swimmable) || (_view is 2 or 3 or 5 && t.Flyable)
        || (_view == 3 && (t.Climbable || t.WallTop && OpenSky || t.Diggable && InClimbZone(t))) || (_view == 4 && t.Diggable);

    /// <summary>
    /// Request 193: where a rock face is marked climbable (a trigger's OW_CLIMB_DC, set by the area), any solid ground there can be
    /// climbed by the skill, not just the steep faces. Asked for the triangle's middle.
    /// </summary>
    public Func<Vector3, bool>? ClimbZone { get => (_land ?? this)._climbZone; set => (_land ?? this)._climbZone = value; }
    Func<Vector3, bool>? _climbZone;
    bool InClimbZone(in Triangle t) => (_land ?? this)._climbZone is { } zone && zone((t.A + t.B + t.C) / 3f);

    public int TriangleCount => _triangles.Count;
    /// <summary>Changes whenever walkability changes (doors opening, footprints added), so caches can rebuild.</summary>
    public int Version { get => _land?.Version ?? _version; private set => _version = value; }
    int _version;
    /// <summary>Changes only when triangle geometry changes, not when a door footprint is enabled.</summary>
    public int GeometryVersion { get; private set; }
    public IReadOnlyList<Triangle> Triangles => _triangles;

    /// <summary>Adds a triangle. <paramref name="owner"/> lets door footprints be switched off when opened (0 = permanent).</summary>
    public void Add(Vector3 a, Vector3 b, Vector3 c, int surface, bool walkable, int owner = 0, bool swimmable = false, bool flyable = false)
    {
        int index = _triangles.Count;
        GeometryVersion++;
        Changed(null);
        _triangles.Add(new Triangle(a, b, c, surface, walkable, owner, swimmable, flyable));
        float minX = MathF.Min(a.X, MathF.Min(b.X, c.X)), maxX = MathF.Max(a.X, MathF.Max(b.X, c.X));
        float minY = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), maxY = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
        if (owner != 0)
            _ownerBounds[owner] = _ownerBounds.TryGetValue(owner, out var ob)
                ? (MathF.Min(ob.MinX, minX), MathF.Min(ob.MinY, minY), MathF.Max(ob.MaxX, maxX), MathF.Max(ob.MaxY, maxY))
                : (minX, minY, maxX, maxY);
        for (int cx = Cell(minX); cx <= Cell(maxX); cx++)
            for (int cy = Cell(minY); cy <= Cell(maxY); cy++)
            {
                long key = Key(cx, cy);
                if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<int>();
                list.Add(index);
            }
    }

    /// <summary>The triangles <see cref="Retag"/> swapped, by index, as they were authored (water level, request 421).</summary>
    readonly Dictionary<int, Triangle> _retagged = new();
    Func<Triangle, Triangle?>? _retagWith;

    /// <summary>
    /// Swaps the flags of tile triangles (owner 0) by <paramref name="change"/> (null keeps one as it is); the authored ones come
    /// back first, so calling it again with another rule, or with null, undoes the last. How many were swapped.
    /// </summary>
    public int Retag(Func<Triangle, Triangle?>? change)
    {
        if (_land != null) return _land.Retag(change);
        foreach (var (i, orig) in _retagged) _triangles[i] = orig;
        _retagged.Clear();
        _retagWith = change;
        if (change != null)
            for (int i = 0; i < _triangles.Count; i++)
                if (_triangles[i].Owner == 0 && change(_triangles[i]) is { } now) { _retagged[i] = _triangles[i]; _triangles[i] = now; }
        GeometryVersion++;
        Changed(null);
        return _retagged.Count;
    }

    /// <summary>Removes every triangle (SetTile rebuilds the walkmesh). Disabled owners stay disabled.</summary>
    public void Clear()
    {
        _retagged.Clear();
        GeometryVersion++;
        Changed(null);
        _triangles.Clear();
        _cells.Clear();
        _ownerBounds.Clear();
    }

    /// <summary>
    /// Takes one owner's triangles out (a placeable taken away, or about to be put back where it now stands); false
    /// when it had none. Everything else keeps its geometry: only the index is made again.
    /// </summary>
    public bool RemoveOwner(int owner)
    {
        if (_land != null) return _land.RemoveOwner(owner);
        if (owner == 0 || !_ownerBounds.ContainsKey(owner)) return false;
        var with = _retagWith;
        if (_retagged.Count > 0) Retag(null);   // keep the authored flags, not the swapped ones
        var keep = _triangles.Where(t => t.Owner != owner).ToArray();
        Clear();
        foreach (var t in keep) Add(t.A, t.B, t.C, t.Surface, t.Walkable, t.Owner, t.Swimmable, t.Flyable);
        if (with != null) Retag(with);
        _placeableOwners.Remove(owner);
        _passageOwners.Remove(owner);
        return true;
    }

    /// <summary>Marks an owner's triangles as a placeable's footprint (see <see cref="GroundHeight"/>).</summary>
    public void SetPlaceableOwner(int owner) => _placeableOwners.Add(owner);

    public void SetOwnerEnabled(int owner, bool enabled)
    {
        bool changed = enabled ? _disabledOwners.Remove(owner) : _disabledOwners.Add(owner);
        if (changed) Changed(_ownerBounds.TryGetValue(owner, out var box) ? box : null);
    }

    void Changed((float, float, float, float)? box)
    {
        Version++;
        // Additions come in thousands while an area loads: one "anywhere" entry covers them.
        if (box == null && _changes.Count > 0 && _changes[^1].Box == null) _changes[^1] = (Version, null);
        else _changes.Add((Version, box));
        if (_changes.Count > 256) _changes.RemoveRange(0, 128);
    }

    /// <summary>
    /// The XY boxes whose walkability changed after <paramref name="version"/>; false when that isn't known
    /// (triangles added or removed, or too long ago), so a cache must start over.
    /// </summary>
    public bool ChangedSince(int version, List<(float MinX, float MinY, float MaxX, float MaxY)> boxes)
    {
        boxes.Clear();
        if (version == Version) return true;
        if (_changes.Count == 0 || _changes[0].Version > version + 1) return false;
        foreach (var (v, box) in _changes)
        {
            if (v <= version) continue;
            if (box == null) return false;
            boxes.Add(box.Value);
        }
        return true;
    }

    /// <summary>
    /// Height differences this close to a limit count as exactly at it. Heights interpolated across a triangle carry
    /// float noise, so a ledge or footprint authored exactly <c>maxStep</c> away would otherwise pass at some points of
    /// a face and fail at others, and a walker's result would depend on where its steps happen to land.
    /// </summary>
    const float HeightTolerance = 1e-3f;

    static int Cell(float v) => (int)MathF.Floor(v / CellSize);
    static long Key(int x, int y) => ((long)x << 32) | (uint)y;

    /// <summary>
    /// Ground height under (x, y) nearest to <paramref name="nearZ"/> within
    /// <paramref name="maxStep"/>, or null if there is no walkable ground in
    /// reach or a blocking footprint covers it at that height.
    /// </summary>
    /// <param name="tilesOnly">Use only authored tile geometry when deriving room openings; ignore all object footprints.</param>
    /// <param name="noPlaceables">Leave placeable footprints out (where a creature may stand partly over one).</param>
    public float? GroundHeight(float x, float y, float nearZ, float maxStep = 1.0f, bool noPlaceables = false, bool ignoreClosedDoors = false, bool tilesOnly = false)
    {
        // Request 146: where the ground was raised or lowered, look for it that much away and give it back shifted.
        float rise = HeightOffset?.Invoke(x, y) ?? 0f;
        if (rise == 0f) return RawGroundHeight(x, y, nearZ, maxStep, noPlaceables, ignoreClosedDoors, tilesOnly);
        return RawGroundHeight(x, y, nearZ - rise, maxStep, noPlaceables, ignoreClosedDoors, tilesOnly) + rise;
    }

    /// <summary>Request 146: how much the ground is raised (negative: lowered) at a point; set by the area.</summary>
    public Func<float, float, float>? HeightOffset { get => (_land ?? this)._heightOffset; set => (_land ?? this)._heightOffset = value; }
    Func<float, float, float>? _heightOffset;

    /// <summary>Request 146: the raised ground changed, so paths and caches must start over.</summary>
    public void HeightsChanged() => (_land ?? this).Changed(null);

    float? RawGroundHeight(float x, float y, float nearZ, float maxStep, bool noPlaceables, bool ignoreClosedDoors, bool tilesOnly)
    {
        if (!tilesOnly && Outside(x, y)) return null;
        if (!_cells.TryGetValue(Key(Cell(x), Cell(y)), out var list)) return null;
        float? best = null;
        float bestDist = float.MaxValue;
        bool passage = false;
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (tilesOnly && t.Owner != 0 || !Open(t) || (t.Owner != 0 && _disabledOwners.Contains(t.Owner))) continue;
            if (_view == 5 && t.Owner != 0) continue;      // the ethereal don't stand on things
            if (!t.TryHeightAt(x, y, out float z)) continue;
            float dist = MathF.Abs(z - nearZ);
            if (dist > maxStep + HeightTolerance) continue;
            bool through = t.Owner != 0 && _passageOwners.Contains(t.Owner);
            if (dist < bestDist || through && !passage && dist <= bestDist + HeightTolerance) { best = z; bestDist = dist; passage = through; }
        }
        if (best == null && _view == 5 && !tilesOnly) best = InsideTiles(list, x, y) ? nearZ : null;   // inside a wall: it floats on
        if (best == null) return null;
        // A climber reaches far up or down, but only what is beside its feet stands in its way.
        if (_view == 3) maxStep = MathF.Min(maxStep, 1.0f);
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (tilesOnly && t.Owner != 0 || Open(t) || (t.Owner != 0 && _disabledOwners.Contains(t.Owner))) continue;
            if (_view == 4 && t.Owner != 0) continue;      // under whatever stands on the ground
            if (_view == 6 && t.Owner != 0 && Cracked?.Invoke(t.Owner) == true) continue;   // 564-10: through the crack
            if (_view == 5 && (t.Owner == 0 || !Solid(t.Owner))) continue;   // through all but force
            if (passage && (t.Owner == 0 || _closedDoorOwners.Contains(t.Owner))) continue;   // through walls and doors
            bool placeable = t.Owner != 0 && _placeableOwners.Contains(t.Owner);
            if (placeable && (noPlaceables || _view == 2) || ignoreClosedDoors && _closedDoorOwners.Contains(t.Owner)) continue;
            // Flat footprints (placeables) block at ground level; door footprints are boxes,
            // so any face of theirs up to head height blocks.
            if (t.TryHeightAt(x, y, out float z) && z > best.Value - maxStep + HeightTolerance
                && z < best.Value + (t.Owner != 0 && !placeable ? 3.5f : maxStep) - HeightTolerance) return null;
        }
        return best;
    }

    /// <summary>
    /// Authored tile floor under (x, y) nearest to <paramref name="nearZ"/> within <paramref name="maxStep"/>, for
    /// room openings. Unlike <see cref="GroundHeight"/> it also counts floor nobody may walk on (a storeroom's
    /// crate-filled half is all "Nonwalk"), as decided by <paramref name="floor"/> per surface; any other tile face
    /// (a wall's obscuring top) covering the point at that height hides it. Object footprints are ignored.
    /// </summary>
    public float? TileFloorHeight(float x, float y, float nearZ, float maxStep, Func<int, bool> floor)
    {
        if (!_cells.TryGetValue(Key(Cell(x), Cell(y)), out var list)) return null;
        float? best = null;
        float bestDist = float.MaxValue;
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (t.Owner != 0 || !(t.Walkable || floor(t.Surface)) || !t.TryHeightAt(x, y, out float z)) continue;
            float dist = MathF.Abs(z - nearZ);
            if (dist <= maxStep && dist < bestDist) { best = z; bestDist = dist; }
        }
        if (best == null) return null;
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (t.Owner != 0 || t.Walkable || floor(t.Surface)) continue;
            if (t.TryHeightAt(x, y, out float z) && z > best.Value - maxStep && z < best.Value + maxStep) return null;
        }
        return best;
    }

    /// <summary>Enabled closed-door slab at a point with otherwise walkable ground; open leaves are excluded.</summary>
    public int ClosedDoorAt(Vector3 point, float maxStep)
    {
        if (_closedDoorOwners.Count == 0 || _view == 5 || !_cells.TryGetValue(Key(Cell(point.X), Cell(point.Y)), out var list)) return 0;
        if (_passageOwners.Count > 0 && OnPassage(list, point, maxStep)) return 0;
        foreach (int index in list)
        {
            var t = _triangles[index];
            if (t.Walkable || !_closedDoorOwners.Contains(t.Owner) || _disabledOwners.Contains(t.Owner)
                || !t.TryHeightAt(point.X, point.Y, out float z)) continue;
            if (GroundHeight(point.X, point.Y, point.Z, maxStep, ignoreClosedDoors: true) is not { } ground) return 0;
            if (z > ground - maxStep && z < ground + 3.5f) return t.Owner;
        }
        return 0;
    }

    /// <summary>Whether any tile face lies over or under the point (the point is inside the map, in a wall or not).</summary>
    bool InsideTiles(List<int> list, float x, float y)
    {
        foreach (int i in list)
            if (_triangles[i].Owner == 0 && _triangles[i].TryHeightAt(x, y, out _)) return true;
        return false;
    }

    /// <summary>An enabled passage (<see cref="SetPassageOwner"/>) is underfoot at the point.</summary>
    bool OnPassage(List<int> list, Vector3 point, float maxStep)
    {
        foreach (int index in list)
        {
            var t = _triangles[index];
            if (t.Owner != 0 && _passageOwners.Contains(t.Owner) && !_disabledOwners.Contains(t.Owner)
                && t.TryHeightAt(point.X, point.Y, out float z) && MathF.Abs(z - point.Z) <= maxStep + HeightTolerance) return true;
        }
        return false;
    }

    readonly List<float> _doorTraceTs = new();

    /// <summary>First closed slab crossed by a step, including steps longer than the authored slab thickness.</summary>
    public int ClosedDoorBetween(Vector3 from, Vector3 to, float maxStep)
    {
        if (_closedDoorOwners.Count == 0 || _view is 4 or 5) return 0;
        var ts = _doorTraceTs;
        ts.Clear(); ts.Add(0); ts.Add(1);
        var a = new Vector2(from.X, from.Y);
        var d = new Vector2(to.X - from.X, to.Y - from.Y);
        for (int x = Cell(MathF.Min(from.X, to.X)); x <= Cell(MathF.Max(from.X, to.X)); x++)
            for (int y = Cell(MathF.Min(from.Y, to.Y)); y <= Cell(MathF.Max(from.Y, to.Y)); y++)
                if (_cells.TryGetValue(Key(x, y), out var list))
                    foreach (int index in list)
                    {
                        var t = _triangles[index];
                        if (t.Walkable || !_closedDoorOwners.Contains(t.Owner) || _disabledOwners.Contains(t.Owner)) continue;
                        Cross(a, d, t.A, t.B, ts); Cross(a, d, t.B, t.C, ts); Cross(a, d, t.C, t.A, ts);
                    }
        ts.Sort();
        for (int i = 1; i < ts.Count; i++)
        {
            if (ts[i] - ts[i - 1] < 1e-6f) continue;
            int owner = ClosedDoorAt(Vector3.Lerp(from, to, (ts[i] + ts[i - 1]) / 2), maxStep);
            if (owner != 0) return owner;
        }
        return ClosedDoorAt(to, maxStep);
    }

    /// <summary>
    /// The walkable point nearest to <paramref name="p"/> in XY (within <paramref name="radius"/>), with its ground
    /// height; where several floors overlap, the one nearest in height. Null when nothing walkable is in reach.
    /// The original moves a player who starts on unwalkable ground there (parity/visual: a module entry point
    /// inside a building's footprint).
    /// </summary>
    public Vector3? NearestWalkable(Vector3 p, float radius = 10f)
    {
        Vector3? best = null;
        float bestD = float.MaxValue, bestDz = float.MaxValue;
        var seen = new HashSet<int>();
        for (int cx = Cell(p.X - radius); cx <= Cell(p.X + radius); cx++)
            for (int cy = Cell(p.Y - radius); cy <= Cell(p.Y + radius); cy++)
            {
                if (!_cells.TryGetValue(Key(cx, cy), out var list)) continue;
                foreach (int i in list)
                {
                    if (!seen.Add(i)) continue;
                    var t = _triangles[i];
                    if (!Open(t) || (t.Owner != 0 && _disabledOwners.Contains(t.Owner))) continue;
                    var q = ClosestInXY(t, new Vector2(p.X, p.Y));
                    if (!t.TryHeightAt(q.X, q.Y, out float z)) z = (t.A.Z + t.B.Z + t.C.Z) / 3;
                    float d = Vector2.Distance(q, new Vector2(p.X, p.Y)), dz = MathF.Abs(z - p.Z);
                    if (d > radius || Outside(q.X, q.Y)) continue;
                    if (d < bestD - 1e-3f || (d < bestD + 1e-3f && dz < bestDz)) { best = new Vector3(q, z); bestD = d; bestDz = dz; }
                }
            }
        return best;
    }

    /// <summary>The point of a triangle (seen from above) nearest to <paramref name="p"/>, nudged a little inside.</summary>
    static Vector2 ClosestInXY(Triangle t, Vector2 p)
    {
        Vector2 a = new(t.A.X, t.A.Y), b = new(t.B.X, t.B.Y), c = new(t.C.X, t.C.Y);
        if (t.TryHeightAt(p.X, p.Y, out _)) return p;
        static Vector2 OnSegment(Vector2 p, Vector2 u, Vector2 v)
        {
            var d = v - u;
            float len = d.LengthSquared();
            float k = len < 1e-9f ? 0 : Math.Clamp(Vector2.Dot(p - u, d) / len, 0f, 1f);
            return u + d * k;
        }
        var best = OnSegment(p, a, b);
        foreach (var q in new[] { OnSegment(p, b, c), OnSegment(p, c, a) })
            if (Vector2.DistanceSquared(q, p) < Vector2.DistanceSquared(best, p)) best = q;
        // A few centimetres towards the middle, so the point is inside rather than on the edge.
        var centre = (a + b + c) / 3;
        var toward = centre - best;
        return toward.LengthSquared() > 1e-6f ? best + Vector2.Normalize(toward) * MathF.Min(0.05f, toward.Length()) : best;
    }

    /// <summary>Highest walkable ground at (x, y), for placing objects whose height is unknown.</summary>
    public float? HighestGround(float x, float y)
    {
        if (Outside(x, y)) return null;
        if (!_cells.TryGetValue(Key(Cell(x), Cell(y)), out var list)) return null;
        float? best = null;
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (_view == 5 && t.Owner != 0) continue;
            if (Open(t) && t.TryHeightAt(x, y, out float z) && (best == null || z > best)) best = z;
        }
        if (best == null && _view == 5)                    // 接口 330: inside a wall the ethereal float at its foot
            foreach (int i in list)
                if (_triangles[i].Owner == 0 && _triangles[i].TryHeightAt(x, y, out float z) && (best == null || z < best)) best = z;
        return best;
    }

    /// <summary>Surface id of the walkable triangle under a point (footstep sounds, GetSurfaceMaterial).</summary>
    public int SurfaceAt(Vector3 p)
    {
        if (!_cells.TryGetValue(Key(Cell(p.X), Cell(p.Y)), out var list)) return 0;
        int surface = 0;
        float bestDist = float.MaxValue;
        foreach (int i in list)
        {
            var t = _triangles[i];
            if (Open(t) && t.TryHeightAt(p.X, p.Y, out float z) && MathF.Abs(z - p.Z) < bestDist)
            {
                bestDist = MathF.Abs(z - p.Z);
                surface = t.Surface;
            }
        }
        return surface;
    }

    /// <summary>
    /// Walks a straight segment; returns how far along (0..1) it can go. Exact, so that it agrees with stepping along
    /// the segment in any step size (Movement checks each step's end with <see cref="GroundHeight"/>): what is under
    /// the segment only changes where it crosses a triangle edge, so it is checked once between each two crossings,
    /// besides every quarter metre to follow the ground's height.
    /// </summary>
    public float Trace(Vector3 from, Vector3 to, float maxStep = 0.6f, bool ignoreClosedDoors = false)
    {
        var delta = to - from;
        float length = new Vector2(delta.X, delta.Y).Length();
        if (length < 1e-5f) return 1f;
        var ts = _traceTs;
        ts.Clear();
        int steps = Math.Max(1, (int)MathF.Ceiling(length / 0.25f));
        for (int s = 1; s <= steps; s++) ts.Add((float)s / steps);
        // Edge crossings of every triangle near the segment.
        if (_traceStamp.Length < _triangles.Count) _traceStamp = new int[_triangles.Count];
        if (++_traceSearch == int.MaxValue) { Array.Clear(_traceStamp); _traceSearch = 1; }
        int cx0 = Cell(MathF.Min(from.X, to.X)), cx1 = Cell(MathF.Max(from.X, to.X));
        int cy0 = Cell(MathF.Min(from.Y, to.Y)), cy1 = Cell(MathF.Max(from.Y, to.Y));
        var a = new Vector2(from.X, from.Y);
        var d = new Vector2(delta.X, delta.Y);
        for (int cx = cx0; cx <= cx1; cx++)
            for (int cy = cy0; cy <= cy1; cy++)
            {
                if (!_cells.TryGetValue(Key(cx, cy), out var list)) continue;
                foreach (int i in list)
                {
                    if (_traceStamp[i] == _traceSearch) continue;
                    _traceStamp[i] = _traceSearch;
                    var t = _triangles[i];
                    Cross(a, d, t.A, t.B, ts);
                    Cross(a, d, t.B, t.C, ts);
                    Cross(a, d, t.C, t.A, ts);
                }
            }
        void CircleCrossings(float cx, float cy, float radius)
        {
            // Where the segment crosses the circle.
            var o = a - new Vector2(cx, cy);
            float qa = Vector2.Dot(d, d), qb = 2 * Vector2.Dot(o, d), qc = Vector2.Dot(o, o) - radius * radius;
            float disc = qb * qb - 4 * qa * qc;
            if (disc > 0)
                foreach (float t in new[] { (-qb - MathF.Sqrt(disc)) / (2 * qa), (-qb + MathF.Sqrt(disc)) / (2 * qa) })
                    if (t > 0 && t < 1) ts.Add(t);
        }
        if ((_land ?? this)._limit is { } limit) CircleCrossings(limit.X, limit.Y, limit.Radius);
        foreach (var ring in (_land ?? this)._rings)
        {
            CircleCrossings(ring.X, ring.Y, ring.Radius - RingHalfWidth);
            CircleCrossings(ring.X, ring.Y, ring.Radius + RingHalfWidth);
        }
        ts.Sort();
        float z = from.Z, prev = 0;
        foreach (float f in ts)
        {
            if (f - prev < 1e-6f) continue;
            // Between two crossings, and at the next one.
            float mid = (prev + f) / 2;
            var hm = GroundHeight(from.X + delta.X * mid, from.Y + delta.Y * mid, z, maxStep, ignoreClosedDoors: ignoreClosedDoors);
            if (hm == null) return prev;
            z = hm.Value;
            var h = GroundHeight(from.X + delta.X * f, from.Y + delta.Y * f, z, maxStep, ignoreClosedDoors: ignoreClosedDoors);
            if (h == null) return mid;
            z = h.Value;
            prev = f;
        }
        return 1f;
    }

    readonly List<float> _traceTs = new();
    int[] _traceStamp = [];
    int _traceSearch;

    /// <summary>Where (0..1) the segment a + d·t crosses the edge p-q, added to the list.</summary>
    static void Cross(Vector2 a, Vector2 d, Vector3 p3, Vector3 q3, List<float> ts)
    {
        var p = new Vector2(p3.X, p3.Y);
        var e = new Vector2(q3.X, q3.Y) - p;
        float den = d.X * e.Y - d.Y * e.X;
        if (MathF.Abs(den) < 1e-12f) return;
        var ap = p - a;
        float t = (ap.X * e.Y - ap.Y * e.X) / den;
        float u = (ap.X * d.Y - ap.Y * d.X) / den;
        if (t > 0 && t < 1 && u >= -1e-4f && u <= 1 + 1e-4f) ts.Add(t);
    }
}
