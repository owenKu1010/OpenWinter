using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Request 654 (server: OpenWinter.Game.Progression.ForkChoice): the one-time picks a class or feat asks for. Opens when
/// the server says one is due ("choice-data"), one choice at a time; the pick is sent as "choice-pick" and the server
/// answers with what is still due. Left: the options with their icons, under spell-level headings when they have them
/// (678: at most topMax of the highest), each greyed with the reason when it can't be taken (why); right: the option
/// looked at — a weapon on the 3D stand (the user, 12-07: "全部的東西都要3d 預覽"), anything else its icon — with its
/// description. The first option is looked at when the window opens.
/// </summary>
public partial class ChoiceWindow : UiTheme.Window
{
    sealed record Option(int Value, string Name, string Desc, string Icon, string Why, int Group);

    static ChoiceWindow? _open;
    ClientSession _session = null!;
    VBoxContainer _list = null!, _detail = null!;
    Label _prompt = null!, _counter = null!;
    Button _confirm = null!, _pass = null!;
    LineEdit _filter = null!;
    readonly List<int> _picked = new();
    readonly Dictionary<int, int> _groups = new();
    readonly Dictionary<int, Option> _options = new();
    readonly Dictionary<int, Button> _rows = new();
    PanelContainer _standBox = null!;
    DM.DmBlueprintPreview? _stand;
    TextureRect _bigIcon = null!;
    Label _detailName = null!, _detailWhy = null!;
    RichTextLabel _detailDesc = null!;
    string _label = "";
    int _count = 1, _topGroup = -1, _topMax, _looked = -1;

    public static void Watch(ClientSession session, Node host)
    {
        void OnNotify(NotifyMessage m)
        {
            if (m.Kind != "choice-data" || m.Subject != session.ControlledId) return;
            Show(session, host, m.Json);
        }
        session.NotifyReceived += OnNotify;
        host.TreeExiting += () => session.NotifyReceived -= OnNotify;
    }

    /// <summary>A "choice-data" body: the first choice due, in the window (opened if need be); none due closes it.</summary>
    public static ChoiceWindow? Show(ClientSession session, Node host, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var choices = doc.RootElement.GetProperty("choices");
        bool here = _open != null && IsInstanceValid(_open) && !_open.IsQueuedForDeletion();
        if (choices.GetArrayLength() == 0)
        {
            if (here) _open!.QueueFree();
            return null;
        }
        if (!here)
        {
            _open = Create<ChoiceWindow>(UiLanguage.T("Make your choice"), new Vector2(780, 560), "heal");
            _open.Build(session);
            host.AddChild(_open);
            _open.Position = ((host.GetViewport().GetVisibleRect().Size - _open.Size) / 2).Floor();
        }
        _open!.Fill(choices[0]);
        // A new window starts hidden (UiTheme.Window.Create): without this the pick was due but never seen.
        if (!_open.Visible)
        {
            _open.Visible = true;
            WindowStack.Activate(_open);
            var screen = host.GetViewport().GetVisibleRect().Size;
            _open.Size = new Vector2(Math.Min(780, screen.X * 0.9f), Math.Min(560, screen.Y * 0.85f));
            _open.Position = ((screen - _open.Size) / 2).Floor();
        }
        return _open;
    }

    void Build(ClientSession session)
    {
        _session = session;
        MinSize = new Vector2(600, 400);
        MaxSize = new Vector2(1600, 1200);
        AddResizeHandle();
        var head = Ui.HBox(Palette.Space2);
        _prompt = Ui.Text("", Ui.TextStyle.Strong, Palette.Accent);
        _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _prompt.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_prompt);
        _counter = Ui.Text("", Ui.TextStyle.Body, Palette.TextSecondary);
        head.AddChild(_counter);
        Body.AddChild(head);
        _filter = new LineEdit { PlaceholderText = UiLanguage.T("Search"), Visible = false, ClearButtonEnabled = true };
        _filter.TextChanged += Filter;
        Body.AddChild(_filter);

        var split = Ui.HBox(Palette.Space3);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(320, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space1);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        split.AddChild(scroll);

        var right = Ui.VBox(Palette.Space2);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _standBox = new PanelContainer { Name = "ChoiceStand", CustomMinimumSize = new Vector2(0, 170), Visible = false };
        right.AddChild(_standBox);
        _bigIcon = new TextureRect { CustomMinimumSize = new Vector2(64, 64), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        right.AddChild(_bigIcon);
        _detailName = Ui.Text("", Ui.TextStyle.Strong);
        _detailName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_detailName);
        _detailWhy = Ui.Text("", Ui.TextStyle.Caption, Palette.Danger);
        _detailWhy.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_detailWhy);
        _detailDesc = new RichTextLabel { BbcodeEnabled = false, FitContent = false, ScrollActive = true, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddChild(_detailDesc);
        _detail = right;
        split.AddChild(right);
        Body.AddChild(split);

        var buttons = Ui.HBox(Palette.Space2);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        _pass = Ui.Ghost(UiLanguage.T("Skip"), () => _session.Request("choice-pick", new { label = _label, values = Array.Empty<int>() }));
        buttons.AddChild(_pass);
        _confirm = Ui.Primary(UiLanguage.T("Confirm"), Send);
        buttons.AddChild(_confirm);
        Body.AddChild(buttons);
    }

    void Fill(JsonElement choice)
    {
        _label = choice.GetProperty("label").GetString() ?? "";
        _count = choice.GetProperty("count").GetInt32();
        _picked.Clear();
        _groups.Clear();
        _options.Clear();
        _rows.Clear();
        _looked = -1;
        _topGroup = choice.TryGetProperty("topGroup", out var top) ? top.GetInt32() : -1;
        _topMax = choice.TryGetProperty("topMax", out var most) ? most.GetInt32() : 0;
        _filter.Text = "";
        _filter.Visible = choice.GetProperty("options").GetArrayLength() > 20;
        int heading = -1;
        var before = choice.GetProperty("picked").EnumerateArray().Select(v => v.GetInt32()).ToHashSet();
        _prompt.Text = choice.GetProperty("name").GetString() ?? "";
        foreach (var child in _list.GetChildren()) child.QueueFree();
        int firstOpen = -1, first = -1;
        foreach (var o in choice.GetProperty("options").EnumerateArray())
        {
            var option = new Option(o.GetProperty("value").GetInt32(), S(o, "name"), S(o, "desc"), S(o, "icon"), S(o, "why"),
                o.TryGetProperty("group", out var of) ? of.GetInt32() : -1);
            int value = option.Value;
            _options[value] = option;
            _groups[value] = option.Group;
            if (option.Group >= 0 && option.Group != heading)
            {
                heading = option.Group;
                var title = Ui.Text(UiLanguage.F("Spell level {0}", option.Group) + (option.Group == _topGroup && _topMax > 0 ? $"（{UiLanguage.T("only")} {_topMax}）" : ""),
                    Ui.TextStyle.Caption, Palette.Accent);
                title.SetMeta("group", option.Group);
                _list.AddChild(title);
            }
            bool had = before.Contains(value);
            if (had) _picked.Add(value);
            bool closed = option.Why.Length > 0 && !had;
            var row = Row(option, closed);
            _rows[value] = row;
            _list.AddChild(row);
            if (first < 0) first = value;
            if (firstOpen < 0 && !closed) firstOpen = value;
        }
        Refresh();
        _pass.Visible = choice.TryGetProperty("optional", out var optional) && optional.GetBoolean();
        Look(firstOpen >= 0 ? firstOpen : first);
    }

    /// <summary>One option: icon, name, and below it the reason it is closed; pressed = picked. Hovering looks at it.</summary>
    Button Row(Option o, bool closed)
    {
        var row = new Button { ToggleMode = true, Disabled = closed, CustomMinimumSize = new Vector2(0, 44), Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
        row.SetMeta("value", o.Value);
        row.SetMeta("name", o.Name);
        var line = Ui.HBox(Palette.Space2);
        line.MouseFilter = MouseFilterEnum.Ignore;
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        line.OffsetLeft = 6;
        var icon = new TextureRect { Texture = Icon(o), CustomMinimumSize = new Vector2(36, 36), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        if (closed) icon.Modulate = new Color(1, 1, 1, 0.4f);
        line.AddChild(icon);
        var text = Ui.VBox(0);
        text.MouseFilter = MouseFilterEnum.Ignore;
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        text.AddChild(Ui.Text(o.Name, Ui.TextStyle.Body, closed ? Palette.TextMuted : null));
        if (closed) text.AddChild(Ui.Text(UiLanguage.T(o.Why), Ui.TextStyle.Caption, Palette.TextMuted));
        foreach (var l in text.GetChildren().OfType<Control>()) l.MouseFilter = MouseFilterEnum.Ignore;
        line.AddChild(text);
        row.AddChild(line);
        row.MouseEntered += () => Look(o.Value);
        row.Toggled += on => Toggle(o.Value, on);
        return row;
    }

    void Toggle(int value, bool on)
    {
        Look(value);
        if (!on) _picked.Remove(value);
        else if (!_picked.Contains(value))
        {
            _picked.Add(value);
            // one too many, of the highest level or in all: the earliest pick gives way
            if (_topMax > 0 && _groups[value] == _topGroup && _picked.Count(v => _groups[v] == _topGroup) > _topMax) Drop(_picked.First(v => _groups[v] == _topGroup));
            if (_picked.Count > _count) Drop(_picked[0]);
        }
        Refresh();
    }

    void Refresh()
    {
        foreach (var (value, row) in _rows) row.SetPressedNoSignal(_picked.Contains(value));
        _counter.Text = $"{_picked.Count} / {_count}";
        _confirm.Disabled = _picked.Count != _count;
    }

    void Drop(int value) => _picked.Remove(value);

    /// <summary>The option on the right: a weapon (its value is its baseitems row) on the 3D stand, else its icon.</summary>
    void Look(int value)
    {
        if (value == _looked || !_options.TryGetValue(value, out var o)) return;
        _looked = value;
        _detailName.Text = o.Name;
        _detailWhy.Text = o.Why.Length > 0 && !_picked.Contains(value) ? UiLanguage.T(o.Why) : "";
        _detailWhy.Visible = _detailWhy.Text.Length > 0;
        _detailDesc.Text = o.Desc;
        _detailDesc.ScrollToLine(0);
        bool weapon = IsWeapon(o);
        _standBox.Visible = weapon;
        _bigIcon.Visible = !weapon;
        _bigIcon.Texture = Icon(o);
        if (!weapon || _session.Content is not { } content) return;
        if (_stand == null)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
        }
        _stand.ShowBaseItem(o.Value);
    }

    /// <summary>A weapon option: its value is a baseitems row and its icon is that row's own (the server gives both).</summary>
    bool IsWeapon(Option o) => o.Icon.Length > 0 && _session.Content is { } content
        && content.Resources.TwoDA("baseitems").Get(o.Value, "DefaultIcon").Equals(o.Icon, StringComparison.OrdinalIgnoreCase)
        && content.Resources.TwoDA("baseitems").GetInt(o.Value, "WeaponType", 0) > 0;

    Texture2D? Icon(Option o) => o.Icon.Length > 0 && o.Icon != "****" && _session.Content is { } content ? content.Textures.Get(o.Icon)?.Texture : null;

    // by name; a level's heading goes when nothing under it matches
    void Filter(string text)
    {
        Control? heading = null;
        foreach (var child in _list.GetChildren().OfType<Control>().Where(x => !x.IsQueuedForDeletion()))
            if (child is Button row)
            {
                row.Visible = text.Length == 0 || row.GetMeta("name").AsString().Contains(text, StringComparison.OrdinalIgnoreCase);
                if (row.Visible && heading != null) heading.Visible = true;
            }
            else
            {
                heading = child;
                heading.Visible = false;
            }
    }

    void Send() => _session.Request("choice-pick", new { label = _label, values = _picked.ToArray() });

    static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
