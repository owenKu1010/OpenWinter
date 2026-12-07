using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// A rune circle's active powers (request 669, J4; Races of Stone p.168–170): while the character stands in one whose power
/// it may use, runecircle-state lists them (gnome charm: charm monster on a creature, a bardic music use; goliath word: a
/// message to a creature in another word circle) with the creatures it may aim at and who last spoke to it. A button at the
/// top of the screen shows then; it opens this window, which sends runecircle-use {id, target, text}.
/// </summary>
public partial class RuneCircleWindow : UiTheme.Window
{
    public sealed record Ability(string Id, string Name, string Target, int UsesLeft);
    public sealed record Target(int Id, string Name);

    ClientSession _session = null!;
    List<Ability> _abilities = [];
    List<Target> _targets = [];
    string _reply = "";
    Button _hudButton = null!;
    VBoxContainer _rows = null!;

    /// <summary>The window and its HUD button (add both).</summary>
    public static (RuneCircleWindow Window, Button Button) Create(ClientSession session)
    {
        var w = Create<RuneCircleWindow>(UiLanguage.T("Rune circle"), new Vector2(460, 440), "magic");
        w._session = session;
        w.MinSize = new Vector2(380, 260);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space2);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        w.Body.AddChild(scroll);
        w.Visible = false;
        var b = Ui.Primary(UiLanguage.T("Rune circle"), () => { session.Request("runecircle-list", new { }); w.Visible = true; WindowStack.Activate(w); });
        b.Name = "RuneCircleButton";
        b.Visible = false;
        b.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        b.OffsetTop = 64; b.OffsetBottom = 96; b.OffsetLeft = -70; b.OffsetRight = 70;
        b.GrowHorizontal = Control.GrowDirection.Both;
        w._hudButton = b;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return (w, b);
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "runecircle-state") return;
        using var doc = JsonDocument.Parse(m.Json);
        var r = doc.RootElement;
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : 0;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        _abilities = r.TryGetProperty("abilities", out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(x => new Ability(S(x, "id"), S(x, "name"), S(x, "target"), x.TryGetProperty("usesLeft", out var u) && u.TryGetInt32(out int n) ? n : -1)).ToList() : [];
        _targets = r.TryGetProperty("targets", out var t) && t.ValueKind == JsonValueKind.Array
            ? t.EnumerateArray().Select(x => new Target(I(x, "id"), S(x, "name"))).ToList() : [];
        _reply = S(r, "reply");
        _hudButton.Visible = _abilities.Count > 0;
        if (_abilities.Count == 0) Visible = false;
        Fill();
    }

    void Fill()
    {
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        foreach (var ab in _abilities)
        {
            var box = new PanelContainer();
            box.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), 5, new Color(1, 1, 1, 0.1f), 1, 10, 6));
            var v = Ui.VBox(Palette.Space1);
            string uses = ab.UsesLeft < 0 ? "" : "  ·  " + UiLanguage.F("{0} uses left", ab.UsesLeft);
            v.AddChild(Ui.Text(ab.Name + uses, Ui.TextStyle.Strong));
            bool spent = ab.UsesLeft == 0;
            LineEdit? text = null;
            if (ab.Target == "message")
            {
                text = new LineEdit { PlaceholderText = UiLanguage.T("Your message (25 words at most)"), Name = "RuneText_" + ab.Id };
                v.AddChild(text);
                if (_reply.Length > 0)
                {
                    var re = Ui.Ghost(UiLanguage.F("Reply to {0}", _reply), () => Use(ab, -1, text));
                    re.Name = "RuneReply";
                    re.Disabled = spent;
                    v.AddChild(re);
                }
            }
            if (_targets.Count == 0) v.AddChild(Ui.Text(UiLanguage.T(ab.Target == "message" ? "No one stands in another word circle." : "No creature in reach."), Ui.TextStyle.Caption, Palette.TextMuted));
            var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            foreach (var t in _targets)
            {
                var b = Ui.Ghost(t.Name, () => Use(ab, t.Id, text));
                b.Name = $"Rune_{ab.Id}_{t.Id}";
                b.Disabled = spent;
                flow.AddChild(b);
            }
            v.AddChild(flow);
            box.AddChild(v);
            _rows.AddChild(box);
        }
    }

    void Use(Ability ab, int target, LineEdit? text)
    {
        string words = text?.Text.Trim() ?? "";
        if (ab.Target == "message" && words.Length == 0) { text?.GrabFocus(); return; }
        // target -1: the reply, its own id ("reply": back to whoever spoke last).
        if (target < 0) _session.Request("runecircle-use", new { id = "reply", text = words });
        else _session.Request("runecircle-use", new { id = ab.Id, target, text = words });
        if (text != null) text.Text = "";
    }
}
