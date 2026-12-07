using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.UI.Nui.Model;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The soulmeld window of the engine's incarnum (OpenWinter.Game.Players.ForkIncarnumPanel; the protocol is
/// 專案資料/暫存/A12-魂能窗協定.md). The server's "incarnum-state" says what the player's classes allow, what is shaped and what
/// could be; the window edits a draft of it and sends "incarnum-shape" (after rest) or "incarnum-invest" (a swift action),
/// uses a soulmeld's acts ("incarnum-act") and the class abilities, and shows the server's answer. It decides nothing: the
/// rules are the server's. It takes over everything PRC8's incarnum page did (shape, bind to chakras, invest, the acts).
/// 计划（設計指南 §2）：
/// 用途＝每天休息后塑灵魂融合、放到脉轮并链接，随时重分配魂能点，使用融合的主动能力；
/// 意象＝冥想者的脉轮图：魂能是身上一盏盏蓝色魂焰，链接的脉轮套金环；
/// 招牌＝中间的脉轮人像，点脉轮就筛出能放那里的融合，选中的融合在身上发亮；
/// 颜色＝魂能蓝 #4f9fe0 为主、深夜蓝底为辅、链接金为强调；字＝游戏现有 Ui 字级，标题用 Display；
/// 版面＝左已塑卡片、中脉轮人像、右可塑名册，上方职业与魂能池，下方主动能力与两个确定键；
/// 预设长相对照＝不用两栏纯列表，灰掉的融合都说原因，魂能点画成魂焰珠而不是数字。
/// </summary>
public partial class IncarnumWindow : Control
{
    public required ClientSession Session;
    /// <summary>The world's click handling, for the acts that need a target (a ray, a touch, a gaze); null in tests.</summary>
    public Interaction? Interaction;

    internal static readonly Color Soul = new("4f9fe0"), SoulBright = new("bfe6ff"), Night = new("0b1622"), Gold = new("e8c46a");

    sealed class Draft
    {
        public int Meld, Cls, Essentia, Capacity, Dc;
        public string Name = "", Chakra = "";
        public HashSet<string> Links = new(StringComparer.OrdinalIgnoreCase);
        public bool Save, Totem, Expanded;
        public string[] Chakras = [];
    }

    PanelContainer _panel = null!;
    VBoxContainer _left = null!, _right = null!;
    HBoxContainer _classes = null!, _abilities = null!, _acts = null!;
    Label _poolText = null!, _message = null!, _rightHead = null!;
    EssentiaBar _bar = null!;
    ChakraBody _body = null!;
    Button _shape = null!, _invest = null!;
    IncarnumState _state = IncarnumState.Off;
    readonly List<Draft> _draft = new();
    readonly List<IncarnumState.Receptacle> _others = new();
    int _rapidIndex = -1, _selected = -1;
    string _filter = "";
    bool _share;

    static readonly string[] ShapeText =
    [
        "", "The engine's incarnum is off.", "You have shaped today: rest first.", "No such soulmeld.", "Its class cannot shape that soulmeld.",
        "Your alignment does not suit that soulmeld.", "A soulmeld can be shaped once.", "More soulmelds than you can shape.",
        "That soulmeld can't be on that chakra.", "That chakra already holds a soulmeld.", "You can't link that chakra yet.",
        "More links than you have.", "That chakra is already linked.", "A soulmeld you keep can't be changed until you rest.",
        "Only a totemist may link a soulmeld twice.", "No room for more soulmelds.",
        "Expanded Soulmeld Capacity is on more soulmelds than you have the feat.",
    ];
    static readonly string[] AbilityText =
    [
        "", "The engine's incarnum is off.", "No uses of that ability left today.", "No such soulmeld.", "Its class cannot shape that soulmeld.",
        "Your alignment does not suit that soulmeld.", "A soulmeld can be shaped once.", "That soulmeld can't be on that chakra.",
        "That chakra already holds a soulmeld.", "More links than you have.", "No full-round action left.", "No soulmeld works in a dead magic zone.",
    ];
    static readonly string[] ActivateText =
    [
        "", "The engine's incarnum is off.", "No uses of that ability left today.", "No ally within reach.", "Refused.",
        "Your alignment does not allow it.", "", "", "", "", "No action left.", "No soulmeld works in a dead magic zone.",
    ];
    static readonly string[] InvestText =
    [
        "", "The engine's incarnum is off.", "No essentia moves in a dead magic zone.", "No swift action left.", "More soulmelds than are shaped.",
        "More essentia than a soulmeld holds.", "More essentia than your pool.", "That container has no name.", "That incarnum feat already took its essentia today.",
    ];
    // ForkIncarnum.ActError: None Off NoSuchAct NotShaped NoEssentia DeadMagic Cooling NoAction NoTarget TooFar Missed WrongTarget.
    static readonly string[] ActText =
    [
        "", "The engine's incarnum is off.", "No such soulmeld ability.", "That soulmeld is not shaped or not linked.", "It needs essentia invested.",
        "No soulmeld works in a dead magic zone.", "Still recharging.", "No action left.", "Choose a creature.", "Too far away.", "Missed.",
        "That ability does not work on this creature.",
    ];

    /// <summary>A chakra's name for the player (the translations are keyed by the upper-case flag name).</summary>
    internal static string ChakraName(string c) => UiLanguage.T(c.ToUpperInvariant());

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.Theme;
        Visible = false;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        _panel = new PanelContainer
        {
            Name = "IncarnumPanel",
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -520, OffsetRight = 520, OffsetTop = -320, OffsetBottom = 320,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Box(Night with { A = 0.97f }, 10, Soul with { A = 0.55f }, 1, 20, 16, shadow: 18));
        AddChild(_panel);
        var col = Ui.VBox(Palette.Space2);
        _panel.AddChild(col);

        // Title, the classes, close.
        var top = Ui.HBox(Palette.Space2);
        top.AddChild(new SoulFlame { CustomMinimumSize = new Vector2(30, 34), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var title = Ui.Text(UiLanguage.T("Soulmelds"), Ui.TextStyle.Title, SoulBright, 24);
        title.AddThemeFontOverride("font", Fonts.Display);
        top.AddChild(title);
        _classes = Ui.HBox(Palette.Space2);
        _classes.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _classes.Alignment = BoxContainer.AlignmentMode.Center;
        top.AddChild(_classes);
        top.AddChild(Ui.Button(UiLanguage.T("Close (Esc)"), () => Visible = false, "GhostButton"));
        col.AddChild(top);

        // The essentia pool as flames.
        var pool = Ui.HBox(Palette.Space3);
        _bar = new EssentiaBar { CustomMinimumSize = new Vector2(0, 26), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _poolText = Ui.Text("", Ui.TextStyle.Body, SoulBright, 14);
        _poolText.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        pool.AddChild(_poolText);
        pool.AddChild(_bar);
        col.AddChild(pool);
        col.AddChild(new Divider { Color = Soul with { A = 0.45f }, Fade = Divider.FadeMode.Both, CustomMinimumSize = new Vector2(0, 1) });

        // Shaped | the body | can be shaped.
        var cols = Ui.HBox(Palette.Space3);
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        _left = Column(cols, UiLanguage.T("Shaped"), out _, 330);
        var mid = Ui.VBox(Palette.Space1);
        mid.CustomMinimumSize = new Vector2(250, 0);
        mid.AddChild(Ui.Text(UiLanguage.T("Chakras"), Ui.TextStyle.Caption, Soul));
        _body = new ChakraBody { Window = this, Name = "ChakraBody", CustomMinimumSize = new Vector2(250, 330), SizeFlagsVertical = SizeFlags.ExpandFill };
        mid.AddChild(_body);
        var legend = Ui.Text(UiLanguage.T("Flame: a soulmeld (brighter with more essentia). Gold ring: linked. Click a chakra to list what fits it."), Ui.TextStyle.Caption, Palette.TextMuted, 12);
        legend.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        legend.CustomMinimumSize = new Vector2(250, 0);
        mid.AddChild(legend);
        cols.AddChild(mid);
        _right = Column(cols, UiLanguage.T("Can be shaped"), out _rightHead, 0);
        col.AddChild(cols);

        // Class abilities and the soulmelds' acts.
        _abilities = Ui.HBox(Palette.Space2);
        col.AddChild(_abilities);
        _acts = Ui.HBox(Palette.Space2);
        _acts.Name = "Acts";
        col.AddChild(_acts);

        var bottom = Ui.HBox(Palette.Space2);
        _message = Ui.Text("", Ui.TextStyle.Caption, Palette.Warning);
        _message.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _message.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bottom.AddChild(_message);
        _invest = Ui.Button(UiLanguage.T("Move essentia"), SendInvest);
        _invest.Name = "Invest";
        _invest.TooltipText = UiLanguage.T("Sends the essentia as set above. A swift action.");
        _shape = Ui.Primary(UiLanguage.T("Shape soulmelds"), SendShape);
        _shape.Name = "Shape";
        bottom.AddChild(_invest);
        bottom.AddChild(_shape);
        col.AddChild(bottom);

        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    static VBoxContainer Column(Control into, string heading, out Label head, int width)
    {
        var box = Ui.VBox(Palette.Space1);
        if (width > 0) box.CustomMinimumSize = new Vector2(width, 0);
        else box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head = Ui.Text(heading, Ui.TextStyle.Caption, Soul);
        box.AddChild(head);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(Palette.Space2);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        box.AddChild(scroll);
        into.AddChild(box);
        return list;
    }

    /// <summary>Opens the panel (the cheat console's system windows page); the state it asks for fills it.</summary>
    public void Open() { Visible = true; Session.Request("incarnum-state"); }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Visible && e.IsActionPressed("ui_cancel")) { Visible = false; GetViewport().SetInputAsHandled(); }
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Subject != Session.ControlledId) return;
        if (m.Kind == "incarnum-panel") { Visible = true; MoveToFront(); Session.Request("incarnum-state"); }
        else if (m.Kind == "incarnum-state") Load(IncarnumState.Parse(m.Json));
        else if (m.Kind == "incarnum-result")
        {
            using var doc = JsonDocument.Parse(m.Json);
            int code = doc.RootElement.TryGetProperty("code", out var c) ? c.GetInt32() : 0;
            string op = doc.RootElement.TryGetProperty("op", out var o) ? o.GetString() ?? "" : "";
            var text = op switch { "shape" => ShapeText, "activate" => ActivateText, "rapid" or "rebind" => AbilityText, "act" => ActText, _ => InvestText };
            _rapidIndex = -1;
            if (op == "choose") { _message.Text = code == 0 ? "" : UiLanguage.T("That soulmeld can't be chosen."); return; }
            if (op == "detect")
            {
                // Detect Opposition answers with how many it found (index).
                int found = doc.RootElement.TryGetProperty("index", out var ix) ? ix.GetInt32() : 0;
                _message.Text = code != 0 ? UiLanguage.T("Refused.") : found > 0 ? UiLanguage.F("You sense {0} creatures of an opposed alignment.", found) : UiLanguage.T("You sense no opposed alignment nearby.");
                return;
            }
            _message.Text = code == 0 ? "" :UiLanguage.T(code < text.Length && text[code].Length > 0 ? text[code] : "Refused.");
        }
    }

    /// <summary>Shows a state as if the server had sent it (the verify run's sample; the window opens).</summary>
    public void ShowSample(string json) { Visible = true; MoveToFront(); _message.Text = ""; _filter = ""; _selected = -1; _rapidIndex = -1; Load(IncarnumState.Parse(json)); }

    /// <summary>Selects the n-th shaped soulmeld, as a click on its card would (the verify run).</summary>
    public void Select(int index) { _selected = index; Redraw(); }

    /// <summary>Filters the list to what fits a chakra, as a click on the body would (the verify run).</summary>
    public void FilterTo(string chakra) => PickChakra(chakra);

    void Load(IncarnumState s)
    {
        _state = s;
        _draft.Clear();
        _others.Clear();
        _others.AddRange(s.Others);
        foreach (var m in s.Melds)
        {
            var d = new Draft
            {
                Meld = m.Meld, Cls = m.Cls, Essentia = m.Essentia, Capacity = m.Capacity, Dc = m.Dc, Save = m.Save, Expanded = m.Expanded,
                Name = Label(m.Name, m.Label), Chakra = m.Chakra.FirstOrDefault() ?? "", Links = new(m.Links, StringComparer.OrdinalIgnoreCase),
            };
            if (s.Choices.FirstOrDefault(a => a.Meld == m.Meld && a.Cls == m.Cls) is { } a) { d.Chakras = a.Chakras; d.Totem = a.Totem; }
            if (d.Chakras.Length == 0) d.Chakras = m.Chakra;
            _draft.Add(d);
        }
        if (_selected >= _draft.Count) _selected = -1;
        Redraw();
    }

    static string Label(string name, string label) => name.Length > 0 ? UiLanguage.T(name) : label;

    string ClassName(int cls)
    {
        // Shape Soulmeld's soulmeld counts as a class of its own (1000000 + the feat).
        if (cls >= IncarnumState.FeatClassBase) return UiLanguage.T("Shape Soulmeld");
        var res = Session.Content?.Resources;
        return res != null && uint.TryParse(res.TwoDA("classes").Get(cls, "Name"), out var strref) && res.Talk?.Get(strref) is { Length: > 0 } s
            ? NwnText.Strip(s) : UiLanguage.F("Class {0}", cls);
    }

    int Used => _draft.Sum(d => d.Essentia) + _others.Sum(o => o.Essentia);

    /// <summary>The links the draft has left: the classes' links less those given out (the totem's link is the totemist's own).</summary>
    int LinksLeft => _state.Classes.Sum(c => c.Links) - _draft.Sum(d => d.Links.Count(l => !l.Equals("Totem", StringComparison.OrdinalIgnoreCase)));

    HashSet<string> Linkable => _state.Classes.SelectMany(c => c.Chakras).ToHashSet(StringComparer.OrdinalIgnoreCase);

    static void Clear(Node n) { foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); } }

    void Redraw()
    {
        Clear(_left); Clear(_right); Clear(_classes); Clear(_abilities); Clear(_acts);
        _body.QueueRedraw();
        if (!_state.Enabled)
        {
            _poolText.Text = UiLanguage.T("The engine's incarnum is not in use in this game.");
            _bar.Set(0, 0, 0);
            _shape.Disabled = _invest.Disabled = true;
            return;
        }

        foreach (var c in _state.Classes)
        {
            var chip = Chip(UiLanguage.F("{0} {1}", ClassName(c.Cls), c.Level), Soul);
            chip.TooltipText = UiLanguage.F("Meldshaper level {0}. Soulmelds {1}. Chakra binds {2}. Essentia capacity {3} (totem {4}).",
                c.Meldshaper, c.MaxMelds, c.Links, c.Capacity, c.TotemCapacity)
                + (c.Chakras.Length > 0 ? "\n" + UiLanguage.F("Chakras it can bind: {0}", string.Join("、", c.Chakras.Select(ChakraName))) : "");
            _classes.AddChild(chip);
        }

        int used = Used, free = _state.Pool - used;
        _bar.Set(_state.Pool, used, _state.Damage);
        _bar.TooltipText = UiLanguage.F("Essentia pool {0}: {1} invested, {2} free.", _state.Pool, used, free)
            + (_state.Damage > 0 ? "\n" + UiLanguage.F("Essentia burned by incarnum damage: {0}.", _state.Damage) : "");
        _poolText.Text = UiLanguage.F("Essentia {0} / {1}", free, _state.Pool) + "   " + UiLanguage.F("Soulmelds {0} / {1}", _draft.Count, _state.TotalMelds)
            + (_state.Classes.Sum(c => c.Links) > 0 ? "   " + UiLanguage.F("Binds left {0}", Math.Max(0, LinksLeft)) : "");
        if (_state.DeadMagic) _message.Text = UiLanguage.T("Dead magic: nothing works.");

        _shape.Disabled = !_state.CanShape || _state.DeadMagic;
        _shape.TooltipText = _state.CanShape ? UiLanguage.T("Shapes the soulmelds as set. Once a day, after rest.") : UiLanguage.T("You have shaped today: rest first.");
        _invest.Disabled = (_draft.Count == 0 && _others.Count == 0) || _state.DeadMagic;

        // Shape Soulmeld feats still to choose their soulmeld (once, for good).
        foreach (var p in _state.Choose) _left.AddChild(ChooseRow(p));

        // Shaped.
        if (_draft.Count == 0)
        {
            var none = Ui.Text(UiLanguage.T(_state.CanShape ? "Nothing shaped. Pick a soulmeld on the right." : "Nothing shaped. Rest to shape soulmelds."), Ui.TextStyle.Caption, Palette.TextMuted);
            none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _left.AddChild(none);
        }
        for (int i = 0; i < _draft.Count; i++) _left.AddChild(Card(i));
        for (int i = 0; i < _others.Count; i++) _left.AddChild(OtherRow(i));

        // Can be shaped.
        _rightHead.Text = _rapidIndex >= 0 ? UiLanguage.F("Swap {0} for", _draft[_rapidIndex].Name)
            : _filter.Length > 0 ? UiLanguage.F("Can be shaped on the {0}", ChakraName(_filter)) : UiLanguage.T("Can be shaped");
        if (_filter.Length > 0)
        {
            var all = Ui.Ghost(UiLanguage.T("Show all"), () => { _filter = ""; Redraw(); });
            all.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            _right.AddChild(all);
        }
        var taken = _draft.Select(d => d.Chakra).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var a in _state.Choices.OrderByDescending(a => a.Fits).ThenBy(a => Label(a.Name, a.Label)))
        {
            if (_draft.Any(d => d.Meld == a.Meld)) continue;
            if (_filter.Length > 0 && !a.Chakras.Contains(_filter, StringComparer.OrdinalIgnoreCase)) continue;
            _right.AddChild(ChoiceRow(a, taken));
        }

        // Class abilities (radiance, perfect meldshaper, totem embodiment, share defense).
        foreach (var x in _state.Activated)
        {
            string name = UiLanguage.T(x.Kind switch
            {
                "Radiance" => "Incarnum radiance", "Perfect" => "Perfect meldshaper", "Embodiment" => "Totem embodiment", "Smite" => "Smite opposition",
                _ => "Share incarnum defense",
            });
            var b = Ui.Ghost(x.Active ? UiLanguage.F("{0} (active)", name) : UiLanguage.F("{0} ({1} left)", name, x.Left),
                () => { _message.Text = ""; Session.Request("incarnum-activate", new { kind = x.Kind, share = _share }); });
            b.Disabled = x.Active || x.Left <= 0;
            b.TooltipText = x.Active ? UiLanguage.T("Already active.") : x.Left <= 0 ? UiLanguage.T("No uses of that ability left today.") : UiLanguage.F("{0} of {1} uses left today.", x.Left, x.Uses);
            // Smite Opposition strikes the creature being fought (the server's default when no target is sent).
            if (x.Kind == "Smite") b.TooltipText = UiLanguage.T("Smites the creature you are fighting.") + "\n" + b.TooltipText;
            _abilities.AddChild(b);
            if (x.Kind == "Radiance")
            {
                var box = new CheckBox { Text = UiLanguage.T("Share with allies"), ButtonPressed = _share };
                box.Toggled += on => _share = on;
                _abilities.AddChild(box);
            }
        }
        if (_state.Share is bool sharing)
        {
            var box = new CheckBox { Text = UiLanguage.T("Share soulmelds with companion"), ButtonPressed = sharing, Name = "ShareMelds" };
            box.Toggled += on => Session.Request("incarnum-share", new { on });
            _abilities.AddChild(box);
        }
        if (_state.Detect)
        {
            var detect = Ui.Ghost(UiLanguage.T("Detect opposition"), () => { _message.Text = ""; Session.Request("incarnum-detect", new { }); });
            detect.Name = "Detect";
            _abilities.AddChild(detect);
        }
        if (_state.RapidLeft > 0 || _state.RebindLeft > 0)
        {
            _abilities.AddChild(Ui.Spacer());
            if (_state.RapidLeft > 0) _abilities.AddChild(Chip(UiLanguage.F("Rapid meldshaping ×{0}", _state.RapidLeft), Soul));
            if (_state.RebindLeft > 0) _abilities.AddChild(Chip(UiLanguage.F("Rebind totem ×{0}", _state.RebindLeft), Gold));
        }
        _abilities.Visible = _abilities.GetChildCount() > 0;

        // The soulmelds' acts.
        if (_state.Acts.Count > 0)
        {
            _acts.AddChild(Ui.Text(UiLanguage.T("Soulmeld abilities"), Ui.TextStyle.Caption, Soul));
            foreach (var a in _state.Acts)
            {
                string meld = _state.Melds.FirstOrDefault(m => m.Meld == a.Meld) is { } sm ? Label(sm.Name, sm.Label) : "";
                var b = Ui.Button(Label(a.Name, a.Label), () => UseAct(a));
                b.Disabled = a.Cooling || _state.DeadMagic;
                b.TooltipText = (meld.Length > 0 ? meld + "\n" : "") + (a.Shape.Length > 0 ? UiLanguage.T(a.Shape) + "  " : "")
                    + (a.Aimed ? UiLanguage.T("Click a target after pressing.") : "") + (a.Cooling ? "\n" + UiLanguage.T("Not ready again yet.") : "");
                _acts.AddChild(b);
            }
        }
        _acts.Visible = _acts.GetChildCount() > 0;
    }

    static Button Chip(string text, Color tint)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Pass };
        var box = Styles.Box(tint with { A = 0.14f }, 10, tint with { A = 0.55f }, 1, 10, 3);
        foreach (var st in new[] { "normal", "hover", "pressed", "disabled" }) b.AddThemeStyleboxOverride(st, box);
        b.AddThemeColorOverride("font_color", tint.Lightened(0.35f));
        b.AddThemeColorOverride("font_hover_color", tint.Lightened(0.5f));
        b.AddThemeFontSizeOverride("font_size", 13);
        return b;
    }

    void UseAct(IncarnumState.Act a)
    {
        _message.Text = "";
        if (!a.Aimed || Interaction == null) { Session.Request("incarnum-act", new { label = a.Label, target = Session.ControlledId }); return; }
        // A ray, a touch or a gaze: the window steps aside for one click in the world (right-click cancels with nothing).
        Visible = false;
        Interaction.Targeting = (target, _) =>
        {
            Interaction.Targeting = null;
            if (target is Views.CreatureView) Session.Request("incarnum-act", new { label = a.Label, target = target.ObjectId });
            Visible = true;
        };
    }

    // ── shaped ──────────────────────────────────────────────────────────────────────────────────────────────────

    Control Card(int at)
    {
        var d = _draft[at];
        bool picked = at == _selected, swapping = at == _rapidIndex;
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, Name = "Meld" + at, MouseDefaultCursorShape = CursorShape.PointingHand };
        card.AddThemeStyleboxOverride("panel", Styles.Box(picked ? Soul with { A = 0.18f } : new Color(0, 0, 0, 0.35f), Palette.RadiusSmall,
            picked || swapping ? (swapping ? Gold : Soul) : Soul with { A = 0.22f }, picked ? 2 : 1, 10, 6));
        card.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { _selected = _selected == at ? -1 : at; Redraw(); }
        };
        var v = Ui.VBox(Palette.Space1);
        v.MouseFilter = MouseFilterEnum.Pass;
        card.AddChild(v);

        var h = Ui.HBox(Palette.Space2);
        var name = Ui.Text(d.Name, Ui.TextStyle.Strong, picked ? SoulBright : Palette.Text, 15);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.ClipText = true;
        h.AddChild(name);
        if (d.Save) h.AddChild(Ui.Text(UiLanguage.F("DC {0}", d.Dc), Ui.TextStyle.Caption, Palette.TextSecondary));
        v.AddChild(h);

        // Where it sits and what it binds.
        var where = new HFlowContainer();
        where.AddThemeConstantOverride("h_separation", 4);
        where.AddThemeConstantOverride("v_separation", 4);
        if (_state.CanShape && d.Chakras.Length > 1)
        {
            var pick = new OptionButton { Name = "Chakra", TooltipText = UiLanguage.T("The chakra it is shaped on.") };
            foreach (var c in d.Chakras) pick.AddItem(ChakraName(c));
            pick.Selected = Math.Max(0, Array.FindIndex(d.Chakras, c => c.Equals(d.Chakra, StringComparison.OrdinalIgnoreCase)));
            pick.ItemSelected += i => { Move(d, d.Chakras[(int)i]); Redraw(); };
            where.AddChild(pick);
        }
        else if (d.Chakra.Length > 0) where.AddChild(Chip(ChakraName(d.Chakra), Soul));
        var linkable = Linkable;
        foreach (var k in new[] { d.Chakra, "Totem" }.Where(k => k.Length > 0 && (k != "Totem" || d.Totem) && linkable.Contains(k)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool on = d.Links.Contains(k);
            if (_state.CanShape)
            {
                var box = new CheckBox { Text = UiLanguage.F("Bind {0}", ChakraName(k)), ButtonPressed = on, Name = "Bind" + k };
                box.Disabled = !on && LinksLeft <= 0 && k != "Totem";
                box.TooltipText = box.Disabled ? UiLanguage.T("More links than you have.") : UiLanguage.T("A bound soulmeld gains its chakra bind power.");
                box.AddThemeColorOverride("font_color", on ? Gold : Palette.TextSecondary);
                box.Toggled += t => { if (t) d.Links.Add(k); else d.Links.Remove(k); Redraw(); };
                where.AddChild(box);
            }
            else if (on) where.AddChild(Chip(UiLanguage.F("Bound: {0}", ChakraName(k)), Gold));
        }
        // Expanded Soulmeld Capacity: on as many soulmelds as the feat allows.
        if (_state.ExpandedCount > 0)
        {
            if (_state.CanShape)
            {
                var x = new CheckBox { Text = UiLanguage.T("Expanded capacity"), ButtonPressed = d.Expanded, Name = "Expanded" };
                x.Disabled = !d.Expanded && _draft.Count(o => o.Expanded) >= _state.ExpandedCount;
                if (x.Disabled) x.TooltipText = UiLanguage.T("Expanded Soulmeld Capacity is on more soulmelds than you have the feat.");
                x.Toggled += on => { d.Expanded = on; Redraw(); };
                where.AddChild(x);
            }
            else if (d.Expanded) where.AddChild(Chip(UiLanguage.T("Expanded capacity"), SoulBright));
        }
        v.AddChild(where);

        // Essentia as flames, with − and +.
        var e = Ui.HBox(Palette.Space1);
        var flames = new EssentiaBar { CustomMinimumSize = new Vector2(Math.Max(1, d.Capacity) * 18 + 4, 20), Small = true };
        flames.Set(d.Capacity, d.Essentia, 0);
        flames.TooltipText = UiLanguage.F("Essentia {0} of {1}", d.Essentia, d.Capacity);
        e.AddChild(flames);
        e.AddChild(Ui.Text(UiLanguage.F("{0}/{1}", d.Essentia, d.Capacity), Ui.TextStyle.Caption, SoulBright));
        e.AddChild(Ui.Spacer());
        var less = Ui.Ghost("−", () => { if (d.Essentia > 0) { d.Essentia--; Redraw(); } });
        less.Disabled = d.Essentia <= 0;
        var more = Ui.Ghost("+", () => { if (d.Essentia < d.Capacity && Used < _state.Pool) { d.Essentia++; Redraw(); } });
        more.Disabled = d.Essentia >= d.Capacity || Used >= _state.Pool;
        more.TooltipText = d.Essentia >= d.Capacity ? UiLanguage.T("More essentia than a soulmeld holds.") : Used >= _state.Pool ? UiLanguage.T("More essentia than your pool.") : "";
        e.AddChild(less);
        e.AddChild(more);
        v.AddChild(e);

        // Remove (while shaping), or the day's abilities on a kept soulmeld.
        var tools = Ui.HBox(Palette.Space1);
        if (_state.CanShape) tools.AddChild(Ui.Ghost(UiLanguage.T("Remove"), () => { _draft.RemoveAt(at); _selected = -1; Redraw(); }));
        else
        {
            if (_state.RapidLeft > 0)
                tools.AddChild(Ui.Ghost(UiLanguage.T(swapping ? "Cancel swap" : "Rapid meldshaping"), () => { _rapidIndex = swapping ? -1 : at; _filter = ""; Redraw(); }));
            int from = _draft.FindIndex(x => x.Links.Contains("Totem"));
            if (_state.RebindLeft > 0 && from >= 0 && from != at && d.Totem)
                tools.AddChild(Ui.Ghost(UiLanguage.T("Rebind totem"), () => Session.Request("incarnum-rebind", new { from, to = at })));
        }
        if (tools.GetChildCount() > 0) v.AddChild(tools);
        return card;
    }

    /// <summary>A Shape Soulmeld feat that has not chosen its soulmeld: the list it may take and Choose (for good).</summary>
    Control ChooseRow(IncarnumState.Pending p)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Choose" + p.Feat };
        row.AddThemeStyleboxOverride("panel", Styles.Box(Gold with { A = 0.08f }, Palette.RadiusSmall, Gold with { A = 0.55f }, 1, 10, 6));
        var v = Ui.VBox(Palette.Space1);
        row.AddChild(v);
        var label = Ui.Text(UiLanguage.F("{0}: choose its soulmeld (for good)", UiLanguage.T(p.Name.Length > 0 ? p.Name : "Shape Soulmeld")), Ui.TextStyle.Body, Gold, 14);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(label);
        var melds = _state.AllMelds.FirstOrDefault(f => f.Feat == p.Feat)?.Melds ?? [];
        var h = Ui.HBox(Palette.Space1);
        var pick = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Pick" };
        foreach (var m in melds) pick.AddItem(Label(m.Name, m.Label));
        h.AddChild(pick);
        var go = Ui.Ghost(UiLanguage.T("Choose"), () =>
        {
            if (pick.Selected < 0 || pick.Selected >= melds.Count) return;
            _message.Text = "";
            Session.Request("incarnum-choose", new { feat = p.Feat, meld = melds[pick.Selected].Meld });
        });
        go.Disabled = melds.Count == 0;
        h.AddChild(go);
        v.AddChild(h);
        return row;
    }

    Control OtherRow(int i)
    {
        var o = _others[i];
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), Palette.RadiusSmall, Gold with { A = 0.25f }, 1, 10, 6));
        var h = Ui.HBox(Palette.Space1);
        row.AddChild(h);
        var name = Ui.Text(UiLanguage.T(o.Label), Ui.TextStyle.Strong, Palette.Text, 14);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.ClipText = true;
        name.TooltipText = UiLanguage.T("An incarnum feat holds essentia like a soulmeld. Once a day.");
        name.MouseFilter = MouseFilterEnum.Pass;
        h.AddChild(name);
        h.AddChild(Ui.Text(UiLanguage.F("{0}/{1}", o.Essentia, o.Capacity), Ui.TextStyle.Caption, SoulBright));
        var less = Ui.Ghost("−", () => { if (o.Essentia > 0) { _others[i] = o with { Essentia = o.Essentia - 1 }; Redraw(); } });
        less.Disabled = o.Essentia <= 0;
        var more = Ui.Ghost("+", () => { if (o.Essentia < o.Capacity && Used < _state.Pool) { _others[i] = o with { Essentia = o.Essentia + 1 }; Redraw(); } });
        more.Disabled = o.Essentia >= o.Capacity || Used >= _state.Pool;
        h.AddChild(less);
        h.AddChild(more);
        return row;
    }

    // ── can be shaped ───────────────────────────────────────────────────────────────────────────────────────────

    Control ChoiceRow(IncarnumState.Available a, HashSet<string> taken)
    {
        string why = _rapidIndex >= 0 ? (a.Fits ? "" : _state.WhyNot(a, taken, 0)) : _state.WhyNot(a, taken, _draft.Count);
        if (_rapidIndex >= 0 && why == "You have shaped today: rest first.") why = "";
        var row = Ui.HBox(Palette.Space2);
        var text = Ui.VBox(0);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.MouseFilter = MouseFilterEnum.Pass;
        var name = Ui.Text(Label(a.Name, a.Label), Ui.TextStyle.Body, why.Length == 0 ? Palette.Text : Palette.TextMuted, 14);
        name.ClipText = true;
        text.AddChild(name);
        var sub = Ui.Text(string.Join(" · ", a.Chakras.Select(ChakraName)) + (a.Totem ? "  ·  " + UiLanguage.T("Totem") : "") + (a.Align.Length > 0 ? "  ·  " + string.Join("/", a.Align.Select(x => UiLanguage.T(x))) : ""),
            Ui.TextStyle.Caption, why.Length == 0 ? Soul.Lightened(0.2f) : Palette.TextMuted, 12);
        sub.ClipText = true;
        text.AddChild(sub);
        row.AddChild(text);
        row.TooltipText = why.Length > 0 ? UiLanguage.T(why) : "";
        text.TooltipText = row.TooltipText;
        Button add;
        if (_rapidIndex >= 0)
        {
            // Rapid Meldshaping: this soulmeld replaces the picked one, on the first chakra it may take.
            var others = _draft.Where((x, k) => k != _rapidIndex).Select(x => x.Chakra).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int index = _rapidIndex;
            add = Ui.Ghost(UiLanguage.T("Swap in"), () => Session.Request("incarnum-rapid", new { index, meld = a.Meld, chakra = a.Chakras.FirstOrDefault(c => !others.Contains(c)) ?? "" }));
        }
        else add = Ui.Ghost(UiLanguage.T("Add"), () => Add(a));
        add.Disabled = why.Length > 0;
        add.TooltipText = row.TooltipText;
        row.AddChild(add);
        return row;
    }

    void Add(IncarnumState.Available a)
    {
        var taken = _draft.Select(x => x.Chakra).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string chakra = _filter.Length > 0 && a.Chakras.Contains(_filter, StringComparer.OrdinalIgnoreCase) && !taken.Contains(_filter)
            ? a.Chakras.First(c => c.Equals(_filter, StringComparison.OrdinalIgnoreCase))
            : a.Chakras.FirstOrDefault(c => !taken.Contains(c)) ?? "";
        _draft.Add(new Draft
        {
            Meld = a.Meld, Cls = a.Cls, Name = Label(a.Name, a.Label), Chakras = a.Chakras, Totem = a.Totem, Chakra = chakra,
            Capacity = _state.Classes.FirstOrDefault(c => c.Cls == a.Cls)?.Capacity ?? 0,
        });
        _selected = _draft.Count - 1;
        Redraw();
    }

    /// <summary>Puts a draft soulmeld on another chakra; a bind of the old chakra goes (the totem's stays).</summary>
    void Move(Draft d, string chakra)
    {
        d.Chakra = chakra;
        d.Links.RemoveWhere(l => !l.Equals("Totem", StringComparison.OrdinalIgnoreCase) && !l.Equals(chakra, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A click on the body: moves the selected soulmeld there while shaping, else lists what fits that chakra.</summary>
    void PickChakra(string chakra)
    {
        if (_state.CanShape && _selected >= 0 && _selected < _draft.Count)
        {
            var d = _draft[_selected];
            bool free = _draft.All(x => x == d || !x.Chakra.Equals(chakra, StringComparison.OrdinalIgnoreCase));
            if (d.Chakras.Contains(chakra, StringComparer.OrdinalIgnoreCase) && free && !d.Chakra.Equals(chakra, StringComparison.OrdinalIgnoreCase))
            {
                Move(d, d.Chakras.First(c => c.Equals(chakra, StringComparison.OrdinalIgnoreCase)));
                Redraw();
                return;
            }
        }
        int holder = _draft.FindIndex(x => x.Chakra.Equals(chakra, StringComparison.OrdinalIgnoreCase));
        if (holder >= 0 && holder != _selected) { _selected = holder; _filter = ""; Redraw(); return; }
        _filter = _filter.Equals(chakra, StringComparison.OrdinalIgnoreCase) ? "" : chakra;
        Redraw();
    }

    void SendShape()
    {
        _message.Text = "";
        Session.Request("incarnum-shape", new
        {
            melds = _draft.Select(d => new { meld = d.Meld, @class = d.Cls, chakra = d.Chakra, links = d.Links.ToArray(), expanded = d.Expanded }).ToArray(),
        });
    }

    void SendInvest()
    {
        _message.Text = "";
        Session.Request("incarnum-invest", new { essentia = _draft.Select(d => d.Essentia).ToArray(), others = _others.ToDictionary(o => o.Name, o => o.Essentia) });
    }

    // ── drawing ─────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A soul flame: the title's mark and, small, one essentia.</summary>
    sealed partial class SoulFlame : Control
    {
        public SoulFlame() => MouseFilter = MouseFilterEnum.Ignore;
        public override void _Draw() => Flame(this, new Rect2(Vector2.Zero, Size), 1f);
    }

    /// <summary>A flame drawn into a rect; <paramref name="lit"/> 0 is an empty socket, 1 a full flame.</summary>
    internal static void Flame(CanvasItem into, Rect2 r, float lit)
    {
        var c = r.GetCenter();
        float w = r.Size.X / 2, h = r.Size.Y / 2;
        Vector2[] Shape(float k) =>
        [
            c + new Vector2(0, -h) * k, c + new Vector2(w * 0.55f, -h * 0.2f) * k, c + new Vector2(w * 0.8f, h * 0.35f) * k,
            c + new Vector2(w * 0.45f, h * 0.9f) * k, c + new Vector2(0, h) * k, c + new Vector2(-w * 0.45f, h * 0.9f) * k,
            c + new Vector2(-w * 0.8f, h * 0.35f) * k, c + new Vector2(-w * 0.55f, -h * 0.2f) * k,
        ];
        if (lit <= 0)
        {
            var s = Shape(0.8f);
            into.DrawPolyline([.. s, s[0]], Soul with { A = 0.45f }, 1.2f, true);
            return;
        }
        into.DrawCircle(c + new Vector2(0, h * 0.25f), Math.Min(w, h) * 0.95f, Soul with { A = 0.18f * lit });
        into.DrawColoredPolygon(Shape(1f), Soul with { A = 0.85f });
        into.DrawColoredPolygon(Shape(0.55f).Select(p => p + new Vector2(0, h * 0.25f)).ToArray(), SoulBright);
    }

    /// <summary>A row of essentia flames: <c>used</c> lit, the rest empty sockets, <c>burned</c> struck through (incarnum damage).</summary>
    sealed partial class EssentiaBar : Control
    {
        int _total, _used, _burned;
        public bool Small;
        public EssentiaBar() => MouseFilter = MouseFilterEnum.Pass;
        public void Set(int total, int used, int burned) { _total = total; _used = used; _burned = burned; QueueRedraw(); }

        public override void _Draw()
        {
            int n = _total + _burned;
            if (n <= 0) return;
            float h = Size.Y, w = h * 0.72f, gap = Small ? 4 : 6;
            float step = Math.Min(w + gap, (Size.X - w) / Math.Max(1, n - 1));
            for (int i = 0; i < n; i++)
            {
                var r = new Rect2(i * step, 0, w, h);
                if (i >= _total) { Flame(this, r, 0); DrawLine(r.Position, r.End, Palette.Danger, 1.5f, true); }
                else Flame(this, r, i < _used ? 1 : 0);
            }
        }
    }

    /// <summary>
    /// The meditating figure with its chakras: a soulmeld on a chakra burns there as a flame (taller with its essentia), a
    /// bound chakra wears a gold ring, the selected soulmeld's chakra glows, and the chakras the list could fill are open
    /// sockets. The soul and totem chakras sit beside the figure. A click picks the chakra (IncarnumWindow.PickChakra).
    /// </summary>
    sealed partial class ChakraBody : Control
    {
        public IncarnumWindow Window = null!;

        public ChakraBody() { MouseFilter = MouseFilterEnum.Stop; MouseDefaultCursorShape = CursorShape.PointingHand; }

        static readonly Dictionary<string, Vector2> Spots = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Crown"] = new(0, -0.97f), ["Brow"] = new(0, -0.74f), ["Throat"] = new(0, -0.52f), ["Shoulder"] = new(0.3f, -0.43f),
            ["Arm"] = new(0.44f, -0.17f), ["Heart"] = new(0, -0.3f), ["Palm"] = new(0.54f, 0.1f), ["Waist"] = new(0, 0.05f),
            ["Feet"] = new(0.22f, 0.92f), ["Soul"] = new(-0.82f, 0.62f), ["Totem"] = new(0.82f, 0.62f),
        };

        float Scale => Math.Min(Size.X / 2.1f, Size.Y / 2.15f);
        Vector2 At(Vector2 p) => Size / 2 + p * Scale;

        string? Hit(Vector2 pos)
        {
            float best = Scale * 0.16f;
            string? found = null;
            foreach (var (k, p) in Spots)
                foreach (var q in p.X > 0.1f && k is not ("Soul" or "Totem") ? new[] { p, p with { X = -p.X } } : [p])
                {
                    float d = At(q).DistanceTo(pos);
                    if (d < best) { best = d; found = k; }
                }
            return found;
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b && Hit(b.Position) is { } k) { Window.PickChakra(k); AcceptEvent(); }
            else if (e is InputEventMouseMotion) TooltipText = e is InputEventMouseMotion m && Hit(m.Position) is { } h ? Window.ChakraTip(h) : "";
        }

        public override void _Draw()
        {
            float s = Scale, w = Math.Max(1.5f, s / 40);
            var ink = Soul with { A = 0.5f };
            Vector2 P(float x, float y) => At(new Vector2(x, y));
            // A faint aura, then the figure in a meditation's stance (as the rite card's chakra figure).
            DrawCircle(P(0, -0.15f), s * 0.95f, Soul with { A = 0.05f });
            DrawArc(P(0, -0.74f), s * 0.16f, 0, Mathf.Tau, 28, ink, w, true);
            DrawLine(P(0, -0.58f), P(0, 0.12f), ink, w, true);
            DrawPolyline([P(-0.54f, 0.1f), P(-0.44f, -0.17f), P(-0.3f, -0.43f), P(0.3f, -0.43f), P(0.44f, -0.17f), P(0.54f, 0.1f)], ink, w, true);
            DrawPolyline([P(-0.22f, 0.92f), P(-0.18f, 0.5f), P(0, 0.12f), P(0.18f, 0.5f), P(0.22f, 0.92f)], ink, w, true);

            var d = Window._draft;
            var open = Window._state.Choices.Where(a => a.Fits).SelectMany(a => a.Chakras).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var linkable = Window.Linkable;
            string selected = Window._selected >= 0 && Window._selected < d.Count ? d[Window._selected].Chakra : "";
            var font = Fonts.Ui;
            foreach (var (k, p) in Spots)
            {
                var holder = d.FirstOrDefault(x => x.Chakra.Equals(k, StringComparison.OrdinalIgnoreCase));
                bool bound = d.Any(x => x.Links.Contains(k)), filtered = Window._filter.Equals(k, StringComparison.OrdinalIgnoreCase);
                bool pick = selected.Equals(k, StringComparison.OrdinalIgnoreCase);
                var spots = p.X > 0.1f && k is not ("Soul" or "Totem") ? new[] { p, p with { X = -p.X } } : [p];
                foreach (var q in spots)
                {
                    var c = At(q);
                    float r = s * 0.075f;
                    if (pick) DrawCircle(c, r * 2.6f, SoulBright with { A = 0.22f });
                    if (filtered) DrawArc(c, r * 2.0f, 0, Mathf.Tau, 28, SoulBright, w, true);
                    if (holder != null)
                    {
                        float lit = holder.Capacity > 0 ? 0.6f + 0.4f * holder.Essentia / holder.Capacity : 0.8f;
                        float fh = r * (2.2f + 1.4f * (holder.Capacity > 0 ? (float)holder.Essentia / holder.Capacity : 0));
                        Flame(this, new Rect2(c - new Vector2(fh * 0.4f, fh * 0.6f), new Vector2(fh * 0.8f, fh)), lit);
                    }
                    else if (open.Contains(k)) DrawArc(c, r, 0, Mathf.Tau, 24, Soul with { A = 0.8f }, w, true);
                    else { DrawCircle(c, r * 0.45f, Soul with { A = 0.25f }); }
                    if (bound) DrawArc(c, r * 1.55f, 0, Mathf.Tau, 28, Gold, w * 1.3f, true);
                    else if (linkable.Contains(k) && holder != null) DrawArc(c, r * 1.55f, 0, Mathf.Tau, 28, Gold with { A = 0.3f }, w * 0.8f, true);
                }
                // The name beside the chakra (the soul and totem below theirs), the holder's essentia after it.
                string label = ChakraName(k) + (holder != null ? " " + holder.Essentia : "");
                var at = At(p);
                var size = font.GetStringSize(label, HorizontalAlignment.Left, -1, 12);
                Vector2 pos = k is "Soul" or "Totem" ? at + new Vector2(-size.X / 2, s * 0.22f) : p.X > 0.1f ? at + new Vector2(s * 0.13f, 4) : at + new Vector2(s * 0.12f, 4);
                if (k is "Brow") pos = at + new Vector2(s * 0.2f, 4);
                if (k is "Heart" or "Waist" or "Throat") pos = at + new Vector2(-size.X - s * 0.12f, 4);
                DrawString(font, pos, label, HorizontalAlignment.Left, -1, 12, holder != null ? SoulBright : pick || filtered ? Palette.Text : Palette.TextMuted);
            }
        }
    }

    /// <summary>What a chakra on the body says under the pointer.</summary>
    string ChakraTip(string k)
    {
        var holder = _draft.FirstOrDefault(x => x.Chakra.Equals(k, StringComparison.OrdinalIgnoreCase));
        string tip = ChakraName(k) + "：" + (holder != null ? holder.Name + "  " + UiLanguage.F("Essentia {0} of {1}", holder.Essentia, holder.Capacity) : UiLanguage.T("empty"));
        if (_draft.Any(x => x.Links.Contains(k))) tip += "\n" + UiLanguage.T("Bound: the soulmeld's bind power works.");
        else if (Linkable.Contains(k)) tip += "\n" + UiLanguage.T("You can bind this chakra.");
        int fits = _state.Choices.Count(a => a.Fits && a.Chakras.Contains(k, StringComparer.OrdinalIgnoreCase));
        tip += "\n" + UiLanguage.F("{0} soulmelds of your list fit here.", fits);
        return tip;
    }
}
