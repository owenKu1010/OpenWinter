using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The line at the top of the screen while the rays of a ray spell are handed out (request 129): the spell, how many rays
/// are left to aim, and that a right click sends the rest at the first target.
/// </summary>
public sealed partial class RayHint : CanvasLayer
{
    Label _text = null!;
    string _spell = "";

    public static RayHint Show(Interaction over, string spell, int left)
    {
        over.GetTree().Root.GetNodeOrNull("RayHint")?.Free();
        var hint = new RayHint { Name = "RayHint", Layer = 40, _spell = spell };
        over.GetTree().Root.AddChild(hint);
        hint.Set(left);
        return hint;
    }

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var box = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, OffsetTop = 96, GrowHorizontal = Control.GrowDirection.Both, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0.06f, 0.05f, 0.09f, 0.88f), 6, new Color(1f, 0.55f, 0.2f, 0.8f), 1, 16, 8));
        _text = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _text.AddThemeFontSizeOverride("font_size", 16);
        _text.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.6f));
        box.AddChild(_text);
        AddChild(box);
    }

    /// <summary>Shows how many rays are left to aim.</summary>
    public void Set(int left)
    {
        if (_text == null) { CallDeferred(nameof(Set), left); return; }
        _text.Text = UiLanguage.F("{0}: pick a target for each of {1} more rays (right click: the rest at the first)", UiLanguage.T(_spell), left);
    }

    public void Close() => QueueFree();
}
