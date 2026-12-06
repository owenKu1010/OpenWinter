using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.HudParts;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 随从（CCOH 原生化第三批补，接口需求 459，J3，ApiLevel 84）：左边列出玩家自己的随从（HUD 的队伍里 associate≠0 的），
/// 右边是选中那个的行为开关——远程攻击、重试开锁、拆陷阱、搜索、潜行（hench-state {target, flag, on}，flag 是原版 NW_ASC_*），
/// 跟随距离 2／4／6 米、治疗时机 75／50／25%（两组各自互斥），「忙碌」只能清除；开窗与选人时问 hench-states {target}，
/// 回通知 hench-states {target, flags{ranged,retryLocks,disarmTraps,search,stealth,busy}, distance, healAt}。
/// 下面是对当前选中目标的命令 hench-do {target, action: attack|openlock|disarm|heal, object}（回通知 hench-do，1 已下令、0 拒绝、
/// −1 还没做），和看背包（associate-command ASSOCIATE_COMMAND_INVENTORY）。随从自己的专长（hench-feat）与战斗模式（hench-mode）
/// 已有轮盘的「特殊能力」环，这里不重复。服务端接口进这条线之前不从 HUD 开（工作流 §21），只由 --verify-hench 打开。
/// </summary>
public partial class HenchWindow : Control
{
    public required ClientSession Session;
    public required HudState State;

    PanelContainer _panel = null!;
    VBoxContainer _list = null!, _detail = null!;
    Label _status = null!;
    uint _pick;
    JsonDocument? _states;

    // NW_ASC_* (nw_i0_generic): the switches, the follow distances and the heal thresholds.
    public const int Ranged = 0x8000, RetryLocks = 0x200, DisarmTraps = 0x4000, Search = 0x80, Stealth = 0x100, Busy = 0x40000000;
    static readonly (int Flag, string Key, string Text, string Tip)[] Switches =
    [
        (Ranged, "ranged", "Prefer ranged attacks", "Fights with a bow or a thrown weapon when it can."),
        (RetryLocks, "retryLocks", "Keep trying locks", "Tries a lock again when the first attempt fails."),
        (DisarmTraps, "disarmTraps", "Disarm traps it finds", "Goes to work on the traps it spots."),
        (Search, "search", "Search as it goes", "Walks in search mode: slower, but finds traps and hidden doors."),
        (Stealth, "stealth", "Move stealthily", "Walks hidden and silent when it can."),
    ];
    static readonly (int Flag, int Metres)[] Distances = [(1, 2), (2, 4), (4, 6)];
    static readonly (int Flag, int Percent)[] Heals = [(8, 75), (0x10, 50), (0x20, 25)];

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -390, OffsetRight = 390, OffsetTop = -330, OffsetBottom = 330,
        };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        var root = Ui.VBox(10);
        _panel.AddChild(Ui.Pad(root, 18, 14, 18, 14));
        var head = Ui.HBox(12);
        root.AddChild(head);
        head.AddChild(Ui.Text("Companions", Ui.TextStyle.Title));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Button("Close", () => Visible = false));

        var body = Ui.HBox(16);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);
        var leftScroll = new ScrollContainer { CustomMinimumSize = new Vector2(210, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(leftScroll);
        _list = Ui.VBox(4);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        leftScroll.AddChild(_list);
        var rightScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(rightScroll);
        _detail = Ui.VBox(8);
        _detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var pad = Ui.Pad(_detail, 0, 0, 14, 0);
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightScroll.AddChild(pad);   // room for the scroll bar

        _status = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(300, 0);
        root.AddChild(_status);
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>The player's own associates in the party (henchmen, companions, familiars, summons, dominated).</summary>
    List<Vitals> Mine() => State.Party.Where(p => !p.Pc && p.Associate != 0 && !p.Dead).ToList();

    /// <summary>Opens on one associate (0: the first).</summary>
    public void Open(uint who = 0)
    {
        var mine = Mine();
        _pick = who != 0 && mine.Any(p => p.Id == who) ? who : mine.FirstOrDefault()?.Id ?? 0;
        _status.Text = "";
        Fill();
        Visible = true;
        Ui.AnimateIn(_panel);
    }

    static string TypeName(int type) => UiLanguage.T(type switch
    {
        1 => "Henchman", 2 => "Animal companion", 3 => "Familiar", 4 => "Summoned", 5 => "Dominated", _ => "Companion",
    });

    void Fill()
    {
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        var mine = Mine();
        if (mine.Count == 0) _list.AddChild(Ui.Text("You have no companions with you.", Ui.TextStyle.Caption, Palette.TextSecondary));
        foreach (var p in mine)
        {
            var b = Ui.Button($"{p.Name}\n{TypeName(p.Associate)}", () => Pick(p.Id));
            b.Name = $"Hench{p.Id}";
            b.Alignment = HorizontalAlignment.Left;
            b.ToggleMode = true;
            b.SetPressedNoSignal(p.Id == _pick);
            b.CustomMinimumSize = new Vector2(0, 48);
            _list.AddChild(b);
        }
        if (_pick != 0) Pick(_pick);
        else Detail();
    }

    void Pick(uint id)
    {
        _pick = id;
        foreach (var b in _list.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Name.ToString() == $"Hench{id}");
        _states?.Dispose();
        _states = null;
        Detail();
        Session.Request("hench-states", new { target = id });
    }

    bool Flag(string key) => _states?.RootElement.TryGetProperty("flags", out var f) == true && f.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
    int Number(string key) => _states?.RootElement.TryGetProperty(key, out var v) == true && v.TryGetInt32(out var n) ? n : 0;

    void Set(int flag, bool on)
    {
        if (_pick == 0) return;
        Session.Request("hench-state", new { target = _pick, flag, on });
    }

    void Detail()
    {
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }
        if (_pick == 0) return;
        if (_states == null)
        {
            _detail.AddChild(Ui.Text("Asking how it behaves… (this needs a newer server)", Ui.TextStyle.Caption, Palette.TextSecondary));
        }
        else
        {
            _detail.AddChild(Ui.Section("Behaviour"));
            foreach (var (flag, key, text, tip) in Switches)
            {
                var box = new CheckBox { Name = $"HenchFlag_{key}", Text = UiLanguage.T(text), TooltipText = UiLanguage.T(tip), FocusMode = FocusModeEnum.None };
                box.SetPressedNoSignal(Flag(key));
                int f = flag;
                box.Toggled += on => Set(f, on);
                _detail.AddChild(box);
            }
            if (Flag("busy"))
            {
                var row = Ui.HBox(8);
                var l = Ui.Text("It is busy with something of its own and will not take orders.", Ui.TextStyle.Caption, Palette.Warning);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(l);
                var clear = Ui.Button("Stop that", () => Set(Busy, false));
                clear.Name = "HenchBusy";
                row.AddChild(clear);
                _detail.AddChild(row);
            }
            _detail.AddChild(Choice("Follow distance", "HenchDistance", Number("distance"), Distances.Select(d => (d.Flag, d.Metres, UiLanguage.F("{0} m", d.Metres))).ToArray()));
            _detail.AddChild(Choice("Heal when hurt below", "HenchHeal", Number("healAt"), Heals.Select(h => (h.Flag, h.Percent, $"{h.Percent}%")).ToArray()));
        }

        _detail.AddChild(Ui.Section("Orders"));
        var target = State.Selected != 0 && State.Selected != _pick && Session.Objects.TryGetValue(State.Selected, out var t) ? t : null;
        var on = Ui.Text(target != null ? UiLanguage.F("On your selected target: {0}", target.DisplayName.Length > 0 ? target.DisplayName : UiLanguage.T("something")) : UiLanguage.T("Select a target in the world first (a door, a chest, a trap, a creature)."),
            Ui.TextStyle.Caption, Palette.TextSecondary);
        on.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        on.CustomMinimumSize = new Vector2(280, 0);
        _detail.AddChild(on);
        var orders = new HFlowContainer();
        orders.AddThemeConstantOverride("h_separation", 6);
        orders.AddThemeConstantOverride("v_separation", 6);
        _detail.AddChild(orders);
        foreach (var (action, text) in new[] { ("attack", "Attack it"), ("openlock", "Open the lock"), ("disarm", "Disarm the trap"), ("heal", "Heal it") })
        {
            string a = action;
            uint obj = target?.ObjectId ?? 0;
            var b = Ui.Button(text, () => Session.Request("hench-do", new { target = _pick, action = a, @object = obj }));
            b.Name = $"HenchDo_{action}";
            b.Disabled = target == null;
            orders.AddChild(b);
        }
        var bag = Ui.Button("Inventory", () => Session.Request("associate-command", new { target = _pick, command = -19 }));
        bag.Name = "HenchInventory";
        orders.AddChild(bag);
    }

    /// <summary>A row of exclusive buttons (follow distance, heal threshold); the one set is pressed, pressing it again clears it.</summary>
    Control Choice(string label, string name, int current, (int Flag, int Value, string Text)[] options)
    {
        var row = Ui.HBox(8);
        var l = Ui.Text(label, Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        foreach (var (flag, value, text) in options)
        {
            int f = flag;
            bool set = value == current;
            var b = Ui.Button(text, () => Set(f, !set));
            b.Name = $"{name}{value}";
            b.ToggleMode = true;
            b.SetPressedNoSignal(set);
            b.CustomMinimumSize = new Vector2(64, 0);
            row.AddChild(b);
        }
        if (current == 0) row.AddChild(Ui.Text("(as it likes)", Ui.TextStyle.Caption, Palette.TextMuted));
        return row;
    }

    /// <summary>The server's answers (public so development runs can hand it one).</summary>
    public void OnNotify(NotifyMessage m)
    {
        if (m.Kind is not ("hench-states" or "hench-do")) return;
        var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        if (!r.TryGetProperty("target", out var t) || t.GetUInt32() != _pick) { d.Dispose(); return; }
        if (m.Kind == "hench-states")
        {
            _states?.Dispose();
            _states = d;
            if (Visible) Detail();
            return;
        }
        int result = r.TryGetProperty("result", out var rv) ? rv.GetInt32() : 0;
        string action = r.TryGetProperty("action", out var av) ? av.GetString() ?? "" : "";
        d.Dispose();
        _status.Text = result switch
        {
            1 => UiLanguage.T(action switch
            {
                "attack" => "It moves to attack.", "openlock" => "It goes to work on the lock.", "disarm" => "It goes to disarm the trap.",
                "heal" => "It goes to heal them.", _ => "It does as you ask.",
            }),
            -1 => UiLanguage.T("It cannot do that yet."),
            _ => UiLanguage.T("It will not or cannot do that now."),
        };
        _status.Modulate = result == 1 ? Colors.White : Palette.Hostile;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
