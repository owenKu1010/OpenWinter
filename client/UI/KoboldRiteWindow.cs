using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The kobold's Dragon Rite and Greater Dragon Rite (server: ForkKoboldRite, request 436, PnP only). Shows what the rites
/// ask for and which of it is met, takes the gem and (for the rite) the first-level sorcerer spell, starts the rite, and
/// follows the fast and the trance; the player can abandon it. Opened from the character sheet.
/// </summary>
public partial class KoboldRiteWindow : UiTheme.Window
{
    public const string Kind = "kobold-rite";

    public static KoboldRiteWindow? Instance { get; private set; }

    ClientSession _session = null!;
    VBoxContainer _body = null!;
    JsonDocument? _doc;
    int _gem = -1, _spell = -1;

    public static KoboldRiteWindow Create(ClientSession session)
    {
        var w = Create<KoboldRiteWindow>(UiLanguage.T("Dragon rite"), new Vector2(520, 560), "heal");
        w._session = session;
        w.MinSize = new Vector2(420, 360);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space2);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        w.Body.AddChild(scroll);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>Opens the window under <paramref name="host"/> (made once), asking for the present state.</summary>
    public static void Show(Node host, ClientSession session)
    {
        if (Instance == null || !GodotObject.IsInstanceValid(Instance)) { var w = Create(session); host.AddChild(w); }
        Instance!.Open();
    }

    public void Open()
    {
        _session.Request(Kind, new { });
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        _doc?.Dispose();
        _doc = JsonDocument.Parse(m.Json);
        Rebuild(_doc.RootElement);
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

    void Rebuild(JsonElement d)
    {
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        string stage = Str(d, "stage");
        if (!Bool(d, "kobold")) { Line(UiLanguage.T("Only a kobold can undergo the dragon rite.")); return; }
        if (stage == "classic") { Line(UiLanguage.T("The dragon rite is a table-top rule; it is not part of the classic rules.")); return; }
        _body.AddChild(Ui.Text(UiLanguage.T("Dragon rite"), Ui.TextStyle.Heading));
        Line(UiLanguage.F("Dragon Rite: {0}", UiLanguage.T(Bool(d, "rite") ? "done" : "not yet")), Bool(d, "rite") ? Palette.Success : null);
        Line(UiLanguage.F("Greater Dragon Rite: {0}", UiLanguage.T(Bool(d, "greater") ? "done" : "not yet")), Bool(d, "greater") ? Palette.Success : null);
        if (stage is "fasting" or "trance") { Running(d, stage); return; }
        Ready(d);
    }

    void Running(JsonElement d, string stage)
    {
        string kind = Str(d, "kind");
        int done = Int(d, "done"), total = stage == "fasting" ? Int(d, "fastHours") : Int(d, "tranceHours", 24);
        Line(UiLanguage.F(kind == "greater" ? "Greater Dragon Rite under way: {0}" : "Dragon Rite under way: {0}", UiLanguage.T(stage == "fasting" ? "fasting" : "trance")), Palette.AccentBright);
        Line(UiLanguage.F("{0} of {1} game hours", done, total));
        Line(UiLanguage.T(stage == "fasting"
            ? "Fighting ends the whole rite. Do not eat or rest in a way that breaks the fast."
            : "Stay in this place and do not fight; moving away or leaving the area ends the rite."), Palette.TextMuted);
        _body.AddChild(Ui.Button("Abandon the rite", () => _session.Request("kobold-rite-abandon", new { })));
    }

    void Ready(JsonElement d)
    {
        bool fast = Bool(d, "fastOption");
        Line(fast
            ? UiLanguage.T("The fast is shortened to one game hour (house option).")
            : UiLanguage.F("The fast takes {0} game hours, then a trance of {1} game hours.", Int(d, "fastHours"), Int(d, "tranceHours", 24)), Palette.TextMuted);
        if (!d.TryGetProperty("checks", out var checks)) return;
        var gems = new List<(int item, string name)>();
        if (d.TryGetProperty("gems", out var ga) && ga.ValueKind == JsonValueKind.Array)
            foreach (var g in ga.EnumerateArray()) gems.Add((Int(g, "item"), Str(g, "name") + " (" + Int(g, "value") + ")"));
        var spells = new List<(int id, string name)>();
        if (d.TryGetProperty("spells", out var sa) && sa.ValueKind == JsonValueKind.Array)
            foreach (var s in sa.EnumerateArray()) spells.Add((Int(s, "id"), Str(s, "name")));
        _gem = gems.Count > 0 ? gems[0].item : -1;
        _spell = spells.Count > 0 ? spells[0].id : -1;

        Picker("Gem to offer", gems.Select(g => g.name).ToList(), i => _gem = gems[i].item);
        Picker("Spell the rite grants", spells.Select(s => s.name).ToList(), i => _spell = spells[i].id);

        foreach (var kind in new[] { "rite", "greater" })
        {
            if (!checks.TryGetProperty(kind, out var list) || list.ValueKind != JsonValueKind.Array) continue;
            _body.AddChild(Ui.Section(kind == "rite" ? "Dragon Rite" : "Greater Dragon Rite"));
            bool all = true;
            foreach (var c in list.EnumerateArray())
            {
                bool ok = Bool(c, "ok");
                all &= ok;
                string need = c.TryGetProperty("need", out var n) ? (n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : n.ToString()) : "";
                Line((ok ? "✔ " : "✘ ") + UiLanguage.T(CheckText(Str(c, "code"))) + (need.Length > 0 && need != "0" ? " (" + need + ")" : ""), ok ? Palette.Success : Palette.Danger);
            }
            string k = kind;
            var start = Ui.Primary(UiLanguage.T(kind == "rite" ? "Begin the Dragon Rite" : "Begin the Greater Dragon Rite"),
                () => _session.Request(Kind, new { kind = k, spell = k == "rite" ? _spell : -1, gem = _gem }));
            start.Disabled = !all || _gem < 0 || (k == "rite" && _spell < 0);
            _body.AddChild(start);
        }
    }

    void Picker(string label, List<string> names, Action<int> chosen)
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(l);
        var o = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        foreach (var n in names) o.AddItem(n);
        if (names.Count == 0) o.Disabled = true;
        o.ItemSelected += i => chosen((int)i);
        row.AddChild(o);
        _body.AddChild(row);
    }

    static string CheckText(string code) => code switch
    {
        "pnp" => "Table-top rules are on",
        "race" => "You are a kobold",
        "once" => "Not done before",
        "gem" => "A gem of enough value in your pack",
        "spell" => "A first-level sorcerer spell chosen",
        "rite" => "The Dragon Rite is done",
        "hd" => "Enough hit dice",
        "sorcerer" => "A sorcerer level",
        "feat" => "The required feat",
        _ => code,
    };
}
