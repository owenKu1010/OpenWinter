using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The limited wish window (K, 專案資料/k_wish/協定-願望窗-C.md; server ForkChoiceSpells, system CHOICESPELLS, tabletop only).
/// The engine's "wish-pick" lists the spells the wish can copy; the player picks one (searched, grouped by circle),
/// then a target in the world (a creature or object, or a point on the ground; a personal spell takes none), and the
/// window answers "wish-answer". "Undo harmful magic" is the wish's other use (spell -1, a creature). Closing answers
/// cancel. A refusal (out of range, short of gold or experience) comes as a chat line and the wish waits on.
/// </summary>
public partial class WishWindow : UiTheme.Window
{
    public const string PickKind = "wish-pick", DoneKind = "wish-done", AnswerRequest = "wish-answer";

    public sealed record Choice(int Spell, int Level, string Range, string Targets);

    ClientSession _session = null!;
    Interaction? _interaction;
    int _id;
    int _xp = 300;
    List<Choice> _spells = [];
    string _search = "";
    int _circle = -1;
    Choice? _picked;
    LineEdit _find = null!;
    OptionButton _circles = null!;
    VBoxContainer _list = null!;
    Label _cost = null!, _chosen = null!, _hint = null!;
    Button _cast = null!;

    public static WishWindow Create(ClientSession session, Interaction? interaction)
    {
        var w = Create<WishWindow>(UiLanguage.T("Limited wish"), new Vector2(560, 640), "magic");
        w._session = session;
        w._interaction = interaction;
        w.MinSize = new Vector2(440, 420);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();

        w._cost = Ui.Text("", Ui.TextStyle.Secondary);
        w._cost.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._cost);

        var filters = Ui.HBox(Palette.Space2);
        w._find = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true, Name = "WishSearch" };
        w._find.TextChanged += t => { w._search = t.Trim(); w.Rebuild(); };
        filters.AddChild(w._find);
        w._circles = new OptionButton { Name = "WishCircle" };
        w._circles.ItemSelected += i => { w._circle = (int)i - 1; w.Rebuild(); };
        filters.AddChild(w._circles);
        w.Body.AddChild(filters);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space1);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        w.Body.AddChild(scroll);

        w._chosen = Ui.Text("", Ui.TextStyle.Strong, Palette.Accent);
        w.Body.AddChild(w._chosen);
        w._hint = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        w._hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._hint);

        var buttons = Ui.HBox(Palette.Space2);
        var undo = Ui.Ghost(UiLanguage.T("Undo harmful magic"), () => w.Aim(null));
        undo.TooltipText = UiLanguage.T("Ends confusion, a curse, charm, domination or fear on a creature you pick.");
        undo.Name = "WishUndo";
        buttons.AddChild(undo);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        w._cast = Ui.Primary(UiLanguage.T("Make the wish"), () => { if (w._picked != null) w.Aim(w._picked); });
        w._cast.Name = "WishCast";
        buttons.AddChild(w._cast);
        w.Body.AddChild(buttons);

        w.Closed += () => { if (w._id != 0) w.Send(new { id = w._id, cancel = true }); w._id = 0; };
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == DoneKind)
        {
            // The wish came true: the window goes without a cancel.
            using var d = JsonDocument.Parse(m.Json);
            if (d.RootElement.TryGetProperty("id", out var i) && i.TryGetInt32(out var id) && id == _id) { _id = 0; Visible = false; }
            return;
        }
        if (m.Kind != PickKind) return;
        using var doc = JsonDocument.Parse(m.Json);
        Receive(Parse(doc.RootElement));
        Visible = true;
        WindowStack.Activate(this);
    }

    public sealed record Pick(int Id, int Xp, List<Choice> Spells);

    public static Pick Parse(JsonElement e)
    {
        static int I(JsonElement o, string k, int d = 0) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : d;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";
        var list = new List<Choice>();
        if (e.TryGetProperty("spells", out var a) && a.ValueKind == JsonValueKind.Array)
            foreach (var x in a.EnumerateArray()) list.Add(new Choice(I(x, "spell", -1), I(x, "level"), S(x, "range"), S(x, "targets")));
        return new Pick(I(e, "id"), I(e, "xp", 300), list);
    }

    public void Receive(Pick p)
    {
        _id = p.Id;
        _xp = p.Xp;
        _spells = p.Spells.Where(s => s.Spell >= 0).ToList();
        _picked = null;
        _cost.Text = UiLanguage.F("The wish costs {0} experience. A copied spell's material component worth more than 1,000 gold must still be paid. Saving throws are as against a 7th-circle spell.", _xp);
        _circles.Clear();
        _circles.AddItem(UiLanguage.T("All circles"));
        foreach (int lv in _spells.Select(s => s.Level).Distinct().Order()) _circles.AddItem(UiLanguage.F("Circle {0}", lv), lv + 1);
        _circle = -1;
        _find.Text = _search = "";
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var c in _list.GetChildren()) c.QueueFree();
        int circle = _circle < 0 ? -1 : _circles.GetItemId(_circle + 1) - 1;
        var shown = _spells.Where(s => circle < 0 || s.Level == circle)
            .Select(s => (s, name: SpellName(s.Spell)))
            .Where(x => _search.Length == 0 || x.name.Contains(_search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.s.Level).ThenBy(x => x.name, StringComparer.CurrentCulture).ToList();
        foreach (var group in shown.GroupBy(x => x.s.Level))
        {
            _list.AddChild(Ui.Text(UiLanguage.F("Circle {0}", group.Key), Ui.TextStyle.Heading));
            foreach (var (s, name) in group) _list.AddChild(Row(s, name));
        }
        if (shown.Count == 0) _list.AddChild(Ui.Text(UiLanguage.T(_spells.Count == 0 ? "No spell to copy." : "No spell matches."), Ui.TextStyle.Secondary));
        _chosen.Text = _picked == null ? UiLanguage.T("Pick a spell to copy.") : UiLanguage.F("Copy: {0}", SpellName(_picked.Spell));
        _hint.Text = _picked == null ? "" : UiLanguage.T(_picked.Range.Equals("P", StringComparison.OrdinalIgnoreCase)
            ? "A personal spell: it takes effect on you." : "Then click a creature, an object or a spot on the ground (right-click cancels).");
        _cast.Disabled = _picked == null;
    }

    Control Row(Choice s, string name)
    {
        var b = new Button { ToggleMode = true, ButtonPressed = _picked == s, Alignment = HorizontalAlignment.Left, Flat = _picked != s, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Wish" + s.Spell };
        b.Text = "  " + name;
        b.Icon = SpellIcon(s.Spell);
        b.ExpandIcon = false;
        b.AddThemeConstantOverride("icon_max_width", 28);
        b.TooltipText = UiLanguage.T(RangeName(s.Range));
        b.Pressed += () => { _picked = s; Rebuild(); };
        return b;
    }

    static string RangeName(string r) => r.ToUpperInvariant() switch
    {
        "P" => "Range: personal",
        "T" => "Range: touch",
        "S" => "Range: short",
        "M" => "Range: medium",
        "L" => "Range: long",
        _ => "Range: special",
    };

    /// <summary>Picks where the wish goes (<paramref name="s"/> null: Undo harmful magic, on a creature) and answers.</summary>
    void Aim(Choice? s)
    {
        if (_id == 0) return;
        int spell = s?.Spell ?? -1;
        if (s != null && s.Range.Equals("P", StringComparison.OrdinalIgnoreCase)) { Answer(new { id = _id, spell, target = _session.ControlledId }); return; }
        if (_interaction == null) { Answer(new { id = _id, spell, target = _session.ControlledId }); return; }
        Visible = false;
        _interaction.Targeting = (target, point) =>
        {
            _interaction.Targeting = null;
            if (target != null) Answer(new { id = _id, spell, target = target.ObjectId });
            else if (point is { } p && s != null) Answer(new { id = _id, spell, point = true, x = p.X, y = p.Y, z = p.Z });
            Visible = true;   // cancelled, or waiting to hear whether the wish was taken
        };
    }

    void Answer(object body)
    {
        Send(body);
        // A refusal comes as a chat line and the wish waits on, so the window stays for another pick; a wish taken, or
        // the window closed, ends it (the engine ignores a cancel for a wish already granted).
        _hint.Text = UiLanguage.T("Wish sent. If it is refused, the reason is in the chat and you may pick again.");
    }

    void Send(object body) => _session.Request(AnswerRequest, body);

    string SpellName(int spell)
    {
        var res = _session.Content?.Resources;
        if (res == null) return spell.ToString();
        string strref = res.TwoDA("spells").Get(spell, "Name");
        return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } name ? name : res.TwoDA("spells").Get(spell, "Label");
    }

    Texture2D? SpellIcon(int spell)
    {
        if (_session.Content is not { } content) return null;
        string icon = content.Resources.TwoDA("spells").Get(spell, "IconResRef");
        return icon.Length > 0 && icon != "****" ? content.Textures.Get(icon)?.Texture : null;
    }
}
