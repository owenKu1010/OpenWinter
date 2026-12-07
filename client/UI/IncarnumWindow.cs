using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The soulmeld window of the engine's incarnum (OpenWinter.Game.Players.ForkIncarnumPanel). The server's "incarnum-state"
/// says what the player's classes allow, what is shaped and what could be; the window edits a draft of it and sends
/// "incarnum-shape" (after rest) or "incarnum-invest" (a swift action), and shows the server's answer. It decides nothing:
/// the rules are the server's.
/// 计划：用途＝每天休息后选灵魂融合、定脉轮与链接，随时重分配魂能点；意象＝一页灵魂融合名册；主画面＝已塑清单；
/// 颜色与字＝游戏现有的 Palette 与 Ui 字级；版面＝居中窗，左已塑、右可塑、底部池与按钮，清单可滚动。
/// </summary>
public partial class IncarnumWindow : Control
{
    public required ClientSession Session;
    /// <summary>For aiming a soulmeld's act at a creature (null: acts that need one are not offered aiming).</summary>
    public SpellCasting? Casting;

    sealed class Draft
    {
        public int Meld, Cls, Essentia, Capacity, Dc;
        public string Name = "", Chakra = "";
        public HashSet<string> Links = new();
        public bool Save, Totem, Expanded;
        public string[] Chakras = [];
    }

    PanelContainer _panel = null!;
    VBoxContainer _left = null!, _right = null!;
    Label _head = null!, _message = null!;
    HBoxContainer _abilities = null!;
    readonly List<(string Kind, int Left, bool Active)> _activated = new();
    readonly List<(string Label, string Name, bool Aimed, bool Cooling)> _acts = new();
    bool _share;
    Button _shape = null!, _invest = null!;
    JsonElement _state;
    readonly List<Draft> _draft = new();
    /// <summary>The incarnum feats as receptacles: the name they are invested by, their name, the essentia in them and what they hold.</summary>
    readonly List<(string Name, string Label, int Essentia, int Capacity)> _others = new();
    /// <summary>Shape Soulmeld feats waiting for their soulmeld, and every soulmeld they may pick (meld, shown name).</summary>
    readonly List<(int Feat, string Name)> _choose = new();
    readonly Dictionary<int, List<(int Meld, string Name)>> _allMelds = new();
    string[] _linkable = [];
    int _pool, _free, _totalMelds, _rapidLeft, _rebindLeft, _rapidIndex = -1, _expandedCount;
    bool _canShape, _enabled, _detect;
    bool? _shareMelds;

    static readonly string[] ShapeText =
    [
        "", "The engine's incarnum is off.", "You have shaped today: rest first.", "No such soulmeld.", "Its class cannot shape that soulmeld.",
        "Your alignment does not suit that soulmeld.", "A soulmeld can be shaped once.", "More soulmelds than you can shape.",
        "That soulmeld can't be on that chakra.", "That chakra already holds a soulmeld.", "You can't link that chakra yet.",
        "More links than you have.", "That chakra is already linked.", "A soulmeld you keep can't be changed until you rest.",
        "Only a totemist may link a soulmeld twice.", "No room for more soulmelds.",
        "Expanded Soulmeld Capacity is on more soulmelds than you have the feat.",
    ];
    static readonly string[] ChooseText = ["", "That soulmeld can't be chosen."];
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
    static readonly string[] ActText =
    [
        "", "The engine's incarnum is off.", "No such soulmeld ability.", "That soulmeld is not shaped or not linked.", "It needs essentia invested.",
        "No soulmeld works in a dead magic zone.", "Still recharging.", "No action left.", "Choose a creature.", "Too far away.", "Missed.",
        "That ability does not work on this creature.",
    ];
    static readonly string[] InvestText =
    [
        "", "The engine's incarnum is off.", "No essentia moves in a dead magic zone.", "No swift action left.", "More soulmelds than are shaped.",
        "More essentia than a soulmeld holds.", "More essentia than your pool.", "That container has no name.",
        "That incarnum feat already took its essentia today.",
    ];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.Theme;
        Visible = false;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -380, OffsetRight = 380, OffsetTop = -280, OffsetBottom = 280,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Window(24));
        AddChild(_panel);
        var col = Ui.VBox(Palette.Space3);
        _panel.AddChild(col);

        var top = Ui.HBox(Palette.Space2);
        var title = Ui.Text(UiLanguage.T("Soulmelds"), Ui.TextStyle.Title, Palette.AccentBright, 24);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(title);
        top.AddChild(Ui.Button(UiLanguage.T("Close (Esc)"), () => Visible = false, "GhostButton"));
        col.AddChild(top);
        col.AddChild(new Divider { Color = Palette.Accent with { A = 0.5f }, Fade = Divider.FadeMode.None, CustomMinimumSize = new Vector2(0, 1) });
        _head = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        col.AddChild(_head);
        _abilities = Ui.HBox(Palette.Space2);
        col.AddChild(_abilities);

        var cols = Ui.HBox(Palette.Space3);
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        _left = Column(cols, UiLanguage.T("Shaped"));
        _right = Column(cols, UiLanguage.T("Can be shaped"));
        col.AddChild(cols);

        _message = Ui.Text("", Ui.TextStyle.Caption, Palette.Warning);
        col.AddChild(_message);
        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(Ui.Spacer());
        _invest = Ui.Button(UiLanguage.T("Move essentia"), SendInvest);
        _shape = Ui.Primary(UiLanguage.T("Shape soulmelds"), SendShape);
        bottom.AddChild(_invest);
        bottom.AddChild(_shape);
        col.AddChild(bottom);

        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    static VBoxContainer Column(Control into, string heading)
    {
        var box = Ui.VBox(Palette.Space2);
        box.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        box.AddChild(Ui.Text(heading, Ui.TextStyle.Caption, Palette.Accent));
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(Palette.Space2);
        list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(list);
        box.AddChild(scroll);
        into.AddChild(box);
        box.SetMeta("list", list);
        return box;
    }

    static VBoxContainer ListOf(VBoxContainer column) => (VBoxContainer)column.GetMeta("list").AsGodotObject();

    public override void _UnhandledInput(InputEvent e)
    {
        if (Visible && e.IsActionPressed("ui_cancel")) { Visible = false; GetViewport().SetInputAsHandled(); }
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Subject != Session.ControlledId) return;
        if (m.Kind == "incarnum-panel") { Visible = true; Session.Request("incarnum-state"); }
        else if (m.Kind == "incarnum-state") { using var doc = JsonDocument.Parse(m.Json); Load(doc.RootElement.Clone()); }
        else if (m.Kind == "incarnum-result")
        {
            using var doc = JsonDocument.Parse(m.Json);
            int code = doc.RootElement.GetProperty("code").GetInt32();
            bool shape = doc.RootElement.GetProperty("op").GetString() == "shape";
            string op = doc.RootElement.GetProperty("op").GetString() ?? "";
            var text = shape ? ShapeText : op == "choose" ? ChooseText : op == "act" ? ActText : op == "activate" ? ActivateText : op is "rapid" or "rebind" ? AbilityText : InvestText;
            _rapidIndex = -1;
            _message.Text = code == 0 ? "" : UiLanguage.T(code < text.Length ? text[code] : "Refused.");
        }
    }

    void Load(JsonElement s)
    {
        _state = s;
        _enabled = s.TryGetProperty("enabled", out var en) && en.GetBoolean();
        _draft.Clear();
        _others.Clear();
        _choose.Clear();
        _allMelds.Clear();
        _activated.Clear();
        _acts.Clear();
        if (_enabled)
        {
            if (s.TryGetProperty("acts", out var actList))
                foreach (var a in actList.EnumerateArray())
                    _acts.Add((a.GetProperty("label").GetString() ?? "", a.GetProperty("name").GetString() ?? "", a.GetProperty("aimed").GetBoolean(), a.GetProperty("cooling").GetBoolean()));
            if (s.TryGetProperty("others", out var os))
                foreach (var o in os.EnumerateArray())
                    _others.Add((o.GetProperty("name").GetString() ?? "", o.GetProperty("label").GetString() ?? "", o.GetProperty("essentia").GetInt32(), o.GetProperty("capacity").GetInt32()));
            if (s.TryGetProperty("choose", out var ch))
                foreach (var x in ch.EnumerateArray()) _choose.Add((x.GetProperty("feat").GetInt32(), x.GetProperty("name").GetString() ?? ""));
            if (s.TryGetProperty("allMelds", out var am))
                foreach (var x in am.EnumerateArray())
                    _allMelds[x.GetProperty("feat").GetInt32()] = [.. x.GetProperty("melds").EnumerateArray().Select(y => (y.GetProperty("meld").GetInt32(), Label(y)))];
            _canShape = s.GetProperty("canShape").GetBoolean();
            _pool = s.GetProperty("pool").GetInt32();
            _free = s.GetProperty("free").GetInt32();
            _totalMelds = s.GetProperty("totalMelds").GetInt32();
            _expandedCount = s.TryGetProperty("expandedCount", out var xc) ? xc.GetInt32() : 0;
            _rapidLeft = s.TryGetProperty("rapidLeft", out var rl) ? rl.GetInt32() : 0;
            if (s.TryGetProperty("activated", out var acts))
                foreach (var x in acts.EnumerateArray())
                    _activated.Add((x.GetProperty("kind").GetString() ?? "", x.GetProperty("left").GetInt32(), x.GetProperty("active").GetBoolean()));
            _rebindLeft = s.TryGetProperty("rebindLeft", out var bl) ? bl.GetInt32() : 0;
            _detect = s.TryGetProperty("detect", out var dt) && dt.ValueKind == System.Text.Json.JsonValueKind.True;
            _shareMelds = s.TryGetProperty("share", out var sh) && sh.ValueKind is JsonValueKind.True or JsonValueKind.False ? sh.GetBoolean() : null;
            var linkable = new HashSet<string>();
            foreach (var c in s.GetProperty("classes").EnumerateArray())
                foreach (var k in c.GetProperty("chakras").EnumerateArray()) linkable.Add(k.GetString() ?? "");
            _linkable = [.. linkable];
            foreach (var m in s.GetProperty("shaped").EnumerateArray())
            {
                int meld = m.GetProperty("meld").GetInt32(), cls = m.GetProperty("cls").GetInt32();
                var d = new Draft
                {
                    Meld = meld, Cls = cls, Essentia = m.GetProperty("essentia").GetInt32(), Capacity = m.GetProperty("capacity").GetInt32(),
                    Dc = m.GetProperty("dc").GetInt32(), Name = Label(m), Chakra = First(m.GetProperty("chakra")),
                    Save = m.GetProperty("save").GetBoolean(), Links = [.. Names(m.GetProperty("links"))],
                    Expanded = m.TryGetProperty("expanded", out var xp) && xp.ValueKind == JsonValueKind.True,
                };
                Fill(d);
                _draft.Add(d);
            }
        }
        Redraw();
    }

    static string Label(JsonElement m) => m.GetProperty("name").GetString() is { Length: > 0 } n ? UiLanguage.T(n) : m.GetProperty("label").GetString() ?? "";
    static string First(JsonElement a) => a.GetArrayLength() > 0 ? a[0].GetString() ?? "" : "";
    static IEnumerable<string> Names(JsonElement a) => a.EnumerateArray().Select(x => x.GetString() ?? "");

    // What the meld may occupy, from the list of what can be shaped.
    void Fill(Draft d)
    {
        foreach (var a in _state.GetProperty("available").EnumerateArray())
            if (a.GetProperty("meld").GetInt32() == d.Meld && a.GetProperty("cls").GetInt32() == d.Cls)
            {
                d.Chakras = [.. Names(a.GetProperty("chakras"))];
                d.Totem = a.GetProperty("totem").GetBoolean();
            }
    }

    void Redraw()
    {
        var left = ListOf(_left); var right = ListOf(_right);
        foreach (var c in left.GetChildren()) { left.RemoveChild(c); c.QueueFree(); }
        foreach (var c in right.GetChildren()) { right.RemoveChild(c); c.QueueFree(); }
        if (!_enabled)
        {
            _head.Text = UiLanguage.T("The engine's incarnum is not in use in this game.");
            _shape.Disabled = _invest.Disabled = true;
            return;
        }
        foreach (var c in _abilities.GetChildren()) { _abilities.RemoveChild(c); c.QueueFree(); }
        foreach (var (kind, usesLeft, active) in _activated)
        {
            string name = UiLanguage.T(kind switch
            {
                "Radiance" => "Incarnum radiance", "Perfect" => "Perfect meldshaper", "Embodiment" => "Totem embodiment", "Smite" => "Smite opposition", _ => "Share incarnum defense",
            });
            var b = Ui.Ghost(active ? UiLanguage.F("{0} (active)", name) : UiLanguage.F("{0} ({1} left)", name, usesLeft),
                () => { _message.Text = ""; Session.Request("incarnum-activate", new { kind, share = _share }); });
            b.Disabled = active || usesLeft <= 0;
            _abilities.AddChild(b);
            if (kind == "Smite") b.TooltipText = UiLanguage.T("Smites the creature you are fighting.");
            if (kind == "Radiance")
            {
                var box = new CheckBox { Text = UiLanguage.T("Share with allies"), ButtonPressed = _share };
                box.Toggled += on => _share = on;
                _abilities.AddChild(box);
            }
        }
        if (_shareMelds is bool sharing)
        {
            // Share Soulmeld: the familiar or companion within 5 feet takes the soulmelds too.
            var box = new CheckBox { Text = UiLanguage.T("Share soulmelds with companion"), ButtonPressed = sharing };
            box.Toggled += on => Session.Request("incarnum-share", new { on });
            _abilities.AddChild(box);
        }
        if (_detect)
            _abilities.AddChild(Ui.Ghost(UiLanguage.T("Detect opposition"), () => { _message.Text = ""; Session.Request("incarnum-detect", new { }); }));
        foreach (var (label, name, aimed, cooling) in _acts)
        {
            string shown = UiLanguage.T(name.Length > 0 ? name : label);
            var b = Ui.Ghost(cooling ? UiLanguage.F("{0} (recharging)", shown) : shown, () =>
            {
                _message.Text = "";
                if (!aimed || Casting == null) { Session.Request("incarnum-act", new { label, target = Session.ControlledId }); return; }
                _message.Text = UiLanguage.T("Click a creature to aim at.");
                var casting = Casting;
                casting.Interaction.Targeting = (target, _) =>
                {
                    casting.Interaction.Targeting = null;
                    _message.Text = "";
                    if (target is not Views.CreatureView) return;
                    Session.Request("incarnum-act", new { label, target = target.ObjectId });
                };
            });
            b.Disabled = cooling;
            _abilities.AddChild(b);
        }
        int used = _draft.Sum(d => d.Essentia) + _others.Sum(o => o.Essentia);
        _head.Text = UiLanguage.F("Essentia: {0} free of {1}. Soulmelds: {2} of {3}.", _pool - used, _pool, _draft.Count, _totalMelds)
            + (_state.GetProperty("deadMagic").GetBoolean() ? "  " + UiLanguage.T("Dead magic: nothing works.") : "");
        _shape.Disabled = !_canShape;
        _invest.Disabled = _draft.Count == 0 && _others.Count == 0;
        if (_draft.Count == 0) left.AddChild(Ui.Text(UiLanguage.T(_canShape ? "Nothing shaped. Pick a soulmeld on the right." : "Nothing shaped. Rest to shape soulmelds."), Ui.TextStyle.Caption, Palette.TextMuted));
        foreach (var d in _draft) left.AddChild(Row(d));
        for (int i = 0; i < _others.Count; i++) left.AddChild(OtherRow(i));
        foreach (var (feat, featName) in _choose)
        {
            // Shape Soulmeld: its one soulmeld, from any class's list, chosen once for good.
            var row = Ui.HBox(Palette.Space2);
            var label = Ui.Text(UiLanguage.F("{0}: choose its soulmeld (for good)", UiLanguage.T(featName)), Ui.TextStyle.Body, Palette.AccentBright, 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill; label.ClipText = true;
            row.AddChild(label);
            var pick = new OptionButton();
            var melds = _allMelds.GetValueOrDefault(feat) ?? [];
            foreach (var (_, n) in melds) pick.AddItem(n);
            row.AddChild(pick);
            var go = Ui.Ghost(UiLanguage.T("Choose"), () =>
            {
                if (pick.Selected < 0 || pick.Selected >= melds.Count) return;
                _message.Text = "";
                Session.Request("incarnum-choose", new { feat, meld = melds[pick.Selected].Meld });
            });
            go.Disabled = melds.Count == 0;
            row.AddChild(go);
            right.AddChild(row);
        }
        foreach (var a in _state.GetProperty("available").EnumerateArray())
        {
            int meld = a.GetProperty("meld").GetInt32(), cls = a.GetProperty("cls").GetInt32();
            if (_draft.Any(d => d.Meld == meld)) continue;
            bool fits = a.GetProperty("fits").GetBoolean();
            var row = Ui.HBox(Palette.Space2);
            var name = Ui.Text(Label(a), Ui.TextStyle.Body, fits ? Palette.Text : Palette.TextMuted, 14);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.ClipText = true;
            row.AddChild(name);
            var add = Ui.Ghost(UiLanguage.T("Add"), () => Add(a, meld, cls));
            add.Disabled = !_canShape || !fits || _draft.Count >= _totalMelds;
            if (_rapidIndex >= 0)
            {
                // Rapid Meldshaping: this soulmeld replaces the picked one, on the first chakra it may take.
                var chakras = Names(a.GetProperty("chakras")).ToArray();
                var taken = _draft.Where((x, k) => k != _rapidIndex).Select(x => x.Chakra).ToHashSet();
                add = Ui.Ghost(UiLanguage.T("Swap in"), () => Session.Request("incarnum-rapid", new { index = _rapidIndex, meld, chakra = chakras.FirstOrDefault(c => !taken.Contains(c)) ?? "" }));
                add.Disabled = !fits;
            }
            row.AddChild(add);
            right.AddChild(row);
        }
    }

    void Add(JsonElement a, int meld, int cls)
    {
        var chakras = Names(a.GetProperty("chakras")).ToArray();
        var d = new Draft { Meld = meld, Cls = cls, Name = Label(a), Chakras = chakras, Totem = a.GetProperty("totem").GetBoolean(), Chakra = chakras.FirstOrDefault(c => _draft.All(x => x.Chakra != c)) ?? "" };
        _draft.Add(d);
        Redraw();
    }

    Control Row(Draft d)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), Palette.RadiusSmall, Palette.Line with { A = 0.25f }, 1, 10, 6));
        var v = Ui.VBox(Palette.Space2);
        row.AddChild(v);
        var h = Ui.HBox(Palette.Space2);
        var name = Ui.Text(d.Name, Ui.TextStyle.Strong, Palette.Text, 15);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.ClipText = true;
        h.AddChild(name);
        if (d.Save) h.AddChild(Ui.Text(UiLanguage.F("DC {0}", d.Dc), Ui.TextStyle.Caption, Palette.TextSecondary));
        v.AddChild(h);
        if (_canShape)
        {
            var pick = new OptionButton();
            foreach (var c in d.Chakras) pick.AddItem(UiLanguage.T(c));
            pick.Selected = Math.Max(0, Array.IndexOf(d.Chakras, d.Chakra));
            pick.ItemSelected += i => { d.Chakra = d.Chakras[(int)i]; d.Links.RemoveWhere(l => l != "TOTEM" && l != d.Chakra); };
            v.AddChild(pick);
            var links = Ui.HBox(Palette.Space2);
            foreach (var k in _linkable.Where(k => k == d.Chakra || (k == "TOTEM" && d.Totem)))
            {
                var box = new CheckBox { Text = UiLanguage.F("Link {0}", UiLanguage.T(k)), ButtonPressed = d.Links.Contains(k) };
                box.Toggled += on => { if (on) d.Links.Add(k); else d.Links.Remove(k); };
                links.AddChild(box);
            }
            if (_expandedCount > 0)
            {
                // Expanded Soulmeld Capacity: chosen at each shaping, on as many soulmelds as the feat is owned.
                var x = new CheckBox { Text = UiLanguage.T("Expanded capacity"), ButtonPressed = d.Expanded };
                x.Toggled += on =>
                {
                    if (on && _draft.Count(o => o.Expanded) >= _expandedCount) { x.SetPressedNoSignal(false); return; }
                    d.Expanded = on;
                };
                links.AddChild(x);
            }
            v.AddChild(links);
        }
        else
            v.AddChild(Ui.Text(UiLanguage.T(d.Chakra) + (d.Links.Count > 0 ? "  ·  " + UiLanguage.F("Linked: {0}", string.Join(", ", d.Links.Select(l => UiLanguage.T(l)))) : ""), Ui.TextStyle.Caption, Palette.TextSecondary));
        var e = Ui.HBox(Palette.Space2);
        var count = Ui.Text(UiLanguage.F("Essentia {0} of {1}", d.Essentia, d.Capacity), Ui.TextStyle.Body, Palette.AccentBright, 14);
        count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        e.AddChild(count);
        e.AddChild(Ui.Ghost("−", () => { if (d.Essentia > 0) { d.Essentia--; Redraw(); } }));
        e.AddChild(Ui.Ghost("+", () => { if (d.Essentia < d.Capacity && _draft.Sum(x => x.Essentia) + _others.Sum(o => o.Essentia) < _pool) { d.Essentia++; Redraw(); } }));
        if (_canShape) e.AddChild(Ui.Ghost(UiLanguage.T("Remove"), () => { _draft.Remove(d); Redraw(); }));
        else
        {
            int at = _draft.IndexOf(d);
            if (_rapidLeft > 0) e.AddChild(Ui.Ghost(UiLanguage.T(_rapidIndex == at ? "Cancel swap" : "Rapid meldshaping"), () => { _rapidIndex = _rapidIndex == at ? -1 : at; Redraw(); }));
            int from = _draft.FindIndex(x => x.Links.Contains("TOTEM"));
            if (_rebindLeft > 0 && from >= 0 && from != at && d.Totem)
                e.AddChild(Ui.Ghost(UiLanguage.T("Rebind totem"), () => Session.Request("incarnum-rebind", new { from, to = at })));
        }
        v.AddChild(e);
        return row;
    }

    Control OtherRow(int i)
    {
        var o = _others[i];
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), Palette.RadiusSmall, Palette.Line with { A = 0.25f }, 1, 10, 6));
        var h = Ui.HBox(Palette.Space2);
        row.AddChild(h);
        var name = Ui.Text(UiLanguage.T(o.Label), Ui.TextStyle.Strong, Palette.Text, 15);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.ClipText = true;
        h.AddChild(name);
        h.AddChild(Ui.Text(UiLanguage.F("Essentia {0} of {1}", o.Essentia, o.Capacity), Ui.TextStyle.Body, Palette.AccentBright, 14));
        h.AddChild(Ui.Ghost("−", () => { if (o.Essentia > 0) { _others[i] = o with { Essentia = o.Essentia - 1 }; Redraw(); } }));
        h.AddChild(Ui.Ghost("+", () =>
        {
            if (o.Essentia < o.Capacity && _draft.Sum(x => x.Essentia) + _others.Sum(x => x.Essentia) < _pool) { _others[i] = o with { Essentia = o.Essentia + 1 }; Redraw(); }
        }));
        return row;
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
}
