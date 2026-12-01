using OpenWinter.Client.Gameplay;
using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// The enhanced style's slight darkening towards the corners of the view (Options, "Colour grade"), over the 3D view and
/// under the interface. The grade's colours themselves are part of the display curve (GraphicsApply).
/// </summary>
public partial class Vignette : CanvasLayer
{
    public required ClientSession Session;

    ColorRect _rect = null!;

    public override void _Ready()
    {
        // With the module's post-process pass: above the 3D view, below the interface (layer 0 and up).
        Layer = -1;
        Name = "Vignette";
        SetMeta(Shaders.PostProcess.SceneLayerMeta, true);
        _rect = new ColorRect
        {
            Name = "Pass", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            Material = new ShaderMaterial { Shader = new Shader { Code = Code } },
        };
        _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_rect);
    }

    public override void _Process(double delta) =>
        _rect.Visible = Preferences.GraphicsApply.Current.Graded && Session.Area != null && IsInstanceValid(Session.Area);

    const string Code = """
shader_type canvas_item;
void fragment() {
	vec2 at = (UV - 0.5) * vec2(1.0, 0.85);
	COLOR = vec4(0.0, 0.0, 0.0, smoothstep(0.32, 0.72, length(at)) * 0.28);
}
""";
}
