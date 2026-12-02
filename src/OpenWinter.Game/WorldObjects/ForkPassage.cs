using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// Passages through walls and doors for a while (a fork addition, request 92: PHB p.261 passwall, p.259 phase door;
/// Complete Adventurer p.43 dungeon delver). A passage is a strip of walkable ground from a point along a facing:
/// on it the tiles' walls and closed doors are not in the way, for walking, tracing and pathfinding alike. Open to
/// everyone, or, given who may use it, there only while one of them is at or in it (phase door: others can follow
/// close behind, a limit of a walkmesh shared by all). When it closes, whoever is inside is put out at the nearer
/// end. Kept as an area local string, so a save keeps it (and a tile rebuild puts it back). Both rule sets.
/// </summary>
public sealed class ForkPassage : IWorldSystem
{
    /// <summary>Area local string per passage: "x y z facing depth width seconds-left id id ..." (seconds 0 = until closed).</summary>
    public const string Prefix = "OW_PASSAGE_";
    /// <summary>Module local int: the last passage number handed out.</summary>
    public const string NextLocal = "OW_PASSAGE_NEXT";
    /// <summary>Walkmesh owners of passages: below every object's (passage n is Base - n).</summary>
    const int Base = -0x20000000;
    /// <summary>How near (metres) one who may use a closed-to-others passage must be for it to open.</summary>
    public const float Reach = 2f;
    const float Every = 0.25f, FindEvery = 5f;

    sealed class Passage
    {
        public int Id;
        public Area Area = null!;
        public Vector3 From;
        public float Facing, Depth, Width, Left;
        public uint[] Only = [];
        public Vector3 To => From + Dir * Depth;
        public Vector3 Dir => new(MathF.Cos(Facing * MathF.PI / 180), MathF.Sin(Facing * MathF.PI / 180), 0);
        public int Owner => Base - Id;
    }

    readonly World _world;
    readonly Dictionary<int, Passage> _open = [];
    float _wait, _find;

    public ForkPassage(World world) => _world = world;

    /// <summary>
    /// Opens a passage from <paramref name="from"/> (in <paramref name="area"/>) along <paramref name="facing"/>
    /// (degrees) for <paramref name="depth"/> metres, <paramref name="width"/> wide, for <paramref name="seconds"/>
    /// (0: until <see cref="Close"/>); <paramref name="only"/>: who may use it (empty: everyone). Its far end lies on
    /// the ground found there (else level with the start). Returns its number (above 0), or 0 when the sizes are bad.
    /// </summary>
    public int Open(Area area, Vector3 from, float facing, float depth, float width = 1.5f, float seconds = 0, IEnumerable<uint>? only = null)
    {
        if (depth <= 0 || width <= 0 || depth > 100 || width > 20 || seconds < 0) return 0;
        int id = _world.Module.Locals.Ints.GetValueOrDefault(NextLocal) + 1;
        _world.Module.Locals.Ints[NextLocal] = id;
        var p = new Passage { Id = id, Area = area, From = from, Facing = facing, Depth = depth, Width = width, Left = seconds, Only = only?.Distinct().ToArray() ?? [] };
        Build(p);
        _open[id] = p;
        Save(p);
        Gate(p);
        return id;
    }

    /// <summary>Closes passage <paramref name="id"/>, putting out whoever is inside; false when no such passage is open.</summary>
    public bool Close(int id)
    {
        if (!_open.Remove(id, out var p)) return false;
        var inside = Inside(p).ToList();
        p.Area.Walkmesh.RemoveOwner(p.Owner);
        p.Area.Locals.Strings.Remove(Prefix + id);
        foreach (var c in inside) PutOut(p, c);
        return true;
    }

    /// <summary>Lets one more creature use passage <paramref name="id"/> (it is then closed to those not listed).</summary>
    public bool Allow(int id, uint creature)
    {
        if (!_open.TryGetValue(id, out var p)) return false;
        if (!p.Only.Contains(creature)) p.Only = [.. p.Only, creature];
        Save(p);
        Gate(p);
        return true;
    }

    /// <summary>Whether passage <paramref name="id"/> is open, and the area it is in.</summary>
    public Area? AreaOf(int id) => _open.TryGetValue(id, out var p) ? p.Area : null;

    /// <summary>Seconds passage <paramref name="id"/> has left (0 until closed), or -1 when it is not open.</summary>
    public float Left(int id) => _open.TryGetValue(id, out var p) ? p.Left : -1;

    /// <summary>The passage the point is in, or 0.</summary>
    public int At(Area area, Vector3 point)
    {
        foreach (var p in _open.Values)
            if (p.Area == area && Within(p, point, 0)) return p.Id;
        return 0;
    }

    void Build(Passage p)
    {
        var wm = p.Area.Walkmesh;
        wm.RemoveOwner(p.Owner);
        var dir = p.Dir;
        var side = new Vector3(-dir.Y, dir.X, 0) * (p.Width / 2);
        // Half a metre into the floor at each end, so the ground runs on without a seam.
        var a = p.From - dir * 0.5f;
        var far = p.To + dir * 0.5f;
        float z0 = wm.GroundHeight(p.From.X, p.From.Y, p.From.Z, 2f) ?? p.From.Z;
        float z1 = wm.GroundHeight(far.X, far.Y, z0, 3f) ?? z0;
        a.Z = z0; far.Z = z1;
        int surface = wm.SurfaceAt(new(p.From.X, p.From.Y, z0)) is > 0 and var s ? s : 1;
        wm.Add(a - side, far - side, far + side, surface, true, p.Owner);
        wm.Add(a - side, far + side, a + side, surface, true, p.Owner);
        wm.SetPassageOwner(p.Owner);
    }

    void Save(Passage p)
    {
        var ci = CultureInfo.InvariantCulture;
        var parts = new List<string>
        {
            p.From.X.ToString("R", ci), p.From.Y.ToString("R", ci), p.From.Z.ToString("R", ci),
            p.Facing.ToString("R", ci), p.Depth.ToString("R", ci), p.Width.ToString("R", ci), p.Left.ToString("R", ci),
        };
        parts.AddRange(p.Only.Select(o => o.ToString(ci)));
        p.Area.Locals.Strings[Prefix + p.Id] = string.Join(' ', parts);
    }

    static Passage? Load(Area area, int id, string text)
    {
        var ci = CultureInfo.InvariantCulture;
        var f = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length < 7) return null;
        float F(int i) => float.TryParse(f[i], NumberStyles.Float, ci, out float v) ? v : 0;
        return new Passage
        {
            Id = id, Area = area, From = new(F(0), F(1), F(2)), Facing = F(3), Depth = F(4), Width = F(5), Left = F(6),
            Only = f.Skip(7).Select(s => uint.TryParse(s, NumberStyles.Integer, ci, out uint o) ? o : GameObject.InvalidId).ToArray(),
        };
    }

    static bool Within(Passage p, Vector3 point, float margin)
    {
        var d = point - p.From;
        var dir = p.Dir;
        float along = d.X * dir.X + d.Y * dir.Y, across = MathF.Abs(-d.X * dir.Y + d.Y * dir.X);
        return along >= -0.5f - margin && along <= p.Depth + 0.5f + margin && across <= p.Width / 2 + margin;
    }

    IEnumerable<Creature> Inside(Passage p) =>
        p.Area.Objects.OfType<Creature>().Where(c => !c.IsDestroyed && Within(p, c.Position, 0)
            && p.Area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z, 1f, tilesOnly: true) == null);

    /// <summary>Out at the nearer end, on ground that holds without the passage.</summary>
    void PutOut(Passage p, Creature c)
    {
        var d = c.Position - p.From;
        float along = d.X * p.Dir.X + d.Y * p.Dir.Y;
        var end = along < p.Depth / 2 ? p.From - p.Dir * 0.5f : p.To + p.Dir * 0.5f;
        var at = p.Area.Walkmesh.NearestWalkable(end, 5f) ?? end;
        _world.Jump(c, new Location(p.Area.Id, at, c.FacingDegrees), teleport: false);
    }

    /// <summary>A passage only some may use is there while one of them is at or in it.</summary>
    void Gate(Passage p)
    {
        if (p.Only.Length == 0) { p.Area.Walkmesh.SetOwnerEnabled(p.Owner, true); return; }
        bool near = p.Only.Any(id => _world.Get(id) is Creature { IsDestroyed: false } c && c.Area == p.Area && Within(p, c.Position, Reach));
        if (!near)
        {
            // Those left inside when it shuts are put out.
            foreach (var c in Inside(p).ToList()) PutOut(p, c);
        }
        p.Area.Walkmesh.SetOwnerEnabled(p.Owner, near);
    }

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            Find();
        }
        if (_open.Count == 0) { _wait = 0; return; }
        _wait += dt;
        if (_wait < Every) return;
        float elapsed = _wait;
        _wait = 0;
        foreach (var p in _open.Values.ToList())
        {
            if (p.Area.IsDestroyed) { _open.Remove(p.Id); continue; }
            if (!p.Area.Walkmesh.HasOwner(p.Owner)) Build(p);
            if (p.Left > 0)
            {
                p.Left -= elapsed;
                if (p.Left <= 0) { Close(p.Id); continue; }
                Save(p);
            }
            Gate(p);
        }
    }

    /// <summary>Passages in the areas' locals not open here yet (after a load).</summary>
    void Find()
    {
        foreach (var area in _world.Areas)
            foreach (var (key, text) in area.Locals.Strings.ToList())
            {
                if (!key.StartsWith(Prefix, StringComparison.Ordinal) || !int.TryParse(key.AsSpan(Prefix.Length), out int id) || _open.ContainsKey(id)) continue;
                if (Load(area, id, text) is not { } p) continue;
                Build(p);
                _open[id] = p;
                Gate(p);
            }
    }
}
