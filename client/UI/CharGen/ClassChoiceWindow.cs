using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// What a character picks before its first level of a class (requests 549, 554; server: OpenWinter.Game.Progression.ClassChoice): the kind of a template
/// class (the half-dragon's colour), or the sect and the element of an element caster. Opened from the level-up window's class list for a class whose card
/// carries <c>choice</c>; the pick is sent as "class-choice-pick" and the server sends the class list again.
/// </summary>
public partial class ClassChoiceWindow : UiTheme.Window
{
    ClientSession _session = null!;
    int _class;
    string _kind = "", _sect = "";
    JsonElement _choice;
    JsonDocument? _doc;
    VBoxContainer _list = null!;
    Label _prompt = null!;

    /// <summary>Opens the picker for a class of the level-up window; <paramref name="choice"/> is the card's <c>choice</c> object.</summary>
    public static ClassChoiceWindow Open(Control host, ClientSession session, int classId, string className, JsonElement choice)
    {
        var w = Create<ClassChoiceWindow>(className, new Vector2(460, 420), "heal");
        w._session = session;
        w._class = classId;
        w._doc = JsonDocument.Parse(choice.GetRawText());
        w._choice = w._doc.RootElement;
        w._kind = choice.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
        w._prompt = Ui.Text("", Ui.TextStyle.Body);
        w._prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._prompt);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space2);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        w.Body.AddChild(scroll);
        w.TreeExiting += () => w._doc?.Dispose();
        (host.GetParent() ?? host).AddChild(w);
        w.Position = ((w.GetViewportRect().Size - w.Size) / 2).Floor();
        w.Fill();
        return w;
    }

    void Fill()
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        if (_kind == "template")
        {
            _prompt.Text = UiLanguage.T("Choose which kind of template you take, before your first level.");
            // request 635: shown by name, sent back by the tag
            var names = _choice.TryGetProperty("names", out var shown) ? shown.EnumerateArray().Select(n => n.GetString() ?? "").ToArray() : [];
            int i = 0;
            foreach (var o in _choice.GetProperty("options").EnumerateArray())
            {
                string option = o.GetString() ?? "";
                string name = i < names.Length && names[i].Length > 0 ? names[i] : option;
                i++;
                _list.AddChild(Ui.Button(name, () => Send(new { @class = _class, kind = "template", option })));
            }
        }
        else if (_sect.Length == 0)
        {
            _prompt.Text = UiLanguage.T("Choose your order.");
            foreach (var s in _choice.GetProperty("sects").EnumerateArray())
            {
                string label = s.GetProperty("label").GetString() ?? "", name = s.GetProperty("name").GetString() ?? "";
                _list.AddChild(Ui.Button(name.Length > 0 ? name : label, () => { _sect = label; Fill(); }));
            }
        }
        else
        {
            _prompt.Text = UiLanguage.T("Choose your element.");
            foreach (var s in _choice.GetProperty("sects").EnumerateArray())
            {
                if (!string.Equals(s.GetProperty("label").GetString(), _sect, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var e in s.GetProperty("elements").EnumerateArray())
                {
                    string element = e.GetString() ?? "";
                    _list.AddChild(Ui.Button(element, () => Send(new { @class = _class, kind = "element", sect = _sect, element })));
                }
            }
            _list.AddChild(Ui.Button(UiLanguage.T("Back"), () => { _sect = ""; Fill(); }, "GhostButton"));
        }
    }

    void Send(object request)
    {
        _session.Request("class-choice-pick", request);
        QueueFree();
    }
}
