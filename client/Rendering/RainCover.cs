using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// What keeps the rain off the ground (the enhanced style's wet ground, <see cref="Keyhole.SetWet"/>): the area's tiles
/// seen once from straight above, as the height of the highest surface over each spot. The wet-ground shading stays dry
/// wherever something stands well above the surface it shades: under eaves, porches, bridges and arches, and trees.
/// Only the tiles count (not creatures, grass, water or effects). Drawn the first time the ground gets wet in an area,
/// again when a tile changes; nothing is drawn while it stays dry.
/// </summary>
public sealed partial class RainCover : Node
{
    /// <summary>The render layer of the tiles' meshes that the overhead camera sees (the main camera sees all layers).</summary>
    public const uint Layer = 1u << 15;
    const uint QuadLayer = 1u << 14;
    /// <summary>Heights are stored this far above the lowest point, so that nothing (an empty spot) reads below 0.</summary>
    const float Below = 10f;

    readonly Node3D _tiles;
    SubViewport? _view;
    Camera3D? _camera;
    bool _dirty = true;

    public RainCover(Node3D tiles)
    {
        _tiles = tiles;
        Name = "RainCover";
    }

    /// <summary>Puts a tile's meshes where the overhead camera sees them.</summary>
    public static void Mark(Node3D tile)
    {
        foreach (var child in tile.GetChildren())
            if (child is MeshInstance3D mi) mi.Layers |= Layer;
    }

    /// <summary>A tile changed: draw again (when the ground is wet).</summary>
    public void Dirty() => _dirty = true;

    public override void _Process(double delta)
    {
        if (!_dirty || Keyhole.Wetness <= 0f) return;
        _dirty = false;
        Draw();
    }

    public override void _ExitTree()
    {
        RenderingServer.GlobalShaderParameterSet("rain_cover_box", Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet("rain_cover", new Variant());
    }

    void Draw()
    {
        var box = new Aabb();
        bool any = false;
        foreach (var tile in _tiles.GetChildren())
            if (tile is Node3D t)
                foreach (var child in t.GetChildren())
                    if (child is MeshInstance3D { Mesh: not null } mi)
                    {
                        var b = mi.GlobalTransform * mi.GetAabb();
                        box = any ? box.Merge(b) : b;
                        any = true;
                    }
        if (!any) return;
        float size = Math.Max(box.Size.X, box.Size.Z) + 2f;
        int pixels = Math.Clamp((int)MathF.Ceiling(size / 0.2f), 256, 2048);
        var centre = box.GetCenter();
        float low = box.Position.Y - Below, top = box.End.Y + 20f;
        if (_view == null)
        {
            _view = new SubViewport
            {
                Name = "View", UseHdr2D = true, Msaa3D = Viewport.Msaa.Disabled, PositionalShadowAtlasSize = 0,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, TransparentBg = true,
            };
            // Straight down: the picture's right is +x, its downward direction +z.
            _camera = new Camera3D
            {
                Projection = Camera3D.ProjectionType.Orthogonal, CullMask = Layer | QuadLayer, Current = true,
                RotationDegrees = new Vector3(-90, 0, 0), Near = 0.05f,
                Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, TonemapMode = Godot.Environment.ToneMapper.Linear },
            };
            _camera.AddChild(new MeshInstance3D
            {
                Name = "Heights", Mesh = new QuadMesh { Size = new Vector2(2, 2) }, Layers = QuadLayer, ExtraCullMargin = 16384,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = HeightCode } },
            });
            _view.AddChild(_camera);
            AddChild(_view);
        }
        _view.Size = new Vector2I(pixels, pixels);
        _camera!.Size = size;
        _camera.Far = top - low + 1f;
        _camera.GlobalPosition = new Vector3(centre.X, top, centre.Z);
        ((ShaderMaterial)_camera.GetNode<MeshInstance3D>("Heights").MaterialOverride).SetShaderParameter("low", low);
        _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        RenderingServer.GlobalShaderParameterSet("rain_cover", _view.GetTexture());
        RenderingServer.GlobalShaderParameterSet("rain_cover_box", new Vector4(centre.X - size / 2f, centre.Z - size / 2f, 1f / size, low));
    }

    /// <summary>
    /// Over the whole overhead picture, the height (above <c>low</c>) of what the camera saw there; 0 where it saw
    /// nothing. Any other camera that meets this quad (none should) doesn't draw it.
    /// </summary>
    const string HeightCode = """
shader_type spatial;
render_mode unshaded, depth_draw_never, depth_test_disabled, cull_disabled, fog_disabled, shadows_disabled;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform float low;

void vertex() {
	bool overhead = PROJECTION_MATRIX[3][3] == 1.0 && INV_VIEW_MATRIX[2].y > 0.999;
	POSITION = overhead ? vec4(VERTEX.xy, 1.0, 1.0) : vec4(2.0, 2.0, 2.0, 1.0);
}

void fragment() {
	float depth = texture(depth_texture, SCREEN_UV).x;
	vec4 at = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	at.xyz /= at.w;
	float height = (INV_VIEW_MATRIX * vec4(at.xyz, 1.0)).y - low;
	ALBEDO = vec3(depth <= 0.0 ? 0.0 : max(height, 0.0));
}
""";
}
