using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// Ends the world where an area's distance fog has become solid, as the original's far plane does (it sits at the area's
/// fog clip distance, see docs/SHADERS.md), so a sky behind it shows. Without it everything further off is still drawn, all
/// in the fog's colour, and stacks up to a wall in front of the sky (which fog doesn't touch). Only world materials have
/// the cut (tiles, placeables, water, grass) and particles: the camera keeps its own far plane, which the sky, shadows and
/// module shaders depend on. The world is cut down to 17 degrees below eye level, as far as the sky's painted hills
/// reach; steeper than that the fog stays, so a camera looking down never shows the underside of the sky (how the
/// original looks there was not measured). Particles, which the fog does not hide,
/// go altogether, and so do creatures, doors and other things without the cut (<see cref="Hide"/>). With the enhanced
/// style the last few metres before the cut dissolves instead of ending in a hard edge. Off in areas without a sky, whose background is the fog's colour anyway.
/// </summary>
public static class FarCut
{
    /// <summary>x: distance from the camera where the world ends (0: nowhere; negative: it dissolves before it); y, z, w: the camera's position.</summary>
    const string Param = "fog_cut";
    static bool _on;
    static float _end;
    static Vector3 _eye;
    static ulong _checked;
    static readonly HashSet<Node3D> Ranged = new();

    /// <summary>For shaders: whether a fragment is past the cut: the world's (past_fog) or a particle's (past_fog_end). Passes from elsewhere (shadows, pictures of things) are
    /// left whole; a few metres of slack, as the camera may move after the area set this frame's position.</summary>
    public const string ShaderCode = """
global uniform vec4 fog_cut;

bool past_fog_end(vec3 view_vertex, vec3 camera_position) {
	return fog_cut.x != 0.0 && length(view_vertex) > abs(fog_cut.x) && distance(camera_position, fog_cut.yzw) < 5.0;
}

bool past_fog(vec3 view_vertex, mat4 inverse_view, vec3 camera_position) {
	if (fog_cut.x == 0.0 || distance(camera_position, fog_cut.yzw) >= 5.0) return false;
	float away = length(view_vertex);
	float end = abs(fog_cut.x);
	if (away < end * 0.96 || (mat3(inverse_view) * view_vertex).y <= -0.3 * away) return false;
	if (fog_cut.x > 0.0 || away > end) return away > end;
	// Dissolves: the same pattern for a place whatever the distance, so it doesn't crawl as the camera nears.
	vec3 fog_cell = floor((inverse_view * vec4(view_vertex, 1.0)).xyz * 12.0);
	float fog_grain = fract(sin(dot(fog_cell, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
	return (away / end - 0.96) / 0.04 > fog_grain;
}

""";

    /// <summary>
    /// Puts an end to how far off creatures, doors and other objects are drawn, where the world ends. Now and then is
    /// enough, so call it every frame.
    /// </summary>
    public static void Hide(IEnumerable<Node3D> views)
    {
        ulong now = Time.GetTicksMsec();
        if (now - _checked < 300) return;
        _checked = now;
        Ranged.RemoveWhere(v => !GodotObject.IsInstanceValid(v));
        foreach (var view in views)
        {
            if (_end <= 0f ? !Ranged.Contains(view) : view.GlobalPosition.DistanceTo(_eye) < _end - 10f && !Ranged.Contains(view)) continue;
            if (_end > 0f) Ranged.Add(view); else Ranged.Remove(view);
            foreach (var mesh in view.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                if (!CutsItself(mesh) && !Mathf.IsEqualApprox(mesh.VisibilityRangeEnd, _end)) mesh.VisibilityRangeEnd = _end;
        }
    }

    static bool CutsItself(MeshInstance3D mesh)
    {
        if (mesh.Mesh == null) return true;
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            if (mesh.GetActiveMaterial(i) is ShaderMaterial m && m.HasMeta("keyhole_material")) return true;
        return false;
    }

    /// <param name="dissolve">Whether the world dissolves before it ends (the enhanced style).</param>
    public static void Set(Camera3D? camera, float distance, bool dissolve = false)
    {
        if (camera == null || distance <= 0f)
        {
            if (_on) RenderingServer.GlobalShaderParameterSet(Param, Vector4.Zero);
            _on = false;
            _end = 0f;
            return;
        }
        _on = true;
        var eye = _eye = camera.GlobalPosition;
        _end = distance;
        RenderingServer.GlobalShaderParameterSet(Param, new Vector4(dissolve ? -distance : distance, eye.X, eye.Y, eye.Z));
    }
}
