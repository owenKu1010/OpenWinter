using OpenWinter.Client.Gameplay;
using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// One row of the status channel (the server's ForkStatus, docs/NOTIFY.md "status"): a chip of the small status strip, or
/// with a group a row of that group's panel. Every text is an English key.
/// </summary>
public sealed record StatusEntry
{
    public string Id { get; init; } = "";
    public string Group { get; init; } = "";
    public string GroupName { get; init; } = "";
    /// <summary>0 text, 1 bar, 2 countdown, 3 toggle, 4 button, 5 list.</summary>
    public int Kind { get; init; }
    public string Icon { get; init; } = "";
    /// <summary>0 normal, 1 warning, 2 danger.</summary>
    public int Severity { get; init; }
    public string Title { get; init; } = "";
    public string Value { get; init; } = "";
    /// <summary>What fills the {0}, {1} of <see cref="Title"/> and <see cref="Value"/> (shown as they came).</summary>
    public string[] TitleArgs { get; init; } = [];
    public string[] ValueArgs { get; init; } = [];
    public string[] Detail { get; init; } = [];
    public string[] Lines { get; init; } = [];
    public double Current { get; init; }
    public double Max { get; init; }
    /// <summary>Seconds left when the message came (0: no countdown).</summary>
    public double Left { get; init; }
    public bool On { get; init; }
    public int Feat { get; init; } = -1;
    public int Sub { get; init; }
    public int Arg { get; init; }
    /// <summary>What a press aims at: 0 nothing, 1 a creature, 2 a place.</summary>
    public int Target { get; init; }
    public string Act { get; init; } = "";
    /// <summary>The objects the row stands for (the creature of an initiative row).</summary>
    public uint[] Objects { get; init; } = [];
    public string Disabled { get; init; } = "";
    /// <summary>From the shared list (an initiative order everyone in the area sees alike).</summary>
    public bool Shared { get; init; }

    public bool Pressable => Disabled.Length == 0 && (Feat >= 0 || Act.Length > 0);

    /// <summary>The rows of a "status" notify: { now, rows, shared }.</summary>
    public static List<StatusEntry> Parse(JsonElement data)
    {
        double now = Num(data, "now");
        var list = new List<StatusEntry>();
        foreach (var (key, shared) in new[] { ("rows", false), ("shared", true) })
            if (data.TryGetProperty(key, out var rows) && rows.ValueKind == JsonValueKind.Array)
                foreach (var r in rows.EnumerateArray())
                {
                    double until = Num(r, "until");
                    list.Add(new StatusEntry
                    {
                        Id = Str(r, "id"), Group = Str(r, "group"), GroupName = Str(r, "groupName"), Kind = (int)Num(r, "kind"),
                        Icon = Str(r, "icon"), Severity = (int)Num(r, "severity"), Title = Str(r, "title"), Value = Str(r, "value"),
                        Detail = Strs(r, "detail"), Lines = Strs(r, "lines"), Current = Num(r, "current"), Max = Num(r, "max"),
                        Left = until > 0 ? Math.Max(0, until - now) : 0, On = r.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True,
                        Feat = r.TryGetProperty("feat", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetInt32() : -1,
                        Sub = (int)Num(r, "sub"), Arg = (int)Num(r, "arg"), Target = (int)Num(r, "target"), Act = Str(r, "act"),
                        Disabled = Str(r, "disabled"), Shared = shared, Objects = Ids(r, "objects"), TitleArgs = Strs(r, "titleArgs"), ValueArgs = Strs(r, "valueArgs"),
                    });
                }
        return list;
    }

    static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static double Num(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    static uint[] Ids(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
        ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetUInt32()).ToArray() : [];
    static string[] Strs(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
        ? v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : x.ToString()).ToArray() : [];

    /// <summary>The row as a class panel row (for the groups the status channel sends), timers counted from <paramref name="clock"/>.</summary>
    public ClassPanelWindow.Row ToPanelRow(double clock) => new(
        Kind switch { 1 => "bar", 2 => "timer", 3 => "toggle", 4 => "action", 5 => "list", _ => "text" },
        TitleArgs.Length > 0 ? ClassPanelWindow.Fill(Title, TitleArgs) : Title, Value, ValueArgs, (int)Current, (int)Max, Left > 0 ? clock + Left : 0, On, Feat, Feat >= 0 ? Sub : -1, Disabled, Lines,
        Severity switch { 1 => "warning", 2 => "bad", _ => "" });
}

/// <summary>
/// The small status strip: the status channel's rows without a group, one chip each (icon or title, value, a countdown or
/// a bar), framed by how serious it is; the pointer shows the detail lines. A chip with a feat or an act is a button. The
/// rows with a group go to the class panel as extra groups. It asks for the rows once it knows the character, and the server
/// sends them again whenever they change. The same under both interfaces.
/// </summary>
public partial class StatusStrip : HFlowContainer
{
    public const string NotifyKind = "status";

    public required ClientSession Session;
    /// <summary>Uses a row's feat (set once the action bar's services exist).</summary>
    public AbilityUser? User;
    /// <summary>The rows with a group, handed on whenever they change (the class panel shows them).</summary>
    public Action<IReadOnlyList<StatusEntry>>? Grouped;

    List<StatusEntry> _rows = new();
    string _raw = "";
    double _elapsed;
    uint _askedFor;
    // Seconds since the last ask that has had no answer yet (NaN once answered). The first ask can come before the server
    // has the player (it is then dropped, and the strip, the initiative bar and the end-turn button never came): asked again.
    double _unanswered = double.NaN;
    const double AskAgain = 2;
    readonly List<(Label Label, double Left)> _timers = new();

    public IReadOnlyList<StatusEntry> Rows => _rows;

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Theme = GameTheme.HudTheme;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("h_separation", Palette.Space2);
        AddThemeConstantOverride("v_separation", Palette.Space2);
        Alignment = FlowContainer.AlignmentMode.Center;
        Session.NotifyReceived += m => { if (m.Kind == NotifyKind) Receive(JsonDocument.Parse(m.Json).RootElement); };
    }

    public void Receive(JsonElement data)
    {
        var rows = StatusEntry.Parse(data);
        _unanswered = double.NaN;
        _elapsed = 0;
        TurnFeed.Set(rows.Where(r => r.Group == TurnFeed.Group).ToList());
        // The time alone moves on every message; redraw only when a row changed (timers are recounted below).
        string key = JsonSerializer.Serialize(rows.Select(r => r with { Left = 0 }));
        if (key == _raw) { Retime(rows); return; }
        _raw = key;
        _rows = rows;
        Rebuild();
        Grouped?.Invoke(_rows.Where(r => r.Group.Length > 0 && r.Group != TurnFeed.Group).ToList());
    }

    void Retime(List<StatusEntry> rows)
    {
        _rows = rows;
        _timers.Clear();
        int i = 0;
        foreach (var child in GetChildren().OfType<Control>())
        {
            if (child.GetMeta("timer", false).AsBool() && child.FindChild("Left", true, false) is Label l)
            {
                var row = _rows.Where(r => r.Group.Length == 0).ElementAtOrDefault(i);
                if (row != null) _timers.Add((l, row.Left));
            }
            i++;
        }
    }

    void Rebuild()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        _timers.Clear();
        foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        foreach (var r in _rows.Where(r => r.Group.Length == 0)) AddChild(Chip(r));
        Visible = GetChildCount() > 0;
    }

    static Color Tint(int severity) => severity switch { 1 => Palette.Warning, 2 => Palette.Danger, _ => Palette.LineStrong };

    Control Chip(StatusEntry r)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        var frame = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, TooltipText = Tooltip(r) };
        var box = Styles.Hud(6, Palette.Radius);
        box.BorderColor = Tint(r.Severity);
        box.SetBorderWidthAll(r.Severity > 0 ? 2 : 1);
        frame.AddThemeStyleboxOverride("panel", box);
        frame.SetMeta("timer", r.Kind == 2 && r.Left > 0);
        var row = Ui.HBox(4);
        row.MouseFilter = MouseFilterEnum.Ignore;
        frame.AddChild(row);
        var color = r.Severity switch { 1 => Palette.Warning, 2 => Palette.Danger, _ => Palette.Text };
        if (r.Icon.Length > 0 && Icons.Get(r.Icon, 32) != null) row.AddChild(Icons.Rect(r.Icon, 16, color));
        else if (r.Title.Length > 0) row.AddChild(Ui.Text(ClassPanelWindow.Fill(r.Title, r.TitleArgs), Ui.TextStyle.Caption, color, 12));
        string value = r.Kind switch
        {
            1 => r.Max > 0 ? $"{r.Current:0}/{r.Max:0}" : $"{r.Current:0}",
            3 => UiLanguage.T(r.On ? "On" : "Off"),
            5 => string.Join(UiLanguage.T(", "), r.Lines.Select(UiLanguage.T)),
            _ => ClassPanelWindow.Fill(r.Value, r.ValueArgs),
        };
        if (value.Length > 0) row.AddChild(Ui.Text(value, Ui.TextStyle.Caption, Palette.TextSecondary, 12));
        if (r.Kind == 2 && r.Left > 0)
        {
            var left = Ui.Text(ClassPanelWindow.Countdown(r.Left), Ui.TextStyle.Caption, Palette.AccentBright, 12);
            left.Name = "Left";
            row.AddChild(left);
            _timers.Add((left, r.Left));
        }
        if (r.Feat >= 0 || r.Act.Length > 0)
        {
            frame.MouseDefaultCursorShape = r.Pressable ? CursorShape.PointingHand : CursorShape.Forbidden;
            frame.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Press(r); };
        }
        if (r.Disabled.Length > 0) frame.Modulate = new Color(1, 1, 1, 0.6f);
        return frame;
    }

    static string Tooltip(StatusEntry r)
    {
        var lines = new List<string>();
        if (r.Title.Length > 0) lines.Add(UiLanguage.T(r.Title));
        lines.AddRange(r.Detail.Select(UiLanguage.T));
        if (r.Disabled.Length > 0) lines.Add(UiLanguage.T(r.Disabled));
        return string.Join("\n", lines);
    }

    /// <summary>A press: the row's feat (aimed as the row says, with its number), or its act.</summary>
    public void Press(StatusEntry r)
    {
        if (!r.Pressable) return;
        if (r.Act.Length > 0) { Session.Request("status-act", new { act = r.Act, id = r.Id, arg = r.Arg }); return; }
        if (User != null) User.UseFeatArg(r.Feat, r.Sub, r.Arg, r.Target);
        else Session.Request("use-feat", new { feat = r.Feat, sub = r.Sub, arg = r.Arg });
    }

    public override void _Process(double delta)
    {
        // Ask once the character is known, and again for a new one (a possessed familiar).
        if (Session.ControlledId != 0 && Session.ControlledId != _askedFor) { _askedFor = Session.ControlledId; Session.Request(NotifyKind); _unanswered = 0; }
        else if (!double.IsNaN(_unanswered) && (_unanswered += delta) >= AskAgain) { Session.Request(NotifyKind); _unanswered = 0; }
        if (_timers.Count == 0) return;
        _elapsed += delta;
        foreach (var (label, left) in _timers) label.Text = ClassPanelWindow.Countdown(left - _elapsed);
    }
}
