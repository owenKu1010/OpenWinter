using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// Legendary locations (server: ForkLegendLoc, request 439, PnP only; Complete Scoundrel "Legendary Locations"). The server
/// tells the client when the player's creature stands in a place (or leaves it), when a run begins, is broken or ends, and
/// when a feat is to be chosen. The window opens by itself on those, shows what the place asks for (which of it is met),
/// the way it is taken up (begin, perform, choose) and the progress, and closes when the creature leaves.
/// </summary>
public partial class LegendLocWindow : UiTheme.Window
{
    public const string Kind = "legend-loc";

    ClientSession _session = null!;
    VBoxContainer _body = null!;
    JsonDocument? _doc;

    public static LegendLocWindow Create(ClientSession session)
    {
        var w = Create<LegendLocWindow>(UiLanguage.T("Legendary location"), new Vector2(480, 480), "heal");
        w._session = session;
        w.MinSize = new Vector2(400, 300);
        w.MaxSize = new Vector2(900, 1100);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space2);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        w.Body.AddChild(scroll);
        w.Visible = false;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        _doc?.Dispose();
        _doc = JsonDocument.Parse(m.Json);
        var d = _doc.RootElement;
        string stage = Str(d, "stage");
        if (stage is "none" or "classic" or "")
        {
            Visible = false;
            return;
        }
        Rebuild(d, stage);
        if (!Visible)
        {
            if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
            Visible = true;
            MoveToFront();
        }
    }

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement d, string n, int dflt = 0) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : dflt;
    static bool Bool(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    void Line(string text, Color? color = null)
    {
        var l = Ui.Text(text, Ui.TextStyle.Body, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(l);
    }

    void Rebuild(JsonElement d, string stage)
    {
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        string name = Str(d, "name");
        _body.AddChild(Ui.Text(name.Length > 0 ? name : Str(d, "id"), Ui.TextStyle.Heading));
        if (Bool(d, "earned")) Line(UiLanguage.T("You already hold what this place gives."), Palette.Success);
        string method = Str(d, "method");
        Line(UiLanguage.T(MethodText(method)), Palette.TextMuted);
        if (Int(d, "cap") > 0) Line(UiLanguage.F("At most {0} may hold it at once ({1} now).", Int(d, "cap"), Int(d, "holders")), Palette.TextMuted);
        if (Str(d, "check") is { Length: > 0 } chk) Line(CheckText(chk, Bool(d, "noTake10")), Palette.TextMuted);

        switch (stage)
        {
            case "check": Checks(d, method); break;
            case "running":
                Line(UiLanguage.F("{0} of {1} game minutes", Int(d, "done"), Int(d, "need")), Palette.AccentBright);
                Line(UiLanguage.T("Stay in this place and do not fight; leaving or fighting ends the attempt."), Palette.TextMuted);
                _body.AddChild(Ui.Button("Abandon the place", () => Act("abandon")));
                break;
            case "choose": Choose(d); break;
        }
        // request 763: in the engine's own scene the place has a fixed challenge, or a week to live through
        if (Bool(d, "trial")) _body.AddChild(Ui.Primary(UiLanguage.T("Try the challenge again"), () => Act("trial")));
        if (Bool(d, "endure")) _body.AddChild(Ui.Primary(UiLanguage.T("Endure the week"), () => Act("endure")));
    }

    void Checks(JsonElement d, string method)
    {
        bool all = true;
        if (d.TryGetProperty("checks", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var c in list.EnumerateArray())
            {
                bool ok = Bool(c, "ok");
                all &= ok;
                string need = c.TryGetProperty("need", out var n) ? (n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : n.ToString()) : "";
                Line((ok ? "✔ " : "✘ ") + UiLanguage.T(CodeText(Str(c, "code"))) + (need.Length > 0 && need != "0" ? " (" + need + ")" : ""), ok ? Palette.Success : Palette.Danger);
            }
        // imprison starts by itself once the conditions are met; the others are begun by the player
        if (method == "meditate") { var b = Ui.Primary(UiLanguage.T("Begin meditating"), () => Act("begin")); b.Disabled = !all; _body.AddChild(b); }
        else if (method == "perform") { var b = Ui.Primary(UiLanguage.T("Perform"), () => Act("perform")); b.Disabled = !all; _body.AddChild(b); }
        else if (method == "imprison") Line(UiLanguage.T("It begins by itself once the conditions are met."), Palette.TextMuted);
    }

    void Choose(JsonElement d)
    {
        Line(UiLanguage.T("Choose the feat this place gives."), Palette.AccentBright);
        if (!d.TryGetProperty("choices", out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var c in list.EnumerateArray())
        {
            int feat = Int(c, "feat");
            _body.AddChild(Ui.Button(Str(c, "name"), () => _session.Request(Kind, new { action = "choose", feat })));
        }
    }

    void Act(string action) => _session.Request(Kind, new { action });

    string SkillName(string id)
    {
        if (!int.TryParse(id, out int n)) return id;
        var t = _session.Content?.Resources.TwoDA("skills");
        return t != null && n >= 0 && n < t.RowCount ? t.Get(n, "Label") : id;
    }

    string CheckText(string check, bool noTake10)
    {
        var p = check.Split(':');
        if (p.Length < 3) return check;
        string what = p[0] == "skill" ? SkillName(p[1]) : UiLanguage.T("Ability") + " " + p[1];
        string text = UiLanguage.F("Check: {0} DC {1}", what, p[2]);
        return noTake10 ? text + " " + UiLanguage.T("(cannot take 10)") : text;
    }

    static string MethodText(string method) => method switch
    {
        "imprison" => "Stay in the place for the whole time.",
        "meditate" => "Meditate in the place, then a check ends it.",
        "perform" => "Perform here; one check decides it.",
        "script" => "The place's own story decides it.",
        _ => "",
    };

    static string CodeText(string code) => code switch
    {
        "pnp" => "Table-top rules are on",
        "once" => "Not held before",
        "level" => "Level high enough",
        "prereq" => "The place's requirement is met",
        "spent" => "The place has not lost its power",
        "charge" => "The place is ready again",
        "choice" => "A feat can be chosen",
        _ => code,
    };
}
