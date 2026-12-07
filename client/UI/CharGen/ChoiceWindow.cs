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
    readonly List<int> _picked = new();
    string _label = "";
    int _count = 1;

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
        var before = choice.GetProperty("picked").EnumerateArray().Select(v => v.GetInt32()).ToHashSet();
        _prompt.Text = (choice.GetProperty("name").GetString() ?? "") + (_count > 1 ? $"（{_count}）" : "");
        foreach (var child in _list.GetChildren()) child.QueueFree();
        foreach (var option in choice.GetProperty("options").EnumerateArray())
        {
            int value = option.GetProperty("value").GetInt32();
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
                    // one too many: the earliest pick gives way
                    if (_picked.Count > _count)
                    {
                        int drop = _picked[0];
                        _picked.RemoveAt(0);
                        foreach (var other in _list.GetChildren().OfType<CheckBox>())
                            if (other.GetMeta("value").AsInt32() == drop) other.SetPressedNoSignal(false);
                    }
                }
                _confirm.Disabled = _picked.Count != _count;
            };
            box.SetMeta("value", value);
            _list.AddChild(box);
        }
        _confirm.Disabled = _picked.Count != _count;
        _pass.Visible = choice.TryGetProperty("optional", out var optional) && optional.GetBoolean();
    }

    void Send() => _session.Request("choice-pick", new { label = _label, values = _picked.ToArray() });
}
