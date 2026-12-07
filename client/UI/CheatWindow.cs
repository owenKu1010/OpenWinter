using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 作弊台（测试台，设计-作弊台.md；起自 CCOH 原生化第四批，接口需求 459，FORK_API 73；只给单人主机或 DM，服务端判断）。
/// 左侧分类：角色、技能、状态、专长（CheatWindow.Pages.cs）、法术与能力、物品、物品目录、生物、模版与职业、世界（CheatWindow.Console.cs）、商店、系统窗口、外形、记录。
/// 角色（cheat {target,key,value}：xp、gold、lc、ge、skill:N、feat:N、flag:plot、flag:immortal；cheat-level {target,level}）、
/// 物品（背包里选一件：charges、identify、flag:plot|droppable|cursed|stolen|pickpocketable；cheat-swap {target,a,b,flags}）、
/// 变形（transform {target,scale,scaleX/Y/Z,rotX/Y/Z,transX/Y/Z,reset}）、商店（cheat-store {} → cheat-stores，cheat-store {store} 开店）、
/// 记录（cheat-log；每条 cheat-undo {n}）。每个请求回 cheat-result {ok,reason,log}，没成功就显示原因。
/// 目标：自己与队伍里的伙伴；法术、模版、职业等级也可对附近的生物。687 的请求见 CheatWindow.Console.cs。
/// </summary>
public partial class CheatWindow : UiTheme.Window
{
    public static CheatWindow? Instance { get; private set; }

    ClientSession _session = null!;
    VBoxContainer _body = null!;
    OptionButton _who = null!;
    Label _status = null!;
    Button[] _tabs = [];
    int _tab;
    uint _target;
    JsonElement? _log;
    bool _changing;   // a change was sent: its answer says "done" (the log's own answer does not)
    bool _logged;     // ... and that change is one the log keeps
    JsonDocument? _logDoc;
    List<(uint Id, string Name)> _stores = [];
    List<ItemEntry> _items = [];
    uint _item, _swapWith;

    /// <summary>The party members besides the player's creature (the host sets it).</summary>
    public static Func<IEnumerable<(uint Id, string Name)>>? Party;

    /// <summary>The pages in the order of the category list on the left.</summary>
    public enum Page { Character, Skills, Status, Feats, Spells, Powers, Items, Catalogue, Creatures, Arena, Stores, Systems, Templates, World, Transform, Log }

    /// <summary>The category list: a heading (page -1) or a page's button.</summary>
    static readonly (string Name, int Page)[] Rail =
    [
        ("Your character", -1), ("Character", (int)Page.Character), ("Skills", (int)Page.Skills), ("Status", (int)Page.Status), ("Feats", (int)Page.Feats),
        ("Spells and powers", (int)Page.Spells), ("Other systems", (int)Page.Powers),
        ("Things", -1), ("Items", (int)Page.Items), ("Item catalogue", (int)Page.Catalogue), ("Creatures", (int)Page.Creatures), ("Arena", (int)Page.Arena), ("Stores", (int)Page.Stores),
        ("Game", -1), ("System windows", (int)Page.Systems), ("Templates and classes", (int)Page.Templates), ("World", (int)Page.World),
        ("Transform", (int)Page.Transform), ("Log", (int)Page.Log),
    ];

    public static CheatWindow Create(ClientSession session)
    {
        var w = Create<CheatWindow>(UiLanguage.T("Cheat console"), new Vector2(860, 800), "dice");
        w._session = session;
        w.MinSize = new Vector2(660, 440);
        w.MaxSize = new Vector2(1200, 1400);
        w.AddResizeHandle();
        var top = Ui.HBox(Palette.Space2);
        w.Body.AddChild(top);
        top.AddChild(Ui.Text("Target", Ui.TextStyle.Body));
        w._who = new OptionButton { Name = "CheatTarget", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        w._who.ItemSelected += i => { w._target = (uint)w._who.GetItemId((int)i); w._item = 0; w.Tab(w._tab); };
        top.AddChild(w._who);
        var split = Ui.HBox(Palette.Space2);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        w.Body.AddChild(split);
        var rail = Ui.VBox(2);
        rail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // the categories scroll on their own, so a small window still reaches the last one
        var side = new ScrollContainer { CustomMinimumSize = new Vector2(150, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        side.AddChild(rail);
        split.AddChild(side);
        w._tabs = new Button[Enum.GetValues<Page>().Length];
        foreach (var (name, page) in Rail)
        {
            if (page < 0) { rail.AddChild(Ui.Text(name, Ui.TextStyle.Caption, Palette.TextMuted)); continue; }
            int p = page;
            var b = Ui.Button(name, () => w.Tab(p));
            b.Name = $"CheatTab{p}";
            b.ToggleMode = true;
            b.Alignment = HorizontalAlignment.Left;
            rail.AddChild(b);
            w._tabs[p] = b;
        }
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space2);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        split.AddChild(scroll);
        w._status = Ui.Text("Single-player host or DM only. Every change is logged and can be undone.", Ui.TextStyle.Caption, Palette.TextSecondary);
        w._status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        w._status.CustomMinimumSize = new Vector2(400, 0);
        w.Body.AddChild(w._status);
        session.NotifyReceived += w.OnNotify;
        w.TreeExiting += () => { session.NotifyReceived -= w.OnNotify; if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    public static void Toggle(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance)) { var w = Create(session); host.AddChild(w); }
        if (Instance!.Visible) { Instance.Close(); return; }
        Instance.Open();
    }

    public void Open()
    {
        _who.Clear();
        _who.AddItem(UiLanguage.T("Yourself"), (int)_session.ControlledId);
        foreach (var (id, name) in Party?.Invoke() ?? []) _who.AddItem(name, (int)id);
        if (_target == 0 || _who.GetItemIndex((int)_target) < 0) _target = _session.ControlledId;
        _who.Select(_who.GetItemIndex((int)_target));
        _session.Request("cheat-log", new { target = _target });
        Tab(_tab);
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    public void Tab(int tab)
    {
        _tab = tab;
        for (int i = 0; i < _tabs.Length; i++) _tabs[i].SetPressedNoSignal(i == tab);
        switch ((Page)tab)
        {
            case Page.Items: _session.Request("inventory"); break;
            case Page.Stores: _session.Request("cheat-store", new { }); break;
            case Page.Log: _session.Request("cheat-log", new { target = _target }); break;
            case Page.Skills: AskSheet(); break;
            case Page.Feats: AskSheet(); break;
            case Page.Spells: AskSheet(); if (_model == null) _session.Request("chargen-data"); break;
            case Page.Powers: AskPowers(); break;
            case Page.Templates: if (_model == null) _session.Request("chargen-data"); break;
        }
        Rebuild();
    }

    void Cheat(string key, string value) => Change("cheat", new { target = _target, key, value });

    void Change(string kind, object data) { _changing = true; _logged = true; _session.Request(kind, data); }

    /// <summary>A request whose effect the log does not keep.</summary>
    void Do(string kind, object data) { _changing = true; _logged = false; _session.Request(kind, data); }

    void Say(string text, Color color) { _status.Text = text; _status.Modulate = color; }

    public void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "cheat-result":
            {
                _logDoc?.Dispose();
                _logDoc = JsonDocument.Parse(m.Json);
                var r = _logDoc.RootElement;
                bool ok = r.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
                string reason = r.TryGetProperty("reason", out var re) && re.ValueKind == JsonValueKind.String ? re.GetString() ?? "" : "";
                _log = r.TryGetProperty("log", out var l) && l.ValueKind == JsonValueKind.Array ? l : null;
                if (!ok) Say(UiLanguage.T(reason switch
                {
                    "disabled" => "Only a single-player host or a DM can use the cheat console.",
                    "no-target" => "That is no longer here.",
                    "bad-key" => "The server does not know that change.",
                    "bad-value" => "That value is not allowed.",
                    "gold" => "Not enough gold to pay the difference.",
                    "kind" => "The two items are not of the same kind.",
                    "none" or "gone" => "There is nothing to do or undo.",
                    "no-class" => "That character has no level in that class.",
                    "immune" => "The target is immune to it.",
                    "saved" => "The target made its saving throw.",
                    "dead" => "Not while dead.",
                    "off" => "The new version of that system is not being played.",
                    "full" => "There is no free place left.",
                    "failed" => "The server could not do that here.",
                    _ when reason.StartsWith("template:") => "That template cannot be applied to this creature.",
                    _ => "The change was refused.",
                }), Palette.Hostile);
                else if (_changing && Visible) Say(UiLanguage.T(_logged ? "Done. It is in the log and can be undone." : "Done."), Palette.Success);
                // A change of the character may have moved ranks or feats: ask for the sheet again (the answer redraws those pages).
                if (Visible && _changing && (Page)_tab is Page.Skills or Page.Feats or Page.Spells) AskSheet();
                if (Visible && _changing && (Page)_tab == Page.Items) _session.Request("inventory");
                if (Visible && _changing && (Page)_tab == Page.Powers) AskPowers();
                _changing = false;
                if (Visible && (Page)_tab == Page.Log) Rebuild();
                break;
            }
            case "cheat-stores":
            {
                using var d = JsonDocument.Parse(m.Json);
                _stores = d.RootElement.TryGetProperty("stores", out var s) && s.ValueKind == JsonValueKind.Array
                    ? s.EnumerateArray().Select(e => (e.GetProperty("id").GetUInt32(),
                        $"{(e.TryGetProperty("name", out var n) ? n.GetString() : "")}  ·  {(e.TryGetProperty("area", out var a) ? a.GetString() : "")}")).ToList()
                    : [];
                if (Visible && (Page)_tab == Page.Stores) Rebuild();
                break;
            }
            case "inventory-open":
            {
                using var d = JsonDocument.Parse(m.Json);
                var r = d.RootElement;
                if (r.GetProperty("creature").GetUInt32() != _session.ControlledId) return;
                _items = r.GetProperty("equipped").EnumerateArray().Select(e => ItemEntry.From(e, e.GetProperty("slot").GetInt32()))
                    .Concat(r.GetProperty("items").EnumerateArray().Select(e => ItemEntry.From(e))).ToList();
                if (Visible && (Page)_tab == Page.Items) Rebuild();
                break;
            }
            case "character-sheet" when m.Subject == _session.ControlledId: ReadSheet(m.Json); break;
            case "chargen-data":
                _model ??= CharGen.ChargenModel.Parse(m.Json);
                if (Visible && (Page)_tab is Page.Spells or Page.Templates) Rebuild();
                break;
            case "chargen-describe": ShowDescription(m.Json); break;
            case "cheat-list": ReadList(m.Json); break;
            case "cheat-systems": ReadPowers(m.Json); break;
            case "cheat-nearby": ReadNearby(m.Json); break;
            case "cheat-planes": ReadPlanes(m.Json); break;
            case "cheat-areamark": ReadMarks(m.Json); break;
            case "cheat-effect": ReadEffects(m.Json); break;
            case "cheat-nocost": ReadNoCost(m.Json); break;
            case "cheat-item": ReadItem(m.Json); break;
            case "cheat-itemtype": ReadItemType(m.Json); break;
        }
    }

    void Rebuild()
    {
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        switch ((Page)_tab)
        {
            case Page.Skills: BuildSkills(); break;
            case Page.Status: BuildStatus(); break;
            case Page.Feats: BuildFeats(); break;
            case Page.Spells: BuildSpells(); break;
            case Page.Powers: BuildPowers(); break;
            case Page.Catalogue: BuildCatalogueItems(); break;
            case Page.Creatures: BuildCreatures(); break;
            case Page.Arena: BuildArena(); break;
            case Page.Templates: BuildTemplates(); break;
            case Page.World: BuildWorld(); break;
            case Page.Items: BuildItems(); break;
            case Page.Stores: BuildStores(); break;
            case Page.Systems: BuildSystems(); break;
            case Page.Transform: BuildTransform(); break;
            case Page.Log: BuildLog(); break;
            default: BuildCharacter(); break;
        }
    }

    /// <summary>A label, a box for the value and a "Set" button that sends it.</summary>
    void Field(string label, string name, string placeholder, Action<string> set, string tip = "")
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(label, Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        var edit = new LineEdit { Name = name, PlaceholderText = UiLanguage.T(placeholder), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = UiLanguage.T(tip) };
        row.AddChild(edit);
        void Go() { if (edit.Text.Trim().Length > 0) set(edit.Text.Trim()); }
        edit.TextSubmitted += _ => Go();
        var b = Ui.Button("Set", Go);
        b.Name = name + "Set";
        row.AddChild(b);
        _body.AddChild(row);
    }

    void Toggle(string label, string key, string tip)
    {
        var row = Ui.HBox(Palette.Space2);
        var l = Ui.Text(label, Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(150, 0);
        l.TooltipText = UiLanguage.T(tip);
        row.AddChild(l);
        row.AddChild(Ui.Button("On", () => Cheat(key, "1")));
        row.AddChild(Ui.Button("Off", () => Cheat(key, "0")));
        _body.AddChild(row);
    }

    string Tlk(string table, int row, string column)
    {
        var res = _session.Content?.Resources;
        if (res == null) return "";
        return uint.TryParse(res.TwoDA(table).Get(row, column), out var strref) && res.Talk?.Get(strref) is { Length: > 0 } s ? NwnText.Strip(s) : "";
    }

    void BuildCharacter()
    {
        _body.AddChild(Ui.Section("Ready for testing"));
        var ready = Ui.HBox(Palette.Space2);
        ready.AddChild(Ui.Text("Level", Ui.TextStyle.Body));
        var to = new SpinBox { Name = "CheatReadyLevel", MinValue = 1, MaxValue = 40, Value = 20, CustomMinimumSize = new Vector2(90, 0) };
        ready.AddChild(to);
        var make = Ui.Button("Experience, a million gold, all restored", () =>
        {
            Change("cheat-level", new { target = _target, level = (int)to.Value });
            Change("cheat", new { target = _target, key = "gold", value = "1000000" });
            Do("cheat-restore", new { target = _target });
        });
        make.Name = "CheatReady";
        ready.AddChild(make);
        _body.AddChild(ready);
        _body.AddChild(Ui.Section("Experience and gold"));
        Field("Experience", "CheatXp", "a number, e.g. 6000", v => Cheat("xp", v));
        Field("Level", "CheatLevel", "1–40", v => { if (int.TryParse(v, out int n)) Change("cheat-level", new { target = _target, level = n }); },
            "Sets the experience to that level's threshold. Lower takes levels away; higher, you choose the levels yourself.");
        Field("Gold", "CheatGold", "a number", v => Cheat("gold", v));
        _body.AddChild(Ui.Section("Health and abilities"));
        Field("Hit points", "CheatHp", "1 – maximum", v => Cheat("hp", v));
        for (int i = 0; i < CharGen.ChargenModel.AbilityNames.Length; i++)
        {
            int ability = i;
            Field(CharGen.ChargenModel.AbilityNames[i], $"CheatAbility{i}", "base score", v => Cheat($"ability:{ability}", v));
        }
        var rest = Ui.HBox(Palette.Space2);
        _body.AddChild(rest);
        var restore = Ui.Button("Restore everything", () => Do("cheat-restore", new { target = _target }));
        restore.Name = "CheatRestore";
        restore.TooltipText = UiLanguage.T("All a finished rest gives back, at once: spells, daily uses, power points, maneuvers.");
        rest.AddChild(restore);
        var clear = Ui.Ghost("Clear effects", () => Do("cheat-clear", new { target = _target }));
        clear.Name = "CheatClear";
        clear.TooltipText = UiLanguage.T("Takes off effects, diseases, poisons and negative levels.");
        rest.AddChild(clear);
        _body.AddChild(Ui.Section("Alignment"));
        Field("Law and chaos", "CheatLc", "0 chaotic – 100 lawful", v => Cheat("lc", v));
        Field("Good and evil", "CheatGe", "0 evil – 100 good", v => Cheat("ge", v));
    }

    void BuildItems()
    {
        if (_target != _session.ControlledId)
            _body.AddChild(Ui.Text("Items: only your own pack is listed (choose yourself as the target).", Ui.TextStyle.Caption, Palette.Warning));
        if (_items.Count == 0) { _body.AddChild(Ui.Text("Asking for your pack…", Ui.TextStyle.Caption, Palette.TextSecondary)); return; }
        var pick = new OptionButton { Name = "CheatItem", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var it in _items) pick.AddItem(NwnText.Strip(it.Name) + (it.Slot >= 0 ? "  " + UiLanguage.T("(worn)") : ""), (int)it.Id);
        if (_item == 0) _item = _items[0].Id;
        pick.Select(Math.Max(0, pick.GetItemIndex((int)_item)));
        pick.ItemSelected += i => { _item = (uint)pick.GetItemId((int)i); _itemInfo = null; FillProperties(); AskItem(); };
        _body.AddChild(pick);
        var all = Ui.Ghost("Identify everything", () =>
        {
            foreach (var it in _items.Where(i => !i.Identified)) Change("cheat", new { target = it.Id, key = "identify", value = "1" });
        });
        all.Name = "CheatIdentifyAll";
        _body.AddChild(all);
        BuildProperties();
        _body.AddChild(Ui.Section("Charges and flags"));
        void ItemCheat(string key, string value) => Change("cheat", new { target = _item, key, value });
        var charges = Ui.HBox(Palette.Space2);
        var cl = Ui.Text("Charges", Ui.TextStyle.Body);
        cl.CustomMinimumSize = new Vector2(150, 0);
        charges.AddChild(cl);
        var cs = new SpinBox { Name = "CheatCharges", MinValue = 0, MaxValue = 250, Value = 50, CustomMinimumSize = new Vector2(90, 0) };
        charges.AddChild(cs);
        charges.AddChild(Ui.Button("Set", () => ItemCheat("charges", ((int)cs.Value).ToString())));
        _body.AddChild(charges);
        var ident = Ui.HBox(Palette.Space2);
        var il = Ui.Text("Identified", Ui.TextStyle.Body);
        il.CustomMinimumSize = new Vector2(150, 0);
        ident.AddChild(il);
        ident.AddChild(Ui.Button("Identify", () => ItemCheat("identify", "1")));
        ident.AddChild(Ui.Ghost("Unidentify", () => ItemCheat("identify", "0")));
        _body.AddChild(ident);
        foreach (var (key, label) in new[] { ("plot", "Plot"), ("droppable", "Droppable"), ("cursed", "Cursed"), ("stolen", "Stolen"), ("pickpocketable", "Pickpocketable") })
        {
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(label, Ui.TextStyle.Body);
            l.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(l);
            string k = key;
            row.AddChild(Ui.Button("On", () => ItemCheat($"flag:{k}", "1")));
            row.AddChild(Ui.Button("Off", () => ItemCheat($"flag:{k}", "0")));
            _body.AddChild(row);
        }

        _body.AddChild(Ui.Section("Swap properties"));
        var note = Ui.Text("Swap the magic of two items of the same kind (both in the pack or worn). You pay what the pair is worth more afterwards.", Ui.TextStyle.Caption, Palette.TextSecondary);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(400, 0);
        _body.AddChild(note);
        var other = new OptionButton { Name = "CheatSwapWith", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var it in _items) other.AddItem(NwnText.Strip(it.Name), (int)it.Id);
        if (_swapWith == 0 && _items.Count > 1) _swapWith = _items[1].Id;
        other.Select(Math.Max(0, other.GetItemIndex((int)_swapWith)));
        other.ItemSelected += i => _swapWith = (uint)other.GetItemId((int)i);
        _body.AddChild(other);
        var flags = new CheckBox { Text = UiLanguage.T("Also swap the cursed, plot and stolen flags"), FocusMode = FocusModeEnum.None };
        _body.AddChild(flags);
        _body.AddChild(Ui.Button("Swap with the item chosen above", () =>
        {
            if (_item != 0 && _swapWith != 0 && _item != _swapWith)
                Change("cheat-swap", new { target = _session.ControlledId, a = _item, b = _swapWith, flags = flags.ButtonPressed });
        }));
    }

    void BuildTransform()
    {
        var note = Ui.Text("Changes how the target looks in the world (size, turn, offset); it is logged like any other change.", Ui.TextStyle.Caption, Palette.TextSecondary);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(400, 0);
        _body.AddChild(note);
        var values = new Dictionary<string, SpinBox>();
        var start = new Dictionary<string, double>();
        void Row(string label, string key, double min, double max, double step, double value)
        {
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(label, Ui.TextStyle.Body);
            l.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(l);
            var s = new SpinBox { Name = $"Transform_{key}", MinValue = min, MaxValue = max, Step = step, Value = value, CustomMinimumSize = new Vector2(110, 0), AllowGreater = false };
            values[key] = s;
            start[key] = value;
            row.AddChild(s);
            _body.AddChild(row);
        }
        Row("Size", "scale", 0.1, 10, 0.05, 1);
        Row("Width", "scaleX", 0.1, 10, 0.05, 1);
        Row("Depth", "scaleY", 0.1, 10, 0.05, 1);
        Row("Height", "scaleZ", 0.1, 10, 0.05, 1);
        Row("Turn (degrees)", "rotZ", -360, 360, 5, 0);
        Row("Tilt forward", "rotX", -360, 360, 5, 0);
        Row("Tilt sideways", "rotY", -360, 360, 5, 0);
        Row("Raise (m)", "transZ", -10, 10, 0.1, 0);
        var row = Ui.HBox(Palette.Space2);
        _body.AddChild(row);
        var apply = Ui.Primary("Apply", () =>
        {
            // Only what was moved since the page opened (each field the server changes is a line of the log).
            var send = new Dictionary<string, object> { ["target"] = _target };
            foreach (var (key, box) in values)
                if (Math.Abs(box.Value - start[key]) > 1e-6) send[key] = (float)box.Value;
            if (send.Count == 1) { Say(UiLanguage.T("Nothing was changed."), Palette.TextSecondary); return; }
            Change("transform", send);
            foreach (var (key, box) in values) start[key] = box.Value;
        });
        apply.Name = "TransformApply";
        row.AddChild(apply);
        var reset = Ui.Ghost("Back to normal", () => { Change("transform", new { target = _target, reset = true }); Rebuild(); });
        reset.Name = "TransformReset";
        row.AddChild(reset);
    }

    void BuildStores()
    {
        if (_stores.Count == 0) { _body.AddChild(Ui.Text("No stores in this module (or the server has not answered).", Ui.TextStyle.Caption, Palette.TextSecondary)); return; }
        foreach (var (id, name) in _stores)
        {
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text(name, Ui.TextStyle.Body);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            uint store = id;
            var b = Ui.Button("Open", () => _session.Request("cheat-store", new { store }));
            b.Name = $"CheatStore{id}";
            row.AddChild(b);
            _body.AddChild(row);
        }
    }

    /// <summary>A log entry's key in words: the field, the skill or feat by name, the flag, the transform's part.</summary>
    string KeyName(string key)
    {
        var (head, rest) = key.IndexOf(':') is var i and >= 0 ? (key[..i], key[(i + 1)..]) : (key, "");
        int.TryParse(rest, out int row);
        return head switch
        {
            "xp" => UiLanguage.T("Experience"),
            "level" => UiLanguage.T("Level"),
            "gold" => UiLanguage.T("Gold"),
            "lc" => UiLanguage.T("Law and chaos"),
            "ge" => UiLanguage.T("Good and evil"),
            "hp" => UiLanguage.T("Hit points"),
            "ability" when row >= 0 && row < 6 => UiLanguage.T(CharGen.ChargenModel.AbilityNames[row]),
            "known" => UiLanguage.F("Known: {0}", Tlk("spells", int.TryParse(rest[(rest.IndexOf(':') + 1)..], out int sp) ? sp : -1, "Name")),
            "iprp" => UiLanguage.T("Properties"),
            "know" => UiLanguage.T("Learn directly"),
            "skill" when Tlk("skills", row, "Name") is { Length: > 0 } s => s,
            "feat" when Tlk("feat", row, "FEAT") is { Length: > 0 } f => FirstLine(f),
            "charges" => UiLanguage.T("Charges"),
            "identify" => UiLanguage.T("Identified"),
            "flag" => UiLanguage.T(rest switch
            {
                "plot" => "Plot", "immortal" => "Immortal", "noprereq" => "Ignore prerequisites", "droppable" => "Droppable", "cursed" => "Cursed",
                "stolen" => "Stolen", "pickpocketable" => "Pickpocketable", _ => rest,
            }),
            "visual" => UiLanguage.T(row switch
            {
                10 => "Size", 11 => "Width", 12 => "Depth", 13 => "Height",
                21 => "Tilt forward", 22 => "Tilt sideways", 23 => "Turn (degrees)",
                31 => "Offset east", 32 => "Offset north", 33 => "Raise (m)", _ => key,
            }),
            _ => key,
        };
    }

    void BuildLog()
    {
        if (_log is not { } log || log.GetArrayLength() == 0) { _body.AddChild(Ui.Text("Nothing changed yet.", Ui.TextStyle.Caption, Palette.TextSecondary)); return; }
        _body.AddChild(Ui.Button("Undo the last change", () => Change("cheat-undo", new { })));
        foreach (var e in log.EnumerateArray().Reverse())
        {
            // the server writes the entries' names capitalised (N, Target, Key, Before, After)
            JsonElement? P(string name) => e.EnumerateObject().Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => (JsonElement?)p.Value).FirstOrDefault();
            int n = P("n") is { } nv && nv.TryGetInt32(out var ni) ? ni : 0;
            string key = P("key")?.ToString() ?? "";
            // the server's words for the value where it has them, else the value itself
            string Value(string name) => P(name + "Text")?.ToString() is { Length: > 0 } words ? NwnText.Strip(words) : P(name)?.ToString() ?? "";
            string before = Value("before"), after = Value("after");
            uint target = P("target") is { } t && t.TryGetUInt32(out var tv) ? tv : 0;
            string who = target == _session.ControlledId ? UiLanguage.T("Yourself") : _session.Objects.TryGetValue(target, out var o) && o.DisplayName.Length > 0 ? o.DisplayName
                : _items.FirstOrDefault(it => it.Id == target) is { } held ? NwnText.Strip(held.Name) : $"#{target}";
            var row = Ui.HBox(Palette.Space2);
            var l = Ui.Text($"{n}.  {who}  ·  {KeyName(key)}:  {before} → {after}", Ui.TextStyle.Small);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(300, 0);
            row.AddChild(l);
            var undo = Ui.Ghost("Undo", () => Change("cheat-undo", new { n }));
            undo.Name = $"CheatUndo{n}";
            row.AddChild(undo);
            _body.AddChild(row);
        }
    }
}
