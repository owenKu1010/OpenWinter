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

    public sealed record State(uint Target, string Name, int Level, int Stealth, bool Defend, int Unidentified, List<string> Identified, string Error);

    ClientSession _session = null!;
    State? _state;
    VBoxContainer _rows = null!;
    bool _confirmDismiss;

    public static CohortWindow Create(ClientSession session)
    {
        var w = Create<CohortWindow>(UiLanguage.T("Cohort"), new Vector2(420, 360), "party");
        w._session = session;
        w.MinSize = new Vector2(360, 260);
        w._rows = Ui.VBox(Palette.Space3);
        w.Body.AddChild(w._rows);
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
        return new State(target, e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "", I(e, "level"), I(e, "stealth"),
            e.TryGetProperty("defend", out var d) && d.ValueKind == JsonValueKind.True, I(e, "unidentified"), names,
            e.TryGetProperty("error", out var er) && er.ValueKind == JsonValueKind.String ? er.GetString() ?? "" : "");
    }

    void Send(string request, object body) => _session.Request(request, body);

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
        if (s.Identified.Count > 0)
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
