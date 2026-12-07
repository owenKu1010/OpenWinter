using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Shapechanging the engine's way (A7, request 659 J4; 暫存/A7-變身介面協定.md), in place of PRC8's prc_shift_convo and
/// prc_chngshp_conv: every way this character changes shape (wild shape, elemental, shifter, changeling…) as tabs with
/// uses left; the forms of the chosen one, filtered by type and size, the ones not allowed yet greyed with why; the form's
/// numbers; change, learn a creature on the map, forget one learned; ten quick slots; turn back. Every request answers
/// with shift-state; the server sends it unasked when a shape feat or a taken-over PRC conversation opens it, so a
/// shift-state opens the window when it is shut.
/// </summary>
public partial class ShapeWindow : UiTheme.Window
{
    public sealed record Profile(string Id, string Name, int UsesLeft, int UsesMax, string Action, bool CanLearn, bool GearChoice);
    public sealed record Form(string Id, string Name, string Portrait, string Type, string Size, int Hd, int Str, int Dex, int Con, int NatAc,
        string Attacks, IReadOnlyList<string> Specials, bool Ok, string Why, bool Learned);
    public sealed record Current(string Form, string Name, string Profile, int Seconds);

    /// <summary>The character has a way to change shape (learned from a quiet shift-list once its abilities came); the
    /// class panel's Shapechange button shows then.</summary>
    public static bool HasShapes { get; private set; }
    public static event Action? ShapesChanged;
    public static ShapeWindow? Instance { get; private set; }
    bool _probing, _probed;

    ClientSession _session = null!;
    Interaction? _interaction;
    List<Profile> _profiles = [];
    string _profile = "";
    Current? _current;
    List<Form> _forms = [];
    List<string> _quick = [];
    string _selected = "", _search = "", _type = "", _size = "";
    bool _meld = true;

    HBoxContainer _tabs = null!, _currentBar = null!, _filters = null!, _slots = null!;
    VBoxContainer _rows = null!, _detail = null!;
    Label _empty = null!;

    public static ShapeWindow Create(ClientSession session, Interaction? interaction)
    {
        var w = Create<ShapeWindow>(UiLanguage.T("Shapechange"), new Vector2(900, 620), "party");
        w._session = session;
        w._interaction = interaction;
        w.MinSize = new Vector2(700, 420);
        w.MaxSize = new Vector2(1600, 1200);
        w.AddResizeHandle();
        w._tabs = Ui.HBox(Palette.Space1);
        w.Body.AddChild(w._tabs);
        w._currentBar = Ui.HBox(Palette.Space2);
        w.Body.AddChild(w._currentBar);
        w._filters = Ui.HBox(Palette.Space1);
        w.Body.AddChild(w._filters);
        w._empty = Ui.Text(UiLanguage.T("You have no way to change your shape."), Ui.TextStyle.Secondary);
        w._empty.Visible = false;
        w.Body.AddChild(w._empty);
        var split = Ui.HBox(Palette.Space3);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(300, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        split.AddChild(scroll);
        var right = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._detail = Ui.VBox(Palette.Space2);
        w._detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.AddChild(w._detail);
        split.AddChild(right);
        w.Body.AddChild(split);
        w.Body.AddChild(Ui.Text(UiLanguage.T("Quick slots: pick a form, then click a slot to put it there; right-click a slot to clear it."), Ui.TextStyle.Caption, Palette.TextMuted));
        w._slots = Ui.HBox(Palette.Space1);
        w.Body.AddChild(w._slots);
        w.Visible = false;
        Instance = w;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    /// <summary>Ask for the state (a class-panel button); the answer opens the window.</summary>
    public void Open(string? profile = null) => _session.Request("shift-list", profile is { Length: > 0 } ? new { profile } : new { });

    void Send(string request, object body) => _session.Request(request, body);

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "abilities" && !_probed && m.Subject == _session.ControlledId)
        {
            // Once: ask without opening, to know whether the class panel gets a Shapechange button.
            _probed = _probing = true;
            _session.Request("shift-list", new { });
            return;
        }
        if (m.Kind != "shift-state") return;
        using var doc = JsonDocument.Parse(m.Json);
        Read(doc.RootElement);
        bool has = _profiles.Count > 0 && _profile.Length > 0;
        if (has != HasShapes) { HasShapes = has; ShapesChanged?.Invoke(); }
        if (_probing) { _probing = false; return; }
        Fill();
        if (!Visible) { Visible = true; WindowStack.Activate(this); }
    }

    static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : 0;
    static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;

    void Read(JsonElement r)
    {
        _profiles = r.TryGetProperty("profiles", out var ps) && ps.ValueKind == JsonValueKind.Array
            ? ps.EnumerateArray().Select(p => new Profile(S(p, "id"), S(p, "name"), I(p, "usesLeft"), I(p, "usesMax"), S(p, "action"), B(p, "canLearn"), B(p, "gearChoice"))).ToList() : [];
        _profile = S(r, "profile");
        _current = r.TryGetProperty("current", out var c) && c.ValueKind == JsonValueKind.Object ? new Current(S(c, "form"), S(c, "name"), S(c, "profile"), I(c, "seconds")) : null;
        _forms = r.TryGetProperty("forms", out var fs) && fs.ValueKind == JsonValueKind.Array
            ? fs.EnumerateArray().Select(f => new Form(S(f, "form"), S(f, "name"), S(f, "portrait"), S(f, "type"), S(f, "size"), I(f, "hd"),
                I(f, "str"), I(f, "dex"), I(f, "con"), I(f, "natAC"), S(f, "attacks"),
                f.TryGetProperty("specials", out var sp) && sp.ValueKind == JsonValueKind.Array ? sp.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [],
                B(f, "ok"), S(f, "why"), B(f, "learned"))).ToList() : [];
        _quick = r.TryGetProperty("quick", out var q) && q.ValueKind == JsonValueKind.Array ? q.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        if (!_forms.Any(f => f.Id == _selected)) _selected = _forms.FirstOrDefault(f => f.Ok)?.Id ?? _forms.FirstOrDefault()?.Id ?? "";
        if (_type.Length > 0 && !_forms.Any(f => f.Type == _type)) _type = "";
        if (_size.Length > 0 && !_forms.Any(f => f.Size == _size)) _size = "";
    }

    Profile? Chosen => _profiles.FirstOrDefault(p => p.Id == _profile);

    static string Uses(Profile p) => p.UsesMax < 0 ? UiLanguage.T("unlimited") : UiLanguage.F("{0}/{1} left", p.UsesLeft, p.UsesMax);

    void Fill()
    {
        Clear(_tabs); Clear(_currentBar); Clear(_filters); Clear(_rows); Clear(_detail); Clear(_slots);
        bool none = _profile.Length == 0;
        _empty.Visible = none;
        foreach (var p in _profiles)
        {
            var b = new Button { Text = $"{p.Name}  ·  {Uses(p)}", ToggleMode = true, ButtonPressed = p.Id == _profile, FocusMode = FocusModeEnum.None, Name = "Profile_" + p.Id };
            string id = p.Id;
            b.Pressed += () => { if (id != _profile) Open(id); };
            _tabs.AddChild(b);
        }
        if (_current is { } cur)
        {
            string time = cur.Seconds > 0 ? UiLanguage.F("{0} min left", Math.Max(1, (cur.Seconds + 59) / 60)) : UiLanguage.T("until you turn back");
            _currentBar.AddChild(Ui.Text(UiLanguage.F("Now: {0} ({1})", cur.Name, time), Ui.TextStyle.Strong, Palette.Accent));
            _currentBar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var back = Ui.Primary(UiLanguage.T("Turn back"), () => Send("shift-back", new { }));
            back.Name = "ShiftBack";
            _currentBar.AddChild(back);
        }
        _currentBar.Visible = _current != null;
        if (none) return;

        var find = new LineEdit { PlaceholderText = UiLanguage.T("Search"), ClearButtonEnabled = true, Text = _search, CustomMinimumSize = new Vector2(180, 0), Name = "ShapeSearch" };
        find.TextChanged += t => { _search = t.Trim(); FillList(); };
        _filters.AddChild(find);
        _filters.AddChild(Choice(UiLanguage.T("All types"), _forms.Select(f => f.Type), _type, v => { _type = v; FillList(); }));
        _filters.AddChild(Choice(UiLanguage.T("All sizes"), _forms.Select(f => f.Size), _size, v => { _size = v; FillList(); }));
        if (Chosen is { CanLearn: true } && _interaction != null)
        {
            _filters.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var learn = Ui.Ghost(UiLanguage.T("Learn a creature…"), LearnFromMap);
            learn.Name = "ShiftLearn";
            learn.TooltipText = UiLanguage.T("Click a creature you can see to remember its shape.");
            _filters.AddChild(learn);
        }
        FillList();
        for (int i = 0; i < 10; i++) _slots.AddChild(Slot(i));
    }

    static void Clear(Node n) { foreach (var c in n.GetChildren()) c.QueueFree(); }

    OptionButton Choice(string all, IEnumerable<string> values, string now, Action<string> chosen)
    {
        var o = new OptionButton { FocusMode = FocusModeEnum.None };
        var list = values.Where(v => v.Length > 0).Distinct().OrderBy(v => v, StringComparer.CurrentCulture).ToList();
        o.AddItem(all);
        foreach (var v in list) o.AddItem(v);
        o.Selected = now.Length == 0 ? 0 : list.IndexOf(now) + 1;
        o.ItemSelected += i => chosen(i == 0 ? "" : list[(int)i - 1]);
        return o;
    }

    void FillList()
    {
        Clear(_rows);
        var shown = _forms.Where(f => (_type.Length == 0 || f.Type == _type) && (_size.Length == 0 || f.Size == _size)
            && (_search.Length == 0 || f.Name.Contains(_search, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var f in shown)
        {
            var b = new Button { Text = f.Name + (f.Learned ? "  ✦" : ""), ToggleMode = true, ButtonPressed = f.Id == _selected, Alignment = HorizontalAlignment.Left,
                FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Form_" + f.Id };
            b.TooltipText = f.Ok ? $"{f.Type} · {f.Size} · HD {f.Hd}" : f.Why;
            if (!f.Ok) b.Modulate = new Color(1, 1, 1, 0.5f);
            string id = f.Id;
            b.Pressed += () => { _selected = id; FillList(); };
            _rows.AddChild(b);
        }
        if (shown.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T(_forms.Count == 0 ? "No forms yet." : "Nothing matches."), Ui.TextStyle.Secondary));
        Detail();
    }

    void Detail()
    {
        Clear(_detail);
        if (_forms.FirstOrDefault(f => f.Id == _selected) is not { } f) return;
        var head = Ui.HBox(Palette.Space2);
        if (f.Portrait.Length > 0 && Portrait(f.Portrait) is { } tex)
            head.AddChild(new TextureRect { Texture = tex, CustomMinimumSize = new Vector2(80, 100), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
        var words = Ui.VBox(2);
        words.AddChild(Ui.Text(f.Name, Ui.TextStyle.Title));
        words.AddChild(Ui.Text(string.Join("  ·  ", new[] { f.Type, f.Size, UiLanguage.F("HD {0}", f.Hd) }.Where(x => x.Length > 0)), Ui.TextStyle.Caption, Palette.TextSecondary));
        if (!f.Ok && f.Why.Length > 0) words.AddChild(Ui.Text(f.Why, Ui.TextStyle.Caption, Palette.Danger));
        head.AddChild(words);
        _detail.AddChild(head);
        var stats = Ui.HBox(Palette.Space3);
        foreach (var (k, v) in new[] { ("STR", f.Str), ("DEX", f.Dex), ("CON", f.Con), ("Natural AC", f.NatAc) })
            stats.AddChild(Chip.Create($"{UiLanguage.T(k)} {(k == "Natural AC" ? "+" : "")}{v}", Palette.TextSecondary));
        _detail.AddChild(stats);
        if (f.Attacks.Length > 0) _detail.AddChild(Ui.Text(UiLanguage.F("Attacks: {0}", f.Attacks), Ui.TextStyle.Body));
        if (f.Specials.Count > 0) _detail.AddChild(Ui.Text(UiLanguage.F("Special: {0}", string.Join("、", f.Specials)), Ui.TextStyle.Body));
        var p = Chosen;
        if (p is { GearChoice: true })
        {
            var gear = new CheckBox { Text = UiLanguage.T("Gear melds into the new form"), ButtonPressed = _meld, FocusMode = FocusModeEnum.None };
            gear.TooltipText = UiLanguage.T("Off: what you wear stays on, if the new form can wear it.");
            gear.Toggled += t => _meld = t;
            _detail.AddChild(gear);
        }
        var row = Ui.HBox(Palette.Space2);
        bool usesLeft = p == null || p.UsesMax < 0 || p.UsesLeft > 0;
        var go = Ui.Primary(UiLanguage.T("Change shape"), () =>
        {
            if (p is { GearChoice: true }) Send("shift-do", new { profile = _profile, form = f.Id, gear = _meld ? "meld" : "keep" });
            else Send("shift-do", new { profile = _profile, form = f.Id });
        });
        go.Name = "ShiftDo";
        go.Disabled = !f.Ok || !usesLeft;
        if (!usesLeft) go.TooltipText = UiLanguage.T("No uses left before resting.");
        row.AddChild(go);
        if (f.Learned)
        {
            var forget = Ui.Ghost(UiLanguage.T("Forget"), () =>
                Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Forget this shape?"), UiLanguage.F("{0} leaves your list; learn it again from a creature you see.", f.Name),
                    UiLanguage.T("Forget"), () => Send("shift-forget", new { profile = _profile, form = f.Id }), danger: true));
            forget.Name = "ShiftForget";
            row.AddChild(forget);
        }
        _detail.AddChild(row);
    }

    Control Slot(int i)
    {
        string form = i < _quick.Count ? _quick[i] : "";
        string name = form.Length == 0 ? "" : _forms.FirstOrDefault(f => f.Id == form)?.Name ?? form;
        var b = new Button { Text = $"{(i + 1) % 10}  {(name.Length > 0 ? name : "—")}", CustomMinimumSize = new Vector2(80, 32), SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true, FocusMode = FocusModeEnum.None, Name = "Quick" + i, TooltipText = name.Length > 0 ? name : UiLanguage.T("Empty slot") };
        b.Pressed += () => { if (_selected.Length > 0) Send("shift-quick", new { profile = _profile, slot = i, form = _selected }); };
        b.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } && form.Length > 0)
                Send("shift-quick", new { profile = _profile, slot = i, form = "" });
        };
        return b;
    }

    void LearnFromMap()
    {
        if (_interaction == null) return;
        Visible = false;
        _interaction.Targeting = (target, _) =>
        {
            _interaction.Targeting = null;
            if (target != null) Send("shift-learn", new { profile = _profile, target = target.ObjectId });
            Visible = true;
        };
    }

    Texture2D? Portrait(string resref)
    {
        if (_session.Content is not { } content) return null;
        foreach (var size in new[] { "m", "l", "h", "s" })
            if (content.Textures.Get(resref + size) is { } tex) return tex.Texture;
        return null;
    }
}
