using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 作弊台接 687 的页面：法术与能力、物品目录、物品属性增删、生物、模版与职业、世界。
/// 清单一律由服务端分页给（cheat-list {list,search,source,group,level,page}，每页 100 行）；目标可选窗口上的目标或附近的生物（cheat-nearby）。
/// 字段见 docs/FORK_API.md 的 cheat-* 条目。
/// </summary>
public partial class CheatWindow
{
    sealed class Catalogue(string list)
    {
        public readonly string List = list;
        public string Search = "", Source = "", Group = "";
        public int Level = -1, Page;
        public JsonElement? Answer;
        public VBoxContainer? Rows;
        public OptionButton? Groups;
        public Action<HBoxContainer, JsonElement> Actions = (_, _) => { };
        public Action? Custom;   // a page that draws the answer its own way (feats)
    }

    static readonly (string Value, string Label)[] Sources = [("", "All sources"), ("nwn", "Original game"), ("prc8", "PRC8"), ("ow", "Added by this game")];

    readonly Dictionary<string, Catalogue> _lists = [];
    readonly Dictionary<string, int> _shelfView = [];   // 0 the server's list, 1 favorites, 2 recently used
    Godot.Timer? _typing;
    Catalogue? _pending;

    List<(uint Id, string Name, bool Creature)> _nearby = [];
    uint _at;   // 0: the window's target
    OptionButton? _atPick;
    VBoxContainer? _nearbyList;

    readonly List<(int Id, int Level)> _classes = [];
    int _learnClass = -1, _addClass = -1, _casterLevel, _giveCount = 1, _spawnCount = 1;
    bool _hostile = true;

    List<(string Id, int Areas)> _planes = [];
    VBoxContainer? _planeList;

    JsonElement? _itemInfo, _itemType;
    VBoxContainer? _propBox, _typeBox;

    // ------------------------------------------------------------------ lists

    Catalogue CatalogueOf(string list) => _lists.TryGetValue(list, out var c) ? c : _lists[list] = new Catalogue(list);

    void Ask(Catalogue c) => _session.Request("cheat-list", new { list = c.List, search = c.Search, source = c.Source, group = c.Group, level = c.Level, page = c.Page });

    void BuildCatalogue(string list, bool sources, bool levels, Action<HBoxContainer, JsonElement> actions)
    {
        var c = CatalogueOf(list);
        c.Actions = actions;
        var top = Ui.HBox(Palette.Space2);
        _body.AddChild(top);
        var search = new LineEdit { Name = $"CheatSearch_{list}", PlaceholderText = UiLanguage.T("Search by name, resref or number…"), Text = c.Search, ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.TextChanged += t => { c.Search = t; c.Page = 0; if (_shelfView.GetValueOrDefault(list) > 0) Fill(c); else Later(c); };
        top.AddChild(search);
        if (list != "area") top.AddChild(ViewPicker($"CheatView_{list}", _shelfView.GetValueOrDefault(list), v => { _shelfView[list] = v; Fill(c); }));
        if (sources)
        {
            var from = new OptionButton { Name = $"CheatSource_{list}", FocusMode = FocusModeEnum.None };
            for (int i = 0; i < Sources.Length; i++) from.AddItem(UiLanguage.T(Sources[i].Label), i);
            from.Select(Math.Max(0, Array.FindIndex(Sources, s => s.Value == c.Source)));
            from.ItemSelected += i => { c.Source = Sources[i].Value; c.Page = 0; Ask(c); };
            top.AddChild(from);
        }
        if (levels)
        {
            var level = new OptionButton { Name = $"CheatLevelPick_{list}", FocusMode = FocusModeEnum.None };
            level.AddItem(UiLanguage.T("All levels"), 0);
            for (int i = 0; i <= 9; i++) level.AddItem(UiLanguage.F("Level {0}", i), i + 1);
            level.Select(c.Level + 1);
            level.ItemSelected += i => { c.Level = (int)i - 1; c.Page = 0; Ask(c); };
            top.AddChild(level);
        }
        c.Groups = new OptionButton { Name = $"CheatGroup_{list}", FocusMode = FocusModeEnum.None, ClipText = true };
        var groups = c.Groups;
        groups.ItemSelected += i => { c.Group = groups.GetItemMetadata((int)i).AsString(); c.Page = 0; Ask(c); };
        _body.AddChild(groups);
        c.Rows = Ui.VBox(3);
        _body.AddChild(c.Rows);
        Fill(c);
        Ask(c);
    }

    /// <summary>Asks a moment after the last key, not at every one.</summary>
    void Later(Catalogue c)
    {
        _pending = c;
        if (_typing == null)
        {
            _typing = new Godot.Timer { OneShot = true, WaitTime = 0.35 };
            _typing.Timeout += () => { if (_pending != null) Ask(_pending); };
            AddChild(_typing);
        }
        _typing.Start();
    }

    void ReadList(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement.Clone();
        if (!r.TryGetProperty("list", out var name) || !_lists.TryGetValue(name.GetString() ?? "", out var c)) return;
        c.Answer = r;
        c.Page = Int(r, "page");
        if (Visible) Fill(c);
    }

    void Fill(Catalogue c)
    {
        if (c.Custom != null) { c.Custom(); return; }
        if (c.Rows == null || !IsInstanceValid(c.Rows) || c.Groups == null || !IsInstanceValid(c.Groups)) return;
        Clear(c.Rows);
        int view = _shelfView.GetValueOrDefault(c.List);
        c.Groups.Visible = view == 0;
        if (view > 0)
        {
            foreach (var (kept, raw) in Shelved(c.List, view, c.Search))
            {
                var line = Ui.HBox(Palette.Space2);
                c.Actions(line, kept);
                Shelve(line, c.List, raw);
                c.Rows.AddChild(line);
            }
            if (c.Rows.GetChildCount() == 0) c.Rows.AddChild(Note(view == 1 ? "No favorites yet: press ☆ beside a row." : "Nothing used yet.", Palette.TextSecondary));
            return;
        }
        if (c.Answer is not { } a) { c.Rows.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary)); return; }
        c.Groups.Clear();
        c.Groups.AddItem(UiLanguage.T("All categories"), 0);
        c.Groups.SetItemMetadata(0, "");
        foreach (var g in Each(a, "groups"))
        {
            int i = c.Groups.ItemCount;
            c.Groups.AddItem($"{FirstLine(NwnText.Strip(Str(g, "name")))}  ({Int(g, "count")})", i);
            c.Groups.SetItemMetadata(i, Str(g, "key"));
            if (Str(g, "key") == c.Group) c.Groups.Select(i);
        }
        int pages = Math.Max(1, Int(a, "pages"));
        var nav = Ui.HBox(Palette.Space2);
        var count = Ui.Text(UiLanguage.F("{0} found, page {1} of {2}", Int(a, "total"), c.Page + 1, pages), Ui.TextStyle.Caption, Palette.TextSecondary);
        count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nav.AddChild(count);
        var back = Ui.Ghost("Previous page", () => { c.Page--; Ask(c); });
        back.Disabled = c.Page <= 0;
        nav.AddChild(back);
        var next = Ui.Ghost("Next page", () => { c.Page++; Ask(c); });
        next.Disabled = c.Page >= pages - 1;
        nav.AddChild(next);
        c.Rows.AddChild(nav);
        foreach (var e in Each(a, "rows"))
        {
            var row = Ui.HBox(Palette.Space2);
            c.Actions(row, e);
            if (c.List != "area") Shelve(row, c.List, e.GetRawText());
            c.Rows.AddChild(row);
        }
    }

    /// <summary>A list row's name (with the resref or note after it), stretching so the buttons line up on the right.</summary>
    static void RowName(HBoxContainer row, JsonElement e, Action? press = null)
    {
        string name = FirstLine(NwnText.Strip(Str(e, "name"))), note = Str(e, "note"), resref = Str(e, "resref");
        var extra = string.Join("  ", new[] { resref, note }.Where(s => s.Length > 0));
        var text = extra.Length > 0 ? $"{name}   {extra}" : name;
        Control c;
        if (press != null)
        {
            var b = Ui.Ghost(text, press);
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            b.TooltipText = UiLanguage.T("Show the description");
            c = b;
        }
        else
        {
            var l = Ui.Text(text, Ui.TextStyle.Body);
            l.ClipText = true;
            l.TooltipText = text;
            l.MouseFilter = MouseFilterEnum.Stop;
            c = l;
        }
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(c);
    }

    // ------------------------------------------------------------------ the target of what a page does

    uint At => _at != 0 && _nearby.Any(n => n.Id == _at) ? _at : _target;

    void TargetPicker(string label)
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(label, Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(l);
        _atPick = new OptionButton { Name = "CheatAt", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        var pick = _atPick;
        pick.ItemSelected += i => _at = (uint)pick.GetItemId((int)i);
        row.AddChild(pick);
        row.AddChild(Ui.Ghost("Look around again", () => _session.Request("cheat-nearby")));
        _body.AddChild(row);
        FillTargets();
        _session.Request("cheat-nearby");
    }

    void FillTargets()
    {
        if (_atPick == null || !IsInstanceValid(_atPick)) return;
        _atPick.Clear();
        _atPick.AddItem(UiLanguage.T("The target above"), 0);
        foreach (var (id, name, _) in _nearby) _atPick.AddItem(name, (int)id);
        _atPick.Select(Math.Max(0, _atPick.GetItemIndex((int)_at)));
    }

    void ReadNearby(string json)
    {
        using var d = JsonDocument.Parse(json);
        _nearby = Each(d.RootElement, "objects").Select(o => (o.GetProperty("id").GetUInt32(), NwnText.Strip(Str(o, "name")), Str(o, "kind") == "creature")).ToList();
        if (!Visible) return;
        FillTargets();
        FillNearby();
        var after = _afterLook;
        _afterLook = null;
        after?.Invoke();
    }

    SpinBox Number(HBoxContainer row, string name, double min, double max, double value, Action<int>? changed = null)
    {
        var s = new SpinBox { Name = name, MinValue = min, MaxValue = max, Value = value, CustomMinimumSize = new Vector2(90, 0) };
        if (changed != null) s.ValueChanged += v => changed((int)v);
        row.AddChild(s);
        return s;
    }

    HBoxContainer Line(string label)
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(label, Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(l);
        _body.AddChild(row);
        return row;
    }

    OptionButton ClassPicker(HBoxContainer row, string name, IEnumerable<(int Id, string Name)> classes, int chosen, Action<int> pick)
    {
        var o = new OptionButton { Name = name, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        foreach (var (id, text) in classes) o.AddItem(text, id);
        if (o.ItemCount > 0)
        {
            int at = Math.Max(0, o.GetItemIndex(chosen));
            o.Select(at);
            pick(o.GetItemId(at));
        }
        o.ItemSelected += i => pick(o.GetItemId((int)i));
        row.AddChild(o);
        return o;
    }

    // ------------------------------------------------------------------ spells and powers

    void BuildSpells()
    {
        _body.AddChild(Note("Cast anything for free, or write it into a class's book. Spells, psionic powers, invocations, maneuvers, utterances and mysteries are all here (choose a category).", Palette.TextSecondary));
        TargetPicker("Cast at");
        var level = Line("Caster level");
        Number(level, "CheatCasterLevel", 0, 60, _casterLevel, v => _casterLevel = v);
        level.AddChild(Ui.Text("0 = your character level", Ui.TextStyle.Caption, Palette.TextSecondary));
        var learn = Line("Learn into");
        var mine = Self && _classes.Count > 0
            ? _classes.Select(k => (k.Id, $"{Tlk("classes", k.Id, "Name")} {k.Level}"))
            : (_model?.Classes.Values.Select(k => (k.Id, k.Name)).OrderBy(k => k.Name, StringComparer.CurrentCulture) ?? Enumerable.Empty<(int, string)>());
        _learnClass = -1;
        ClassPicker(learn, "CheatLearnClass", mine, _learnClass, id => _learnClass = id);
        _featText = new RichTextLabel { Name = "CheatSpellText", BbcodeEnabled = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110), Visible = false };
        _body.AddChild(_featText);
        BuildCatalogue("spell", sources: true, levels: true, (row, e) =>
        {
            int spell = Int(e, "id");
            row.AddChild(Picture("spells", spell, "IconResRef"));
            RowName(row, e, () => _session.Request("chargen-describe", new { kind = "spell", id = spell }));
            var cast = Ui.Button("Cast", () => Do("cheat-cast", new { spell, target = At, cl = _casterLevel }));
            cast.Name = $"CheatCast{spell}";
            row.AddChild(cast);
            var aim = Ui.Ghost("Aim", () => AimCast(spell));
            aim.Name = $"CheatAim{spell}";
            aim.TooltipText = UiLanguage.T("Then click a creature, an object or a spot on the ground; right click cancels.");
            row.AddChild(aim);
            row.AddChild(Ui.Ghost("Learn", () => Change("cheat-learn", new { target = _target, spell, @class = _learnClass })));
            row.AddChild(Ui.Ghost("Forget", () => Change("cheat-learn", new { target = _target, spell, @class = _learnClass, forget = true })));
        });
    }

    /// <summary>The next click in the world picks what is aimed at (the host sets it): an object's id, else the ground point; neither when cancelled.</summary>
    public static Action<Action<uint?, System.Numerics.Vector3?>>? PickInWorld;

    void AimCast(int spell)
    {
        if (PickInWorld == null) return;
        Say(UiLanguage.T("Then click a creature, an object or a spot on the ground; right click cancels."), Palette.Warning);
        PickInWorld((target, ground) =>
        {
            if (!IsInstanceValid(this)) return;
            if (target is { } o) Do("cheat-cast", new { spell, target = o, cl = _casterLevel });
            else if (ground is { } p) Do("cheat-cast", new { spell, pos = new[] { p.X, p.Y, p.Z }, cl = _casterLevel });
            else Say(UiLanguage.T("Cancelled."), Palette.TextSecondary);
        });
    }

    // ------------------------------------------------------------------ items

    void BuildCatalogueItems()
    {
        _body.AddChild(Note("Every item the game can make, identified, into the target's pack.", Palette.TextSecondary));
        var count = Line("How many");
        Number(count, "CheatGiveCount", 1, 100, _giveCount, v => _giveCount = v);
        BuildCatalogue("item", sources: true, levels: false, (row, e) =>
        {
            string resref = Str(e, "resref");
            RowName(row, e);
            var give = Ui.Button("Give", () => Do("cheat-give", new { target = _target, resref, count = _giveCount }));
            give.Name = $"CheatGive_{resref}";
            row.AddChild(give);
        });
    }

    void BuildProperties()
    {
        _body.AddChild(Ui.Section("Properties"));
        _body.AddChild(Note("Add or take away a property. You pay what the item is worth more afterwards; nothing comes back for taking one off.", Palette.TextSecondary));
        _propBox = Ui.VBox(3);
        _body.AddChild(_propBox);
        FillProperties();
        AskItem();
    }

    void AskItem() { if (_item != 0) _session.Request("cheat-item", new { item = _item }); }

    void ReadItem(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement.Clone();
        if (!r.TryGetProperty("item", out var id) || id.GetUInt32() != _item) return;
        _itemInfo = r;
        _itemType = null;
        if (Visible) FillProperties();
    }

    void ReadItemType(string json)
    {
        using var d = JsonDocument.Parse(json);
        _itemType = d.RootElement.Clone();
        if (Visible) FillType();
    }

    void FillProperties()
    {
        if (_propBox == null || !IsInstanceValid(_propBox)) return;
        Clear(_propBox);
        _typeBox = null;
        if (_itemInfo is not { } info || info.GetProperty("item").GetUInt32() != _item) { _propBox.AddChild(Note("Asking about the item…", Palette.TextSecondary)); return; }
        uint item = _item;
        _propBox.AddChild(Ui.Text(UiLanguage.F("Worth {0} gold", Int(info, "value")), Ui.TextStyle.Caption, Palette.TextSecondary));
        foreach (var p in Each(info, "props"))
        {
            int n = Int(p, "n");
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(NwnText.Strip(Str(p, "text")), Ui.TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(300, 0);
            row.AddChild(l);
            var off = Ui.Ghost("Take off", () => Change("cheat-prop", new { item, remove = n }));
            off.Name = $"CheatPropRemove{n}";
            row.AddChild(off);
            _propBox.AddChild(row);
        }
        var types = new OptionButton { Name = "CheatPropType", FocusMode = FocusModeEnum.None, ClipText = true };
        types.AddItem(UiLanguage.T("Add a property…"), 0);
        foreach (var t in Each(info, "types"))
        {
            int i = types.ItemCount;
            types.AddItem(NwnText.Strip(Str(t, "name")), i);
            types.SetItemMetadata(i, Int(t, "type"));
        }
        types.ItemSelected += i => { if (i > 0) _session.Request("cheat-itemtype", new { item, type = types.GetItemMetadata((int)i).AsInt32() }); };
        _propBox.AddChild(types);
        _typeBox = Ui.VBox(3);
        _propBox.AddChild(_typeBox);
        FillType();
    }

    void FillType()
    {
        if (_typeBox == null || !IsInstanceValid(_typeBox)) return;
        Clear(_typeBox);
        if (_itemType is not { } t) return;
        var box = _typeBox;
        OptionButton? Picker(string field, string label)
        {
            // the tables' "Random" row is for loot generation, not a strength one can choose
            var rows = Each(t, field).Where(r => !Str(r, "name").Equals("Random", StringComparison.OrdinalIgnoreCase)).ToList();
            if (rows.Count == 0) return null;
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(label, Ui.TextStyle.Body);
            l.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(l);
            var o = new OptionButton { Name = $"CheatProp_{field}", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
            foreach (var r in rows) o.AddItem(NwnText.Strip(Str(r, "name")), Int(r, "row"));
            o.Select(0);
            row.AddChild(o);
            box.AddChild(row);
            return o;
        }
        var sub = Picker("subs", "Kind");
        var cost = Picker("costs", "Ability strength");
        var param = Picker("params", "Detail");
        int type = Int(t, "type"), costTable = Int(t, "costTable"), paramTable = Int(t, "paramTable");
        uint item = _item;
        var add = Ui.Primary("Add", () =>
        {
            // the same six numbers the enchanting window sends
            var v = new[] { type, sub?.GetSelectedId() ?? 0, costTable > 0 ? costTable : 0, cost?.GetSelectedId() ?? 0, paramTable >= 0 ? paramTable : 255, param?.GetSelectedId() ?? 0 };
            Change("cheat-prop", new { item, add = string.Join(',', v) });
        });
        add.Name = "CheatPropAdd";
        box.AddChild(add);
    }

    // ------------------------------------------------------------------ creatures

    void BuildCreatures()
    {
        _body.AddChild(Ui.Section("Nearby"));
        var tools = Ui.HBox(Palette.Space2);
        tools.AddChild(Ui.Ghost("Look around again", () => _session.Request("cheat-nearby")));
        var clear = Ui.Ghost("Remove all spawned here", () => { Do("cheat-despawn", new { }); _session.Request("cheat-nearby"); });
        clear.Name = "CheatDespawn";
        tools.AddChild(clear);
        _body.AddChild(tools);
        _nearbyList = Ui.VBox(3);
        _body.AddChild(_nearbyList);
        FillNearby();
        _session.Request("cheat-nearby");

        _body.AddChild(Ui.Section("Summon for a test"));
        var how = Line("How many");
        Number(how, "CheatSpawnCount", 1, 20, _spawnCount, v => _spawnCount = v);
        var hostile = new CheckBox { Name = "CheatHostile", Text = UiLanguage.T("Hostile"), ButtonPressed = _hostile, FocusMode = FocusModeEnum.None };
        hostile.Toggled += on => _hostile = on;
        how.AddChild(hostile);
        BuildCatalogue("creature", sources: true, levels: false, (row, e) =>
        {
            string resref = Str(e, "resref");
            RowName(row, e);
            var spawn = Ui.Button("Spawn", () => Do("cheat-spawn", new { resref, hostile = _hostile, count = _spawnCount }));
            spawn.Name = $"CheatSpawn_{resref}";
            row.AddChild(spawn);
        });
    }

    void FillNearby()
    {
        if (_nearbyList == null || !IsInstanceValid(_nearbyList)) return;
        Clear(_nearbyList);
        var creatures = _nearby.Where(n => n.Creature).Take(12).ToList();
        if (creatures.Count == 0) { _nearbyList.AddChild(Note("No creatures close by.", Palette.TextSecondary)); return; }
        foreach (var (id, name, _) in creatures)
        {
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(name, Ui.TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.ClipText = true;
            row.AddChild(l);
            foreach (var (action, label) in new[] { ("heal", "Heal"), ("kill", "Kill"), ("ai", "AI on/off"), ("destroy", "Remove") })
            {
                var a = action;
                row.AddChild(Ui.Ghost(label, () => { Do("cheat-creature", new { target = id, action = a }); if (a == "destroy") _session.Request("cheat-nearby"); }));
            }
            _nearbyList.AddChild(row);
        }
    }

    // ------------------------------------------------------------------ templates and class levels

    void BuildTemplates()
    {
        TargetPicker("Apply to");
        _body.AddChild(Ui.Section("Class levels"));
        _body.AddChild(Note("Adds levels of a class with automatic choices (a character is given the experience first). These changes are not in the log.", Palette.TextSecondary));
        var row = Line("Class");
        ClassPicker(row, "CheatAddClass", _model?.Classes.Values.Select(k => (k.Id, k.Name)).OrderBy(k => k.Name, StringComparer.CurrentCulture) ?? Enumerable.Empty<(int, string)>(), _addClass, id => _addClass = id);
        var levels = Number(row, "CheatAddLevels", 1, 40, 1);
        var add = Ui.Button("Add levels", () => { if (_addClass >= 0) Do("cheat-class", new { target = At, @class = _addClass, levels = (int)levels.Value }); });
        add.Name = "CheatAddClassSet";
        row.AddChild(add);
        _body.AddChild(Ui.Section("Templates"));
        _body.AddChild(Note("A template cannot be taken off again: try it on a copy of your character.", Palette.Warning));
        BuildCatalogue("template", sources: false, levels: false, (line, e) =>
        {
            string label = Str(e, "resref");
            RowName(line, e);
            var apply = Ui.Button("Apply", () => Do("cheat-template", new { target = At, label }));
            apply.Name = $"CheatTemplate_{label}";
            line.AddChild(apply);
        });
    }

    // ------------------------------------------------------------------ world

    void BuildWorld()
    {
        _body.AddChild(Ui.Section("Go to an area"));
        BuildCatalogue("area", sources: false, levels: false, (row, e) =>
        {
            uint area = (uint)Int(e, "id");
            RowName(row, e);
            var go = Ui.Button("Go", () => Do("cheat-jump", new { area }));
            go.Name = $"CheatJump{area}";
            row.AddChild(go);
        });
        _body.AddChild(Ui.Section("Vehicle stops"));
        _body.AddChild(Note("Mark the area you are in so an elemental galleon or the lightning rail can set out from it and come to it. Do it in two areas to have somewhere to go.", Palette.TextSecondary));
        _markBox = Ui.VBox(3);
        _body.AddChild(_markBox);
        FillMarks();
        _session.Request("cheat-areamark", new { });
        _body.AddChild(Ui.Section("Time and weather"));
        var time = Line("Hour of day");
        var hour = Number(time, "CheatHour", 0, 23, 12);
        var set = Ui.Button("Set", () => Do("cheat-time", new { hour = (int)hour.Value }));
        set.Name = "CheatHourSet";
        time.AddChild(set);
        var weather = Line("Weather");
        foreach (var (value, label) in new[] { (0, "Clear skies"), (1, "Rain"), (2, "Snow"), (-1, "The area's own") })
        {
            var v = value;
            var b = Ui.Ghost(label, () => Do("cheat-weather", new { weather = v }));
            b.Name = $"CheatWeather{v + 1}";
            weather.AddChild(b);
        }
        var moon = Line("Moon phase");
        var phase = Number(moon, "CheatMoon", 0, 7, 4);
        moon.AddChild(Ui.Button("Set", () => Do("cheat-time", new { moon = (int)phase.Value })));
        moon.AddChild(Ui.Text("0 new, 4 full", Ui.TextStyle.Caption, Palette.TextSecondary));
        foreach (var (key, label, max) in new[] { ("cold", "Cold", 5), ("heat", "Heat", 5), ("dust", "Dust", 5), ("altitude", "Altitude", 3), ("wind", "Wind", 6), ("lava", "Lava", 2) })
        {
            var mark = Line(label);
            var value = Number(mark, $"CheatMark_{key}", 0, max, 0);
            var k = key;
            mark.AddChild(Ui.Button("Set", () => Do("cheat-weather", new Dictionary<string, int> { [k] = (int)value.Value })));
        }
        _body.AddChild(Note("Cold to lava mark the area you are in; 0 takes the mark off.", Palette.TextSecondary));

        _body.AddChild(Ui.Section("Waiting and crafting"));
        var days = Line("Wait days");
        var d = Number(days, "CheatWaitDays", 1, 365, 1);
        days.AddChild(Ui.Button("Wait", () => Do("cheat-wait", new { days = (int)d.Value })));
        var rounds = Line("Wait rounds");
        var n = Number(rounds, "CheatWaitRounds", 1, 14400, 10);
        rounds.AddChild(Ui.Button("Wait", () => Do("cheat-wait", new { rounds = (int)n.Value })));
        var craft = Line("Crafting");
        var finish = Ui.Button("Finish what is being made", () => Do("cheat-craft-finish", new { }));
        finish.Name = "CheatCraftFinish";
        craft.AddChild(finish);
        var free = Line("Free crafting");
        free.AddChild(Ui.Button("On", () => Do("cheat-freecraft", new { on = true })));
        free.AddChild(Ui.Button("Off", () => Do("cheat-freecraft", new { on = false })));

        _body.AddChild(Ui.Section("Planes"));
        _planeList = Ui.VBox(3);
        _body.AddChild(_planeList);
        FillPlanes();
        _session.Request("cheat-planes");
    }

    // ------------------------------------------------------------------ vehicle stops (OW_WATER_ROUTE, OW_RAIL_STATION)

    JsonElement? _marks;
    VBoxContainer? _markBox;

    void ReadMarks(string json)
    {
        using var d = JsonDocument.Parse(json);
        _marks = d.RootElement.Clone();
        if (Visible) FillMarks();
    }

    void FillMarks()
    {
        if (_markBox == null || !IsInstanceValid(_markBox)) return;
        Clear(_markBox);
        if (_marks is not { } m) { _markBox.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary)); return; }
        foreach (var (mark, label) in new[] { ("water", "Galleon harbour"), ("rail", "Lightning rail station") })
        {
            bool on = m.TryGetProperty(mark, out var v) && v.ValueKind == JsonValueKind.True;
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(label, Ui.TextStyle.Body);
            l.CustomMinimumSize = new Vector2(200, 0);
            row.AddChild(l);
            var state = Ui.Text(on ? "Marked" : "Not marked", Ui.TextStyle.Body, on ? Palette.Success : Palette.TextSecondary);
            state.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(state);
            var k = mark;
            var b = Ui.Button(on ? "Take the mark off" : "Mark this area", () => Do("cheat-areamark", new { mark = k, on = !on }));
            b.Name = $"CheatMarkArea_{mark}";
            row.AddChild(b);
            _markBox.AddChild(row);
        }
    }

    void ReadPlanes(string json)
    {
        using var d = JsonDocument.Parse(json);
        _planes = Each(d.RootElement, "planes").Select(p => (Str(p, "id"), p.TryGetProperty("areas", out var a) && a.ValueKind == JsonValueKind.Array ? a.GetArrayLength() : Int(p, "areas"))).ToList();
        if (Visible) FillPlanes();
    }

    void FillPlanes()
    {
        if (_planeList == null || !IsInstanceValid(_planeList)) return;
        Clear(_planeList);
        if (_planes.Count == 0) { _planeList.AddChild(Note("This module has no planes to travel to.", Palette.TextSecondary)); return; }
        foreach (var (id, areas) in _planes)
        {
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(UiLanguage.F("{0} ({1} areas)", id, areas), Ui.TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            var plane = id;
            var go = Ui.Button("Go", () => Do("cheat-jump", new { plane }));
            go.Disabled = areas == 0;
            go.Name = $"CheatPlane_{plane}";
            row.AddChild(go);
            _planeList.AddChild(row);
        }
    }

    // ------------------------------------------------------------------ JSON

    static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";

    static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? unchecked((int)n) : 0;

    static IEnumerable<JsonElement> Each(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
}
