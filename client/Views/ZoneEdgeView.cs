using System.Text.Json;
using Godot;

namespace OpenWinter.Client.Views;

/// <summary>
/// The edges of an area's zones (request 430, OpenWinter.Zone*: Genesis and the like made in place): the server keeps each
/// zone as a circle with a wall in the walkmesh; this draws that wall, a ring of drifting mist, or of void when the zone's
/// string variable OW_ZONE_EDGE is "void", along every circle that is not open. A growing zone's radius moves by its rate
/// (metres a game day) between notifies, so the wall creeps outward as the server's does.
///
/// From the area notify <c>zones</c> {zones: [{id, tag, x, y, radius, open, rate, cap, ints, floats, strings}]}: the full
/// list each time, so it replaces what is drawn. Area space (Z up), a child of the area.
/// </summary>
public partial class ZoneEdgeView : Node3D
{
    public sealed record Zone(int Id, string Tag, float X, float Y, float Radius, bool Open, float Rate, float Cap, bool Void);

    readonly IReadOnlyList<Vector3> _walk;
    readonly Func<int> _minutesPerHour;
    readonly Dictionary<int, (Zone Zone, MeshInstance3D Wall, ShaderMaterial Mat, double Since, float Shown)> _drawn = new();
    public IEnumerable<Zone> Zones => _drawn.Values.Select(d => d.Zone);
    /// <summary>A drawn zone's radius now (metres), with its growth since the last notify; -1 when it isn't drawn.</summary>
    public float RadiusOf(int id) => _drawn.TryGetValue(id, out var d) ? d.Shown : -1;

    const float Height = 6f, Segments = 96;
    static Shader? _shader;

    public ZoneEdgeView(IReadOnlyList<Vector3> walk, Func<int> minutesPerHour)
    {
        _walk = walk;
        _minutesPerHour = minutesPerHour;
        Name = "ZoneEdges";
    }

    public void Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var d = doc.RootElement;
        static float F(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetSingle(out float f) ? f : 0;
        var seen = new HashSet<int>();
        if (d.TryGetProperty("zones", out var zs) && zs.ValueKind == JsonValueKind.Array)
            foreach (var z in zs.EnumerateArray())
            {
                int id = z.TryGetProperty("id", out var i) && i.TryGetInt32(out int n) ? n : 0;
                bool open = z.TryGetProperty("open", out var o) && o.ValueKind == JsonValueKind.True;
                string edge = z.TryGetProperty("strings", out var ss) && ss.ValueKind == JsonValueKind.Object
                    && ss.TryGetProperty("OW_ZONE_EDGE", out var ev) ? ev.GetString() ?? "" : "";
                var zone = new Zone(id, z.TryGetProperty("tag", out var t) ? t.GetString() ?? "" : "", F(z, "x"), F(z, "y"), F(z, "radius"),
                    open, F(z, "rate"), F(z, "cap"), edge.Equals("void", StringComparison.OrdinalIgnoreCase));
                if (open || zone.Radius <= 0) continue;
                seen.Add(id);
                Place(zone);
            }
        foreach (var id in _drawn.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            var gone = _drawn[id].Wall;
            _drawn.Remove(id);
            // Opened or taken away: the wall thins out rather than blinking off.
            var tw = gone.CreateTween();
            tw.TweenMethod(Callable.From<float>(a => ((ShaderMaterial)gone.MaterialOverride).SetShaderParameter("fade", a)), 1f, 0f, 0.8f);
            tw.TweenCallback(Callable.From(gone.QueueFree));
        }
        GD.Print($"[zones] {_drawn.Count} walls: {string.Join(", ", _drawn.Values.Select(v => $"{v.Zone.Id} r{v.Zone.Radius:0.0}{(v.Zone.Void ? " void" : "")}"))}");
    }

    void Place(Zone z)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (_drawn.TryGetValue(z.Id, out var had) && had.Zone.Void == z.Void)
        {
            had.Wall.Position = new Vector3(z.X, z.Y, Ground(z) - 1f);
            _drawn[z.Id] = (z, had.Wall, had.Mat, now, had.Shown);
            return;
        }
        if (had.Wall != null) had.Wall.QueueFree();
        var mat = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        mat.SetShaderParameter("void_edge", z.Void);
        mat.SetShaderParameter("fade", 0f);
        var wall = new MeshInstance3D
        {
            Name = $"Zone{z.Id}",
            Mesh = Ring(),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(z.X, z.Y, Ground(z) - 1f),
        };
        AddChild(wall);
        _drawn[z.Id] = (z, wall, mat, now, z.Radius);
        // A new wall rises out of the ground's haze.
        var tw = wall.CreateTween();
        tw.TweenMethod(Callable.From<float>(a => mat.SetShaderParameter("fade", a)), 0f, 1f, 1.2f);
        Size(z.Id, z.Radius);
    }

    void Size(int id, float radius)
    {
        var d = _drawn[id];
        d.Wall.Scale = new Vector3(radius, radius, 1);
        d.Mat.SetShaderParameter("radius", radius);
        _drawn[id] = d with { Shown = radius };
    }

    public override void _Process(double delta)
    {
        if (_drawn.Count == 0) return;
        double now = Time.GetTicksMsec() / 1000.0;
        double daySeconds = 24.0 * Math.Max(1, _minutesPerHour()) * 60.0;
        foreach (var id in _drawn.Keys.ToList())
        {
            var (z, _, _, since, shown) = _drawn[id];
            if (z.Rate == 0) continue;
            float r = z.Radius + (float)(z.Rate * (now - since) / daySeconds);
            if (z.Cap > 0) r = z.Rate > 0 ? Math.Min(r, z.Cap) : Math.Max(r, z.Cap);
            r = Math.Max(r, 0.5f);
            if (Math.Abs(r - shown) > 0.001f) Size(id, r);
        }
    }

    /// <summary>The ground under the circle: the middle height of the walkmesh corners near its edge (0 when none are).</summary>
    float Ground(Zone z)
    {
        var c = new Vector2(z.X, z.Y);
        var zs = _walk.Where(v => Math.Abs(new Vector2(v.X, v.Y).DistanceTo(c) - z.Radius) < Math.Max(3f, z.Radius * 0.2f))
            .Select(v => v.Z).OrderBy(h => h).ToList();
        if (zs.Count == 0) zs = _walk.OrderBy(v => new Vector2(v.X, v.Y).DistanceSquaredTo(c)).Take(8).Select(v => v.Z).OrderBy(h => h).ToList();
        return zs.Count == 0 ? 0 : zs[zs.Count / 2];
    }

    /// <summary>An open cylinder of radius 1 standing on Z = 0, Height tall; UV.x runs once around, UV.y up.</summary>
    static ArrayMesh Ring()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int k = 0; k < Segments; k++)
        {
            float u0 = k / Segments, u1 = (k + 1) / Segments;
            float a0 = u0 * MathF.Tau, a1 = u1 * MathF.Tau;
            Vector3 b0 = new(MathF.Cos(a0), MathF.Sin(a0), 0), b1 = new(MathF.Cos(a1), MathF.Sin(a1), 0);
            Vector3 t0 = b0 + new Vector3(0, 0, Height), t1 = b1 + new Vector3(0, 0, Height);
            void V(Vector3 p, float u, float v) { st.SetUV(new Vector2(u, v)); st.AddVertex(p); }
            V(b0, u0, 0); V(b1, u1, 0); V(t1, u1, 1);
            V(b0, u0, 0); V(t1, u1, 1); V(t0, u0, 1);
        }
        return st.Commit();
    }

    const string Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, shadows_disabled;
        uniform bool void_edge = false;
        uniform float radius = 10.0;
        uniform float fade = 1.0;

        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * noise(p); p *= 2.03; a *= 0.5; } return s; }

        void fragment() {
            // Around the ring in metres, so the mist keeps its grain however big the circle grows.
            float around = UV.x * 6.2831853 * radius;
            vec2 p = vec2(around * 0.6, UV.y * 4.5);
            float drift = fbm(p + vec2(TIME * 0.12, -TIME * 0.18)) * 0.65 + fbm(p * 2.1 - vec2(TIME * 0.07, TIME * 0.11)) * 0.35;
            // Thick near the ground, thinning out above a man's height; the foot sinks into the haze.
            float body = smoothstep(0.0, 0.1, UV.y) * (1.0 - smoothstep(0.25, 0.9, UV.y));
            // Seen edge-on the sheet thickens, as a fog bank does.
            float rim = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), 1.5);
            float wisps = smoothstep(0.3, 0.75, drift);
            float a = body * (0.15 + 0.85 * wisps) * (0.5 + 0.5 * rim);
            if (void_edge) {
                vec3 deep = vec3(0.015, 0.01, 0.03);
                vec3 glint = vec3(0.35, 0.22, 0.6) * smoothstep(0.62, 0.9, drift);
                ALBEDO = deep + glint;
                ALPHA = clamp(a * 1.6, 0.0, 0.96) * fade;
            } else {
                ALBEDO = mix(vec3(0.62, 0.66, 0.72), vec3(0.9, 0.92, 0.95), drift);
                ALPHA = clamp(a * 0.8, 0.0, 0.7) * fade;
            }
        }
        """;
}
