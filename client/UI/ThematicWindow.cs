using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Spell Thematics (法术专旨, PGtF p.44; request 686, J4 zh-api-cast d4771df6): one thematic spell per spell level, cast
/// at +1 caster level and fixed once chosen (a level not chosen yet can be filled at any time), and a look for the
/// caster's casting that changes nothing else. thematic-list → thematic-state {has, levels[{level, chosen, chosenName,
/// options[{spell,name}]}], theme, themes[{row,name}]}; thematic-set {spell} or {theme} (-1 none). The window asks once,
/// quietly, after the first abilities, so the spellbook's class row only shows its button to a character with the feat.
/// </summary>
public partial class ThematicWindow : UiTheme.Window
{
    public sealed record Option(int Spell, string Name);
    public sealed record Level(int Number, int Chosen, string ChosenName, List<Option> Options);
    public sealed record Theme(int Row, string Name);

    public static bool HasFeat { get; private set; }
    public static event Action? HasFeatChanged;
    public static ThematicWindow? Instance { get; private set; }

    ClientSession _session = null!;
    bool _probing, _probed;
    List<Level> _levels = [];
    List<Theme> _themes = [];
    int _theme = -1;
    VBoxContainer _rows = null!;
    OptionButton _themePick = null!;

    public static ThematicWindow Create(ClientSession session)
    {
        var w = Create<ThematicWindow>(UiLanguage.T("Spell Thematics"), new Vector2(560, 560), "magic");
        w._session = session;
        w.MinSize = new Vector2(460, 360);
        w.MaxSize = new Vector2(1200, 1200);
        w.AddResizeHandle();
        w.Body.AddChild(Ui.Text(UiLanguage.T("Thematic spells: one for each spell level, cast at +1 caster level. A choice can't be changed."), Ui.TextStyle.Secondary));
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        w.Body.AddChild(scroll);
        w.Body.AddChild(Ui.Text(UiLanguage.T("Look of your casting"), Ui.TextStyle.Strong, Palette.Accent));
        w._themePick = new OptionButton { Name = "ThematicTheme", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        w._themePick.ItemSelected += i => w.Send(new { theme = w._themePick.GetItemId((int)i) });
        w.Body.AddChild(w._themePick);
        w.Body.AddChild(Ui.Text(UiLanguage.T("The look only changes how your casting appears, not what the spell does."), Ui.TextStyle.Caption, Palette.TextMuted));
        w.Visible = false;
        Instance = w;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    /// <summary>Ask for the state (the spellbook's button); the answer opens the window.</summary>
    public void Open() => _session.Request("thematic-list", new { });

    /// <summary>Ask without opening: does the class row get the button? Once after the first abilities, and again each
    /// time the spellbook builds its class row (the feat may have come with a new level).</summary>
    public void Probe()
    {
        _probing = true;
        _session.Request("thematic-list", new { });
    }

    void Send(object body) => _session.Request("thematic-set", body);

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "abilities" && !_probed && m.Subject == _session.ControlledId)
        {
            _probed = true;
            Probe();
            return;
        }
        if (m.Kind != "thematic-state") return;
        using var doc = JsonDocument.Parse(m.Json);
        var e = doc.RootElement;
        bool has = B(e, "has");
        if (has != HasFeat) { HasFeat = has; HasFeatChanged?.Invoke(); }
        if (_probing) { _probing = false; if (!Visible) return; }
        Read(e);
        if (!has) { Visible = false; return; }
        Fill();
        if (!Visible) { Visible = true; WindowStack.Activate(this); }
    }

    void Read(JsonElement e)
    {
        _levels = e.TryGetProperty("levels", out var ls) && ls.ValueKind == JsonValueKind.Array
            ? ls.EnumerateArray().Select(l => new Level(I(l, "level"), I(l, "chosen", -1), S(l, "chosenName"),
                l.TryGetProperty("options", out var os) && os.ValueKind == JsonValueKind.Array
                    ? os.EnumerateArray().Select(o => new Option(I(o, "spell", -1), S(o, "name"))).Where(o => o.Spell >= 0).ToList()
                    : [])).OrderBy(l => l.Number).ToList()
            : [];
        _themes = e.TryGetProperty("themes", out var ts) && ts.ValueKind == JsonValueKind.Array
            ? ts.EnumerateArray().Select(t => new Theme(I(t, "row", -1), S(t, "name"))).Where(t => t.Row >= 0).ToList()
            : [];
        _theme = I(e, "theme", -1);
    }

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        if (_levels.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T("You know no spell to choose yet."), Ui.TextStyle.Secondary));
        foreach (var l in _levels)
        {
            var row = Ui.HBox(Palette.Space2);
            row.Name = "ThematicLevel" + l.Number;
            var label = Ui.Text(UiLanguage.F("Spell level {0}", l.Number), Ui.TextStyle.Strong);
            label.CustomMinimumSize = new Vector2(70, 0);
            row.AddChild(label);
            if (l.Chosen >= 0)
            {
                var name = Ui.Text(l.ChosenName, Ui.TextStyle.Body, Palette.Accent);
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(name);
                row.AddChild(Ui.Text(UiLanguage.T("Fixed"), Ui.TextStyle.Caption, Palette.TextMuted));
            }
            else if (l.Options.Count == 0)
            {
                var none = Ui.Text(UiLanguage.T("No spell of this level to choose."), Ui.TextStyle.Secondary);
                none.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(none);
            }
            else
            {
                var pick = new OptionButton { Name = "ThematicPick" + l.Number, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                foreach (var o in l.Options) pick.AddItem(o.Name, o.Spell);
                row.AddChild(pick);
                var level = l;
                row.AddChild(Ui.Primary(UiLanguage.T("Choose"), () =>
                {
                    if (pick.Selected < 0) return;
                    var o = level.Options[pick.Selected];
                    Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Choose a thematic spell?"),
                        UiLanguage.F("{0} becomes your level {1} thematic spell. This can't be changed.", o.Name, level.Number),
                        UiLanguage.T("Choose"), () => Send(new { spell = o.Spell }));
                }));
            }
            _rows.AddChild(row);
        }

        _themePick.Clear();
        _themePick.AddItem(UiLanguage.T("None"), -1);
        foreach (var t in _themes) _themePick.AddItem(t.Name, t.Row);
        int at = _themePick.GetItemIndex(_theme);
        _themePick.Select(at >= 0 ? at : 0);
    }

    static int I(JsonElement o, string k, int otherwise = 0) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : otherwise;
    static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
