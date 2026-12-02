using System.Text.Json;
using Godot;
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
    }
    public sealed record Group(string Id, string Title, Row[] Rows);

    /// <summary>The notify that carries the panel. Provisional: the channel is 接口需求 #50 (with #38), and J names it.</summary>
    public const string NotifyKind = "class-panel";

    public AbilityUser? User;
    public AbilityBook? Book;
    /// <summary>Selects an object (a savant aboleth's thrall in its list), as clicking it in the world would.</summary>
    public Action<uint>? SelectObject;
    /// <summary>The groups last received (empty when the character has nothing to show).</summary>
    public IReadOnlyList<Group> Groups => _groups;
    /// <summary>Fired when the groups change (the action bar shows its button only when there is something to open).</summary>
    public event Action? Changed;
    /// <summary>Asks the server for a fresh panel (set by whoever knows the request).</summary>
    public Action? Poll;

    Group[] _groups = [];
    string _raw = "";
    double _serverTime, _elapsed, _nextPoll;
    VBoxContainer _list = null!;
    readonly List<(Label Label, double Until)> _timers = new();

    public static ClassPanelWindow Create()
    {
        var w = Create<ClassPanelWindow>("Class abilities", new Vector2(460, 560), "feat");
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space2);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        w.Body.AddChild(scroll);
        w.Rebuild();
        return w;
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Poll?.Invoke();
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
                }).ToArray()
                : [])).ToArray();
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
        foreach (var child in _list.GetChildren()) { _list.RemoveChild(child); child.QueueFree(); }
        if (_groups.Length == 0)
        {
            _list.AddChild(Wrapped(UiLanguage.T("Your classes have nothing to show here."), Palette.TextMuted));
            return;
        }
        foreach (var g in _groups)
        {
            _list.AddChild(Ui.Section(UiLanguage.T(g.Title)));
            foreach (var row in g.Rows) _list.AddChild(Draw(row));
        }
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
                    Text = label, ButtonPressed = r.On, Disabled = r.Feat < 0 || r.Disabled.Length > 0,
                    TooltipText = UiLanguage.T(r.Disabled), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                if (r.Max > 0) sw.Text = $"{label}  ({r.Current}/{r.Max})";
                // The server says whether it went on; until its answer comes the switch keeps what it showed.
                sw.Toggled += _ => { sw.SetPressedNoSignal(r.On); Use(r); };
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
                button.Disabled = r.Feat < 0 || r.Disabled.Length > 0;
                button.TooltipText = UiLanguage.T(r.Disabled);
                button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                line.AddChild(button);
                if (r.Max > 0) line.AddChild(Ui.Text($"{r.Current}/{r.Max}", Ui.TextStyle.Number, r.Current > 0 ? Palette.Text : Palette.Danger));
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
                        TooltipText = UiLanguage.T("Click to select"), MouseDefaultCursorShape = CursorShape.PointingHand,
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
        if (r.Feat < 0 || User == null) return;
        var subs = r.Sub < 0 ? Book?.Feat(r.Feat)?.Subs ?? [] : [];
        if (subs.Length == 0) { User.Use(new BarSlot { Kind = "feat", Id = r.Feat, Sub = Math.Max(0, r.Sub) }); return; }
        var menu = new PopupMenu();
        foreach (var s in subs) menu.AddItem(s.Name, s.Id);
        menu.IdPressed += id => User.Use(new BarSlot { Kind = "feat", Id = r.Feat, Sub = (int)id });
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I((Vector2I)GetGlobalMousePosition(), Vector2I.Zero));
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _elapsed += delta;
        foreach (var (label, until) in _timers) label.Text = Countdown(until - (_serverTime + _elapsed));
        // An open panel asks again now and then, so what the dragon thinks or which song plays never lags far behind.
        if (Poll != null && (_nextPoll -= delta) <= 0) { _nextPoll = 1; Poll(); }
    }
}
