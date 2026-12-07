using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI.HudParts;

/// <summary>
/// What a far eye sees (request 417 item 12: Prying Eyes, a familiar's eyes): a small window on the right of the screen with
/// a second camera at the eye, looking where it faces, over the same world. From the notify <c>viewpoint</c> {eye, x, y, z,
/// facing} (area metres, facing in degrees, 0 east, counter-clockwise), sent to the player while their OW_SEES_WITH points at
/// a creature; {eye: 0} closes it. On entering an area the client asks <c>viewpoint</c> for how things stand.
/// </summary>
public partial class SecondSight : PanelContainer
{
    public required ClientSession Session;

    SubViewport _view = null!;
    Camera3D _camera = null!;
    Vector3 _at, _wantAt;
    float _facing, _wantFacing;
    bool _placed;
    public uint Eye { get; private set; }

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = AnchorRight = 1;
        AnchorTop = AnchorBottom = 0;
        OffsetLeft = -360; OffsetRight = -24; OffsetTop = 300; OffsetBottom = 300 + 230;
        AddThemeStyleboxOverride("panel", Styles.Box(new Color(0.05f, 0.04f, 0.06f, 0.92f), 10, Palette.Accent with { A = 0.8f }, 2, 6, 6, shadow: 14));
        var col = Ui.VBox(4);
        col.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(col);
        var head = Ui.HBox(6);
        if (Icons.Get("eye", 32) is { } eye)
            head.AddChild(new TextureRect { Texture = eye, CustomMinimumSize = new Vector2(16, 16), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = Palette.AccentBright, MouseFilter = MouseFilterEnum.Ignore });
        head.AddChild(Ui.Text(UiLanguage.T("What the far eye sees"), Ui.TextStyle.Caption, Palette.AccentBright));
        col.AddChild(head);
        var frame = new SubViewportContainer { Stretch = true, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        col.AddChild(frame);
        _view = new SubViewport { RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible, Msaa3D = Viewport.Msaa.Msaa2X };
        frame.AddChild(_view);
        _camera = new Camera3D { Fov = 70, Near = 0.05f, Current = true };
        _view.AddChild(_camera);
        Session.NotifyReceived += OnNotify;
        Session.AreaLoaded += () => { Shut(); Session.Request("viewpoint"); };
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void Shut() { Eye = 0; Visible = false; _placed = false; }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "viewpoint" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        uint eye = d.TryGetProperty("eye", out var e) && e.TryGetUInt32(out uint id) ? id : 0;
        if (eye == 0) { Shut(); return; }
        static float F(JsonElement x, string n) => x.TryGetProperty(n, out var v) && v.TryGetSingle(out float f) ? f : 0;
        _wantAt = new Vector3(F(d, "x"), F(d, "y"), F(d, "z"));
        _wantFacing = F(d, "facing");
        if (!_placed || eye != Eye) { _at = _wantAt; _facing = _wantFacing; _placed = true; }
        Eye = eye;
        // The same world as the main view: the eye looks into it, it doesn't copy it.
        _view.World3D = GetViewport().World3D;
        Visible = true;
        Aim();
        GD.Print($"[viewpoint] eye {eye} at {_wantAt} facing {_wantFacing}");
    }

    public override void _Process(double delta)
    {
        if (!Visible || !_placed) return;
        // The notify comes every half second at most: glide between them.
        float k = 1 - MathF.Exp(-(float)delta * 6);
        _at = _at.Lerp(_wantAt, k);
        _facing += Mathf.Wrap(_wantFacing - _facing, -180, 180) * k;
        Aim();
    }

    void Aim()
    {
        // Eye height over its spot (a floating eye or a familiar's head), looking a little down.
        float rad = Mathf.DegToRad(_facing);
        // Just in front of the creature's face, so its own head doesn't fill the picture.
        var eyeAt = _at + new Vector3(MathF.Cos(rad) * 0.6f, MathF.Sin(rad) * 0.6f, 1.5f);
        var ahead = eyeAt + new Vector3(MathF.Cos(rad), MathF.Sin(rad), -0.25f) * 4;
        var from = Session.Space.ToGlobal(eyeAt);
        var to = Session.Space.ToGlobal(ahead);
        if (from.IsEqualApprox(to)) return;
        _camera.LookAtFromPosition(from, to, Vector3.Up);
    }
}
