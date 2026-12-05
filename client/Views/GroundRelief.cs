using System.Text.Json;
using Godot;
using OpenWinter.Net;

namespace OpenWinter.Client.Views;

/// <summary>
/// Raised and lowered ground (request 146, OpenWinter.Game.Rules.ForkHeight): the server never moves the walkmesh, a place only
/// carries a height in metres over it (a trigger's OW_HEIGHT, or a patch a script lays down). This draws it and tells creature
/// views how far to lift (or sink) their models. A rise is a mound of earth with a flat top and sloping sides; a pit is a dark
/// hollow ringed by the spoil dug out of it, and the bodies in it sink into the ground to the waist as in a trench.
///
/// The data comes in the area notify <c>ground-heights</c> {patches: [{id, round, x0, y0, x1, y1, rise}], triggers: [{id, rise,
/// points?}]} (request 399 to J): a round patch's x0, y0 are its centre and x1 its radius, a rectangle's the two corners; a
/// trigger's polygon is taken from the trigger itself when the notify does not carry it. The last patch that holds a place
/// wins, and any patch over a trigger, as on the server.
///
/// <c>ground</c> [{id, round, x0, y0, x1, y1, rise}] (OW_GROUND_HEIGHT, OW_RaiseGround) is the other kind: there the server has
/// moved the walkmesh and the creatures' z already, so it is only drawn (the client's tiles keep the old ground), never lifted.
/// Those add up where they overlap.
/// </summary>
public partial class GroundRelief : Node3D
{
    /// <summary>The relief of the area on screen (one at a time), or null.</summary>
    public static GroundRelief? Current { get; private set; }

    public readonly record struct Patch(int Id, bool Round, float X0, float Y0, float X1, float Y1, float Rise);
    public readonly record struct Raised(int Id, float Rise, Vector2[] Points);

    readonly IReadOnlyList<Vector3> _walk;
    Patch[] _patches = [];
    Raised[] _triggers = [];
    Patch[] _ground = [];
    /// <summary>Every place in the order they count (triggers, then patches as laid): its rise, how deep a point lies in it, the width of its slope.</summary>
    (float Rise, Func<Vector2, float> Depth, float Slope)[] _shapes = [];

    const float Step = 0.4f, Above = 0.03f;
    static readonly Color Earth = new(0.33f, 0.24f, 0.15f), Turf = new(0.27f, 0.29f, 0.14f), Hollow = new(0.07f, 0.05f, 0.035f);

    public GroundRelief(IReadOnlyList<Vector3> walk)
    {
        _walk = walk;
        Name = "GroundRelief";
    }

    public override void _EnterTree() => Current = this;
    public override void _ExitTree() { if (Current == this) Current = null; }

    /// <summary>How far the ground at a place is raised (negative: lowered), as the server reckons it.</summary>
    public float Rise(float x, float y)
    {
        var at = new Vector2(x, y);
        for (int i = _shapes.Length - 1; i >= 0; i--) if (_shapes[i].Depth(at) >= 0) return _shapes[i].Rise;
        return 0;
    }

    /// <summary>How far a body standing there is drawn up or down: on a mound's slope only part of the way, so it walks up the side.</summary>
    public float Lift(float x, float y)
    {
        var at = new Vector2(x, y);
        for (int i = _shapes.Length - 1; i >= 0; i--)
        {
            var (rise, depth, slope) = _shapes[i];
            float d = depth(at);
            if (d >= 0) return rise > 0 ? rise * Smooth(d / slope) : rise;
        }
        return 0;
    }

    /// <summary>Reads a <c>ground-heights</c> notify; <paramref name="trigger"/> gives a trigger's polygon (area space) by id.</summary>
    public void Read(NotifyMessage m, Func<uint, Vector2[]?> trigger)
    {
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        var triggers = new List<Raised>();
        static float F(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetSingle(out float f) && float.IsFinite(f) ? f : 0;
        List<Patch> Patches(string name)
        {
            var list = new List<Patch>();
            if (d.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
                foreach (var p in array.EnumerateArray())
                    list.Add(new Patch(p.TryGetProperty("id", out var id) && id.TryGetInt32(out int n) ? n : 0,
                        p.TryGetProperty("round", out var r) && r.ValueKind == JsonValueKind.True,
                        F(p, "x0"), F(p, "y0"), F(p, "x1"), F(p, "y1"), F(p, "rise")));
            return list;
        }
        var patches = Patches("patches");
        if (d.TryGetProperty("triggers", out var tl) && tl.ValueKind == JsonValueKind.Array)
            foreach (var t in tl.EnumerateArray())
            {
                uint id = t.TryGetProperty("id", out var i) && i.TryGetUInt32(out uint u) ? u : 0;
                Vector2[]? points = null;
                if (t.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array)
                    points = pts.EnumerateArray().Select(e => e.EnumerateArray().Select(x => x.GetSingle()).ToArray())
                        .Where(v => v.Length >= 2).Select(v => new Vector2(v[0], v[1])).ToArray();
                points ??= trigger(id);
                if (points is { Length: >= 3 }) triggers.Add(new Raised((int)id, F(t, "rise"), points));
            }
        Set(patches, triggers, Patches("ground"));
    }

    /// <summary>Replaces what is drawn.</summary>
    public void Set(IReadOnlyList<Patch> patches, IReadOnlyList<Raised> triggers, IReadOnlyList<Patch>? ground = null)
    {
        _ground = (ground ?? []).Where(p => MathF.Abs(p.Rise) >= 0.01f).ToArray();
        _patches = patches.Where(p => MathF.Abs(p.Rise) >= 0.01f).ToArray();
        _triggers = triggers.Where(t => MathF.Abs(t.Rise) >= 0.01f).ToArray();
        foreach (var child in GetChildren()) child.QueueFree();
        var shapes = new List<(float, Func<Vector2, float>, float)>();
        foreach (var t in _triggers) { var pts = t.Points; shapes.Add((t.Rise, q => Depth(pts, q), Build($"trigger_{t.Id}", t.Rise, Bounds(pts), q => Depth(pts, q), shapes.Count))); }
        foreach (var p in _patches) shapes.Add((p.Rise, q => Depth(p, q), Build($"patch_{p.Id}", p.Rise, Bounds(p), q => Depth(p, q), shapes.Count)));
        _shapes = shapes.ToArray();
        int n = shapes.Count;
        foreach (var g in _ground) Build($"ground_{g.Id}", g.Rise, Bounds(g), q => Depth(g, q), n++);
    }

    /// <summary>The width of a place's slope: about its height for a mound, at most 40% of the way in; at least 0.3 m.</summary>
    static float SlopeOf(float rise, (Vector2 Min, Vector2 Max) box)
    {
        float inner = MathF.Min(MathF.Abs(box.Max.X - box.Min.X), MathF.Abs(box.Max.Y - box.Min.Y)) / 2;
        return MathF.Max(0.3f, MathF.Min(rise > 0 ? rise * 1.1f : 0.6f, inner * 0.4f));
    }

    // ---- shapes: how far a point lies inside (negative: outside), in metres ----

    static float Depth(Patch p, Vector2 q) => p.Round
        ? p.X1 - q.DistanceTo(new Vector2(p.X0, p.Y0))
        : MathF.Min(MathF.Min(q.X - p.X0, p.X1 - q.X), MathF.Min(q.Y - p.Y0, p.Y1 - q.Y));

    static (Vector2 Min, Vector2 Max) Bounds(Patch p) => p.Round
        ? (new Vector2(p.X0 - p.X1, p.Y0 - p.X1), new Vector2(p.X0 + p.X1, p.Y0 + p.X1))
        : (new Vector2(p.X0, p.Y0), new Vector2(p.X1, p.Y1));

    static (Vector2 Min, Vector2 Max) Bounds(Vector2[] pts) =>
        (pts.Aggregate((a, b) => a.Min(b)), pts.Aggregate((a, b) => a.Max(b)));

    static bool Inside(Vector2[] pts, Vector2 q)
    {
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            if ((pts[i].Y > q.Y) != (pts[j].Y > q.Y) && q.X < (pts[j].X - pts[i].X) * (q.Y - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X)
                inside = !inside;
        return inside;
    }

    static float Depth(Vector2[] pts, Vector2 q)
    {
        float best = float.MaxValue;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            Vector2 a = pts[j], b = pts[i], ab = b - a;
            float t = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp((q - a).Dot(ab) / ab.LengthSquared(), 0, 1);
            best = MathF.Min(best, q.DistanceTo(a + ab * t));
        }
        return Inside(pts, q) ? best : -best;
    }

    // ---- drawing ----

    /// <summary>The walkable height under a point (the highest face below head height over the nearest), or null off the walkmesh.</summary>
    float? Ground(Vector2 q, List<(Vector3 A, Vector3 B, Vector3 C)> faces)
    {
        float? best = null;
        foreach (var (a, b, c) in faces)
        {
            var v0 = new Vector2(b.X - a.X, b.Y - a.Y);
            var v1 = new Vector2(c.X - a.X, c.Y - a.Y);
            var v2 = new Vector2(q.X - a.X, q.Y - a.Y);
            float d = v0.X * v1.Y - v1.X * v0.Y;
            if (MathF.Abs(d) < 1e-8f) continue;
            float u = (v2.X * v1.Y - v1.X * v2.Y) / d, w = (v0.X * v2.Y - v2.X * v0.Y) / d;
            if (u < -1e-4f || w < -1e-4f || u + w > 1 + 1e-4f) continue;
            float z = a.Z + u * (b.Z - a.Z) + w * (c.Z - a.Z);
            if (best is not { } had || z > had) best = z;
        }
        return best;
    }

    /// <summary>
    /// One raised or lowered place as a draped grid over its bounds. A mound: the side slopes over about its height (at most
    /// 40% of the way in), earth on the slopes and turf on the top. A pit: dark towards the middle, with a lip of spoil
    /// outside the edge a third of its depth high (at most 0.4 m).
    /// </summary>
    /// Returns the slope's width.
    float Build(string name, float rise, (Vector2 Min, Vector2 Max) box, Func<Vector2, float> depth, int seed)
    {
        bool mound = rise > 0;
        float slope = SlopeOf(rise, box);
        float lip = mound ? 0 : MathF.Min(0.4f, -rise / 3), lipWide = mound ? 0 : MathF.Max(0.4f, slope);
        float margin = lipWide + Step;
        Vector2 min = box.Min - Vector2.One * margin, max = box.Max + Vector2.One * margin;
        var faces = new List<(Vector3, Vector3, Vector3)>();
        for (int i = 0; i + 2 < _walk.Count; i += 3)
        {
            Vector3 a = _walk[i], b = _walk[i + 1], c = _walk[i + 2];
            if (MathF.Max(a.X, MathF.Max(b.X, c.X)) < min.X || MathF.Min(a.X, MathF.Min(b.X, c.X)) > max.X
                || MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < min.Y || MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) > max.Y) continue;
            faces.Add((a, b, c));
        }
        if (faces.Count == 0) return slope;
        int nx = Math.Max(2, (int)MathF.Ceiling((max.X - min.X) / Step) + 1), ny = Math.Max(2, (int)MathF.Ceiling((max.Y - min.Y) / Step) + 1);
        var height = new float?[nx, ny];
        var colour = new Color[nx, ny];
        var inPlay = new bool[nx, ny];
        for (int ix = 0; ix < nx; ix++)
            for (int iy = 0; iy < ny; iy++)
            {
                var q = new Vector2(min.X + ix * (max.X - min.X) / (nx - 1), min.Y + iy * (max.Y - min.Y) / (ny - 1));
                if (Ground(q, faces) is not { } g) continue;
                float dIn = depth(q), noise = Noise(q, seed);
                float h;
                Color c;
                if (mound)
                {
                    float k = Smooth(dIn / slope);
                    h = rise * k;
                    c = Earth.Lerp(Turf, Smooth((dIn - slope) / 0.6f)).Darkened(0.12f * noise);
                    c.A = Smooth((dIn + Step) / (Step + 0.25f));   // the foot fades into the tiles
                    inPlay[ix, iy] = dIn > -Step;
                }
                else
                {
                    // The lip outside the edge, then a short drop and the dark floor.
                    float outside = -dIn;
                    h = outside >= 0 ? lip * Bump(outside / lipWide) : -0.02f;
                    float dark = Smooth(dIn / MathF.Max(slope, 0.3f));
                    c = Earth.Darkened(0.1f * noise).Lerp(Hollow, 0.85f * dark);
                    c.A = 1 - Smooth((outside - lipWide * 0.5f) / (lipWide * 0.5f + Step));
                    inPlay[ix, iy] = outside < lipWide + Step;
                }
                height[ix, iy] = g + h + Above;
                colour[ix, iy] = c;
            }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Vertex(int ix, int iy)
        {
            st.SetColor(colour[ix, iy]);
            st.AddVertex(new Vector3(min.X + ix * (max.X - min.X) / (nx - 1), min.Y + iy * (max.Y - min.Y) / (ny - 1), height[ix, iy]!.Value));
        }
        int quads = 0;
        for (int ix = 0; ix + 1 < nx; ix++)
            for (int iy = 0; iy + 1 < ny; iy++)
            {
                if (height[ix, iy] == null || height[ix + 1, iy] == null || height[ix, iy + 1] == null || height[ix + 1, iy + 1] == null) continue;
                if (!(inPlay[ix, iy] || inPlay[ix + 1, iy] || inPlay[ix, iy + 1] || inPlay[ix + 1, iy + 1])) continue;
                Vertex(ix, iy); Vertex(ix + 1, iy); Vertex(ix + 1, iy + 1);
                Vertex(ix, iy); Vertex(ix + 1, iy + 1); Vertex(ix, iy + 1);
                quads++;
            }
        if (quads == 0) return slope;
        st.GenerateNormals();
        AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = st.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass,
            },
            CastShadow = mound ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return slope;
    }

    static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static float Bump(float t) => t >= 1 ? 0 : MathF.Sin(MathF.PI * Math.Clamp(t, 0, 1));

    static float Noise(Vector2 q, int seed)
    {
        uint h = (uint)((int)MathF.Floor(q.X * 2.3f) * 73856093 ^ (int)MathF.Floor(q.Y * 2.3f) * 19349663 ^ seed * 83492791);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xffff) / 65535f;
    }
}
