using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Epic spells the engine's way (A4, zh-epicspells 0803b67b; 暫存/A4-傳奇法術窗協定.md), in place of the handbook's card 2
/// (PRC8's epic spell pages): the spells, which may be developed now (and why not), the ones known and the seven on the
/// radial; the seeds known; the contingent resurrection to release. epic-state asks; epic-develop {spell} after a confirm
/// showing gold, experience and days (no undo), epic-radial {spell, on}, epic-release; each answers epic-result
/// {op, code, spell, text} and a fresh state. The book's casting check: Spellcraft + 20 under the DC is a warning only.
/// </summary>
public partial class EpicWindow : UiTheme.Window
{
    public sealed record Seed(int Row, int Feat, string Name, int Dc, bool Known);
    public sealed record Spell(int Id, int Feat, string Name, string School, int Dc, int CastingXp, int Gold, int Xp, int Days,
        IReadOnlyList<int> Seeds, IReadOnlyList<string> Requires, bool Known, bool Radial, int Code);
    public sealed record State(bool Enabled, bool Caster, bool Learning, int SlotsLeft, int SlotsMax, int Spellcraft, int Gold, int XpSpare,
        int RadialMax, int RadialCount, bool ContingentRez, IReadOnlyList<Seed> Seeds, IReadOnlyList<Spell> Spells);

    public static bool Native { get; private set; }
    public static State? Last { get; private set; }
    static bool _asked;

    ClientSession _session = null!;
    bool _wanted;
    int _page, _selected = -1;
    string _search = "";
    HBoxContainer _head = null!;
    PillTabs _tabs = null!;
    VBoxContainer _rows = null!, _detail = null!;
    Label _message = null!;

    /// <summary>Once: ask quietly, so the handbook knows whether card 2 is ours.</summary>
    public static void Probe(ClientSession session)
    {
        if (_asked) return;
        _asked = true;
        session.Request("epic-state", new { });
    }

    public static EpicWindow Create(ClientSession session)
    {
        var w = Create<EpicWindow>(UiLanguage.T("Epic spells"), new Vector2(900, 620), "magic");
        w._session = session;
        w.MinSize = new Vector2(700, 420);
        w.MaxSize = new Vector2(1600, 1200);
        w.AddResizeHandle();
        w._head = Ui.HBox(Palette.Space2);
        w.Body.AddChild(w._head);
        w._tabs = new PillTabs();
        w._tabs.Add("Spells");
        w._tabs.Add("Seeds");
        w._tabs.Add("Contingency");
        w._tabs.Add("My spells");   // A4: spells of the caster's own (EpicWindow.Designs.cs)
        w._tabs.Select(0, notify: false);
        w._tabs.Changed += i => { w._page = i; w._selected = -1; w.Fill(); };
        w.Body.AddChild(w._tabs);
        var find = new LineEdit { PlaceholderText = UiLanguage.T("Search"), ClearButtonEnabled = true, Name = "EpicSearch" };
        find.TextChanged += t => { w._search = t.Trim(); w.Fill(); };
        w.Body.AddChild(find);
        var split = Ui.HBox(Palette.Space3);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(340, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._rows = Ui.VBox(Palette.Space1);
        w._rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._rows);
        split.AddChild(scroll);
        var right = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._detail = Ui.VBox(Palette.Space2);
        w._detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.AddChild(w._detail);
        split.AddChild(right);
        w.Body.AddChild(split);
        w._message = Ui.Text("", Ui.TextStyle.Caption);
        w._message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._message);
        w.Visible = false;
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => session.NotifyReceived -= w.OnNotify;
        return w;
    }

    public void Open()
    {
        _wanted = true;
        _message.Text = "";
        _session.Request("epic-state", new { });
        _session.Request("epic-designs", new { });
        if (Last != null) { Fill(); Visible = true; WindowStack.Activate(this); }
    }

    internal void OnNotify(NotifyMessage m)
    {
        if (OnDesignNotify(m)) return;
        if (m.Kind == "epic-result")
        {
            using var rd = JsonDocument.Parse(m.Json);
            var r = rd.RootElement;
            int code = r.TryGetProperty("code", out var c) && c.TryGetInt32(out int ci) ? ci : 0;
            string text = r.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
            _message.Text = text.Length > 0 ? UiLanguage.T(text) : UiLanguage.T(code == 0 ? "Done." : "That can't be done now.");
            _message.AddThemeColorOverride("font_color", code == 0 ? Palette.Success : Palette.Danger);
            return;
        }
        if (m.Kind != "epic-state") return;
        using var doc = JsonDocument.Parse(m.Json);
        Native = true;
        Last = Parse(doc.RootElement);
        if (!_wanted && !Visible) return;
        Fill();
        if (_wanted) { _wanted = false; Visible = true; WindowStack.Activate(this); }
    }

    public static State Parse(JsonElement r)
    {
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : 0;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        var seeds = r.TryGetProperty("seeds", out var ss) && ss.ValueKind == JsonValueKind.Array
            ? ss.EnumerateArray().Select(x => new Seed(I(x, "seed"), I(x, "feat"), S(x, "name"), I(x, "dc"), B(x, "known"))).ToList() : [];
        var spells = new List<Spell>();
        if (r.TryGetProperty("spells", out var sp) && sp.ValueKind == JsonValueKind.Array)
            foreach (var x in sp.EnumerateArray())
                spells.Add(new Spell(I(x, "spell"), I(x, "feat"), S(x, "name"), S(x, "school"), I(x, "dc"), I(x, "castingXp"), I(x, "gold"), I(x, "xp"), I(x, "days"),
                    x.TryGetProperty("seeds", out var sd) && sd.ValueKind == JsonValueKind.Array ? sd.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Number).Select(v => v.GetInt32()).ToList() : [],
                    x.TryGetProperty("requires", out var rq) && rq.ValueKind == JsonValueKind.Array ? rq.EnumerateArray().Select(v => S(v, "name")).ToList() : [],
                    B(x, "known"), B(x, "radial"), I(x, "code")));
        return new State(B(r, "enabled"), B(r, "caster"), B(r, "learning"), I(r, "slotsLeft"), I(r, "slotsMax"), I(r, "spellcraft"), I(r, "gold"), I(r, "xpSpare"),
            r.TryGetProperty("radialMax", out var rm) && rm.TryGetInt32(out int rmax) ? rmax : 7, I(r, "radialCount"), B(r, "contingentRez"), seeds, spells);
    }

    /// <summary>Why a spell can't be developed now (epic-result codes; the server's own sentence comes with a result).</summary>
    public static string CodeText(int code) => code switch
    {
        1 => "Epic spells are off in this game.",
        2 => "You need the Epic Spellcasting feat.",
        4 => "You already know this spell.",
        5 => "You don't know every seed it needs.",
        6 => "You don't meet its prerequisites.",
        7 => "You don't have the gold.",
        8 => "You don't have the experience to spare.",
        9 => "Not during a fight.",
        14 => "This module doesn't allow developing epic spells.",
        _ => "You can't develop this spell now.",
    };

    static string School(string letter) => letter.ToUpperInvariant() switch
    {
        "A" => "Abjuration", "C" => "Conjuration", "D" => "Divination", "E" => "Enchantment",
        "V" => "Evocation", "I" => "Illusion", "N" => "Necromancy", "T" => "Transmutation", _ => "",
    };

    void Fill()
    {
        if (Last is not { } st) return;
        foreach (var c in _head.GetChildren()) c.QueueFree();
        _head.AddChild(Chip.Create(UiLanguage.F("Epic spell slots {0}/{1}", st.SlotsLeft, st.SlotsMax), Palette.Magic));
        _head.AddChild(Chip.Create(UiLanguage.F("Spellcraft {0}", st.Spellcraft), Palette.TextSecondary));
        _head.AddChild(Chip.Create(UiLanguage.F("Radial {0}/{1}", st.RadialCount, st.RadialMax), Palette.TextSecondary));
        _head.AddChild(Chip.Create(UiLanguage.F("{0} gold", st.Gold), Palette.Accent));
        _head.AddChild(Chip.Create(UiLanguage.F("Spare XP {0}", st.XpSpare), Palette.Xp));
        if (!st.Caster) _head.AddChild(Ui.Text(UiLanguage.T("You need the Epic Spellcasting feat."), Ui.TextStyle.Caption, Palette.Danger));
        foreach (var c in _rows.GetChildren()) c.QueueFree();
        foreach (var c in _detail.GetChildren()) c.QueueFree();
        if (_page == 0) FillSpells(st);
        else if (_page == 1) FillSeeds(st);
        else if (_page == 2) FillContingency(st);
        else FillDesigns(st);
    }

    bool Matches(string name) => _search.Length == 0 || name.Contains(_search, StringComparison.OrdinalIgnoreCase);

    void Section(string title) => _rows.AddChild(Ui.Text(title, Ui.TextStyle.Strong, Palette.AccentDim.Lightened(0.3f)));

    void FillSpells(State st)
    {
        var shown = st.Spells.Where(s => Matches(s.Name)).ToList();
        if (_selected < 0 || !st.Spells.Any(s => s.Id == _selected)) _selected = shown.FirstOrDefault()?.Id ?? -1;
        void Group(string title, IEnumerable<Spell> list)
        {
            var l = list.OrderBy(s => s.Name, StringComparer.CurrentCulture).ToList();
            if (l.Count == 0) return;
            Section(title);
            foreach (var s in l)
            {
                var b = new Button { Text = s.Name + (s.Radial ? "  ◆" : ""), ToggleMode = true, ButtonPressed = s.Id == _selected, Alignment = HorizontalAlignment.Left,
                    FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Epic" + s.Id };
                if (!s.Known && s.Code != 0) b.Modulate = new Color(1, 1, 1, 0.55f);
                int id = s.Id;
                b.Pressed += () => { _selected = id; Fill(); };
                _rows.AddChild(b);
            }
        }
        Group(UiLanguage.T("Known"), shown.Where(s => s.Known));
        Group(UiLanguage.T("Can develop now"), shown.Where(s => !s.Known && s.Code == 0));
        Group(UiLanguage.T("Not yet"), shown.Where(s => !s.Known && s.Code != 0));
        if (shown.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T("Nothing matches."), Ui.TextStyle.Secondary));
        if (st.Spells.FirstOrDefault(s => s.Id == _selected) is { } sp) SpellDetail(st, sp);
    }

    void SpellDetail(State st, Spell s)
    {
        _detail.AddChild(Ui.Text(s.Name, Ui.TextStyle.Title));
        string school = School(s.School);
        if (school.Length > 0) _detail.AddChild(Ui.Text(UiLanguage.T(school), Ui.TextStyle.Caption, Palette.TextSecondary));
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddThemeConstantOverride("v_separation", 6);
        chips.AddChild(Chip.Create(UiLanguage.F("Spellcraft DC {0}", s.Dc), st.Spellcraft + 20 < s.Dc ? Palette.Danger : Palette.Magic));
        if (s.CastingXp > 0) chips.AddChild(Chip.Create(UiLanguage.F("{0} XP to cast", s.CastingXp), Palette.Xp));
        if (!s.Known)
        {
            chips.AddChild(Chip.Create(UiLanguage.F("{0} gold", s.Gold), st.Gold >= s.Gold ? Palette.Accent : Palette.Danger));
            chips.AddChild(Chip.Create(UiLanguage.F("{0} XP", s.Xp), st.XpSpare >= s.Xp ? Palette.Xp : Palette.Danger));
            chips.AddChild(Chip.Create(UiLanguage.F("{0} days", s.Days), Palette.TextSecondary));
        }
        _detail.AddChild(chips);
        if (st.Spellcraft + 20 < s.Dc)
            _detail.AddChild(Ui.Text(UiLanguage.T("Beyond you: Spellcraft + 20 is under this spell's DC, so casting it would fail (the book's rule; not enforced here)."), Ui.TextStyle.Caption, Palette.Warning));
        if (s.Seeds.Count > 0)
        {
            var names = s.Seeds.Select(r => st.Seeds.FirstOrDefault(x => x.Row == r) is { } seed ? (seed.Known ? "✓ " : "✗ ") + seed.Name : r.ToString());
            _detail.AddChild(Ui.Text(UiLanguage.F("Seeds: {0}", string.Join("、", names)), Ui.TextStyle.Body));
        }
        if (s.Requires.Count > 0) _detail.AddChild(Ui.Text(UiLanguage.F("Requires: {0}", string.Join("、", s.Requires)), Ui.TextStyle.Body));
        var row = Ui.HBox(Palette.Space2);
        if (!s.Known)
        {
            if (s.Code != 0) _detail.AddChild(Ui.Text(UiLanguage.T(CodeText(s.Code)), Ui.TextStyle.Caption, Palette.Danger));
            var dev = Ui.Primary(UiLanguage.T("Develop"), () =>
                Dialogs.Confirm(GetParent() ?? this, UiLanguage.F("Develop {0}?", s.Name),
                    UiLanguage.F("Research costs {0} gold, {1} experience and {2} days (the calendar moves in single player). It can't be undone.", s.Gold, s.Xp, s.Days),
                    UiLanguage.T("Develop"), () => _session.Request("epic-develop", new { spell = s.Id })));
            dev.Name = "EpicDevelop";
            dev.Disabled = s.Code != 0;
            row.AddChild(dev);
        }
        else
        {
            bool full = !s.Radial && st.RadialCount >= st.RadialMax;
            var radial = Ui.Ghost(UiLanguage.T(s.Radial ? "Take off the radial" : "Put on the radial"), () => _session.Request("epic-radial", new { spell = s.Id, on = s.Radial ? 0 : 1 }));
            radial.Name = "EpicRadial";
            radial.Disabled = full;
            if (full) radial.TooltipText = UiLanguage.F("The radial holds {0} at most.", st.RadialMax);
            row.AddChild(radial);
        }
        _detail.AddChild(row);
        if (Description(s.Feat) is { Length: > 0 } text)
        {
            var t = Ui.Text(text, Ui.TextStyle.Reading);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detail.AddChild(t);
        }
    }

    void FillSeeds(State st)
    {
        var shown = st.Seeds.Where(s => Matches(s.Name)).ToList();
        if (_selected < 0 || !st.Seeds.Any(s => s.Row == _selected)) _selected = shown.FirstOrDefault()?.Row ?? -1;
        foreach (var (title, known) in new[] { (UiLanguage.T("Known"), true), (UiLanguage.T("Not learned"), false) })
        {
            var l = shown.Where(s => s.Known == known).OrderBy(s => s.Name, StringComparer.CurrentCulture).ToList();
            if (l.Count == 0) continue;
            Section(title);
            foreach (var s in l)
            {
                var b = new Button { Text = s.Name, ToggleMode = true, ButtonPressed = s.Row == _selected, Alignment = HorizontalAlignment.Left,
                    FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Seed" + s.Row };
                if (!known) b.Modulate = new Color(1, 1, 1, 0.6f);
                int row = s.Row;
                b.Pressed += () => { _selected = row; Fill(); };
                _rows.AddChild(b);
            }
        }
        if (st.Seeds.FirstOrDefault(s => s.Row == _selected) is not { } seed) return;
        _detail.AddChild(Ui.Text(seed.Name, Ui.TextStyle.Title));
        _detail.AddChild(Chip.Create(UiLanguage.F("Spellcraft DC {0}", seed.Dc), Palette.Magic));
        _detail.AddChild(Ui.Text(UiLanguage.T(seed.Known ? "You know this seed." : "Learn it by reading its seed book (from your pack)."), Ui.TextStyle.Caption, seed.Known ? Palette.Success : Palette.TextMuted));
        if (Description(seed.Feat) is { Length: > 0 } text)
        {
            var t = Ui.Text(text, Ui.TextStyle.Reading);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detail.AddChild(t);
        }
    }

    void FillContingency(State st)
    {
        _rows.AddChild(Ui.Text(UiLanguage.T(st.ContingentRez ? "A contingent resurrection is waiting on you." : "No contingency is set."), Ui.TextStyle.Body));
        if (!st.ContingentRez) return;
        var release = Ui.Ghost(UiLanguage.T("Release it"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Release the contingent resurrection?"), UiLanguage.T("Its epic spell slot comes back; the resurrection is gone."),
                UiLanguage.T("Release it"), () => _session.Request("epic-release", new { }), danger: true));
        release.Name = "EpicRelease";
        _rows.AddChild(release);
    }

    string Description(int feat)
    {
        var res = _session.Content?.Resources;
        if (res == null || feat <= 0) return "";
        try
        {
            string strref = res.TwoDA("feat").Get(feat, "DESCRIPTION");
            return uint.TryParse(strref, out uint s) && res.TlkString(s) is { Length: > 0 } d ? NwnText.Strip(d) : "";
        }
        catch (Exception) { return ""; }
    }
}
