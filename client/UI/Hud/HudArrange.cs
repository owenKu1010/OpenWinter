using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI.HudParts;

/// <summary>
/// The arrange mode: every movable HUD piece is outlined and named, and dragged by its outline with snapping.
/// While it is up nothing reaches the game. Esc or 完成 leaves it.
/// </summary>
public partial class HudArrange : Control
{
    UiLayout.Piece? _held;
    Vector2 _grab, _startMoved;
    Rect2 _startBounds;
    float? _guideX, _guideY;
    HBoxContainer _bar = null!;

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.HudTheme;
        Visible = false;
        _bar = Ui.HBox(12);
        var panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f, GrowHorizontal = GrowDirection.Both, GrowVertical = GrowDirection.Both };
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 0.96f }, Palette.Radius, Palette.Accent, 1, 16, 10));
        panel.AddChild(_bar);
        AddChild(panel);
        _bar.AddChild(Ui.Text("Drag a box to move it · it snaps to edges and other boxes · hold Shift to skip snapping", Ui.TextStyle.Small, Palette.Text));
        _bar.AddChild(Ui.Button("Reset all", () => { UiLayout.ResetAll(); QueueRedraw(); }, "GhostButton"));
        _bar.AddChild(Ui.Button("Done", Leave, "PrimaryButton"));
    }

    public void Open()
    {
        if (Visible) return;
        Visible = true;
        PlayerInput.Blocked = true;
        MoveToFront();
        QueueRedraw();
    }

    void Leave()
    {
        _held = null;
        Visible = false;
        PlayerInput.Blocked = false;
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey key) return;
        if (key is { Pressed: true, Echo: false, Keycode: Key.Escape }) Leave();
        GetViewport().SetInputAsHandled();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                // The last registered is drawn on top.
                _held = UiLayout.Pieces.LastOrDefault(p => p.Node.IsVisibleInTree() && p.Bounds().HasPoint(mb.GlobalPosition));
                if (_held != null) (_grab, _startMoved, _startBounds) = (mb.GlobalPosition, _held.Moved, _held.Bounds());
            }
            else if (_held != null)
            {
                UiLayout.Set("hud:" + _held.Key, _held.Moved);
                _held = null;
                _guideX = _guideY = null;
                QueueRedraw();
            }
            AcceptEvent();
        }
        else if (e is InputEventMouseMotion mm && _held != null)
        {
            var others = UiLayout.Pieces.Where(p => p != _held && p.Node.IsVisibleInTree()).Select(p => p.Bounds());
            var to = UiLayout.Snap(_startBounds, _startBounds.Position + (mm.GlobalPosition - _grab), others, GetViewportRect().Size);
            _held.Place(_startMoved + (new Vector2(to.X, to.Y) - _startBounds.Position));
            (_guideX, _guideY) = (to.GuideX, to.GuideY);
            QueueRedraw();
            AcceptEvent();
        }
    }

    // The pieces lay themselves out a frame after they are moved.
    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.25f));
        foreach (var p in UiLayout.Pieces)
        {
            if (!p.Node.IsVisibleInTree()) continue;
            var r = p.Bounds();
            DrawRect(r, (p == _held ? Palette.AccentBright : Palette.Accent) with { A = 0.18f });
            DrawRect(r, p == _held ? Palette.AccentBright : Palette.Accent, filled: false, width: p == _held ? 2 : 1);
            DrawString(Fonts.UiBold, r.Position + new Vector2(6, 16), UiLanguage.T(p.Title), HorizontalAlignment.Left, -1, 13, Colors.White);
        }
        if (_guideX is { } x) DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), Palette.AccentBright, 1);
        if (_guideY is { } y) DrawLine(new Vector2(0, y), new Vector2(Size.X, y), Palette.AccentBright, 1);
    }
}
