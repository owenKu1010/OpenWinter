using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The cohort window (G6, docs/COHORT.md on zh-newsys-control; server ForkCohortTalk, system COHORT, tabletop only). Talking
/// to one's own cohort sends the notify "cohort" in place of PRC8's prc_cohort_convo: who it is, its tactics (stealth:
/// never / always / until the next fight; defend the master), what it can identify of the master's unknown items, and
/// dismissal (asked twice). "cohort-gone" closes it. Casting, feats and gear stay on the radial menu and party control.
/// </summary>
public partial class CohortWindow : UiTheme.Window
{
    public const string Kind = "cohort", GoneKind = "cohort-gone";

    public sealed record Item(uint Id, string Resref, string Name, int Stack, bool Identified);
    public sealed record State(uint Target, string Name, int Level, int Stealth, bool Defend, int Unidentified, List<string> Identified, string Error)
    {
        /// <summary>The master's unidentified items (G6: named by their base item until known); after cohort-identify, everything tried.</summary>
        public List<Item> Items { get; init; } = [];
    }

    ClientSession _session = null!;
    State? _state;
    VBoxContainer _rows = null!, _standBox = null!;
    DM.DmBlueprintPreview? _stand;
    uint _item;
    bool _confirmDismiss;

    public static CohortWindow Create(ClientSession session)
    {
        var w = Create<CohortWindow>(UiLanguage.T("Cohort"), new Vector2(420, 360), "party");
        w._session = session;
        w.MinSize = new Vector2(360, 260);
        var cols = Ui.HBox(Palette.Space4);
        w.Body.AddChild(cols);
        w._rows = Ui.VBox(Palette.Space3);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.AddChild(w._rows);
        // the item picked from the list, in 3D
        w._standBox = Ui.VBox(0);
        w._standBox.CustomMinimumSize = new Vector2(240, 240);
        w._standBox.SizeFlagsVertical = SizeFlags.ShrinkBegin;   // a square stand, not stretched to the window's height
        w._standBox.Visible = false;
        cols.AddChild(w._standBox);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        w.Closed += () => { w._confirmDismiss = false; };
        return w;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == GoneKind)
        {
            using var g = JsonDocument.Parse(m.Json);
            if (_state != null && g.RootElement.TryGetProperty("target", out var t) && t.TryGetUInt32(out var id) && id == _state.Target) { _state = null; Visible = false; }
            return;
        }
        if (m.Kind != Kind) return;
        using var doc = JsonDocument.Parse(m.Json);
        var s = Parse(doc.RootElement);
        if (_state?.Target != s.Target) _confirmDismiss = false;
        _state = s;
        Fill();
        if (!Visible) { Visible = true; WindowStack.Activate(this); }
    }

    public static State Parse(JsonElement e)
    {
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        uint target = e.TryGetProperty("target", out var t) && t.TryGetUInt32(out var id) ? id : 0;
        var names = new List<string>();
        if (e.TryGetProperty("identified", out var a) && a.ValueKind == JsonValueKind.Array)
            foreach (var x in a.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) names.Add(x.GetString() ?? "");
        var items = new List<Item>();
        if (e.TryGetProperty("items", out var its) && its.ValueKind == JsonValueKind.Array)
            foreach (var x in its.EnumerateArray())
                items.Add(new Item(x.TryGetProperty("id", out var iv) && iv.TryGetUInt32(out var iid) ? iid : 0,
                    x.TryGetProperty("resref", out var rv) ? rv.GetString() ?? "" : "", x.TryGetProperty("name", out var nv) ? nv.GetString() ?? "" : "",
                    Math.Max(1, I(x, "stack")), x.TryGetProperty("identified", out var dv) && dv.ValueKind == JsonValueKind.True));
        return new State(target, e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "", I(e, "level"), I(e, "stealth"),
            e.TryGetProperty("defend", out var d) && d.ValueKind == JsonValueKind.True, I(e, "unidentified"), names,
            e.TryGetProperty("error", out var er) && er.ValueKind == JsonValueKind.String ? er.GetString() ?? "" : "") { Items = items };
    }

    void Send(string request, object body) => _session.Request(request, body);

    void ShowItem(Item it)
    {
        if (it.Resref.Length == 0) { _standBox.Visible = false; return; }
        if (_stand == null && _session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _stand.CustomMinimumSize = new Vector2(240, 240);
            _standBox.AddChild(_stand);
        }
        if (_stand == null) return;
        _standBox.Visible = true;
        _stand.ShowItem(it.Resref);
    }

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        if (_state is not { } s) return;
        uint target = s.Target;

        _rows.AddChild(Ui.Text(s.Name, Ui.TextStyle.Heading));
        _rows.AddChild(Ui.Text(UiLanguage.F("Level {0} cohort", s.Level), Ui.TextStyle.Secondary));

        // Tactics.
        _rows.AddChild(Ui.Text(UiLanguage.T("Tactics"), Ui.TextStyle.Strong, Palette.Accent));
        var stealthRow = Ui.HBox(Palette.Space2);
        stealthRow.AddChild(Ui.Text(UiLanguage.T("Move stealthily"), Ui.TextStyle.Body));
        var stealth = new OptionButton { Name = "CohortStealth", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        stealth.AddItem(UiLanguage.T("Never"), 0);
        stealth.AddItem(UiLanguage.T("Always"), 1);
        stealth.AddItem(UiLanguage.T("Until the next fight"), 2);
        stealth.Selected = Math.Clamp(s.Stealth, 0, 2);
        stealth.ItemSelected += i => Send("cohort-tactics", new { target, stealth = stealth.GetItemId((int)i) });
        stealthRow.AddChild(stealth);
        _rows.AddChild(stealthRow);
        var defend = new CheckBox { Text = UiLanguage.T("Stay close and defend me"), ButtonPressed = s.Defend, Name = "CohortDefend" };
        defend.Toggled += on => Send("cohort-tactics", new { target, defend = on });
        _rows.AddChild(defend);

        // Identifying the master's items with its Lore.
        _rows.AddChild(Ui.Text(UiLanguage.T("Identify items"), Ui.TextStyle.Strong, Palette.Accent));
        var idRow = Ui.HBox(Palette.Space2);
        var count = Ui.Text(s.Unidentified > 0 ? UiLanguage.F("You carry {0} unidentified items.", s.Unidentified) : UiLanguage.T("You carry no unidentified items."), Ui.TextStyle.Body);
        count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        idRow.AddChild(count);
        var identify = Ui.Ghost(UiLanguage.T("Have it identify them"), () => Send("cohort-identify", new { target }));
        identify.Disabled = s.Unidentified == 0;
        identify.TooltipText = UiLanguage.T("Your cohort tries its Lore on each of them.");
        idRow.AddChild(identify);
        _rows.AddChild(idRow);
        if (s.Items.Count > 0)
        {
            var list = Ui.VBox(2);
            foreach (var it in s.Items)
            {
                var pick = it;
                string label = (it.Stack > 1 ? $"{it.Name} ×{it.Stack}" : it.Name) + (it.Identified ? "  ·  " + UiLanguage.T("identified") : "");
                var b = Ui.Button(label, () => { _item = pick.Id; ShowItem(pick); Fill(); });
                b.Name = "CohortItem" + it.Id;
                b.ToggleMode = true;
                b.Alignment = HorizontalAlignment.Left;
                b.SetPressedNoSignal(it.Id == _item);
                if (it.Identified) b.AddThemeColorOverride("font_color", Palette.Success);
                list.AddChild(b);
            }
            _rows.AddChild(list);
            var shown = s.Items.FirstOrDefault(x => x.Id == _item) ?? s.Items[0];
            _item = shown.Id;
            ShowItem(shown);
        }
        else _standBox.Visible = false;
        if (s.Identified.Count > 0 && s.Items.Count == 0)
            _rows.AddChild(Ui.Text(UiLanguage.F("Identified: {0}", string.Join(UiLanguage.T(", "), s.Identified)), Ui.TextStyle.Caption, Palette.TextMuted));

        _rows.AddChild(Ui.Text(UiLanguage.T("Spells, feats and gear: right-click your cohort, or take control of it."), Ui.TextStyle.Caption, Palette.TextMuted));

        // Dismissal, asked twice.
        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (_confirmDismiss)
        {
            bottom.AddChild(Ui.Text(UiLanguage.T("Dismiss for good? It hands you what it carries and leaves."), Ui.TextStyle.Body, Palette.Danger));
            bottom.AddChild(Ui.Ghost(UiLanguage.T("Keep"), () => { _confirmDismiss = false; Fill(); }));
            var yes = Ui.Primary(UiLanguage.T("Dismiss"), () => { _confirmDismiss = false; Send("cohort-dismiss", new { target }); });
            yes.Name = "CohortDismissYes";
            bottom.AddChild(yes);
        }
        else
        {
            var dismiss = Ui.Ghost(UiLanguage.T("Dismiss cohort"), () => { _confirmDismiss = true; Fill(); });
            dismiss.Name = "CohortDismiss";
            bottom.AddChild(dismiss);
        }
        _rows.AddChild(bottom);

        if (s.Error.Length > 0)
            _rows.AddChild(Ui.Text(UiLanguage.T(s.Error), Ui.TextStyle.Body, Palette.Danger));
        Size = new Vector2(Size.X, 0);
        ResetSize();
    }
}
