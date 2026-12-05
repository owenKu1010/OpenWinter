using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 坐骑（CCOH 原生化第三批，接口需求 459 第三批，J3）：列出身边的生物，选一只看 3D 预览，按「上马」骑上去（服务端判断体型、
/// 距离、区域），「下马」下来。服务端回 mount 通知，结果码照 docs/FORK_API.md：1 上了、2 下来了、0 经典规则（原版马匹菜单管）、
/// −1 不行、−2 不够大、−3 不在身边、−4 这里不许骑、−5 被拒、10 不是你的、11 没这只坐骑。只在桌面规则下有用。
/// 服务端接口还没进这条线之前不从 HUD 开（工作流 §21），只由 --verify-mount 打开。
/// </summary>
public partial class MountWindow : Control
{
    public required ClientSession Session;

    PanelContainer _panel = null!;
    VBoxContainer _list = null!;
    PreviewStage _stage = null!;
    Label _status = null!, _picked = null!;
    Button _mount = null!, _dismount = null!;
    uint _choice, _riding;
    bool _asked, _infoAsked;
    const float Near = 10;   // metres: what the list shows (the server decides what "next to" is)

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -400, OffsetRight = 400, OffsetTop = -260, OffsetBottom = 260,
        };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        var root = Ui.VBox(10);
        _panel.AddChild(Ui.Pad(root, 18, 14, 18, 14));
        var head = Ui.HBox(12);
        root.AddChild(head);
        head.AddChild(Ui.Text("Mounts", Ui.TextStyle.Title));
        head.AddChild(Ui.Spacer());
        var refresh = Ui.Ghost("Look around", Fill);
        refresh.TooltipText = "List the creatures near you again";
        head.AddChild(refresh);

        var body = Ui.HBox(14);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);
        var left = Ui.VBox(6);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(left);
        var note = Ui.Text("Creatures near you. A mount has to be at least one size larger than its rider.", Ui.TextStyle.Caption, Palette.TextSecondary);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        left.AddChild(note);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        left.AddChild(scroll);
        _list = Ui.VBox(4);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);

        var right = Ui.VBox(8);
        right.CustomMinimumSize = new Vector2(320, 0);
        body.AddChild(right);
        _stage = PreviewStage.Create(Session.Content);
        _stage.SizeFlagsVertical = SizeFlags.ExpandFill;
        _stage.CustomMinimumSize = new Vector2(320, 0);
        right.AddChild(_stage);
        _picked = Ui.Text("", Ui.TextStyle.Body);
        right.AddChild(_picked);

        var foot = Ui.HBox(10);
        root.AddChild(foot);
        _status = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status.CustomMinimumSize = new Vector2(260, 0);   // a wrapping label with no width grows one letter per line
        foot.AddChild(_status);
        _dismount = Ui.Button("Dismount", () => { _asked = true; Session.Request("dismount", new { target = Session.ControlledId }); });
        _dismount.Name = "MountOff";
        foot.AddChild(_dismount);
        _mount = Ui.Primary("Mount", () => { if (_choice != 0) { _asked = true; Session.Request("mount", new { target = Session.ControlledId, mount = _choice }); } });
        _mount.Name = "MountOn";
        foot.AddChild(_mount);
        var close = Ui.Button("Close", () => Visible = false);
        foot.AddChild(close);
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    public void Open()
    {
        _riding = 0;
        _status.Text = UiLanguage.T("The server has not answered: riding needs a newer server.");
        Fill();
        _infoAsked = true;
        Session.Request("mount-info", new { target = Session.ControlledId });
        Visible = true;
        Ui.AnimateIn(_panel);
    }

    int SizeOf(CreatureView c) => c.CurrentAppearance is { } a ? Session.Content?.Resources.TwoDA("appearance").GetInt(a.Type, "SIZECATEGORY", 3) ?? 3 : 3;

    static string SizeName(int size) => UiLanguage.T(size switch { 1 => "Tiny", 2 => "Small", 3 => "Medium", 4 => "Large", 5 => "Huge", _ => "Medium" });

    /// <summary>The creatures near the controlled one, nearest first; too small ones are shown but greyed.</summary>
    void Fill()
    {
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        if (Session.Controlled is not CreatureView me) return;
        int mine = SizeOf(me);
        var near = Session.Objects.Values.OfType<CreatureView>()
            .Where(c => c != me && c.CurrentAppearance != null && c.GlobalPosition.DistanceTo(me.GlobalPosition) <= Near)
            .OrderBy(c => c.GlobalPosition.DistanceTo(me.GlobalPosition)).ToList();
        if (near.Count == 0) _list.AddChild(Ui.Text("Nothing near you.", Ui.TextStyle.Caption, Palette.TextSecondary));
        foreach (var c in near)
        {
            int size = SizeOf(c);
            float metres = c.GlobalPosition.DistanceTo(me.GlobalPosition);
            string name = c.DisplayName.Length > 0 ? c.DisplayName : UiLanguage.T("Creature");
            var b = Ui.Button($"{name}   {SizeName(size)} · {metres:0.0} m" + (c.ObjectId == _riding ? "   " + UiLanguage.T("(riding)") : ""), () => Pick(c));
            b.Name = $"Mount{c.ObjectId}";
            b.Alignment = HorizontalAlignment.Left;
            b.ToggleMode = true;
            b.SetPressedNoSignal(c.ObjectId == _choice);
            if (size <= mine)
            {
                b.Modulate = new Color(1, 1, 1, 0.5f);
                b.TooltipText = UiLanguage.F("Not large enough: a {0} rider needs a larger mount.", SizeName(mine));
            }
            _list.AddChild(b);
        }
        if (_choice != 0 && !near.Any(c => c.ObjectId == _choice)) _choice = 0;
        if (_choice == 0 && near.FirstOrDefault(c => SizeOf(c) > mine) is { } first) Pick(first);
        Sync();
    }

    void Pick(CreatureView c)
    {
        _choice = c.ObjectId;
        foreach (var b in _list.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Name.ToString() == $"Mount{c.ObjectId}");
        _stage.Preview.Content ??= Session.Content;
        if (c.CurrentAppearance is { } a) _stage.Preview.Show(a);
        _picked.Text = c.DisplayName;
        Sync();
    }

    void Sync()
    {
        _mount.Disabled = _choice == 0 || _riding != 0;
        _dismount.Disabled = _riding == 0;
    }

    string NameOf(uint id) => Session.Objects.TryGetValue(id, out var o) && o.DisplayName.Length > 0 ? o.DisplayName : UiLanguage.T("a creature");

    /// <summary>The server's answer (public so development runs can hand it one).</summary>
    public void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "mount") return;
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        if (r.TryGetProperty("target", out var t) && t.GetUInt32() != Session.ControlledId) return;
        int result = r.GetProperty("result").GetInt32();
        uint mount = r.TryGetProperty("mount", out var mv) ? mv.GetUInt32() : 0;
        if (mount == 0x7F000000) mount = 0;
        bool info = _infoAsked && !_asked;
        _infoAsked = false;
        if (info)
        {
            // mount-info: what the target rides now (result 0 here only means "asked").
            _riding = result == 10 ? 0 : mount;
            _status.Text = _riding != 0 ? UiLanguage.F("You are riding {0}.", NameOf(_riding)) : UiLanguage.T("You are on foot.");
            Fill();
            return;
        }
        _asked = false;
        if (result == 1) _riding = mount;
        if (result == 2) _riding = 0;
        _status.Text = result switch
        {
            1 => UiLanguage.F("You are riding {0}.", NameOf(mount)),
            2 => UiLanguage.T("You got down."),
            0 => UiLanguage.T("Under the classic rules riding goes through the horse menu, as in the original game."),
            -2 => UiLanguage.T("That creature is not large enough to carry you."),
            -3 => UiLanguage.T("Go closer to it first."),
            -4 => UiLanguage.T("You cannot ride here."),
            -5 => UiLanguage.T("It will not let you ride it."),
            10 => UiLanguage.T("You can only do this for yourself and your own companions."),
            11 => UiLanguage.T("That creature is no longer here."),
            _ => UiLanguage.T("You cannot ride that."),
        };
        Fill();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
