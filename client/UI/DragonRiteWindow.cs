using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The dragonblood rebirth (Races of the Dragon p.8–11; B's design, request 425 to J): a covenant written on a
/// metallic dragon scale. Three screens from one notify <c>dragon-rite</c> {stage, …}:
///   check    — the terms one per line, ticked or crossed with what is missing; the price and the warning that it can't be
///              undone; "Begin the rite", then a confirming line in the same card;
///   running  — the fast and the sleep in the egg, 24 hours each, and "Abandon (nothing returned)";
///   choose   — three steps, one at a time: give back the extra feats and skill points owed, pick a dragon aspect (for good),
///              and if wished trade one feat for a 1st-level feat that asks for draconic blood.
/// The server judges every term and keeps the time; this only shows and asks. Requests: dragon-rite (how things stand),
/// dragon-rite-start, dragon-rite-abandon, dragon-rite-finish {feats, skills, aspect, swapFrom, swapTo}.
/// One thing stands out: the scale, which glows when every term is met.
/// </summary>
public partial class DragonRiteWindow : Control
{
    public required ClientSession Session;

    // The draft's colours: tooled leather, parchment letters, old bronze; ember red only for "can't be undone" and the start.
    static readonly Color Ground = new("241b14"), Letters = new("e9dfc8"), Bronze = new("b9894a"), Ember = new("c85a2e"), Dim = new("8f8270");

    PanelContainer _card = null!;
    VBoxContainer _body = null!;
    ScaleSeal _seal = null!;
    Label _title = null!, _sub = null!;
    HBoxContainer _foot = null!;
    JsonElement _data;
    string _stage = "";
    bool _confirming;
    int _step;
    // The choices so far (the choose stage).
    readonly HashSet<int> _feats = new();
    readonly Dictionary<int, int> _skills = new();
    int _aspect = -1, _swapFrom, _swapTo;
    bool _swap;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _card = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -300, OffsetRight = 300, OffsetTop = -280, OffsetBottom = 280,
        };
        _card.AddThemeStyleboxOverride("panel", Styles.Box(Ground, 8, Bronze with { A = 0.85f }, 2, 22, 18, shadow: 24, shadowAlpha: 0.6f));
        AddChild(_card);
        var root = Ui.VBox(10);
        _card.AddChild(root);
        var head = Ui.HBox(14);
        _seal = new ScaleSeal { CustomMinimumSize = new Vector2(64, 76) };
        head.AddChild(_seal);
        var words = Ui.VBox(2);
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _title = Ui.Text(UiLanguage.T("Dragonblood rebirth"), Ui.TextStyle.Title, Bronze, 24);
        _sub = Ui.Text("", Ui.TextStyle.Caption, Dim);
        words.AddChild(_title);
        words.AddChild(_sub);
        head.AddChild(words);
        var close = Ui.Ghost("×", () => Visible = false);
        close.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(close);
        root.AddChild(head);
        root.AddChild(Rule());
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _body = Ui.VBox(8);
        _body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_body);
        root.AddChild(scroll);
        root.AddChild(Rule());
        _foot = Ui.HBox(10);
        root.AddChild(_foot);
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    /// <summary>Asks the server how the rite stands (the window opens when it answers).</summary>
    public void Open() => Session.Request("dragon-rite");

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "dragon-rite" || m.Subject != Session.ControlledId) return;
        _data = JsonDocument.Parse(m.Json).RootElement.Clone();
        string stage = Str(_data, "stage");
        if (stage == "done") { Visible = false; _stage = ""; return; }
        if (stage != _stage) { _confirming = false; _step = 0; _feats.Clear(); _skills.Clear(); _aspect = -1; _swapFrom = _swapTo = 0; _swap = false; }
        _stage = stage;
        Build();
        // A refused finish comes back with the stage and why (J's codes): said in words at the top.
        if (Str(_data, "error") is { Length: > 0 } error)
        {
            var why = Line(ErrorText(error), Ember, 14);
            why.Name = "RiteError";
            _body.AddChild(why);
            _body.MoveChild(why, 0);
            GD.Print($"[rite] refused: {error}");
        }
        Visible = true;
        MoveToFront();
    }

    static string ErrorText(string code) => UiLanguage.T(code switch
    {
        "NotChoosing" => "The rite isn't at the choosing yet.",
        "BadAspect" => "Choose one of the dragon's aspects.",
        "NoRow" => "Your race has no dragonblood form to take.",
        "BadFeats" => "The feats to give back don't match what your old race granted.",
        "BadSkills" => "The skill ranks to give back don't add up.",
        "BadSwap" => "That feat can't be traded for that one.",
        "NotLaid" => "The rebirth couldn't be laid on you; nothing was changed.",
        _ => "The rite refused that step.",
    });

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : 0;
    static IEnumerable<JsonElement> List(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    static Control Rule() => new ColorRect { Color = Bronze with { A = 0.35f }, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };

    static Label Line(string text, Color? color = null, int size = 15, Ui.TextStyle style = Ui.TextStyle.Body)
    {
        var l = Ui.Text(text, style, color ?? Letters, size);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    Button Go(string text, Action pressed, bool ember = false)
    {
        var b = Ui.Button(text, pressed);
        b.CustomMinimumSize = new Vector2(120, 38);
        var edge = ember ? Ember : Bronze;
        b.AddThemeStyleboxOverride("normal", Styles.Box(ember ? Ember with { A = 0.85f } : Ground.Lightened(0.06f), 6, edge, 1, 14, 6));
        b.AddThemeStyleboxOverride("hover", Styles.Box(ember ? Ember.Lightened(0.12f) : Ground.Lightened(0.14f), 6, edge.Lightened(0.3f), 1, 14, 6));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(ember ? Ember.Darkened(0.2f) : Ground.Darkened(0.1f), 6, edge, 1, 14, 6));
        b.AddThemeStyleboxOverride("disabled", Styles.Box(Ground.Lightened(0.03f), 6, Dim with { A = 0.4f }, 1, 14, 6));
        b.AddThemeColorOverride("font_color", ember ? Letters : Bronze.Lightened(0.25f));
        b.AddThemeColorOverride("font_hover_color", Letters);
        b.AddThemeColorOverride("font_disabled_color", Dim with { A = 0.6f });
        return b;
    }

    void Build()
    {
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _foot.GetChildren()) { _foot.RemoveChild(c); c.QueueFree(); }
        switch (_stage)
        {
            case "running": Running(); break;
            case "choose": Choose(); break;
            case "classic": Classic(); break;
            default: Check(); break;
        }
    }

    // ------------------------------------------------------------------ the terms

    static string Term(string code) => UiLanguage.T(code switch
    {
        "pnp" => "Played by the tabletop rules",
        "race" => "Your race can take the rite",
        "humanoid" => "A humanoid",
        "alignment" => "Not evil",
        "int" => "Intelligence 3 or more",
        "scale" => "A metallic dragon scale",
        "gold" => "100 gold pieces",
        "gear" => "Nothing worn or held",
        "once" => "Not reborn before",
        _ => code,
    });

    void Check()
    {
        _sub.Text = UiLanguage.T("The terms of the covenant");
        var checks = List(_data, "checks").ToList();
        bool all = checks.Count > 0 && checks.All(c => c.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True);
        _seal.Lit = all;
        foreach (var c in checks)
        {
            bool ok = c.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
            var row = Ui.HBox(10);
            row.AddChild(Ui.Text(ok ? "✔" : "✘", Ui.TextStyle.Strong, ok ? Bronze : Ember, 17));
            var term = Line(Term(Str(c, "code")), ok ? Letters : Letters with { A = 0.75f });
            term.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(term);
            string need = Str(c, "need");
            if (!ok && need.Length > 0) row.AddChild(Ui.Text(UiLanguage.T(need), Ui.TextStyle.Caption, Ember.Lightened(0.15f), 13));
            _body.AddChild(row);
        }
        _body.AddChild(Rule());
        _body.AddChild(Line(UiLanguage.T("Can't be undone: you are a dragonblood for good. Your size, speed and looks stay those of your birth; some extra feats or skill points from your old race are given back."),
            Ember.Lightened(0.1f), 14));
        int gold = Int(_data, "gold") is > 0 and var g ? g : 100, scales = Int(_data, "scales") is > 0 and var s ? s : 1, hours = Int(_data, "hours") is > 0 and var h ? h : 48;
        _body.AddChild(Line(UiLanguage.F("Price: {0} gold and {1} metallic dragon scale · takes {2} hours (a day's fast, then a day asleep in the egg)", gold, scales, hours), Dim, 13));
        if (_confirming)
        {
            var sure = Line(UiLanguage.T("Begin? Once the price is paid, it isn't returned, even if the rite is broken off."), Letters, 15, Ui.TextStyle.Strong);
            sure.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _foot.AddChild(sure);
            _foot.AddChild(Go(UiLanguage.T("Back"), () => { _confirming = false; Build(); }));
            _foot.AddChild(Go(UiLanguage.T("Begin the rebirth"), () => { _confirming = false; Session.Request("dragon-rite-start"); }, ember: true));
            return;
        }
        _foot.AddChild(Ui.Spacer());
        _foot.AddChild(Go(UiLanguage.T("Cancel"), () => Visible = false));
        var start = Go(UiLanguage.T("Begin the rite"), () => { _confirming = true; Build(); }, ember: true);
        start.Disabled = !all;
        if (!all) start.TooltipText = UiLanguage.T("Meet every term first.");
        start.Name = "RiteStart";
        _foot.AddChild(start);
    }

    void Classic()
    {
        _sub.Text = "";
        _seal.Lit = false;
        _body.AddChild(Line(UiLanguage.T("The classic rules have no rebirth rite: a dragonblood is chosen when the character is made."), Letters));
        _foot.AddChild(Ui.Spacer());
        _foot.AddChild(Go(UiLanguage.T("Close"), () => Visible = false));
    }

    // ------------------------------------------------------------------ the fast and the egg

    void Running()
    {
        _sub.Text = UiLanguage.T("The rite is under way");
        _seal.Lit = true;
        var run = _data.TryGetProperty("running", out var r) ? r : default;
        float fast = r.ValueKind == JsonValueKind.Object ? Int(run, "fast") : 0, sleep = r.ValueKind == JsonValueKind.Object ? Int(run, "sleep") : 0;
        Phase(UiLanguage.T("The fast"), fast, UiLanguage.T("No food or drink, in prayer to the dragon in your blood."));
        Phase(UiLanguage.T("Asleep in the egg"), sleep, UiLanguage.T("Wrapped in a shell of hardened mud, you dream of your new self."));
        _body.AddChild(Rule());
        _body.AddChild(Line(UiLanguage.T("Fighting, moving or putting gear on starts the rite over from the beginning. What was paid isn't returned."), Ember.Lightened(0.1f), 14));
        _foot.AddChild(Ui.Spacer());
        _foot.AddChild(Go(UiLanguage.T("Close"), () => Visible = false));
        _foot.AddChild(Go(UiLanguage.T("Abandon (nothing returned)"), () => Session.Request("dragon-rite-abandon")));
    }

    void Phase(string name, float hours, string what)
    {
        var box = Ui.VBox(4);
        var top = Ui.HBox(8);
        var n = Ui.Text(name, Ui.TextStyle.Strong, Bronze.Lightened(0.2f), 16);
        n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(n);
        top.AddChild(Ui.Text(hours <= 0 ? UiLanguage.T("Not begun") : hours >= 24 ? UiLanguage.T("Done") : UiLanguage.F("{0} / 24 hours", (int)hours), Ui.TextStyle.Caption, Dim, 13));
        box.AddChild(top);
        var bar = new ProgressBar { MinValue = 0, MaxValue = 24, Value = Math.Clamp(hours, 0, 24), ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
        bar.AddThemeStyleboxOverride("background", Styles.Box(new Color(0, 0, 0, 0.35f), 4, Bronze with { A = 0.3f }, 1, 0, 0));
        bar.AddThemeStyleboxOverride("fill", Styles.Box(Bronze, 4, null, 0, 0, 0));
        box.AddChild(bar);
        box.AddChild(Line(what, Dim, 13));
        _body.AddChild(box);
    }

    // ------------------------------------------------------------------ the choices at the end

    void Choose()
    {
        var ch = _data.TryGetProperty("choose", out var c) ? c : default;
        int featDebt = c.ValueKind == JsonValueKind.Object ? Int(ch, "featDebt") : 0, skillDebt = c.ValueKind == JsonValueKind.Object ? Int(ch, "skillDebt") : 0;
        bool owes = featDebt > 0 || skillDebt > 0;
        var steps = new List<string>();
        if (owes) steps.Add("debt");
        steps.Add("aspect");
        steps.Add("swap");
        _step = Math.Clamp(_step, 0, steps.Count - 1);
        _seal.Lit = true;
        _sub.Text = UiLanguage.F("Reborn: step {0} of {1}", _step + 1, steps.Count);
        bool ready = true;
        switch (steps[_step])
        {
            case "debt": ready = Debt(ch, featDebt, skillDebt); break;
            case "aspect": ready = Aspects(ch); break;
            default: Swap(ch); break;
        }
        if (_step > 0) _foot.AddChild(Go(UiLanguage.T("Previous"), () => { _step--; Build(); }));
        _foot.AddChild(Ui.Spacer());
        bool last = _step == steps.Count - 1;
        var next = Go(last ? UiLanguage.T("Finish") : UiLanguage.T("Next"), () =>
        {
            if (!last) { _step++; Build(); return; }
            Session.Request("dragon-rite-finish", new
            {
                feats = _feats.ToArray(), skills = _skills.Where(s => s.Value > 0).Select(s => new { skill = s.Key, ranks = s.Value }).ToArray(),
                aspect = _aspect, swapFrom = _swap ? _swapFrom : 0, swapTo = _swap ? _swapTo : 0,
            });
        }, ember: last);
        next.Disabled = !ready;
        next.Name = "RiteNext";
        _foot.AddChild(next);
    }

    bool Debt(JsonElement ch, int featDebt, int skillDebt)
    {
        _body.AddChild(Line(UiLanguage.T("Give back what your old race granted"), Bronze.Lightened(0.2f), 17, Ui.TextStyle.Strong));
        _body.AddChild(Line(UiLanguage.T("A dragonblood doesn't keep the extra feat or skill points of the race it was born to. Choose what goes."), Dim, 13));
        int feats = _feats.Count, ranks = _skills.Values.Sum();
        if (featDebt > 0)
        {
            _body.AddChild(Line(UiLanguage.F("Feats to give back: {0} / {1}", feats, featDebt), feats == featDebt ? Bronze : Ember.Lightened(0.15f), 14, Ui.TextStyle.Strong));
            foreach (var f in List(ch, "feats"))
            {
                int id = Int(f, "feat");
                var box = new CheckBox { Text = Str(f, "name"), ButtonPressed = _feats.Contains(id), FocusMode = FocusModeEnum.None };
                box.Disabled = !box.ButtonPressed && feats >= featDebt;
                box.AddThemeColorOverride("font_color", Letters);
                box.Toggled += on => { if (on) _feats.Add(id); else _feats.Remove(id); Build(); };
                _body.AddChild(box);
            }
        }
        if (skillDebt > 0)
        {
            _body.AddChild(Line(UiLanguage.F("Skill points to give back: {0} / {1}", ranks, skillDebt), ranks == skillDebt ? Bronze : Ember.Lightened(0.15f), 14, Ui.TextStyle.Strong));
            foreach (var s in List(ch, "skills"))
            {
                int id = Int(s, "skill"), have = Int(s, "ranks");
                var row = Ui.HBox(8);
                var name = Line(UiLanguage.F("{0} (rank {1})", Str(s, "name"), have));
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(name);
                int taken = _skills.GetValueOrDefault(id);
                var less = Go("−", () => { _skills[id] = taken - 1; Build(); });
                less.CustomMinimumSize = new Vector2(36, 30);
                less.Disabled = taken <= 0;
                var more = Go("+", () => { _skills[id] = taken + 1; Build(); });
                more.CustomMinimumSize = new Vector2(36, 30);
                more.Disabled = taken >= have || ranks >= skillDebt;
                row.AddChild(less);
                row.AddChild(Ui.Text(taken.ToString(), Ui.TextStyle.Strong, Letters, 15));
                row.AddChild(more);
                _body.AddChild(row);
            }
        }
        return feats == featDebt && ranks == skillDebt;
    }

    bool Aspects(JsonElement ch)
    {
        _body.AddChild(Line(UiLanguage.T("Choose your dragon aspect"), Bronze.Lightened(0.2f), 17, Ui.TextStyle.Strong));
        _body.AddChild(Line(UiLanguage.T("It can't be changed once chosen."), Ember.Lightened(0.1f), 13));
        var group = new ButtonGroup();
        foreach (var a in List(ch, "aspects"))
        {
            int id = Int(a, "id");
            var card = new Button { ToggleMode = true, ButtonGroup = group, ButtonPressed = id == _aspect, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 54), Name = "RiteAspect" };
            bool on = id == _aspect;
            card.AddThemeStyleboxOverride("normal", Styles.Box(on ? Bronze with { A = 0.22f } : Ground.Lightened(0.05f), 6, on ? Bronze : Bronze with { A = 0.3f }, 1, 12, 6));
            card.AddThemeStyleboxOverride("hover", Styles.Box(Ground.Lightened(0.12f), 6, Bronze, 1, 12, 6));
            card.AddThemeStyleboxOverride("pressed", Styles.Box(Bronze with { A = 0.22f }, 6, Bronze, 1, 12, 6));
            var words = Ui.VBox(0);
            words.MouseFilter = MouseFilterEnum.Ignore;
            words.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            words.OffsetLeft = 12; words.OffsetRight = -12; words.OffsetTop = 6;
            words.AddChild(Ui.Text(Str(a, "name"), Ui.TextStyle.Strong, on ? Bronze.Lightened(0.3f) : Letters, 15));
            var d = Ui.Text(Str(a, "desc"), Ui.TextStyle.Caption, Dim, 12);
            d.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            words.AddChild(d);
            card.AddChild(words);
            card.TooltipText = Str(a, "desc");
            card.Pressed += () => { _aspect = id; Build(); };
            _body.AddChild(card);
        }
        return _aspect >= 0;
    }

    void Swap(JsonElement ch)
    {
        _body.AddChild(Line(UiLanguage.T("Trade a feat (optional)"), Bronze.Lightened(0.2f), 17, Ui.TextStyle.Strong));
        _body.AddChild(Line(UiLanguage.T("You may trade one feat you have for a 1st-level feat that asks for draconic blood."), Dim, 13));
        var toggle = new CheckBox { Text = UiLanguage.T("Trade one feat"), ButtonPressed = _swap, FocusMode = FocusModeEnum.None };
        toggle.AddThemeColorOverride("font_color", Letters);
        toggle.Toggled += on => { _swap = on; Build(); };
        _body.AddChild(toggle);
        if (!_swap) return;
        OptionButton Pick(string label, IEnumerable<JsonElement> rows, int chosen, Action<int> set)
        {
            _body.AddChild(Line(label, Dim, 13));
            var o = new OptionButton { FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            o.AddItem(UiLanguage.T("(choose)"), 0);
            foreach (var r in rows) o.AddItem(Str(r, "name"), Int(r, "feat"));
            for (int i = 0; i < o.ItemCount; i++) if (o.GetItemId(i) == chosen) o.Select(i);
            o.ItemSelected += i => set(o.GetItemId((int)i));
            _body.AddChild(o);
            return o;
        }
        Pick(UiLanguage.T("Give up"), List(ch, "swapFrom"), _swapFrom, v => _swapFrom = v);
        Pick(UiLanguage.T("Take instead"), List(ch, "swapTo"), _swapTo, v => _swapTo = v);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }

    /// <summary>The metallic dragon scale the covenant is sealed with: dull bronze until every term is met, then it glows.</summary>
    public partial class ScaleSeal : Control
    {
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var s = Size;
            var c = new Vector2(s.X / 2, s.Y * 0.46f);
            float w = s.X * 0.44f, h = s.Y * 0.46f;
            // A scale: round shoulders, coming to a point below.
            var pts = new List<Vector2>();
            for (int i = 0; i <= 20; i++)
            {
                float a = Mathf.Pi + i / 20f * Mathf.Pi;
                pts.Add(c + new Vector2(MathF.Cos(a) * w, MathF.Sin(a) * h * 0.7f));
            }
            pts.Add(c + new Vector2(w * 0.55f, h * 0.55f));
            pts.Add(c + new Vector2(0, h * 1.05f));
            pts.Add(c + new Vector2(-w * 0.55f, h * 0.55f));
            var metal = _lit ? new Color("d9a75a") : new Color("7a5a33");
            if (_lit) DrawCircle(c + new Vector2(0, h * 0.15f), w * 1.25f, new Color(0.85f, 0.55f, 0.2f, 0.18f));
            DrawColoredPolygon(pts.ToArray(), metal);
            // the ridge down its middle and the growth lines across it
            DrawLine(c + new Vector2(0, -h * 0.62f), c + new Vector2(0, h * 0.95f), metal.Lightened(0.35f), 2f, true);
            for (int k = 1; k <= 3; k++)
            {
                float r = k / 4f;
                DrawArc(c + new Vector2(0, h * 0.9f), h * (0.55f + r), Mathf.Pi * 1.18f, Mathf.Pi * 1.82f, 18, metal.Darkened(0.3f) with { A = 0.7f }, 1.2f, true);
            }
            DrawPolyline([.. pts, pts[0]], metal.Darkened(0.45f), 1.6f, true);
            // a glint on the upper left
            DrawArc(c + new Vector2(-w * 0.15f, -h * 0.1f), w * 0.55f, Mathf.Pi * 1.1f, Mathf.Pi * 1.45f, 10, new Color(1, 0.95f, 0.8f, _lit ? 0.8f : 0.3f), 2f, true);
        }
    }
}
