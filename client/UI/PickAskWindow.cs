using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// A script's question for a place or a creature (request 655, J4; OW_PickAsk). The engine sends "places" or
/// "known-creatures" with ask = true: the places the character knows (with the area's name and how well it knows it,
/// as teleport reckons it) or the creatures it knows of (where they are, whether in the party). The player picks one
/// ("place-pick" / "creature-pick" {pick}), renames a place ({rename, name}), or answers nothing ({cancel}, also on
/// closing). Lists sent without ask (the spellbook asking for them) don't open it.
/// </summary>
public partial class PickAskWindow : UiTheme.Window
{
    public sealed record Entry(int Index, string Name, string Where, int Familiarity, bool Here, bool Party);

    ClientSession _session = null!;
    bool _creatures, _open;
    List<Entry> _list = [];
    string _search = "";
    int _renaming = -1;
    VBoxContainer _rows = null!;
    Label _note = null!;
    LineEdit _find = null!;

    public static PickAskWindow Create(ClientSession session)
    {
        var w = Create<PickAskWindow>(UiLanguage.T("Choose a place"), new Vector2(520, 520), "map");
        w._session = session;
        w.MinSize = new Vector2(420, 320);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();
        w._note = Ui.Text("", Ui.TextStyle.Secondary);
        w._note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._note);
        w._find = new LineEdit { PlaceholderText = UiLanguage.T("Search"), ClearButtonEnabled = true, Name = "PickSearch" };
        w._find.TextChanged += t => { w._search = t.Trim(); w.Fill(); };
        w.Body.AddChild(w._find);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        w.Body.AddChild(scroll);
        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        bottom.AddChild(Ui.Ghost(UiLanguage.T("Choose none"), () => w.Close()));
        w.Body.AddChild(bottom);
        w.Closed += () => { if (w._open) w.Send(new { cancel = true }); w._open = false; };
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    string Request => _creatures ? "creature-pick" : "place-pick";
    void Send(object body) => _session.Request(Request, body);

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind is not ("places" or "known-creatures")) return;
        using var doc = JsonDocument.Parse(m.Json);
        var root = doc.RootElement;
        bool ask = root.TryGetProperty("ask", out var a) && a.ValueKind == JsonValueKind.True;
        bool creatures = m.Kind == "known-creatures";
        // A list without a question only refreshes an open one of the same kind (after a rename).
        if (!ask && !(_open && creatures == _creatures)) return;
        _creatures = creatures;
        _list = Parse(root, creatures);
        if (ask && !_open) { _search = ""; _find.Text = ""; _renaming = -1; }
        TitleLabel.Text = UiLanguage.T(creatures ? "Choose a creature" : "Choose a place");
        _note.Text = UiLanguage.T(creatures ? "A spell asks which creature it is meant for." : "A spell asks where it is meant to go.");
        Fill();
        if (ask) { _open = true; Visible = true; WindowStack.Activate(this); }
    }

    public static List<Entry> Parse(JsonElement root, bool creatures)
    {
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        var list = new List<Entry>();
        if (root.TryGetProperty(creatures ? "creatures" : "places", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray())
                list.Add(new Entry(I(x, "index"), S(x, "name"), creatures ? S(x, "area") : S(x, "areaName"), I(x, "familiarity"), B(x, "here"), B(x, "party")));
        return list;
    }

    /// <summary>How well a place is known (ForkTeleport's familiarity; PHB teleport table).</summary>
    public static string FamiliarityName(int f) => f switch
    {
        0 => "Very familiar",
        1 => "Studied carefully",
        2 => "Seen casually",
        _ => "Viewed once",
    };

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        var shown = _list.Where(e => _search.Length == 0 || e.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) || e.Where.Contains(_search, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var e in shown) _rows.AddChild(Row(e));
        if (shown.Count == 0)
            _rows.AddChild(Ui.Text(UiLanguage.T(_list.Count == 0 ? (_creatures ? "You know of no creature yet." : "You know no place yet.") : "Nothing matches."), Ui.TextStyle.Secondary));
    }

    Control Row(Entry e)
    {
        var card = new PanelContainer { Name = "Pick" + e.Index };
        card.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), 5, new Color(1, 1, 1, 0.1f), 1, 10, 5));
        var row = Ui.HBox(Palette.Space2);
        var text = Ui.VBox(0);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (_renaming == e.Index)
        {
            var edit = new LineEdit { Text = e.Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "RenameEdit" };
            int index = e.Index;
            void Done(string name) { _renaming = -1; if (name.Trim().Length > 0 && name.Trim() != e.Name) Send(new { rename = index, name = name.Trim() }); else Fill(); }
            edit.TextSubmitted += Done;
            text.AddChild(edit);
            row.AddChild(text);
            row.AddChild(Ui.Ghost(UiLanguage.T("OK"), () => Done(edit.Text)));
            card.AddChild(row);
            Callable.From(() => { if (IsInstanceValid(edit)) edit.GrabFocus(); }).CallDeferred();
            return card;
        }
        text.AddChild(Ui.Text(e.Name, Ui.TextStyle.Body));
        var sub = new List<string>();
        if (e.Where.Length > 0) sub.Add(e.Where);
        if (_creatures)
        {
            if (e.Party) sub.Add(UiLanguage.T("In your party"));
            else if (!e.Here) sub.Add(UiLanguage.T("Not in this module"));
        }
        else
        {
            sub.Add(UiLanguage.T(FamiliarityName(e.Familiarity)));
            if (!e.Here) sub.Add(UiLanguage.T("Not in this module"));
        }
        if (sub.Count > 0) text.AddChild(Ui.Text(string.Join("  ·  ", sub), Ui.TextStyle.Caption, Palette.TextMuted));
        row.AddChild(text);
        int pick = e.Index;
        if (!_creatures)
        {
            var rename = Ui.Ghost(UiLanguage.T("Rename"), () => { _renaming = pick; Fill(); });
            rename.Name = "Rename" + pick;
            row.AddChild(rename);
        }
        var choose = Ui.Primary(UiLanguage.T("Choose"), () => { _open = false; Send(new { pick }); Visible = false; });
        choose.Name = "Choose" + pick;
        row.AddChild(choose);
        card.AddChild(row);
        return card;
    }
}
