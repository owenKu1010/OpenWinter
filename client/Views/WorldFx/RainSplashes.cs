using OpenWinter.Client.Gameplay;
using Godot;

namespace OpenWinter.Client.Views.WorldFx;

/// <summary>
/// The enhanced style's rain on the ground (Options, "Weather detail"): small rings and drops that jump up where rain
/// hits walkable ground round the player, not under roofs. The original has none.
/// </summary>
public partial class RainSplashes : MultiMeshInstance3D
{
    public required ClientSession Session;
    /// <summary>How much of the rain has faded in (0 to 1).</summary>
    public float Level;
    /// <summary>Colour of the light falling on the drops.</summary>
    public Color Light = Colors.White;

    const int Count = 500;
    const float Life = 0.4f, Radius = 15f, Cell = 4f, Shelter = 25f;

    readonly float[] _birth = new float[Count];
    readonly Dictionary<(int, int), List<int>> _cells = new();
    readonly RandomNumberGenerator _random = new();
    AreaView? _area;
    int _triangles;
    float _now;
    ShaderMaterial _material = null!;
    static Shader? _shader;

    public override void _Ready()
    {
        Name = "RainSplashes";
        CastShadow = ShadowCastingSetting.Off;
        // Instances move about with the player; never cull the batch.
        CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));
        _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        MaterialOverride = _material;
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = SplashMesh(), InstanceCount = Count };
        for (int i = 0; i < Count; i++)
        {
            // Spread over the first lifetime, hidden until their first turn.
            _birth[i] = -Life * _random.Randf();
            Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(0, -1e4f, 0)));
        }
    }

    /// <summary>A flat unit square (UV2.x 0) for the ring and an upright one (UV2.x 1) the shader turns to the camera.</summary>
    static ArrayMesh SplashMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(Vector3 x, Vector3 y, Vector3 origin, float kind)
        {
            foreach (var (u, v) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 0f), (1f, 1f), (0f, 1f) })
            {
                st.SetUV(new Vector2(u, v));
                st.SetUV2(new Vector2(kind, 0));
                st.AddVertex(origin + x * (u - 0.5f) + y * v);
            }
        }
        Quad(new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -0.5f), 0);
        Quad(new Vector3(1, 0, 0), new Vector3(0, 1, 0), Vector3.Zero, 1);
        return st.Commit();
    }

    public override void _Process(double delta)
    {
        _now += (float)delta;
        // Start over now and then, so the times keep their precision.
        if (_now > 600f)
        {
            for (int i = 0; i < Count; i++)
            {
                _birth[i] -= _now;
                Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(0, -1e4f, 0)));
            }
            _now = 0;
        }
        _material.SetShaderParameter("now", _now);
        _material.SetShaderParameter("light", Light);
        var area = Session.Area;
        if (area == null || !IsInstanceValid(area)) return;
        if (area != _area || area.WalkTriangles.Count != _triangles) Index(area);
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var focus = camera is OrbitCamera { Target: { } t } && IsInstanceValid(t) ? t.GlobalPosition : camera.GlobalPosition;
        for (int i = 0; i < Count; i++)
        {
            if (_now - _birth[i] < Life) continue;
            _birth[i] = _now;
            var place = _random.Randf() < Level && Spot(area, focus) is { } found && Open(found) ? found : new Vector3(0, -1e4f, 0);
            Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, place));
            Multimesh.SetInstanceCustomData(i, new Color(_now, _random.RandfRange(0.7f, 1.2f), 0, 0));
        }
    }

    /// <summary>Sorts the walkable triangles into squares, to find the ground under a point.</summary>
    void Index(AreaView area)
    {
        _area = area;
        _triangles = area.WalkTriangles.Count;
        _cells.Clear();
        for (int i = 0; i + 2 < area.WalkTriangles.Count; i += 3)
        {
            Vector3 a = area.WalkTriangles[i], b = area.WalkTriangles[i + 1], c = area.WalkTriangles[i + 2];
            int x0 = Square(Math.Min(a.X, Math.Min(b.X, c.X))), x1 = Square(Math.Max(a.X, Math.Max(b.X, c.X)));
            int y0 = Square(Math.Min(a.Y, Math.Min(b.Y, c.Y))), y1 = Square(Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    if (!_cells.TryGetValue((x, y), out var list)) _cells[(x, y)] = list = new();
                    list.Add(i);
                }
        }
    }

    static int Square(float v) => (int)MathF.Floor(v / Cell);

    /// <summary>A random spot of ground near the focus (renderer space), or null where there is none.</summary>
    Vector3? Spot(AreaView area, Vector3 focus)
    {
        // Evenly over the disc; area space is (x, -z) of the renderer's.
        float angle = _random.Randf() * Mathf.Tau, r = Radius * MathF.Sqrt(_random.Randf());
        var p = new Vector2(focus.X + r * MathF.Cos(angle), -focus.Z + r * MathF.Sin(angle));
        if (!_cells.TryGetValue((Square(p.X), Square(p.Y)), out var list)) return null;
        float? best = null;
        foreach (int i in list)
        {
            if (i + 2 >= area.WalkTriangles.Count) return null;
            Vector3 a = area.WalkTriangles[i], b = area.WalkTriangles[i + 1], c = area.WalkTriangles[i + 2];
            float d = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
            if (Math.Abs(d) < 1e-6f) continue;
            float u = ((b.Y - c.Y) * (p.X - c.X) + (c.X - b.X) * (p.Y - c.Y)) / d, v = ((c.Y - a.Y) * (p.X - c.X) + (a.X - c.X) * (p.Y - c.Y)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float z = u * a.Z + v * b.Z + (1 - u - v) * c.Z;
            if (best is not { } top || z > top) best = z;
        }
        return best is { } height ? new Vector3(p.X, height + 0.02f, -p.Y) : null;
    }

    /// <summary>Whether nothing is over a spot (the area's camera collision stands in for its roofs).</summary>
    bool Open(Vector3 at)
    {
        var space = GetWorld3D()?.DirectSpaceState;
        if (space == null) return true;
        var query = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 0.4f, at + Vector3.Up * Shelter, AreaView.CameraLayer);
        query.HitBackFaces = true;
        return space.IntersectRay(query).Count == 0;
    }

    const string Code = """
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform float now = 0.0;
uniform vec4 light : source_color = vec4(1.0);
varying float age;
varying float kind;
void vertex() {
	age = clamp((now - INSTANCE_CUSTOM.x) / 0.4, 0.0, 1.0);
	kind = UV2.x;
	float size = INSTANCE_CUSTOM.y;
	vec3 base = MODEL_MATRIX[3].xyz;
	vec3 offset;
	if (kind < 0.5) {
		offset = VERTEX * (0.05 + 0.2 * age) * size;
	} else {
		vec3 right = normalize(vec3(INV_VIEW_MATRIX[0].x, 0.0, INV_VIEW_MATRIX[0].z) + vec3(1e-5, 0.0, 0.0));
		offset = right * VERTEX.x * 0.2 * size + vec3(0.0, VERTEX.y * 0.2 * size, 0.0);
	}
	VERTEX = (inverse(MODEL_MATRIX) * vec4(base + offset, 1.0)).xyz;
}
void fragment() {
	float a;
	if (kind < 0.5) {
		float d = length(UV - 0.5) * 2.0;
		a = smoothstep(0.55, 0.8, d) * (1.0 - smoothstep(0.85, 1.0, d)) * 0.45;
	} else {
		// Three droplets thrown up and apart.
		a = 0.0;
		for (int k = -1; k <= 1; k++) {
			float side = float(k);
			vec2 drop = vec2(0.5 + side * 0.38 * age, 0.05 + (0.8 - 0.35 * abs(side)) * 4.0 * age * (1.0 - age));
			a += 1.0 - smoothstep(0.03, 0.1, length(UV - drop));
		}
		a = clamp(a, 0.0, 1.0) * 0.7;
	}
	ALBEDO = light.rgb;
	ALPHA = a * (1.0 - age);
}
""";
}
