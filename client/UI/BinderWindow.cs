using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The binder's pact window, ours through and through (A14, 專案資料/a14_binder/A14-契約窗協定.md; server ForkBinding and
/// ForkBinderPanel, system BINDING, tabletop only). Left, the vestiges by level (greyed with the reason when out of
/// reach); middle, the one picked: its sign, influence and powers, and the binding (rushed, pact augmentations, the bind
/// button and the binding's progress); right, the pacts held (hours left, good or poor, the sign, expel) and the powers
/// they give (the active ones as buttons, cooling down greyed). While the server plays BINDING, PRC8's pact window is
/// shut as it opens and the class button opens this one; otherwise PRC8's stays, drawn as ours (<see cref="PrcBinderWindow"/>).
/// </summary>
public partial class BinderWindow : UiTheme.Window
{
    public const string PanelKind = "binder-panel", StateKind = "binder-state", ResultKind = "binder-result";

    /// <summary>The server's last word on whether the engine's binding is in play (null: not heard).</summary>
    public static bool? Native { get; private set; }
    public static BinderWindow? Instance { get; private set; }

    ClientSession _session = null!;
    Interaction? _interaction;
    JsonElement _s;
    bool _has, _asked, _rushed;
    int _pick = -1;
    readonly List<string> _augments = [];
    VBoxContainer _left = null!, _mid = null!, _right = null!;
    Label _head = null!, _message = null!;
    ProgressBar _progress = null!;
    double _secondsLeft, _secondsAll;

    static readonly Color Violet = new("9a7fd1"), VioletDim = new("4a3d66"), Good = new("8fc08a"), Poor = new("d07a6a");

    public static BinderWindow Create(ClientSession session, Interaction? interaction)
    {
        var w = Create<BinderWindow>(UiLanguage.T("Pacts"), new Vector2(980, 600), "magic");
        w._session = session;
        w._interaction = interaction;
        w.MinSize = new Vector2(820, 440);
        w.MaxSize = new Vector2(1600, 1200);
        w.AddResizeHandle();
        w._head = Ui.Text("", Ui.TextStyle.Secondary);
        w._head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._head);
        var columns = Ui.HBox(Palette.Space3);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        w.Body.AddChild(columns);
        ScrollContainer Column(out VBoxContainer box, float ratio)
        {
            var sc = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsStretchRatio = ratio };
            box = Ui.VBox(Palette.Space2);
            box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            sc.AddChild(box);
            return sc;
        }
        columns.AddChild(Column(out w._left, 0.9f));
        columns.AddChild(Divider());
        columns.AddChild(Column(out w._mid, 1.2f));
        columns.AddChild(Divider());
        columns.AddChild(Column(out w._right, 1f));
        w._progress = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10), Visible = false };
        w.Body.AddChild(w._progress);
        w._message = Ui.Text("", Ui.TextStyle.Body, Palette.Danger);
        w._message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._message);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    static ColorRect Divider() => new() { Color = Palette.AccentDim with { A = 0.45f }, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>The class buttons' "Vestige pacts": ours while the server plays BINDING, else PRC8's window.</summary>
    public static void OpenFor(ClientSession session)
    {
        if (Native == true && Instance != null) { session.Request("status-act", new { act = "binder-open", id = "binder/open" }); return; }
        session.Request("prc-window", new { name = "binder" });
    }

    /// <summary>PRC8's pact window opening (NuiManager.ReplacedWith): shut and ours instead while BINDING is on.</summary>
    public static bool ReplacesPrc(ClientSession session)
    {
        if (Native != true || Instance == null) return false;
        session.Request("status-act", new { act = "binder-open", id = "binder/open" });
        return true;
    }

    public override void _Process(double delta)
    {
        if (!_progress.Visible || _secondsAll <= 0) return;
        _secondsLeft = Math.Max(0, _secondsLeft - delta);
        _progress.Value = 1 - _secondsLeft / _secondsAll;
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "abilities" when !_asked && m.Subject == _session.ControlledId && m.Json.Contains("\"binder\""):
                _asked = true;
                _session.Request("binder-state");
                break;
            case PanelKind:
                _message.Text = "";
                Visible = true;
                WindowStack.Activate(this);
                break;
            case StateKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                _s = doc.RootElement.Clone();
                _has = true;
                Native = B(_s, "enabled");
                if (Native != true) { Visible = false; return; }
                Fill();
                break;
            }
            case ResultKind:
            {
                using var doc = JsonDocument.Parse(m.Json);
                string op = S(doc.RootElement, "op");
                int code = I(doc.RootElement, "code");
                _message.AddThemeColorOverride("font_color", code == 0 ? Palette.Accent : Palette.Danger);
                _message.Text = UiLanguage.T(code == 0 ? Done(op) : op == "act" ? ActError(code) : BindError(code, op));
                if (op == "bind" && code == 0) _augments.Clear();
                break;
            }
        }
    }

    static string Done(string op) => op switch
    {
        "bind" => "You begin to draw the seal and call the vestige. Stay where you are.",
        "cancel" => "The binding is broken off.",
        "expel" => "The vestige is expelled.",
        "augment" => "Your pact augmentations are chosen.",
        "sign" => "Done.",
        "toggle" => "Done.",
        "act" => "Done.",
        _ => "Done.",
    };

    public static string BindError(int code, string op = "") => code switch
    {
        1 => "The new pact magic is not in play.",
        2 => "Only a binder can make pacts.",
        3 => "There is no such vestige.",
        4 => "That vestige is beyond your reach yet.",
        5 => "You are already bound to that vestige.",
        6 => "You can hold no more pacts.",
        7 => "You are already binding a vestige.",
        8 => "You can't speak the calling now.",
        9 => op == "expel" ? "The vestige resists: the expulsion fails." : "You don't meet that vestige's requirement.",
        10 => "Those pact augmentations can't be taken.",
        11 => "You are not bound to that vestige.",
        12 => "You can't expel vestiges.",
        13 => "You have expelled a vestige today already.",
        14 => "No binding is under way.",
        15 => "You moved: the binding is broken.",
        _ => "It can't be done.",
    };

    public static string ActError(int code) => code switch
    {
        1 => "The new pact magic is not in play.",
        2 => "No such vestige ability.",
        3 => "You are not bound to that vestige.",
        4 => "That ability is still cooling down.",
        5 => "You have no action left for it.",
        6 => "It needs a target.",
        7 => "The target is too far away.",
        8 => "It missed.",
        9 => "That ability is not available.",
        10 => "Not while a binding is under way.",
        _ => "It can't be done.",
    };

    static int I(JsonElement o, string k, int d = 0) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : d;
    static double D(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    static string S(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static JsonElement O(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) ? v : default;
    static List<JsonElement> A(JsonElement o, string k) => O(o, k) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().ToList() : [];
    static string N(JsonElement o) => UiLanguage.T(S(o, "name"));

    void Fill()
    {
        if (!_has) return;
        var protection = A(_s, "protection").Select(p => UiLanguage.T(p.GetString() switch
        {
            "Fear" => "fear", "SlipperyMind" => "slippery mind", "LevelDrain" => "level drain", "Mind" => "mind-affecting", var x => x ?? "",
        })).ToList();
        _head.Text = UiLanguage.F("Effective binder level {0}  ·  Binding check +{1}  ·  Pacts {2}/{3}  ·  Vestiges up to level {4}  ·  Ability DC {5}",
            I(_s, "ebl"), I(_s, "checkBonus"), A(_s, "pacts").Count, I(_s, "maxVestiges"), I(_s, "maxLevel"), I(_s, "dcBase"))
            + (protection.Count > 0 ? "  ·  " + UiLanguage.F("Protected from {0}", string.Join(UiLanguage.T(", "), protection)) : "")
            + (B(_s, "featBinder") ? "\n" + UiLanguage.T("Bind Vestige only: one vestige, one or two of its abilities, no binder class features.") : "");
        var pending = O(_s, "pending");
        _progress.Visible = pending.ValueKind == JsonValueKind.Object;
        if (_progress.Visible)
        {
            _secondsLeft = D(pending, "secondsLeft");
            _secondsAll = B(pending, "rushed") ? 66 : 126;
            _progress.Value = 1 - _secondsLeft / _secondsAll;
        }
        FillVestiges();
        FillPick();
        FillPacts();
    }

    // ── the vestiges ────────────────────────────────────────────────────────────────────────────────────────────
    void FillVestiges()
    {
        foreach (var c in _left.GetChildren()) c.QueueFree();
        var all = A(_s, "vestiges");
        if (_pick < 0 || all.All(v => I(v, "vestige") != _pick))
            _pick = all.Where(v => I(v, "why") == 0).Select(v => I(v, "vestige")).DefaultIfEmpty(all.Count > 0 ? I(all[0], "vestige") : -1).First();
        foreach (var level in all.GroupBy(v => I(v, "level")).OrderBy(g => g.Key))
        {
            _left.AddChild(Ui.Text(UiLanguage.F("Level {0} vestiges", level.Key), Ui.TextStyle.Strong, Palette.Accent));
            foreach (var v in level)
            {
                int id = I(v, "vestige");
                int why = I(v, "why");
                var b = new Button { ToggleMode = true, ButtonPressed = id == _pick, Alignment = HorizontalAlignment.Left, Text = N(v), Name = "Vestige" + id, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                if (why != 0) { b.Modulate = new Color(1, 1, 1, 0.5f); b.TooltipText = UiLanguage.T(BindError(why)); }
                b.Pressed += () => { _pick = id; FillVestiges(); FillPick(); };
                _left.AddChild(b);
            }
        }
        if (all.Count == 0) _left.AddChild(Ui.Text(UiLanguage.T("No vestige answers you yet."), Ui.TextStyle.Secondary));
    }

    // ── the vestige picked and the binding ──────────────────────────────────────────────────────────────────────
    void FillPick()
    {
        foreach (var c in _mid.GetChildren()) c.QueueFree();
        var v = A(_s, "vestiges").FirstOrDefault(x => I(x, "vestige") == _pick);
        if (v.ValueKind != JsonValueKind.Object) return;
        int why = I(v, "why");
        _mid.AddChild(Ui.Text(N(v), Ui.TextStyle.Heading, Violet));
        _mid.AddChild(Ui.Text(UiLanguage.F("Level {0}  ·  Binding DC {1}", I(v, "level"), I(v, "dc")), Ui.TextStyle.Secondary));
        void Para(string title, string text)
        {
            if (text.Length == 0) return;
            _mid.AddChild(Ui.Text(UiLanguage.T(title), Ui.TextStyle.Caption, Palette.TextMuted));
            var l = Ui.Text(text, Ui.TextStyle.Body);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _mid.AddChild(l);
        }
        Para("Requirement", S(v, "req"));
        Para("Sign", S(v, "sign"));
        Para("Influence", S(v, "influence"));
        _mid.AddChild(Ui.Text(UiLanguage.T("Granted abilities"), Ui.TextStyle.Caption, Palette.TextMuted));
        foreach (var p in A(v, "powers"))
        {
            string kind = S(p, "kind");
            string line = N(p) + (I(p, "minLevel") > 1 ? "  " + UiLanguage.F("(binder level {0})", I(p, "minLevel")) : "") + (kind == "PENDING" ? "  " + UiLanguage.T("(not in play yet)") : "");
            _mid.AddChild(Ui.Text("· " + line, Ui.TextStyle.Body, kind == "PENDING" ? Palette.TextMuted : null));
        }

        // Binding.
        _mid.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        if (O(_s, "pending") is { ValueKind: JsonValueKind.Object } pending)
        {
            var row = Ui.HBox(Palette.Space2);
            row.AddChild(Ui.Text(UiLanguage.F("Binding {0}…", N(A(_s, "vestiges").FirstOrDefault(x => I(x, "vestige") == I(pending, "vestige")))), Ui.TextStyle.Body, Violet));
            row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            row.AddChild(Ui.Ghost(UiLanguage.T("Break off"), () => _session.Request("binder-cancel")));
            _mid.AddChild(row);
            return;
        }
        var rushed = new CheckBox { Text = UiLanguage.T("Rushed binding (66 seconds, −10 on the check)"), ButtonPressed = _rushed, Name = "Rushed" };
        rushed.Toggled += on => _rushed = on;
        _mid.AddChild(rushed);
        AugmentPicker(_mid, false);
        var go = Ui.Primary(UiLanguage.T("Make the pact"), () =>
        {
            _message.Text = "";
            _session.Request("binder-bind", new { vestige = _pick, rushed = _rushed, augments = _augments.ToArray() });
        });
        go.Name = "Bind";
        go.Disabled = why != 0;
        go.TooltipText = why != 0 ? UiLanguage.T(BindError(why)) : UiLanguage.T("Draw the seal and call the vestige: 126 seconds standing still (rushed: 66), then the binding check.");
        var r2 = Ui.HBox(); r2.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }); r2.AddChild(go);
        _mid.AddChild(r2);
    }

    /// <summary>The pact augmentations: as many picks as augmentCount, the same one more than once if wanted.</summary>
    void AugmentPicker(VBoxContainer into, bool later)
    {
        int count = I(_s, "augmentCount");
        var list = A(_s, "augmentList");
        if (count <= 0 || list.Count == 0) return;
        into.AddChild(Ui.Text(UiLanguage.F("Pact augmentation: {0} of {1} chosen", _augments.Count, count), Ui.TextStyle.Caption, Palette.TextMuted));
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        foreach (var a in list)
        {
            string label = S(a, "label");
            int n = _augments.Count(x => x == label);
            var b = Ui.Ghost(N(a) + (n > 0 ? $" ×{n}" : ""), () => { if (_augments.Count < count) _augments.Add(label); Fill(); });
            b.Name = "Aug_" + label;
            b.Disabled = _augments.Count >= count;
            flow.AddChild(b);
        }
        into.AddChild(flow);
        var tools = Ui.HBox(Palette.Space2);
        if (_augments.Count > 0) tools.AddChild(Ui.Ghost(UiLanguage.T("Clear"), () => { _augments.Clear(); Fill(); }));
        if (later)
        {
            var send = Ui.Primary(UiLanguage.T("Choose them"), () => _session.Request("binder-augment", new { augments = _augments.ToArray() }));
            send.Disabled = _augments.Count == 0;
            tools.AddChild(send);
        }
        into.AddChild(tools);
    }

    // ── the pacts held and their powers ─────────────────────────────────────────────────────────────────────────
    void FillPacts()
    {
        foreach (var c in _right.GetChildren()) c.QueueFree();
        _right.AddChild(Ui.Text(UiLanguage.T("Your pacts"), Ui.TextStyle.Strong, Palette.Accent));
        var pacts = A(_s, "pacts");
        int expels = I(_s, "expelsLeft");
        foreach (var p in pacts)
        {
            int vestige = I(p, "vestige");
            bool good = B(p, "good");
            var card = new PanelContainer { Name = "Pact" + vestige };
            card.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), 6, (good ? Good : Poor) with { A = 0.6f }, 1, 10, 6));
            var box = Ui.VBox(2);
            var top = Ui.HBox(Palette.Space2);
            var name = Ui.Text(N(p), Ui.TextStyle.Body, Violet);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            top.AddChild(name);
            top.AddChild(Ui.Text(UiLanguage.T(good ? "Good pact" : "Poor pact"), Ui.TextStyle.Caption, good ? Good : Poor));
            box.AddChild(top);
            box.AddChild(Ui.Text(UiLanguage.F("{0} h left  ·  DC {1}", I(p, "hoursLeft"), I(p, "dc")), Ui.TextStyle.Caption, Palette.TextMuted));
            if (S(p, "signText") is { Length: > 0 } sign)
            {
                var l = Ui.Text(UiLanguage.T(B(p, "sign") ? "Sign (shown): " : "Sign (hidden): ") + sign, Ui.TextStyle.Caption, Palette.TextMuted);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                box.AddChild(l);
            }
            if (S(p, "influence") is { Length: > 0 } infl && !good)
            {
                var l = Ui.Text(UiLanguage.T("Influence: ") + infl, Ui.TextStyle.Caption, Poor);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                box.AddChild(l);
            }
            var tools = Ui.HBox(Palette.Space2);
            tools.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var expel = Ui.Ghost(UiLanguage.T("Expel"), () => { _message.Text = ""; _session.Request("binder-expel", new { vestige }); });
            expel.Disabled = expels <= 0;
            expel.TooltipText = UiLanguage.T("Once a day: a binding check; whatever comes of it, your next binding is at −10.");
            expel.Name = "Expel" + vestige;
            tools.AddChild(expel);
            box.AddChild(tools);
            card.AddChild(box);
            _right.AddChild(card);
        }
        if (pacts.Count == 0) _right.AddChild(Ui.Text(UiLanguage.T("You hold no pact."), Ui.TextStyle.Secondary));
        if (B(_s, "canHideSign"))
        {
            var hide = new CheckBox { Text = UiLanguage.T("Suppress my signs (a poor pact's sign still shows)"), ButtonPressed = B(_s, "signHidden"), Name = "HideSign" };
            hide.Toggled += on => _session.Request("binder-sign", new { hidden = on });
            _right.AddChild(hide);
        }
        if (B(_s, "augmentOpen")) AugmentPicker(_right, true);

        // Powers: the active ones as buttons, toggles as checkboxes, the rest listed.
        var acts = A(_s, "acts");
        var powers = A(_s, "powers");
        if (acts.Count + powers.Count == 0) return;
        _right.AddChild(Ui.Text(UiLanguage.T("Vestige abilities"), Ui.TextStyle.Strong, Palette.Accent));
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        foreach (var a in acts)
        {
            string label = S(a, "label");
            bool aimed = B(a, "aimed"), cooling = B(a, "cooling");
            var b = Ui.Ghost(N(a) + (cooling ? "  " + UiLanguage.F("({0} rounds)", I(a, "cooldown")) : ""), () => UseAct(label, aimed));
            b.Disabled = cooling;
            b.Name = "Act_" + label;
            flow.AddChild(b);
        }
        _right.AddChild(flow);
        foreach (var p in powers)
        {
            string kind = S(p, "kind");
            if (kind == "ACT") continue;
            if (kind == "TOGGLE")
            {
                string label = S(p, "label");
                var t = new CheckBox { Text = N(p), ButtonPressed = B(p, "on"), Name = "Toggle_" + label, TooltipText = S(p, "desc") };
                t.Toggled += on => _session.Request("binder-toggle", new { label, on });
                _right.AddChild(t);
                continue;
            }
            var l = Ui.Text("· " + N(p) + (kind == "PENDING" ? "  " + UiLanguage.T("(not in play yet)") : ""), Ui.TextStyle.Caption, kind == "PENDING" ? Palette.TextMuted : null);
            l.TooltipText = S(p, "desc");
            l.MouseFilter = MouseFilterEnum.Stop;
            _right.AddChild(l);
        }
    }

    void UseAct(string label, bool aimed)
    {
        _message.Text = "";
        if (!aimed || _interaction == null) { _session.Request("binder-act", new { label }); return; }
        Visible = false;
        _interaction.Targeting = (target, _) =>
        {
            _interaction.Targeting = null;
            if (target != null) _session.Request("binder-act", new { label, target = target.ObjectId });
            Visible = true;
        };
    }
}
