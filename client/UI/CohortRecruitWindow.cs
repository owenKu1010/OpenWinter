using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Recruiting cohorts (G6, docs/COHORT.md "Recruiting"; server ForkCohortRecruit): the handbook's cards 6 (register this
/// character), 7 (make one, take a saved one, delete a saved one) and 56 (a Hathran's cohort) in a window of their own, in
/// place of PRC8's handbook pages. cohort-recruit-data {} is answered with the notify cohort-recruit; no answer means the
/// system is off and PRC8's cards stay. A recruit arrives a moment after the answer, so the window asks again a second later.
/// </summary>
public partial class CohortRecruitWindow : UiTheme.Window
{
    public const string Kind = "cohort-recruit";
    public static CohortRecruitWindow? Instance { get; private set; }
    /// <summary>The server has answered cohort-recruit-data once: its window stands for PRC8's cards.</summary>
    public static bool Native { get; private set; }

    public sealed record Member(uint Id, string Name, int Level);
    public sealed record RaceClass(int Id, int[] Genders);
    public sealed record Race(int Id, string Name, List<RaceClass> Classes);
    public sealed record Class(int Id, string Name, int[] Alignments);
    public sealed record Saved(int Id, string Name, int Race, List<string> Classes, int Order, int Moral, bool CanJoin);
    public sealed record State(int Max, List<Member> Cohorts, int Score, int Level, string Why, bool CanCustom, List<Race> Races, List<Class> Classes,
        bool CanStored, List<Saved> Stored, bool CanRegister, int Hathran, string Done, string Error)
    {
        /// <summary>G6: registering stores the character as it is (no trip to level 40).</summary>
        public bool NativeRegister { get; init; }
    }

    const int MakePage = 0, SavedPage = 1, RegisterPage = 2, HathranPage = 3;
    static readonly string[] AlignmentNames = ["Lawful Good", "Neutral Good", "Chaotic Good", "Lawful Neutral", "True Neutral", "Chaotic Neutral", "Lawful Evil", "Neutral Evil", "Chaotic Evil"];

    ClientSession _session = null!;
    State? _state;
    bool _wanted;
    readonly List<int> _pages = [];
    int _page = MakePage;
    PillTabs _tabs = null!;
    Label _head = null!, _message = null!;
    HBoxContainer _body = null!;
    PreviewStage? _stage;
    string _search = "";
    int _race = -1, _gender, _class = -1, _alignment = -1, _saved = -1;

    public static CohortRecruitWindow Create(ClientSession session)
    {
        var w = Create<CohortRecruitWindow>(UiLanguage.T("Cohorts"), new Vector2(900, 560), "party");
        w._session = session;
        w.MinSize = new Vector2(760, 440);
        w.MaxSize = new Vector2(1600, 1200);
        w.AddResizeHandle();
        w._head = Ui.Text("", Ui.TextStyle.Secondary);
        w._head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._head);
        w._tabs = new PillTabs();
        w._tabs.Changed += i => { if (i >= 0 && i < w._pages.Count) { w._page = w._pages[i]; w.Fill(); } };
        w.Body.AddChild(w._tabs);
        w._body = Ui.HBox(Palette.Space4);
        w._body.SizeFlagsVertical = SizeFlags.ExpandFill;
        w.Body.AddChild(w._body);
        w._message = Ui.Text("", Ui.TextStyle.Body, Palette.Danger);
        w._message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w.Body.AddChild(w._message);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>Asks quietly whether the server plays the cohort system (the handbook then shows this window's cards).</summary>
    public static void Probe(ClientSession session)
    {
        if (_asked) return;
        _asked = true;
        session.Request("cohort-recruit-data", new { });
    }
    static bool _asked;

    /// <summary>A handbook card: 6 register, 7 cohorts, 56 a Hathran's cohort.</summary>
    public static void OpenFor(ClientSession session, int card)
    {
        if (Instance is not { } w) return;
        w._wanted = true;
        w._page = card switch { 6 => RegisterPage, 56 => HathranPage, _ => MakePage };
        w._message.Text = "";
        session.Request("cohort-recruit-data", new { });
    }

    /// <summary>Verify: a page (0 make, 1 saved, 2 register, 3 Hathran) with a race, gender, class and alignment, or a saved one, picked.</summary>
    internal void VerifyPick(int page, int race = -1, int gender = 0, int cls = -1, int alignment = -1, int saved = -1)
    {
        _page = page; _race = race; _gender = gender; _class = cls; _alignment = alignment; _saved = saved;
        Fill();
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        Native = true;
        using var doc = JsonDocument.Parse(m.Json);
        _state = Parse(doc.RootElement);
        if (_state.Done.Length > 0) Said(_state.Done);
        if (_state.Error.Length > 0) { _message.Text = UiLanguage.T(_state.Error); _message.AddThemeColorOverride("font_color", Palette.Danger); }
        if (!_wanted) return;
        Fill();
        if (!Visible) { Visible = true; WindowStack.Activate(this); }
    }

    void Said(string done)
    {
        _message.Text = UiLanguage.T(done switch
        {
            "recruit" => "Your new cohort is on its way.",
            "delete" => "The saved cohort is gone from the list.",
            "register" => "This character is registered as a cohort others can recruit.",
            "hathran" => "Your choice is noted.",
            _ => "Done.",
        });
        _message.AddThemeColorOverride("font_color", Palette.Success);
        if (done == "recruit")   // the cohort itself comes a moment later
            GetTree().CreateTimer(1.0).Timeout += () => { if (IsInstanceValid(this)) _session.Request("cohort-recruit-data", new { }); };
    }

    public static State Parse(JsonElement e)
    {
        static int I(JsonElement o, string k, int or = 0) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : or;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        static List<T> L<T>(JsonElement o, string k, Func<JsonElement, T> f) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(f).ToList() : [];
        static int[] Ints(JsonElement o, string k) => L(o, k, x => x.ValueKind == JsonValueKind.Number ? x.GetInt32() : -1).Where(x => x >= 0).ToArray();
        return new State(
            I(e, "max"),
            L(e, "cohorts", x => new Member(x.TryGetProperty("id", out var id) && id.TryGetUInt32(out var u) ? u : 0, S(x, "name"), I(x, "level"))),
            I(e, "score"), I(e, "level"), S(e, "why"), B(e, "canCustom"),
            L(e, "races", x => new Race(I(x, "id"), S(x, "name"), L(x, "classes", c => new RaceClass(I(c, "id"), Ints(c, "genders"))))),
            L(e, "classes", x => new Class(I(x, "id"), S(x, "name"), Ints(x, "alignments"))),
            B(e, "canStored"),
            L(e, "stored", x => new Saved(I(x, "id"), S(x, "name"), I(x, "race"), L(x, "classes", c => c.GetString() ?? ""), I(x, "order"), I(x, "moral"), B(x, "canJoin"))),
            B(e, "canRegister"), I(e, "hathran", -1), S(e, "done"), S(e, "error")) { NativeRegister = B(e, "native") };
    }

    void Fill()
    {
        if (_state is not { } s) return;
        // the header: how many may follow, who does, and why no more may come
        var line = UiLanguage.F("Leadership score {0}  ·  a cohort recruited now is level {1}  ·  {2}/{3} cohorts", s.Score, s.Level, s.Cohorts.Count, s.Max);
        if (s.Cohorts.Count > 0) line += "\n" + UiLanguage.T("Following you: ") + string.Join(UiLanguage.T(", "), s.Cohorts.Select(c => UiLanguage.F("{0} (level {1})", c.Name, c.Level)));
        if (s.Why.Length > 0) line += "\n" + UiLanguage.T(s.Why);
        _head.Text = line;

        _pages.Clear();
        _tabs.Clear();
        if (s.CanCustom || s.Races.Count > 0) { _pages.Add(MakePage); _tabs.Add("Make a cohort"); }
        if (s.CanStored) { _pages.Add(SavedPage); _tabs.Add("Saved characters"); }
        if (s.CanRegister) { _pages.Add(RegisterPage); _tabs.Add("Register this character"); }
        if (s.Hathran >= 0) { _pages.Add(HathranPage); _tabs.Add("A Hathran's cohort"); }
        if (_pages.Count == 0) { _pages.Add(MakePage); _tabs.Add("Make a cohort"); }
        if (!_pages.Contains(_page)) _page = _pages[0];
        _tabs.Select(_pages.IndexOf(_page), notify: false);

        foreach (var c in _body.GetChildren()) { if (c != _stage) c.QueueFree(); }
        if (_stage != null && _stage.GetParent() == _body) _body.RemoveChild(_stage);
        switch (_page)
        {
            case SavedPage: FillSaved(s); break;
            case RegisterPage: FillRegister(s.NativeRegister); break;
            case HathranPage: FillHathran(s); break;
            default: FillMake(s); break;
        }
    }

    PreviewStage Stage()
    {
        if (_stage == null)
        {
            _stage = PreviewStage.Create(_session.Content);
            _stage.CustomMinimumSize = new Vector2(280, 0);
            _stage.SizeFlagsVertical = SizeFlags.ExpandFill;
        }
        _body.AddChild(_stage);
        return _stage;
    }

    /// <summary>The race's look (racialtypes.2da Appearance) in the given gender on the stage.</summary>
    void ShowRace(PreviewStage stage, int race, int gender, string title, string subtitle)
    {
        stage.SetCaption(title, subtitle);
        if (_session.Content is not { } content || race < 0) return;
        var t = content.Resources.TwoDA("racialtypes");
        if (race >= t.RowCount || t.GetInt(race, "Appearance", -1) is not (>= 0 and var look)) return;
        stage.Preview.Content ??= content;
        stage.Preview.Show(new Appearance { Type = look, Gender = (byte)gender, Colors = new byte[4] });
    }

    // ── make one ──────────────────────────────────────────────────────────────────────────────────────────────────
    void FillMake(State s)
    {
        var left = Ui.VBox(Palette.Space2);
        left.CustomMinimumSize = new Vector2(220, 0);
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search races…"), ClearButtonEnabled = true, Name = "CohortRaceSearch", Text = _search };
        left.AddChild(search);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(3);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        left.AddChild(scroll);
        _body.AddChild(left);
        void Races()
        {
            foreach (var c in list.GetChildren()) c.QueueFree();
            foreach (var r in s.Races.Where(r => _search.Length == 0 || UiLanguage.T(r.Name).Contains(_search, StringComparison.OrdinalIgnoreCase) || r.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)))
            {
                int id = r.Id;
                var b = Ui.Button(UiLanguage.T(r.Name), () => { _race = id; _class = -1; _alignment = -1; Fill(); });
                b.Name = "CohortRace" + id;
                b.ToggleMode = true;
                b.SetPressedNoSignal(id == _race);
                b.Alignment = HorizontalAlignment.Left;
                list.AddChild(b);
            }
            if (s.Races.Count == 0) list.AddChild(Ui.Text(UiLanguage.T("Making a cohort is not open to you now."), Ui.TextStyle.Caption, Palette.TextMuted));
        }
        search.TextChanged += t => { _search = t.Trim(); Races(); };
        Races();

        var mid = Ui.VBox(Palette.Space3);
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(mid);
        var race = s.Races.FirstOrDefault(r => r.Id == _race);
        if (race == null)
        {
            mid.AddChild(Ui.Text(UiLanguage.T("Choose a race, then a class and an alignment. The cohort is made at the level above, with gear and a look of its kind."), Ui.TextStyle.Body, Palette.TextSecondary));
            var st = Stage();
            st.SetCaption(UiLanguage.T("Make a cohort"), "");
            return;
        }
        // gender: what the race's classes allow
        var genders = race.Classes.SelectMany(c => c.Genders).Distinct().OrderBy(g => g).ToList();
        if (!genders.Contains(_gender) && genders.Count > 0) _gender = genders[0];
        mid.AddChild(Ui.Text(UiLanguage.T("Gender"), Ui.TextStyle.Strong, Palette.Accent));
        var gRow = Ui.HBox(Palette.Space2);
        foreach (int g in new[] { 0, 1 })
        {
            int pick = g;
            var b = Ui.Button(UiLanguage.T(g == 0 ? "Male" : "Female"), () => { _gender = pick; _class = -1; _alignment = -1; Fill(); });
            b.ToggleMode = true;
            b.SetPressedNoSignal(g == _gender);
            b.Disabled = !genders.Contains(g);
            gRow.AddChild(b);
        }
        mid.AddChild(gRow);

        mid.AddChild(Ui.Text(UiLanguage.T("Class"), Ui.TextStyle.Strong, Palette.Accent));
        var classes = race.Classes.Where(c => c.Genders.Contains(_gender)).Select(c => s.Classes.FirstOrDefault(k => k.Id == c.Id)).OfType<Class>().ToList();
        var cls = new OptionButton { Name = "CohortClass", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cls.AddItem(UiLanguage.T("Choose…"), 100000);
        foreach (var c in classes) cls.AddItem(UiLanguage.T(c.Name), c.Id);
        cls.Select(Math.Max(0, classes.FindIndex(c => c.Id == _class) + 1));
        cls.ItemSelected += i => { int id = cls.GetItemId((int)i); _class = id == 100000 ? -1 : id; _alignment = -1; Fill(); };
        mid.AddChild(cls);

        mid.AddChild(Ui.Text(UiLanguage.T("Alignment"), Ui.TextStyle.Strong, Palette.Accent));
        var allowed = classes.FirstOrDefault(c => c.Id == _class)?.Alignments ?? [];
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        for (int a = 0; a < 9; a++)
        {
            int pick = a;
            var b = Ui.Button(UiLanguage.T(AlignmentNames[a]), () => { _alignment = pick; Fill(); });
            b.Name = "CohortAlign" + a;
            b.ToggleMode = true;
            b.CustomMinimumSize = new Vector2(120, 34);
            b.SetPressedNoSignal(a == _alignment);
            b.Disabled = !allowed.Contains(a);
            grid.AddChild(b);
        }
        mid.AddChild(grid);
        if (_class < 0) mid.AddChild(Ui.Text(UiLanguage.T("Choose a class: its alignments open up."), Ui.TextStyle.Caption, Palette.TextMuted));

        var recruit = Ui.Primary(UiLanguage.T("Recruit"), () =>
        {
            _message.Text = "";
            _session.Request("cohort-recruit-custom", new { race = _race, gender = _gender, @class = _class, alignment = _alignment });
        });
        recruit.Name = "CohortRecruitCustom";
        recruit.Disabled = s.Why.Length > 0 || !s.CanCustom || _class < 0 || _alignment < 0;
        if (s.Why.Length > 0) recruit.TooltipText = UiLanguage.T(s.Why);
        mid.AddChild(recruit);

        var stage = Stage();
        string sub = _class >= 0 ? UiLanguage.T(classes.FirstOrDefault(c => c.Id == _class)?.Name ?? "") : "";
        if (_alignment >= 0) sub += (sub.Length > 0 ? "  ·  " : "") + UiLanguage.T(AlignmentNames[_alignment]);
        ShowRace(stage, race.Id, _gender, UiLanguage.T(race.Name), sub);
    }

    // ── saved characters ──────────────────────────────────────────────────────────────────────────────────────────
    static string AlignmentOf(int order, int moral)
    {
        int law = order >= 70 ? 0 : order <= 30 ? 2 : 1, good = moral >= 70 ? 0 : moral <= 30 ? 2 : 1;
        return AlignmentNames[good * 3 + law];
    }

    string RaceName(int race) =>
        _state?.Races.FirstOrDefault(r => r.Id == race)?.Name is { Length: > 0 } n ? UiLanguage.T(n)
        : _session.Content is { } c && race >= 0 && race < c.Resources.TwoDA("racialtypes").RowCount
            && uint.TryParse(c.Resources.TwoDA("racialtypes").Get(race, "Name"), out var strref) && c.Resources.Talk?.Get(strref) is { Length: > 0 } t ? t : "";

    void FillSaved(State s)
    {
        var left = Ui.VBox(Palette.Space2);
        left.CustomMinimumSize = new Vector2(260, 0);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(3);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        left.AddChild(scroll);
        _body.AddChild(left);
        foreach (var x in s.Stored)
        {
            int id = x.Id;
            var b = Ui.Button(x.Name, () => { _saved = id; Fill(); });
            b.Name = "CohortSaved" + id;
            b.ToggleMode = true;
            b.SetPressedNoSignal(id == _saved);
            b.Alignment = HorizontalAlignment.Left;
            if (!x.CanJoin) b.Modulate = new Color(1, 1, 1, 0.6f);
            list.AddChild(b);
        }
        if (s.Stored.Count == 0) list.AddChild(Ui.Text(UiLanguage.T("No character has been registered as a cohort yet."), Ui.TextStyle.Caption, Palette.TextMuted));

        var mid = Ui.VBox(Palette.Space3);
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(mid);
        var pick = s.Stored.FirstOrDefault(x => x.Id == _saved);
        var stage = Stage();
        if (pick == null)
        {
            mid.AddChild(Ui.Text(UiLanguage.T("Characters registered as cohorts that may follow you: their own build, gear and look."), Ui.TextStyle.Body, Palette.TextSecondary));
            stage.SetCaption(UiLanguage.T("Saved characters"), "");
            return;
        }
        mid.AddChild(Ui.Text(pick.Name, Ui.TextStyle.Heading));
        string race = RaceName(pick.Race);
        mid.AddChild(Ui.Text($"{race}  ·  {string.Join(" / ", pick.Classes.Select(UiLanguage.T))}", Ui.TextStyle.Body));
        mid.AddChild(Ui.Text(UiLanguage.T(AlignmentOf(pick.Order, pick.Moral)), Ui.TextStyle.Secondary));
        if (!pick.CanJoin) mid.AddChild(Ui.Text(UiLanguage.T("This one can't follow you."), Ui.TextStyle.Caption, Palette.Danger));
        var row = Ui.HBox(Palette.Space2);
        var take = Ui.Primary(UiLanguage.T("Recruit"), () => { _message.Text = ""; _session.Request("cohort-recruit-stored", new { id = pick.Id }); });
        take.Name = "CohortRecruitStored";
        take.Disabled = !pick.CanJoin || s.Why.Length > 0;
        if (s.Why.Length > 0) take.TooltipText = UiLanguage.T(s.Why);
        row.AddChild(take);
        var del = Ui.Ghost(UiLanguage.T("Delete from the list"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.F("Delete {0}?", pick.Name), UiLanguage.T("The saved cohort is removed for good: no one can recruit it any more."),
                UiLanguage.T("Delete"), () => { _saved = -1; _session.Request("cohort-stored-delete", new { id = pick.Id }); }, danger: true));
        del.Name = "CohortStoredDelete";
        row.AddChild(del);
        mid.AddChild(row);
        ShowRace(stage, pick.Race, 0, pick.Name, race);
    }

    // ── register this character ───────────────────────────────────────────────────────────────────────────────────
    void FillRegister(bool asIs)
    {
        var mid = Ui.VBox(Palette.Space3);
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(mid);
        mid.AddChild(Ui.Text(UiLanguage.T("Register this character as a cohort others can recruit with Leadership."), Ui.TextStyle.Body));
        var how = Ui.Text(UiLanguage.T(asIs ? "The character is stored as it is now. Others then recruit it with its own build, gear and look."
            : "The character is taken to level 40 and stored once every level has been taken; then it gets its experience back. Others then recruit it with its own build, gear and look."), Ui.TextStyle.Caption, Palette.TextSecondary);
        how.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        mid.AddChild(how);
        var go = Ui.Primary(UiLanguage.T("Register"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Register this character?"), UiLanguage.T(asIs ? "It is stored as it is now, with its gear and look."
                : "It will be taken to level 40 for the record; its experience comes back when it is stored."),
                UiLanguage.T("Register"), () => { _message.Text = ""; _session.Request("cohort-register", new { }); }));
        go.Name = "CohortRegister";
        mid.AddChild(go);
    }

    // ── a Hathran's cohort ────────────────────────────────────────────────────────────────────────────────────────
    void FillHathran(State s)
    {
        var mid = Ui.VBox(Palette.Space3);
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(mid);
        mid.AddChild(Ui.Text(UiLanguage.T("A Hathran of Rashemen is guarded by a cohort of her people: choose which."), Ui.TextStyle.Body));
        var row = Ui.HBox(Palette.Space3);
        foreach (var (type, title, line) in new[] { (0, "Barbarian", "A Rashemi berserker who fights at your side."), (1, "Rashemi", "Another of the people of Rashemen.") })
        {
            int pick = type;
            var card = Ui.VBox(Palette.Space1);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var b = Ui.Button(UiLanguage.T(title), () => { _message.Text = ""; _session.Request("cohort-hathran", new { type = pick }); });
            b.Name = "CohortHathran" + type;
            b.ToggleMode = true;
            b.SetPressedNoSignal(s.Hathran == type);
            b.CustomMinimumSize = new Vector2(0, 44);
            card.AddChild(b);
            card.AddChild(Ui.Text(UiLanguage.T(line), Ui.TextStyle.Caption, Palette.TextSecondary));
            row.AddChild(card);
        }
        mid.AddChild(row);
    }
}
