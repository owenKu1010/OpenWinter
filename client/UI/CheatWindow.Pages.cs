using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 作弊台的技能、状态、专长、系统窗口页。专长清单与分类用服务端的 cheat-list（专长太多：先选分类或搜索才列出），说明用
/// chargen-describe；自己现有的技能等级与专长读 character-sheet（伙伴的读不到，只能给或拿）。
/// </summary>
public partial class CheatWindow
{
    /// <summary>The windows of the fork's systems, opened from the "System windows" page (the host sets them).</summary>
    public static List<(string Group, string Name, string What, Action Open)> Systems = [];

    CharGen.ChargenModel? _model;
    readonly HashSet<int> _ownedFeats = [];
    readonly Dictionary<int, int> _ranks = [];
    string _skillSearch = "", _featCategory = "";   // "" none chosen, "class" the classes' feats, else the server's group
    bool _ownedOnly;
    VBoxContainer? _skillList;
    HFlowContainer? _featChips;
    OptionButton? _featClass;
    RichTextLabel? _featText;

    bool Self => _target == _session.ControlledId;

    // "version" present but never current: the sheet comes back without counting as the player opening it.
    void AskSheet() => _session.Request("character", new { version = "" });

    void ReadSheet(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        if (r.TryGetProperty("feats", out var feats) && feats.ValueKind == JsonValueKind.Array)
        {
            _ownedFeats.Clear();
            foreach (var f in feats.EnumerateArray()) _ownedFeats.Add(f.GetProperty("id").GetInt32());
        }
        if (r.TryGetProperty("skills", out var skills) && skills.ValueKind == JsonValueKind.Array)
        {
            _ranks.Clear();
            foreach (var s in skills.EnumerateArray()) _ranks[s.GetProperty("id").GetInt32()] = s.GetProperty("ranks").GetInt32();
        }
        bool classes = false;
        if (r.TryGetProperty("classes", out var kinds) && kinds.ValueKind == JsonValueKind.Array)
        {
            var now = kinds.EnumerateArray().Select(k => (Int(k, "id"), Int(k, "level"))).ToList();
            classes = !now.SequenceEqual(_classes);
            _classes.Clear();
            _classes.AddRange(now);
        }
        // only the lists are redrawn, so a search box keeps its text and the cursor
        if (!Visible || !Self) return;
        if ((Page)_tab is Page.Spells or Page.Character && classes) Rebuild();
        if ((Page)_tab == Page.Feats) Fill(CatalogueOf("feat"));
        if ((Page)_tab == Page.Skills) FillSkills();
    }

    void BuildSkills()
    {
        var search = new LineEdit { Name = "CheatSkillSearch", PlaceholderText = UiLanguage.T("Search skills…"), Text = _skillSearch, ClearButtonEnabled = true };
        search.TextChanged += t => { _skillSearch = t; FillSkills(); };
        _body.AddChild(search);
        if (!Self) _body.AddChild(Note("A companion's ranks cannot be read here; what you set still applies.", Palette.Warning));
        _skillList = Ui.VBox(3);
        _body.AddChild(_skillList);
        FillSkills();
    }

    void FillSkills()
    {
        if (_skillList == null || !IsInstanceValid(_skillList)) return;
        Clear(_skillList);
        var res = _session.Content?.Resources;
        if (res == null) return;
        var table = res.TwoDA("skills");
        for (int i = 0; i < table.RowCount; i++)
        {
            if (Tlk("skills", i, "Name") is not { Length: > 0 } name || name.StartsWith('{') || table.Get(i, "REMOVED") == "1") continue;
            if (_skillSearch.Trim().Length > 0 && !name.Contains(_skillSearch.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            int skill = i;
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(name, Ui.TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            var ranks = new SpinBox { Name = $"CheatSkillRanks{i}", MinValue = 0, MaxValue = 127, Value = Self ? _ranks.GetValueOrDefault(i) : 0, CustomMinimumSize = new Vector2(90, 0) };
            row.AddChild(ranks);
            var set = Ui.Button("Set", () => Cheat($"skill:{skill}", ((int)ranks.Value).ToString()));
            set.Name = $"CheatSkillSet{i}";
            row.AddChild(set);
            _skillList.AddChild(row);
        }
    }

    // ---- request 687, addendum 3: conditions to test with, and nothing used up

    List<(string Key, string Name)> _effects = [];
    VBoxContainer? _effectBox;
    CheckBox? _noCost;
    int _effectRounds = 10;
    bool _effectSave;

    void ReadEffects(string json)
    {
        using var d = JsonDocument.Parse(json);
        _effects = Each(d.RootElement, "effects").Select(e => (Str(e, "key"), NwnText.Strip(Str(e, "name")))).ToList();
        FillEffects();
    }

    void ReadNoCost(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        if (_noCost == null || !IsInstanceValid(_noCost) || !r.TryGetProperty("target", out var t) || t.GetUInt32() != _target) return;
        _noCost.Disabled = false;
        _noCost.SetPressedNoSignal(r.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True);
    }

    void FillEffects()
    {
        if (_effectBox == null || !IsInstanceValid(_effectBox)) return;
        Clear(_effectBox);
        if (_effects.Count == 0) { _effectBox.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary)); return; }
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (key, name) in _effects)
        {
            var b = Ui.Button(name, () => Do("cheat-effect", new { target = At, effect = key, rounds = _effectRounds, save = _effectSave }));
            b.Name = $"CheatEffect_{key}";
            flow.AddChild(b);
        }
        _effectBox.AddChild(flow);
    }

    void BuildConditions()
    {
        _body.AddChild(Ui.Section("Nothing used up"));
        _noCost = new CheckBox { Name = "CheatNoCost", Text = UiLanguage.T("Spells, power points and daily uses are not used up"), FocusMode = FocusModeEnum.None, Disabled = true };
        _noCost.Toggled += on => Change("cheat-nocost", new { target = _target, on });
        _body.AddChild(_noCost);
        _session.Request("cheat-nocost", new { target = _target });

        _body.AddChild(Ui.Section("Conditions"));
        TargetPicker("Apply to");
        var how = Line("Rounds");
        Number(how, "CheatEffectRounds", 0, 1000, _effectRounds, v => _effectRounds = v);
        how.AddChild(Ui.Text("0 = until removed", Ui.TextStyle.Caption, Palette.TextSecondary));
        var save = new CheckBox { Name = "CheatEffectSave", Text = UiLanguage.T("Saving throws and immunities count"), ButtonPressed = _effectSave, FocusMode = FocusModeEnum.None };
        save.Toggled += on => _effectSave = on;
        _body.AddChild(save);
        _effectBox = Ui.VBox(3);
        _body.AddChild(_effectBox);
        FillEffects();
        _session.Request("cheat-effect", new { });
        var off = Ui.Ghost("Clear effects", () => Do("cheat-clear", new { target = At }));
        off.Name = "CheatEffectClear";
        _body.AddChild(off);
    }

    void BuildStatus()
    {
        _body.AddChild(Ui.Section("Flags"));
        Toggle("Plot", "flag:plot", "A plot creature cannot be harmed or killed.");
        Toggle("Immortal", "flag:immortal", "Takes damage but never drops below 1 hit point.");
        Toggle("Ignore prerequisites", "flag:noprereq", "Class and feat prerequisites do not hold this character back at level-up.");
        _body.AddChild(Ui.Section("Rest"));
        _body.AddChild(Note("Rests by the usual rules (place and time still count): restores spells and daily uses.", Palette.TextSecondary));
        var rest = Ui.Button("Rest now", () => _session.Request("rest"));
        rest.Name = "CheatRest";
        _body.AddChild(rest);
        BuildConditions();
    }

    void BuildFeats()
    {
        var c = CatalogueOf("feat");
        c.Custom = () => FillFeats(c);
        var top = Ui.HBox(Palette.Space2);
        _body.AddChild(top);
        var search = new LineEdit { Name = "CheatFeatSearch", PlaceholderText = UiLanguage.T("Search feats…"), Text = c.Search, ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.TextChanged += t => { c.Search = t; c.Page = 0; if (_ownedOnly && Self || _shelfView.GetValueOrDefault("feat") > 0) FillFeats(c); else Later(c); };
        top.AddChild(search);
        top.AddChild(ViewPicker("CheatView_feat", _shelfView.GetValueOrDefault("feat"), v => { _shelfView["feat"] = v; FillFeats(c); }));
        var from = new OptionButton { Name = "CheatFeatSource", FocusMode = FocusModeEnum.None };
        for (int i = 0; i < Sources.Length; i++) from.AddItem(UiLanguage.T(Sources[i].Label), i);
        from.Select(Math.Max(0, Array.FindIndex(Sources, x => x.Value == c.Source)));
        from.ItemSelected += i => { c.Source = Sources[i].Value; c.Page = 0; Ask(c); };
        top.AddChild(from);
        if (Self)
        {
            var owned = new CheckBox { Name = "CheatFeatOwned", Text = UiLanguage.T("Only mine"), ButtonPressed = _ownedOnly, FocusMode = FocusModeEnum.None };
            owned.Toggled += on => { _ownedOnly = on; FillFeats(c); };
            top.AddChild(owned);
        }
        _featChips = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddChild(_featChips);
        _featClass = new OptionButton { Name = "CheatFeatClass", FocusMode = FocusModeEnum.None, ClipText = true, Visible = false };
        var classes = _featClass;
        classes.ItemSelected += i => { c.Group = classes.GetItemMetadata((int)i).AsString(); c.Page = 0; Ask(c); };
        _body.AddChild(classes);
        // a box of its own height that scrolls: some descriptions are a whole class table, which would push the list away
        _featText = new RichTextLabel { Name = "CheatFeatText", BbcodeEnabled = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 130), Visible = false };
        _body.AddChild(_featText);
        c.Rows = Ui.VBox(3);
        _body.AddChild(c.Rows);
        FillFeats(c);
        Ask(c);
    }

    /// <summary>A category button: the list shows only what the chosen one holds.</summary>
    void Chip(Catalogue c, string key, string name, int count)
    {
        var b = Ui.Button($"{name} {count}", () =>
        {
            _featCategory = _featCategory == key ? "" : key;
            c.Group = _featCategory == "class" ? "" : _featCategory;
            c.Page = 0;
            Ask(c);
        });
        b.Name = $"CheatFeatCat_{key}";
        b.ToggleMode = true;
        b.SetPressedNoSignal(_featCategory == key);
        _featChips!.AddChild(b);
    }

    void FillFeats(Catalogue c)
    {
        if (c.Rows == null || !IsInstanceValid(c.Rows) || _featChips == null || !IsInstanceValid(_featChips) || _featClass == null || !IsInstanceValid(_featClass)) return;
        Clear(c.Rows);
        Clear(_featChips);
        _featClass.Visible = false;
        if (_ownedOnly && Self)
        {
            string text = c.Search.Trim();
            var mine = _ownedFeats.Select(id => (Id: id, Name: FirstLine(Tlk("feat", id, "FEAT"))))
                .Where(f => f.Name.Length > 0 && (text.Length == 0 || f.Name.Contains(text, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(f => f.Name, StringComparer.CurrentCulture).ToList();
            c.Rows.AddChild(Ui.Text(UiLanguage.F("{0} feats", mine.Count), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var (id, name) in mine) c.Rows.AddChild(FeatRow(id, name));
            return;
        }
        if (_shelfView.GetValueOrDefault("feat") is > 0 and var view)
        {
            foreach (var (kept, _) in Shelved("feat", view, c.Search)) c.Rows.AddChild(FeatRow(Int(kept, "id"), Str(kept, "name")));
            if (c.Rows.GetChildCount() == 0) c.Rows.AddChild(Note(view == 1 ? "No favorites yet: press ☆ beside a row." : "Nothing used yet.", Palette.TextSecondary));
            return;
        }
        if (c.Answer is not { } a) { c.Rows.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary)); return; }
        var groups = Each(a, "groups").Select(g => (Key: Str(g, "key"), Name: FirstLine(NwnText.Strip(Str(g, "name"))), Count: Int(g, "count"))).ToList();
        var ofClass = groups.Where(g => g.Key == "class" || g.Key.StartsWith("class:")).ToList();
        foreach (var (key, name, count) in groups.Except(ofClass).OrderByDescending(g => g.Count)) Chip(c, key, name, count);
        if (ofClass.Count > 0) Chip(c, "class", UiLanguage.T("Class and racial"), ofClass.Sum(g => g.Count));
        if (_featCategory == "class")
        {
            _featClass.Visible = true;
            _featClass.Clear();
            _featClass.AddItem(UiLanguage.T("Pick a class…"), 0);
            _featClass.SetItemMetadata(0, "");
            foreach (var (key, name, count) in ofClass.OrderBy(g => g.Name, StringComparer.CurrentCulture))
            {
                int i = _featClass.ItemCount;
                _featClass.AddItem($"{(key == "class" ? UiLanguage.T("Other") : name)}  ({count})", i);
                _featClass.SetItemMetadata(i, key);
                if (key == c.Group) _featClass.Select(i);
            }
        }
        bool chosen = c.Group.Length > 0 || c.Search.Trim().Length > 0 && _featCategory != "class";
        if (!chosen) { c.Rows.AddChild(Note(_featCategory == "class" ? "Pick a class to see its feats." : "Pick a category above, or search by name.", Palette.TextSecondary)); return; }
        int pages = Math.Max(1, Int(a, "pages"));
        var nav = Ui.HBox(Palette.Space2);
        var found = Ui.Text(UiLanguage.F("{0} feats, page {1} of {2}", Int(a, "total"), c.Page + 1, pages), Ui.TextStyle.Caption, Palette.TextSecondary);
        found.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nav.AddChild(found);
        var back = Ui.Ghost("Previous page", () => { c.Page--; Ask(c); });
        back.Disabled = c.Page <= 0;
        nav.AddChild(back);
        var next = Ui.Ghost("Next page", () => { c.Page++; Ask(c); });
        next.Disabled = c.Page >= pages - 1;
        nav.AddChild(next);
        c.Rows.AddChild(nav);
        foreach (var e in Each(a, "rows")) c.Rows.AddChild(FeatRow(Int(e, "id"), FirstLine(NwnText.Strip(Str(e, "name")))));
    }

    HBoxContainer FeatRow(int feat, string title)
    {
        bool has = Self && _ownedFeats.Contains(feat);
        var row = Ui.HBox(Palette.Space2);
        row.AddChild(Picture("feat", feat, "ICON"));
        var name = Ui.Ghost(title, () => _session.Request("chargen-describe", new { kind = "feat", id = feat }));
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.Alignment = HorizontalAlignment.Left;
        name.ClipText = true;
        name.TooltipText = UiLanguage.T("Show the description");
        if (has) name.AddThemeColorOverride("font_color", Palette.Success);
        row.AddChild(name);
        if (!has)
        {
            var give = Ui.Button("Give", () => Cheat($"feat:{feat}", "1"));
            give.Name = $"CheatFeatGive{feat}";
            row.AddChild(give);
        }
        if (has || !Self) row.AddChild(Ui.Ghost("Take away", () => Cheat($"feat:{feat}", "0")));
        Shelve(row, "feat", JsonSerializer.Serialize(new { id = feat, name = title }));
        return row;
    }

    /// <summary>A row's own icon, as the spellbook and level-up screens draw it; an empty square of the same size where it has none, so names line up.</summary>
    TextureRect Picture(string table, int row, string column)
    {
        string resref = _session.Content?.Resources?.TwoDA(table).Get(row, column) ?? "";
        return new TextureRect
        {
            Texture = CharGen.ChargenModel.Icon(_session.Content, resref.StartsWith('*') ? "" : resref.ToLowerInvariant()),
            CustomMinimumSize = new Vector2(28, 28),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
    }

    void ShowDescription(string json)
    {
        if (_featText == null || !IsInstanceValid(_featText) || (Page)_tab is not (Page.Feats or Page.Spells or Page.Powers)) return;
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        if (!(r.TryGetProperty("kind", out var k) && k.GetString() == ((Page)_tab == Page.Feats ? "feat" : "spell"))) return;
        _featText.Text = r.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? NwnText.Strip(t.GetString() ?? "") : "";
        _featText.Visible = _featText.Text.Length > 0;
        _featText.ScrollToLine(0);
    }

    /// <summary>A few of the module's feats have a whole description in their name row: the list shows the first line.</summary>
    static string FirstLine(string name) => name.Trim().Split((char)10)[0].Trim();

    void BuildSystems()
    {
        _body.AddChild(Note("Open the windows of the game's systems to try what you have just given yourself.", Palette.TextSecondary));
        string last = "";
        for (int i = 0; i < Systems.Count; i++)
        {
            var (group, name, what, open) = Systems[i];
            if (group != last) _body.AddChild(Ui.Section(last = group));
            var row = Ui.HBox(Palette.Space2);
            var b = Ui.Button(name, open);
            b.Name = $"CheatSystem{i}";
            b.CustomMinimumSize = new Vector2(170, 0);
            row.AddChild(b);
            var l = Note(what, Palette.TextSecondary);
            l.CustomMinimumSize = new Vector2(300, 0);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            _body.AddChild(row);
        }
    }

    static Label Note(string text, Color color)
    {
        var l = Ui.Text(text, Ui.TextStyle.Caption, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(400, 0);
        return l;
    }

    static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }
}
