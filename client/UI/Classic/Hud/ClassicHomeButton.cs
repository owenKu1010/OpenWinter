using Godot;

namespace OpenWinter.Client.UI.Classic;

/// <summary>
/// The home door beside the party bar's buttons (the user, 12-04: with the inventory and the rest): a small dark plate
/// with a bronze edge and a house drawn in the bar's tan, brightening on hover. Claims a home, goes home or leaves it
/// by the server's last home-state (HomeStatus); the tooltip says which.
/// </summary>
public partial class ClassicHomeButton : BaseButton
{
    public ClassicAssets Assets = null!;

    public ClassicHomeButton()
    {
        FocusMode = FocusModeEnum.None;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        ButtonDown += QueueRedraw;
        ButtonUp += QueueRedraw;
        Pressed += () => ClassicSounds.Play(Assets, ClassicSounds.Button);
    }

    public override void _Draw()
    {
        bool hover = IsHovered(), down = IsPressed();
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, down ? new Color(0.16f, 0.12f, 0.06f, 0.95f) : new Color(0.05f, 0.04f, 0.03f, 0.92f));
        DrawRect(r.Grow(-0.5f), hover ? new Color("d8b46a") : new Color("7a6236"), false, 1);
        DrawRect(r.Grow(-2.5f), new Color("3a2e1a"), false, 1);
        // A house: roof, walls, a door.
        var ink = hover ? new Color("f2dfae") : new Color("c9b285");
        float w = Size.X, h = Size.Y;
        var c = new Vector2(w / 2, h / 2 + (down ? 1 : 0));
        float s = Math.Min(w, h) * 0.32f;
        DrawPolyline([c + new Vector2(-s * 1.15f, -s * 0.05f), c + new Vector2(0, -s * 1.05f), c + new Vector2(s * 1.15f, -s * 0.05f)], ink, 2, true);
        DrawPolyline([c + new Vector2(-s * 0.8f, -s * 0.25f), c + new Vector2(-s * 0.8f, s * 0.9f), c + new Vector2(s * 0.8f, s * 0.9f), c + new Vector2(s * 0.8f, -s * 0.25f)], ink, 1.6f, true);
        DrawRect(new Rect2(c + new Vector2(-s * 0.25f, s * 0.25f), new Vector2(s * 0.5f, s * 0.65f)), ink);
    }
}
