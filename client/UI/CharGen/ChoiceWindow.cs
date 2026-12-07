using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Request 654 (server: OpenWinter.Game.Progression.ForkChoice): the one-time picks a class or feat asks for. Opens when the server says one is due ("choice-data"), one choice at a time; the pick is
/// sent as "choice-pick" and the server answers with what is still due.
/// </summary>
public partial class ChoiceWindow : UiTheme.Window
{
    static ChoiceWindow? _open;
    ClientSession _session = null!;
    VBoxContainer _list = null!;
    Label _prompt = null!;
    Button _confirm = null!, _pass = null!;
    LineEdit _filter = null!;
    readonly List<int> _picked = new();
    readonly Dictionary<int, int> _groups = new();
    string _label = "";
    int _count = 1, _topGroup = -1, _topMax;

    public static void Watch(ClientSession session, Node host)
    {
        void OnNotify(NotifyMessage m)
        {
            if (m.Kind != "choice-data" || m.Subject != session.ControlledId) return;
            using var doc = JsonDocument.Parse(m.Json);
            var choices = doc.RootElement.GetProperty("choices");
            bool here = _open != null && IsInstanceValid(_open) && !_open.IsQueuedForDeletion();
            if (choices.GetArrayLength() == 0)
            {
                if (here) _open!.QueueFree();
                return;
            }
            if (!here)
            {
                _open = Create<ChoiceWindow>(UiLanguage.T("Make your choice"), new Vector2(460, 520), "heal");
                _open.Build(session);
                host.AddChild(_open);
                _open.Position = ((host.GetViewport().GetVisibleRect().Size - _open.Size) / 2).Floor();
            }
            _open!.Fill(choices[0]);
        }
        session.NotifyReceived += OnNotify;
        host.TreeExiting += () => session.NotifyReceived -= OnNotify;
    }

    void Build(ClientSession session)
    {
        _session = session;
        _prompt = Ui.Text("", Ui.TextStyle.Body);
        _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Body.AddChild(_prompt);
        _filter = new LineEdit { PlaceholderText = UiLanguage.T("Search"), Visible = false };
        _filter.TextChanged += Filter;
        Body.AddChild(_filter);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space2);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        Body.AddChild(scroll);
        _confirm = Ui.Button(UiLanguage.T("Confirm"), Send);
        Body.AddChild(_confirm);
        _pass = Ui.Button(UiLanguage.T("Skip"), () => _session.Request("choice-pick", new { label = _label, values = Array.Empty<int>() }));
        Body.AddChild(_pass);
    }

    void Fill(JsonElement choice)
    {
        _label = choice.GetProperty("label").GetString() ?? "";
        _count = choice.GetProperty("count").GetInt32();
        _picked.Clear();
        _groups.Clear();
        _topGroup = choice.TryGetProperty("topGroup", out var top) ? top.GetInt32() : -1;
        _topMax = choice.TryGetProperty("topMax", out var most) ? most.GetInt32() : 0;
        _filter.Text = "";
        _filter.Visible = choice.GetProperty("options").GetArrayLength() > 20;
        int heading = -1;
        var before = choice.GetProperty("picked").EnumerateArray().Select(v => v.GetInt32()).ToHashSet();
        _prompt.Text = (choice.GetProperty("name").GetString() ?? "") + (_count > 1 ? $"（{_count}）" : "");
        foreach (var child in _list.GetChildren()) child.QueueFree();
        foreach (var option in choice.GetProperty("options").EnumerateArray())
        {
            int value = option.GetProperty("value").GetInt32();
            int group = option.TryGetProperty("group", out var of) ? of.GetInt32() : -1;
            _groups[value] = group;
            if (group >= 0 && group != heading)
            {
                heading = group;
                var title = Ui.Text($"{UiLanguage.T("Spell level")} {group}" + (group == _topGroup ? $"（{UiLanguage.T("only")} {_topMax}）" : ""), Ui.TextStyle.Body);
                title.SetMeta("group", group);
                _list.AddChild(title);
            }
            var box = new CheckBox { Text = option.GetProperty("name").GetString() ?? "", ButtonPressed = before.Contains(value) };
            if (before.Contains(value)) _picked.Add(value);
            string why = option.TryGetProperty("why", out var said) ? said.GetString() ?? "" : "";
            box.Disabled = why.Length > 0 && !before.Contains(value);
            box.TooltipText = box.Disabled ? UiLanguage.T(why) : option.TryGetProperty("desc", out var desc) ? desc.GetString() ?? "" : "";
            box.Toggled += on =>
            {
                if (!on) _picked.Remove(value);
                else
                {
                    _picked.Add(value);
                    // one too many, of the highest level or in all: the earliest pick gives way
                    if (_topMax > 0 && _groups[value] == _topGroup && _picked.Count(v => _groups[v] == _topGroup) > _topMax) Drop(_picked.First(v => _groups[v] == _topGroup));
                    if (_picked.Count > _count) Drop(_picked[0]);
                }
                _confirm.Disabled = _picked.Count != _count;
            };
            box.SetMeta("value", value);
            _list.AddChild(box);
        }
        _confirm.Disabled = _picked.Count != _count;
        _pass.Visible = choice.TryGetProperty("optional", out var optional) && optional.GetBoolean();
    }

    void Drop(int value)
    {
        _picked.Remove(value);
        foreach (var other in _list.GetChildren().OfType<CheckBox>())
            if (!other.IsQueuedForDeletion() && other.GetMeta("value").AsInt32() == value) other.SetPressedNoSignal(false);
    }

    // by name; a level's heading goes when nothing under it matches
    void Filter(string text)
    {
        Control? heading = null;
        foreach (var child in _list.GetChildren().OfType<Control>().Where(x => !x.IsQueuedForDeletion()))
            if (child is CheckBox box)
            {
                box.Visible = text.Length == 0 || box.Text.Contains(text, StringComparison.OrdinalIgnoreCase);
                if (box.Visible && heading != null) heading.Visible = true;
            }
            else
            {
                heading = child;
                heading.Visible = false;
            }
    }

    void Send() => _session.Request("choice-pick", new { label = _label, values = _picked.ToArray() });
}
