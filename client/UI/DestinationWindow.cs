using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The list of places a character could set out for (request 546; server: OpenWinter.Game.Players.ForkDestinations, docs/NOTIFY.md).
/// A script opens it (OW_DestinationPanel → "destination-panel"); the exits and landmarks of the area the player stands in come first
/// (the nearest exit marked), then those of the areas it has been in. Choosing a place, or closing the list, is answered with
/// a "destination-pick" request ({index}, -1 for none), which has the script that asked run.
/// </summary>
public partial class DestinationWindow : Control
{
    public const string PanelKind = "destination-panel", PickRequest = "destination-pick";

    public ClientSession Session = null!;

    /// <summary>One place of the list (kind 0 an exit, 1 a landmark).</summary>
    public readonly record struct Place(int Index, string Area, string Name, int Kind, bool Here, bool Nearest);

    PanelContainer _panel = null!;
    VBoxContainer _list = null!;
    Label _empty = null!;
    bool _answered = true;

    public static List<Place> Parse(JsonElement root)
    {
        var places = new List<Place>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("places", out var arr) || arr.ValueKind != JsonValueKind.Array) return places;
        foreach (var p in arr.EnumerateArray())
            places.Add(new Place(
                p.TryGetProperty("index", out var i) ? i.GetInt32() : places.Count,
                p.TryGetProperty("area", out var a) ? a.GetString() ?? "" : "",
                p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                p.TryGetProperty("kind", out var k) ? k.GetInt32() : 0,
                p.TryGetProperty("here", out var h) && h.ValueKind == JsonValueKind.True,
                p.TryGetProperty("nearest", out var ne) && ne.ValueKind == JsonValueKind.True));
        return places;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.Theme;
        Visible = false;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -300, OffsetRight = 300, OffsetTop = -260, OffsetBottom = 260,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Window(24));
        AddChild(_panel);

        var col = Ui.VBox(Palette.Space3);
        _panel.AddChild(col);
        var head = Ui.HBox(Palette.Space2);
        var title = Ui.Text(UiLanguage.T("Where to?"), Ui.TextStyle.Title, Palette.AccentBright, 24);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Ui.Button(UiLanguage.T("Close (Esc)"), () => Answer(-1), "GhostButton"));
        col.AddChild(head);
        col.AddChild(new Divider { Color = Palette.Accent with { A = 0.5f }, Fade = Divider.FadeMode.None, CustomMinimumSize = new Vector2(0, 1) });

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space2);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        col.AddChild(scroll);
        _empty = Ui.Text(UiLanguage.T("No exits or landmarks known yet."), Ui.TextStyle.Caption, Palette.TextMuted);
        col.AddChild(_empty);

        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Kind != PanelKind) return;
        using var doc = JsonDocument.Parse(m.Json);
        Show(Parse(doc.RootElement));
    }

    /// <summary>Draws the list and opens the window.</summary>
    public void Show(List<Place> places)
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        _empty.Visible = places.Count == 0;
        string? area = null; bool? here = null;
        foreach (var p in places)
        {
            if (p.Area != area || p.Here != here)
            {
                area = p.Area; here = p.Here;
                string head = p.Here ? area + " — " + UiLanguage.T("here") : area;
                _list.AddChild(Ui.Text(head, Ui.TextStyle.Heading, Palette.AccentBright));
            }
            string text = (p.Kind == 0 ? UiLanguage.T("Exit") : UiLanguage.T("Landmark")) + ": " + p.Name + (p.Nearest ? "  (" + UiLanguage.T("nearest exit") + ")" : "");
            int index = p.Index;
            _list.AddChild(Ui.Button(text, () => Answer(index), p.Nearest ? "PrimaryButton" : "GhostButton"));
        }
        _answered = false;
        Visible = true;
    }

    void Answer(int index)
    {
        Visible = false;
        if (_answered) return;
        _answered = true;
        Session.Request(PickRequest, new { index });
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Visible && e.IsActionPressed("ui_cancel")) { Answer(-1); GetViewport().SetInputAsHandled(); }
    }
}
