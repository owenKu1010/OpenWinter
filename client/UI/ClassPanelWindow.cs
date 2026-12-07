using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The class panel: what the player's classes have to show (the dragonkith's dragon, the metamagic waiting on the next spell,
/// uses left, switches), as the server describes it (OpenWinter.Game.Rules.ClassPanels): groups of rows of six kinds. The window
/// draws every class the same way; buttons and switches use the feat through the same path as the action bar, so sub-options
/// and targets are asked for as usual.
/// </summary>
public partial class ClassPanelWindow : UiTheme.Window
{
    public sealed record Row(string Kind, string Label, string Value, string[] Args, int Current, int Max, double Until, bool On,
        int Feat, int Sub, string Disabled, string[] Items, string Severity)
    {
        /// <summary>For a list row: the object each item stands for (0 for none); a click on that item selects it.</summary>
        public uint[] Objects { get; init; } = [];
        /// <summary>For an action row: the object the feat is used on (0: asks for a target as the action bar would).</summary>
        public uint Target { get; init; }
        /// <summary>For an action row: the spot the feat is used at ([x, y, z]; empty for none).</summary>
        public float[] At { get; init; } = [];
        /// <summary>What a press does instead of using the feat (a status-channel row with its own number, aim or act).</summary>
        public Action? Press { get; init; }
        /// <summary>For an action row: a number for the feat's script (use-feat's "arg"; 0: none).</summary>
        public int Arg { get; init; }
        /// <summary>The sub a quickbar slot dragged from the row keeps (-1: <see cref="Sub"/>).</summary>
        public int DragSub { get; init; } = -1;
        public bool NoDrag { get; init; }
    }
    public sealed record Group(string Id, string Title, Row[] Rows)
    {
        /// <summary>The class's emblem: a texture resref from the game's art (the class icon, or its first feat's); "" for none.</summary>
        public string Icon { get; init; } = "";
        /// <summary>What kind of class it is (arcane, divine, finesse, martial; "" for none): tints the seal and the line after the title.</summary>
        public string Tone { get; init; } = "";
    }

    /// <summary>
    /// The notify that carries the panel, and the request that asks for it (OpenWinter.Game.Rules.ClassPanelFeed): once asked,
    /// the server sends it again whenever it changes. It moves to the status channel once that can carry the panel's rows whole.
    /// </summary>
    public const string NotifyKind = "class-panel";

    public AbilityUser? User;
    public AbilityBook? Book;
    /// <summary>Selects an object (a savant aboleth's thrall in its list), as clicking it in the world would.</summary>
    public Action<uint>? SelectObject;
    /// <summary>The groups last received (empty when the character has nothing to show).</summary>
    public IReadOnlyList<Group> Groups => [.. _groups, .. _extra];
    /// <summary>Fired when the groups change (the action bar shows its button only when there is something to open).</summary>
    public event Action? Changed;
    /// <summary>Asks the server for the panel and to keep sending it as it changes (set by whoever knows the request).</summary>
    public Action? Poll;

    Group[] _groups = [];
    /// <summary>The groups the status channel sends (ForkStatus rows with a group), after the class groups.</summary>
    Group[] _extra = [];
    string _raw = "";
    double _serverTime, _elapsed;
    VBoxContainer _list = null!;
    ScrollContainer _scroll = null!;
    float _fitted;
    readonly List<(Label Label, double Until)> _timers = new();
    bool _emblemMissing;

    public static ClassPanelWindow Create()
    {
        var w = Create<ClassPanelWindow>("Class abilities", new Vector2(460, 560), "feat");
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space2);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        w._scroll = scroll;
        w.Body.AddChild(scroll);
        // Drag the bottom-right corner to resize; the －／＋ buttons draw the whole panel smaller or larger. Both are remembered.
        w.MinSize = new Vector2(360, 240);
        w.MaxSize = new Vector2(1200, 1400);
        w.AddResizeHandle();
        w.Rebuild();
        w.CallDeferred(MethodName.FitHeight);
        return w;
    }

    /// <summary>
    /// A panel that is shorter than the window shrinks the window to it (a class with one small block no longer sits in a tall empty
    /// box). Only while the player has not resized it: it follows the size it set itself, or the default height.
    /// </summary>
    void FitHeight()
    {
        if (_scroll == null || !IsInsideTree()) return;
        if (_fitted > 0 && Mathf.Abs(Size.Y - _fitted) > 1f) return;                 // the player resized it
        if (_fitted == 0 && Mathf.Abs(Size.Y - 560) > 1f) return;                    // a saved size from the player
        float chrome = Size.Y - _scroll.Size.Y;
        float want = Math.Clamp(_list.GetCombinedMinimumSize().Y + chrome + 8, 240, 560);
        if (Mathf.Abs(want - Size.Y) < 1f) { _fitted = Size.Y; return; }
        ResizeTo(new Vector2(Size.X, want));
        _fitted = want;
    }


    uint _askedFor;
    double _askAgain;

    /// <summary>
    /// Asks the server for the panel once the controlled character is known (and again when control moves to another one), whichever
    /// interface is up; the action bar used to be the only one that asked, so the classic interface never got a panel in a real game.
    /// Asks again every few seconds until the first answer, in case the first request came before the character was in the world.
    /// </summary>
    void AskWhenKnown(double delta)
    {
        var session = User?.Session;
        if (session == null || Poll == null || (session.Controlled?.DisplayName ?? "").Length == 0) return;
        uint id = session.ControlledId;
        _askAgain -= delta;
        if (id != _askedFor) { _askedFor = id; _askAgain = 5; _raw = ""; Poll(); }
        else if (_raw.Length == 0 && _askAgain <= 0) { _askAgain = 5; Poll(); }
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Poll?.Invoke();
        if (_emblemMissing) Rebuild();   // built before the game's art was there
        Visible = true;
    }

    /// <summary>Takes the panel as the server sends it: { time, groups: [{ id, title, rows: [...] }] }.</summary>
    public void Receive(JsonElement data)
    {
        _serverTime = data.TryGetProperty("time", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : 0;
        _elapsed = 0;
        string raw = data.TryGetProperty("groups", out var gs) ? gs.GetRawText() : "[]";
        if (raw == _raw) { RetimeOnly(); return; }
        _raw = raw;
        _groups = Parse(gs);
        Rebuild();
        CallDeferred(MethodName.FitHeight);
        Changed?.Invoke();
    }

    /// <summary>Takes the status channel's rows that carry a group; each group is shown after the class groups, its timers counted from now.</summary>
    public void SetStatusGroups(IReadOnlyList<StatusEntry> rows, Action<StatusEntry> press)
    {
        double clock = _serverTime + _elapsed;
        var extra = rows.GroupBy(r => r.Group).Select(g => new Group(g.Key, g.First().GroupName.Length > 0 ? g.First().GroupName : g.Key,
            g.Select(r => r.ToPanelRow(clock) with { Press = r.Feat >= 0 || r.Act.Length > 0 ? () => press(r) : null }).ToArray())).ToArray();
        if (extra.Length == 0 && _extra.Length == 0) return;
        _extra = extra;
        Rebuild();
        Changed?.Invoke();
    }

    public static Group[] Parse(JsonElement groups)
    {
        if (groups.ValueKind != JsonValueKind.Array) return [];
        static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static int I(JsonElement e, string k, int d = 0) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : d;
        static string[] A(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : x.ToString()).ToArray() : [];
        return groups.EnumerateArray().Select(g => new Group(S(g, "id"), S(g, "title"),
            g.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array
                ? rows.EnumerateArray().Select(r => new Row(S(r, "kind"), S(r, "label"), S(r, "value"), A(r, "args"), I(r, "current"), I(r, "max"),
                    r.TryGetProperty("until", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : 0,
                    r.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True, I(r, "feat", -1), I(r, "sub", -1),
                    S(r, "disabled"), A(r, "items"), S(r, "severity"))
                {
                    Objects = r.TryGetProperty("objects", out var o) && o.ValueKind == JsonValueKind.Array
                        ? o.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number ? x.GetUInt32() : 0u).ToArray() : [],
                    Target = r.TryGetProperty("target", out var tg) && tg.ValueKind == JsonValueKind.Number ? tg.GetUInt32() : 0,
                    Arg = I(r, "arg"),
                    DragSub = I(r, "dragSub", -1),
                    NoDrag = r.TryGetProperty("noDrag", out var nd) && nd.ValueKind == JsonValueKind.True,
                    At = r.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Array && at.GetArrayLength() == 3
                        ? at.EnumerateArray().Select(x => x.GetSingle()).ToArray() : [],
                }).ToArray()
                : []) { Icon = S(g, "icon"), Tone = S(g, "tone") }).ToArray();
    }

    /// <summary>A key with its {0}, {1} filled; the key is translated, the arguments are shown as they came.</summary>
    public static string Fill(string key, string[] args)
    {
        string text = UiLanguage.T(key);
        if (args.Length == 0 || !text.Contains('{')) return text;
        try { return string.Format(text, args.Cast<object>().ToArray()); }
        catch (FormatException) { return text; }
    }

    /// <summary>Seconds as the panel shows them: "45 s", "3:07", "1:02:30".</summary>
    public static string Countdown(double seconds)
    {
        int s = (int)Math.Ceiling(Math.Max(0, seconds));
        return s < 60 ? UiLanguage.F("{0} s", s) : s < 3600 ? $"{s / 60}:{s % 60:00}" : $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
    }

    static Color Tint(string severity) => severity switch
    {
        "good" => Palette.Success, "warning" => Palette.Warning, "bad" => Palette.Danger, _ => Palette.Text,
    };

    void RetimeOnly() { foreach (var (label, until) in _timers) label.Text = Countdown(until - _serverTime); }

    void Rebuild()
    {
        _timers.Clear();
        _emblemMissing = false;
        foreach (var child in _list.GetChildren()) { _list.RemoveChild(child); child.QueueFree(); }
        if (_groups.Length == 0 && _extra.Length == 0)
        {
            _list.AddChild(Wrapped(UiLanguage.T("Your classes have nothing to show here yet. A class panel appears as soon as you take a class that has one."), Palette.TextMuted));
            return;
        }
        bool first = true;
        foreach (var g in Groups)
        {
            // Rows of one class sit close; a class from the next starts after a clear gap (spacing groups, not boxes).
            if (!first) _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, Palette.Space1), MouseFilter = MouseFilterEnum.Ignore });
            first = false;
            if (g.Id.StartsWith("locked:"))
            {
                // A class of yours whose panel has nothing to show yet: greyed, with what it is waiting for.
                var locked = Ui.VBox(Palette.Space1);
                locked.Modulate = new Color(1, 1, 1, 0.55f);
                locked.AddChild(GroupHeader(UiLanguage.T(g.Title), g.Icon, g.Tone));
                foreach (var r in g.Rows)
                    locked.AddChild(Wrapped("🔒 " + (r.Label == "Locked" ? "" : UiLanguage.T(r.Label) + "：") + UiLanguage.T(r.Value), Palette.TextMuted));
                _list.AddChild(locked);
                continue;
            }
            _list.AddChild(GroupHeader(UiLanguage.T(g.Title), g.Icon, g.Tone));
            if (g.Id == "class:lycanthrope" && LycanBlock(g) is { } lycan) _list.AddChild(lycan);
            foreach (var row in g.Rows) if (!(g.Id == "class:lycanthrope" && LycanHidden(row))) _list.AddChild(Draw(row));
        }
    }

    // The lycanthrope's group draws its forms as medallions (LycanForms) instead of the form, moon and three button rows.
    static readonly string[] LycanForm = ["Human form", "Hybrid form", "Animal form"];
    static bool LycanHidden(Row r) => r.Label is "Form" or "Moon" or "Control Shape" or "Animal" || r.Label.StartsWith("Traits ") || (r.Kind == "action" && LycanForm.Contains(r.Label));

    Control? LycanBlock(Group g)
    {
        var form = g.Rows.FirstOrDefault(r => r.Label == "Form"); var moon = g.Rows.FirstOrDefault(r => r.Label == "Moon");
        if (form == null || moon == null) return null;
        int current = Math.Max(0, Array.IndexOf(LycanForm, form.Value));
        int phase = Math.Max(0, Array.IndexOf(MoonDial.PhaseNames, moon.Value));
        var control = g.Rows.FirstOrDefault(r => r.Label == "Control Shape");
        string?[] checks = new string?[3]; string?[] reasons = new string?[3]; Action?[] press = new Action?[3];
        for (int i = 0; i < 3; i++)
        {
            var row = g.Rows.FirstOrDefault(r => r.Kind == "action" && r.Label == LycanForm[i]);
            if (row == null) continue;
            reasons[i] = row.Disabled;
            press[i] = () => Use(row);
        }
        // The server sends the three numbers as the Control Shape row's args (hybrid, animal, human); none at all for a born lycanthrope.
        if (control != null && control.Args.Length == 3)
        {
            (checks[0], checks[1], checks[2]) = ("DC " + control.Args[2], "DC " + control.Args[0], "DC " + control.Args[1]);
        }
        else checks[0] = checks[1] = checks[2] = UiLanguage.T("at will");
        checks[current] = "";
        var traits = LycanForm.Select(f => g.Rows.FirstOrDefault(r => r.Label == "Traits " + f)?.Args ?? []).ToArray();
        var theme = LycanForms.ThemeOf(g.Rows.FirstOrDefault(r => r.Label == "Animal")?.Value ?? "");
        return new LycanForms(current, moon.Severity == "bad", phase, moon.Value, checks, reasons, press, theme, traits);
    }

    /// <summary>A class's heading: the display face in the bright accent at a readable size, with a hairline after it (the shared section label is too small to carry a class).</summary>
    /// <summary>The colour of a class's kind, from the game's own colours: spells of the arcane are blue, the divine gold, the martial red, the nimble green.</summary>
    static Color ToneColor(string tone) => tone switch
    {
        "arcane" => Palette.Magic, "divine" => Palette.AccentBright, "martial" => Palette.HealthBright, "finesse" => Palette.Success, _ => Palette.AccentDim,
    };

    Control GroupHeader(string title, string icon, string tone = "")
    {
        var toneColor = ToneColor(tone);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        // The class's emblem, framed like a seal on a character sheet; the game's own icon, so each class is known at a glance.
        if (CharGen.ChargenModel.Icon(User?.Session.Content, icon) is { } tex)
        {
            var seal = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            seal.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = Palette.Bg1, BorderColor = toneColor, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6,
                CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1,
                BorderWidthBottom = 1, ContentMarginLeft = 2, ContentMarginTop = 2, ContentMarginRight = 2, ContentMarginBottom = 2,
            });
            seal.AddChild(new TextureRect
            {
                Texture = tex, CustomMinimumSize = new Vector2(30, 30), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
            });
            row.AddChild(seal);
        }
        else if (icon.Length > 0) _emblemMissing = true;
        var name = Ui.Text(title, Ui.TextStyle.Heading, null, 16);
        name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(name);
        row.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = tone.Length > 0 ? toneColor with { A = 0.55f } : Palette.LineStrong });
        return row;
    }

    /// <summary>Chinese has no spaces to break at, so it breaks anywhere; other languages break between words.</summary>
    internal static TextServer.AutowrapMode Wrap => TranslationServer.GetLocale().StartsWith("zh") ? TextServer.AutowrapMode.Arbitrary : TextServer.AutowrapMode.WordSmart;

    static Label Wrapped(string text, Color color, Ui.TextStyle style = Ui.TextStyle.Small)
    {
        var l = Ui.Text(text, style, color);
        l.AutowrapMode = Wrap;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    /// <summary>Label on the left, the given control on the right.</summary>
    static HBoxContainer Line(string label, Control right)
    {
        var line = Ui.HBox(Palette.Space2);
        var name = Ui.Text(label, Ui.TextStyle.Body, Palette.TextSecondary);
        name.CustomMinimumSize = new Vector2(150, 0);
        name.AutowrapMode = Wrap;
        name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        line.AddChild(name);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        line.AddChild(right);
        return line;
    }

    Control Draw(Row r)
    {
        string label = Fill(r.Label, r.Args), value = Fill(r.Value, r.Args);
        switch (r.Kind)
        {
            case "bar" when r.Max is > 0 and <= UseTicks.Most:
                return Line(label, new UseTicks(r.Current, r.Max));
            case "bar":
            {
                var bar = new Bar
                {
                    CustomMinimumSize = new Vector2(0, 18), ShowTrail = false, Fill = Palette.AccentDim, FillTop = Palette.Accent,
                    TextOverride = $"{r.Current} / {r.Max}",
                };
                bar.Set(r.Current, r.Max);
                return Line(label, bar);
            }
            case "timer":
            {
                var left = Ui.Text(Countdown(r.Until - _serverTime), Ui.TextStyle.Number, Tint(r.Severity));
                _timers.Add((left, r.Until));
                return Line(label, left);
            }
            case "toggle":
            {
                var box = Ui.VBox(2);
                var sw = new CheckButton
                {
                    Text = label, ButtonPressed = r.On, Disabled = (r.Feat < 0 && r.Press == null) || r.Disabled.Length > 0,
                    TooltipText = UiLanguage.T(r.Disabled), SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = Wrap,
                };
                if (r.Max > 0) sw.Text = $"{label}  ({r.Current}/{r.Max})";
                // The server says whether it went on; until its answer comes the switch keeps what it showed.
                sw.Toggled += _ => { sw.SetPressedNoSignal(r.On); Use(r); };
                MakeDraggable(sw, r);
                box.AddChild(sw);
                string note = r.Disabled.Length > 0 ? UiLanguage.T(r.Disabled) : value;
                if (note.Length > 0) box.AddChild(Wrapped(note, r.Disabled.Length > 0 ? Palette.TextMuted : Tint(r.Severity)));
                return box;
            }
            case "action":
            {
                var box = Ui.VBox(2);
                var line = Ui.HBox(Palette.Space2);
                var button = Ui.Button(label, () => Use(r));
                button.Disabled = (r.Feat < 0 && r.Press == null) || r.Disabled.Length > 0;
                button.TooltipText = UiLanguage.T(r.Disabled);
                button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                button.AutowrapMode = Wrap;
                MakeDraggable(button, r);
                line.AddChild(button);
                if (r.Max is > 0 and <= UseTicks.Most) line.AddChild(new UseTicks(r.Current, r.Max) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
                else if (r.Max > 0) line.AddChild(Ui.Text($"{r.Current}/{r.Max}", Ui.TextStyle.Number, r.Current > 0 ? Palette.Text : Palette.Danger));
                box.AddChild(line);
                if (r.Disabled.Length > 0) box.AddChild(Wrapped(UiLanguage.T(r.Disabled), Palette.TextMuted));
                else if (r.Items.Length > 0) box.AddChild(Wrapped(string.Join(" · ", r.Items.Select(UiLanguage.T)), Palette.TextSecondary));
                return box;
            }
            case "list":
            {
                var box = Ui.VBox(2);
                box.AddChild(Ui.Text(value.Length > 0 ? label + "  " + value : label, Ui.TextStyle.Body, Palette.TextSecondary));
                for (int i = 0; i < r.Items.Length; i++)
                {
                    uint id = i < r.Objects.Length ? r.Objects[i] : 0;
                    if (id == 0 || SelectObject == null) { box.AddChild(Wrapped("· " + UiLanguage.T(r.Items[i]), Tint(r.Severity))); continue; }
                    var pick = new Button
                    {
                        Text = "· " + UiLanguage.T(r.Items[i]), Flat = true, Alignment = HorizontalAlignment.Left,
                        TooltipText = UiLanguage.T("Click to select"), MouseDefaultCursorShape = CursorShape.PointingHand, AutowrapMode = Wrap,
                    };
                    pick.AddThemeColorOverride("font_color", Tint(r.Severity));
                    pick.Pressed += () => SelectObject?.Invoke(id);
                    box.AddChild(pick);
                }
                return box;
            }
            default:
                return Line(label, Wrapped(value, Tint(r.Severity), Ui.TextStyle.Body));
        }
    }

    /// <summary>
    /// Uses the row's feat the way the action bar would. A feat with sub-options (the dragon's colour, which metamagic) and no
    /// option on the row asks which one first.
    /// </summary>
    void Use(Row r)
    {
        if (r.Press != null) { if (r.Disabled.Length == 0) r.Press(); return; }
        if (r.Feat < 0 || User == null) return;
        var subs = r.Sub < 0 ? Book?.Feat(r.Feat)?.Subs ?? [] : [];
        // A row that names its target (an ally to lend metamagic to, a summon to snatch) uses the feat on it straight away.
        void Send(int sub)
        {
            if (r.Arg != 0 && r.At.Length == 0 && r.Target == 0) { User.UseFeatArg(r.Feat, sub, r.Arg); return; }
            if (r.Arg != 0) { User.Session.Request("use-feat", r.At.Length == 3 ? new { feat = r.Feat, sub, arg = r.Arg, pos = r.At } : (object)new { feat = r.Feat, sub, arg = r.Arg, target = (long)r.Target }); return; }
            if (r.At.Length == 3) User.Session.Request("use-feat", new { feat = r.Feat, sub, pos = r.At });
            else if (r.Target != 0) User.Session.Request("use-feat", new { feat = r.Feat, sub, target = (long)r.Target });
            else User.Use(new BarSlot { Kind = "feat", Id = r.Feat, Sub = sub });
        }
        if (subs.Length == 0) { Send(Math.Max(0, r.Sub)); return; }
        var menu = new PopupMenu();
        foreach (var s in subs) menu.AddItem(s.Name, s.Id);
        menu.IdPressed += id => Send((int)id);
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I((Vector2I)GetGlobalMousePosition(), Vector2I.Zero));
    }

    /// <summary>
    /// The quickbar slot that does what the row's button does, or null when the bar can't keep it. A row whose button asks
    /// which option first (or turns off when on) is kept as "press the panel's button"; a row with its own number keeps it.
    /// </summary>
    public BarSlot? SlotFor(Row r)
    {
        if (r.Kind is not ("action" or "toggle") || r.Feat < 0 || r.Press != null || r.NoDrag) return null;
        var slot = new BarSlot { Kind = "feat", Id = r.Feat, Sub = Math.Max(0, r.DragSub >= 0 ? r.DragSub : r.Sub) };
        if (StolenSlots.Is(slot.Sub)) return slot;
        var feat = Book?.Feat(r.Feat);
        if (r.Arg != 0) slot.Arg = BarSlot.NumberArg + r.Arg;
        else if (r.Sub <= 0 && feat?.Subs.Length > 0) { slot.Arg = BarSlot.PanelArg; return slot; }
        // Several rows of one feat would look alike on the bar: the slot keeps the row's label.
        if (r.Arg != 0 || slot.Sub != 0 && feat?.Subs.Any(s => s.Id == slot.Sub) != true) slot.Name = Fill(r.Label, r.Args);
        return slot;
    }

    /// <summary>A quickbar slot kept as "press the panel's button": the row of its feat as the panel has it now.</summary>
    public void PressSlot(BarSlot s)
    {
        var row = Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Feat == s.Id && r.Kind is "toggle" or "action" && r.Press == null);
        if (row == null) { User?.Use(new BarSlot { Kind = "feat", Id = s.Id, Sub = s.Sub }); return; }
        if (row.Disabled.Length > 0) { User?.Feedback?.Invoke(UiLanguage.T(row.Disabled)); return; }
        Use(row);
    }

    /// <summary>Lets the row's button be dragged onto the quickbar (either interface's).</summary>
    void MakeDraggable(Button button, Row r)
    {
        if (SlotFor(r) == null) return;
        if (r.Disabled.Length == 0) button.TooltipText = UiLanguage.T("Drag onto the quickbar to keep it there");
        button.SetDragForwarding(Callable.From((Vector2 _) =>
        {
            if (User == null || SlotFor(r) is not { } slot) return default;
            button.SetDragPreview(SlotPreview.Centered(User.Look(slot), User.Session.Content));
            return Variant.From(slot.ToDrag());
        }), default, default);
    }

    public override void _Process(double delta)
    {
        AskWhenKnown(delta);
        if (!Visible) return;
        _elapsed += delta;
        foreach (var (label, until) in _timers) label.Text = Countdown(until - (_serverTime + _elapsed));
    }
}

/// <summary>
/// Uses left drawn as the boxes a player ticks on a paper character sheet: a filled gold box for each use left, a crossed-out empty
/// one for each used. Up to <see cref="Most"/> boxes; more than that the panel shows a bar.
/// </summary>
public partial class UseTicks : Control
{
    public const int Most = 10;
    const float Box = 13, Gap = 4;
    readonly int _left, _max;

    public UseTicks(int left, int max)
    {
        (_left, _max) = (Math.Clamp(left, 0, max), max);
        CustomMinimumSize = new Vector2(max * Box + (max - 1) * Gap, Box + 2);
        TooltipText = UiLanguage.F("{0} of {1} uses left", _left, _max);
        MouseFilter = MouseFilterEnum.Pass;
    }

    public UseTicks() : this(0, 1) { }

    public override void _Draw()
    {
        float y = (Size.Y - Box) / 2;
        for (int i = 0; i < _max; i++)
        {
            var rect = new Rect2(i * (Box + Gap), y, Box, Box);
            if (i < _left)
            {
                DrawRect(rect, Palette.Accent);
                DrawRect(rect.Grow(-3), Palette.AccentBright);
                DrawRect(rect, Palette.AccentDim, false, 1);
            }
            else
            {
                DrawRect(rect, Palette.Bg1);
                DrawRect(rect, Palette.TextMuted, false, 1);
                var r = rect.Grow(-3);
                DrawLine(r.Position, r.End, Palette.TextMuted, 1.5f, true);
                DrawLine(new Vector2(r.End.X, r.Position.Y), new Vector2(r.Position.X, r.End.Y), Palette.TextMuted, 1.5f, true);
            }
        }
    }
}
