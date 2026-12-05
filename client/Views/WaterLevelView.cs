using System.Text.Json;
using Godot;

namespace OpenWinter.Client.Views;

/// <summary>
/// Control Water and the like (request 421, OpenWinter.WaterLevel): the server has already made the deep water and the
/// dry ground swimmable or walkable over some circles and rectangles; this draws the water that much higher or lower there.
/// Raised water is a still, half-clear sheet at the ground's level plus the rise; lowered water is the wet bed it leaves,
/// a dark sheet of mud just over the ground.
///
/// The data comes in the area notify <c>water-level</c> {patches: [{id, round, x0, y0, x1, y1, feet}], depth}: a round
/// patch's x0, y0 are its centre and x1 its radius, a rectangle's the two corners (metres); feet positive is higher water.
/// Each notify carries every patch the area has, so it replaces what was drawn. Area space (Z up), a child of the area.
/// </summary>
public partial class WaterLevelView : Node3D
{
    public readonly record struct Patch(int Id, bool Round, float X0, float Y0, float X1, float Y1, float Feet);

    readonly IReadOnlyList<Vector3> _walk;
    Patch[] _patches = [];
    public IReadOnlyList<Patch> Patches => _patches;

    const float FootMetres = 0.3048f;
    static readonly Color Raised = new(0.16f, 0.3f, 0.36f, 0.62f), Drained = new(0.16f, 0.12f, 0.08f, 0.9f);

    public WaterLevelView(IReadOnlyList<Vector3> walk)
    {
        _walk = walk;
        Name = "WaterLevel";
    }

    public void Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var d = doc.RootElement;
        static float F(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetSingle(out float f) ? f : 0;
        var list = new List<Patch>();
        if (d.TryGetProperty("patches", out var ps) && ps.ValueKind == JsonValueKind.Array)
            foreach (var p in ps.EnumerateArray())
                list.Add(new Patch(p.TryGetProperty("id", out var id) && id.TryGetInt32(out int i) ? i : 0,
                    p.TryGetProperty("round", out var r) && r.ValueKind == JsonValueKind.True,
                    F(p, "x0"), F(p, "y0"), F(p, "x1"), F(p, "y1"), F(p, "feet")));
        _patches = list.ToArray();
        Rebuild();
    }

    bool Inside(Patch p, Vector2 at) => p.Round
        ? at.DistanceTo(new Vector2(p.X0, p.Y0)) <= p.X1
        : at.X >= Math.Min(p.X0, p.X1) && at.X <= Math.Max(p.X0, p.X1) && at.Y >= Math.Min(p.Y0, p.Y1) && at.Y <= Math.Max(p.Y0, p.Y1);

    /// <summary>The ground under a patch: the middle height of the walkmesh corners inside it (0 when none is).</summary>
    float Ground(Patch p)
    {
        var zs = _walk.Where(v => Inside(p, new Vector2(v.X, v.Y))).Select(v => v.Z).OrderBy(z => z).ToList();
        if (zs.Count == 0)
        {
            var centre = p.Round ? new Vector2(p.X0, p.Y0) : new Vector2((p.X0 + p.X1) / 2, (p.Y0 + p.Y1) / 2);
            zs = _walk.OrderBy(v => new Vector2(v.X, v.Y).DistanceSquaredTo(centre)).Take(6).Select(v => v.Z).OrderBy(z => z).ToList();
        }
        return zs.Count == 0 ? 0 : zs[zs.Count / 2];
    }

    void Rebuild()
    {
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
        foreach (var p in _patches)
        {
            if (p.Feet == 0) continue;
            float z = Ground(p) + (p.Feet > 0 ? p.Feet * FootMetres : 0.04f);
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            st.SetNormal(Vector3.Back);   // area space: +Z is up
            if (p.Round)
            {
                const int n = 40;
                var c = new Vector3(p.X0, p.Y0, z);
                for (int k = 0; k < n; k++)
                {
                    float a0 = k * MathF.Tau / n, a1 = (k + 1) * MathF.Tau / n;
                    st.AddVertex(c);
                    st.AddVertex(c + new Vector3(MathF.Cos(a0), MathF.Sin(a0), 0) * p.X1);
                    st.AddVertex(c + new Vector3(MathF.Cos(a1), MathF.Sin(a1), 0) * p.X1);
                }
            }
            else
            {
                float x0 = Math.Min(p.X0, p.X1), x1 = Math.Max(p.X0, p.X1), y0 = Math.Min(p.Y0, p.Y1), y1 = Math.Max(p.Y0, p.Y1);
                Vector3 a = new(x0, y0, z), b = new(x1, y0, z), c = new(x1, y1, z), dd = new(x0, y1, z);
                foreach (var v in new[] { a, b, c, a, c, dd }) st.AddVertex(v);
            }
            var color = p.Feet > 0 ? Raised : Drained;
            AddChild(new MeshInstance3D
            {
                Name = $"Water{p.Id}",
                Mesh = st.Commit(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = color,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    Roughness = p.Feet > 0 ? 0.08f : 0.85f,
                    Metallic = p.Feet > 0 ? 0.25f : 0f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            });
        }
    }
}
