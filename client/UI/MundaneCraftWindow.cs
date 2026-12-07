using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 手艺制作窗（工匠工坊的样子：皮革框、旋转的 3D 展示台、羊皮订制单加蜡封，同 K2 的附魔页一套）（U 线，取代 PRC8「制造物品」里的普通物品）：照 3.5 PHB「制作」技能做普通武器、护甲、盾牌。
/// 问 mcraft-open {}，服务端回 mcraft {gold, takesTime, classic, items[], materials[], jobs[]}；选一件后问 mcraft-quote
/// {baseItem, material, masterwork, hurry}，回 mcraft-quote {price, rawGold, dc, masterworkGold, masterworkDc, rank, weeks, instant, problems[]}；
/// 「开始制作」送 mcraft-start（同参数），收 mcraft。做不了的写原因、按钮变灰。价格、检定、周数都由服务端算（MundaneCraft）。
/// </summary>
public partial class MundaneCraftWindow : Control
{
    public const string Kind = "mcraft", QuoteKind = "mcraft-quote", CloneKind = "mcraft-clone", RepairKind = "mcraft-repair";
    public static MundaneCraftWindow? Instance { get; private set; }

    ClientSession _session = null!;
    PanelContainer _panel = null!;
    VBoxContainer _list = null!, _mid = null!, _right = null!;
    ParchmentSlip _slip = null!;
    HBoxContainer _slipFoot = null!;
    PanelContainer _standBox = null!;
    Label _noModel = null!;
    DM.DmBlueprintPreview? _stand;
    JsonElement _data;
    bool _has, _cloneMode, _repair;
    JsonElement _clones;
    uint _cloneId;
    string _key = "";
    string _material = "", _dragon = "", _dragonKind = "";
    bool _masterwork, _hurry;
    int _mighty;
    JsonElement _quote;
    bool _hasQuote;

    public static void Watch(ClientSession session) => session.NotifyReceived += m =>
    {
        if (Instance == null || !IsInstanceValid(Instance)) return;
        if (m.Kind == Kind) Instance.TakeList(m);
        else if (m.Kind == QuoteKind) Instance.TakeQuote(m);
        else if (m.Kind == CloneKind) Instance.TakeClone(m);
        else if (m.Kind == RepairKind) Instance.TakeRepair(m);
    };

    public static void Show(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance))
        {
            var w = new MundaneCraftWindow { _session = session };
            w.TreeExiting += () => { if (Instance == w) Instance = null; };
            Instance = w;
            host.AddChild(w);
        }
        var me = Instance!;
        session.Request("mcraft-open", new { });
        me.Visible = true;
        me.MoveToFront();
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f, OffsetLeft = -480, OffsetRight = 480, OffsetTop = -290, OffsetBottom = 290 };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        Build();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }

    static VBoxContainer Column(Control into, int width, bool pocket = true)
    {
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var box = Ui.VBox(Palette.Space2);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(box);
        if (pocket)
        {
            var bag = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            bag.AddThemeStyleboxOverride("panel", CraftArt.Pocket());
            bag.AddChild(scroll);
            into.AddChild(bag);
        }
        else into.AddChild(scroll);
        return box;
    }

    void Build()
    {
        var root = Ui.VBox(Palette.Space3);
        _panel.AddChild(root);
        var head = Ui.HBox(Palette.Space3);
        head.AddChild(CraftArt.Plate("cog", UiLanguage.T("Craft an item"), UiLanguage.T("Plain weapons, armor, accessories, ammunition, alchemy and poisons: made by hand, one check a week")));
        head.AddChild(Ui.Spacer());
        var close = Ui.Ghost(UiLanguage.T("Close"), () => Visible = false);
        close.Name = "CraftClose";
        close.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(close);
        root.AddChild(head);
        root.AddChild(new CraftArt.Stitching { CustomMinimumSize = new Vector2(0, 4) });
        var cols = Ui.HBox(Palette.Space4);
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(cols);
        _list = Column(cols, 250);
        var mid = Ui.VBox(Palette.Space2);
        mid.CustomMinimumSize = new Vector2(330, 0);
        mid.SizeFlagsVertical = SizeFlags.ExpandFill;
        cols.AddChild(mid);
        _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 190) };
        _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, CraftArt.Stitch with { A = 0.5f }, 1, 2));
        if (_session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
        }
        _noModel = Ui.Text(UiLanguage.T("Nothing to show yet."), Ui.TextStyle.Caption, Palette.TextMuted);
        _noModel.HorizontalAlignment = HorizontalAlignment.Center;
        _noModel.VerticalAlignment = VerticalAlignment.Center;
        _standBox.AddChild(_noModel);
        mid.AddChild(_standBox);
        _mid = Column(mid, 330);
        _slip = new ParchmentSlip { CustomMinimumSize = new Vector2(290, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        cols.AddChild(_slip);
        _right = Column(_slip.Body, 250, pocket: false);
        _slipFoot = Ui.HBox(Palette.Space2);
        _slip.Body.AddChild(_slipFoot);
        Rebuild();
    }

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
    static bool Bool(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    public void TakeList(NotifyMessage m)
    {
        _data = JsonDocument.Parse(m.Json).RootElement.Clone();
        _has = true;
        // something is always on the stand: the first thing of the list until the player picks
        var keys = _data.GetProperty("items").EnumerateArray().Select(i => Str(i, "key")).ToList();
        if (!keys.Contains(_key)) { _key = keys.FirstOrDefault() ?? ""; _hasQuote = false; }
        Rebuild();
        if (_key.Length > 0 && !_cloneMode) AskQuote();
    }

    public void TakeQuote(NotifyMessage m)
    {
        _quote = JsonDocument.Parse(m.Json).RootElement.Clone();
        _hasQuote = Str(_quote, "key") == _key;
        RebuildSide();
    }

    public void TakeRepair(NotifyMessage m) { _repair = true; TakeCloneData(m); }

    public void TakeClone(NotifyMessage m) { _repair = false; TakeCloneData(m); }

    void TakeCloneData(NotifyMessage m)
    {
        _clones = JsonDocument.Parse(m.Json).RootElement.Clone();
        _cloneMode = true;
        var ids = _clones.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetUInt32()).ToList();
        if (!ids.Contains(_cloneId)) _cloneId = ids.FirstOrDefault();
        Rebuild();
    }

    /// <summary>For the verify harness: pick without asking the server.</summary>
    public void Select(string key, uint clone = 0) { _key = key; _cloneId = clone; _hasQuote = false; Rebuild(); }

    void AskQuote() => _session.Request("mcraft-quote", new { key = _key, material = _material, masterwork = _masterwork, hurry = _hurry, mighty = _mighty, dragon = _dragon, dragonKind = _dragonKind });

    static string PartName(string part) => part switch { "armor" => UiLanguage.T("Armor"), "shield" => UiLanguage.T("Shields"), "alchemical" => UiLanguage.T("Alchemical items"), "poison" => UiLanguage.T("Poisons"), "ammo" => UiLanguage.T("Ammunition and thrown weapons"), "dragon" => UiLanguage.T("Dragoncraft"), "misc" => UiLanguage.T("Accessories"), "blank" => UiLanguage.T("Blanks and materials"), "race" => UiLanguage.T("Race abilities"), _ => UiLanguage.T("Weapons") };

    void ClearSlip(ParchmentSlip.Seal seal = ParchmentSlip.Seal.None)
    {
        foreach (var c in _right.GetChildren()) { _right.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _slipFoot.GetChildren()) { _slipFoot.RemoveChild(c); c.QueueFree(); }
        _slip.Stamp(seal);
    }

    void Rebuild()
    {
        if (!IsInstanceValid(_list)) return;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        var tabs = Ui.HBox(6);
        var mk = CraftArt.Line(UiLanguage.T("Make"), () => { _cloneMode = false; _repair = false; Rebuild(); }, !_cloneMode);
        mk.Name = "McraftMakeTab";
        mk.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var cp = CraftArt.Line(UiLanguage.T("Copy"), () => _session.Request("mcraft-clone-open", new { }), _cloneMode && !_repair);
        cp.Name = "McraftCopyTab";
        mk.TooltipText = UiLanguage.T("Make new");
        cp.TooltipText = UiLanguage.T("Copy a magic item");
        cp.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var rp = CraftArt.Line(UiLanguage.T("Repair"), () => _session.Request("mcraft-repair-open", new { }), _repair);
        rp.Name = "McraftRepairTab";
        rp.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        tabs.AddChild(mk); tabs.AddChild(cp); tabs.AddChild(rp);
        _list.AddChild(tabs);
        if (!_has) { _list.AddChild(Ui.Text(UiLanguage.T("Asking…"), Ui.TextStyle.Body, Palette.TextMuted)); RebuildSide(); return; }
        if (_cloneMode)
        {
            var copies = _clones.GetProperty("items").EnumerateArray().ToList();
            if (copies.Count == 0) _list.AddChild(Ui.Text(UiLanguage.T(_repair ? "Nothing you carry is damaged." : "You carry no magic item that can be copied."), Ui.TextStyle.Body, Palette.TextSecondary));
            foreach (var it in copies)
            {
                uint id = it.GetProperty("id").GetUInt32();
                var b = CraftArt.Line(Str(it, "name"), () => { _cloneId = id; Rebuild(); }, id == _cloneId);
                b.Name = $"McraftCopyItem{id}";
                _list.AddChild(b);
            }
            RebuildSide();
            return;
        }
        var items = _data.GetProperty("items").EnumerateArray().ToList();
        if (items.Count == 0) _list.AddChild(Ui.Text(UiLanguage.T("This module has no plain item to make."), Ui.TextStyle.Body, Palette.TextMuted));
        foreach (var group in items.GroupBy(i => Str(i, "part")))
        {
            _list.AddChild(CraftArt.Heading(PartName(group.Key)));
            foreach (var it in group)
            {
                string key = Str(it, "key");
                var b = CraftArt.Line(UiLanguage.T(Str(it, "name")) + (Bool(it, "old") ? $" [{UiLanguage.T("Old version")}]" : ""), () => { _key = key; _mighty = 0; _dragon = ""; _hasQuote = false; AskQuote(); Rebuild(); }, key == _key, $"DC {Int(it, "dc")}");
                b.Name = $"McraftItem{key}";
                b.TooltipText = UiLanguage.F("DC {0} · {1}: {2}", Int(it, "dc"), UiLanguage.T(Str(it, "skillName")), Int(it, "rank"));
                if (Str(it, "need") is { Length: > 0 } need) b.TooltipText += "\n" + UiLanguage.T(need);
                _list.AddChild(b);
            }
        }
        RebuildSide();
    }

    /// <summary>The stand above the middle column: the thing being made, turning slowly.</summary>
    void ShowModel(JsonElement thing)
    {
        if (_stand == null) return;
        if (Str(thing, "preview") is { Length: > 0 } shape && _stand.ShowModelName(shape, "craft|" + shape))
        {
            _stand.Visible = true;
            _noModel.Visible = false;
            return;
        }
        _stand.ShowItem(Str(thing, "model"));   // stand-in models for what has none of its own (localization/item_models.tsv)
        if (!_stand.HasModel && Str(thing, "standIn") is { Length: > 0 } other) _stand.ShowItem(other);
        _stand.Visible = _stand.HasModel;
        _noModel.Visible = !_stand.HasModel;
    }

    void ClearStand()
    {
        _stand?.Clear();
        if (_stand != null) _stand.Visible = false;
        _noModel.Visible = true;
    }

    /// <summary>For the verify harness: whether the stand shows a model.</summary>
    public bool StandHasModel => _stand is { HasModel: true };

    void RebuildSide()
    {
        if (!IsInstanceValid(_mid)) return;
        foreach (var c in _mid.GetChildren()) { _mid.RemoveChild(c); c.QueueFree(); }
        ClearSlip();
        if (!_has) return;
        if (_cloneMode) { ShowClones(); return; }
        bool takesTime = Bool(_data, "takesTime"), classic = Bool(_data, "classic");
        _mid.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{Int(_data, "gold")}", Palette.Accent));
        var hint = Ui.Text(UiLanguage.T(takesTime
            ? "Ordinary items are made with the Craft skill: a check each week adds its result times the DC in silver until the price is reached. The raw materials cost a third of the price."
            : "Ordinary items are made with the Craft skill: one check at the DC. The raw materials cost a third of the price."), Ui.TextStyle.Caption, Palette.TextMuted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _mid.AddChild(hint);
        var jobs = _data.GetProperty("jobs").EnumerateArray().ToList();
        if (_key.Length == 0)
        {
            ClearStand();
            _mid.AddChild(Ui.Text(UiLanguage.T("Pick an item on the left."), Ui.TextStyle.Body, Palette.TextSecondary));
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Order"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick an item on the left."), CraftArt.InkMuted, 14));
        }
        else
        {
            var picked = _data.GetProperty("items").EnumerateArray().First(i => Str(i, "key") == _key);
            string name = Str(picked, "name");
            ShowModel(picked);
            _mid.AddChild(CraftArt.Heading(name));
            bool plain = _key.StartsWith("alch:") || _key.StartsWith("pois:") || _key.StartsWith("ammo:") || _key.StartsWith("drg:") || _key.StartsWith("misc:") || _key.StartsWith("blank:") || _key.StartsWith("race:");
            var mw = new CheckBox { Name = "McraftMasterwork", Text = UiLanguage.T("Masterwork"), ButtonPressed = _masterwork, FocusMode = FocusModeEnum.None };
            mw.Toggled += on => { _masterwork = on; _hasQuote = false; AskQuote(); };
            if (!plain) _mid.AddChild(mw);
            if (Str(picked, "need") is { Length: > 0 } lacking)
            {
                var said = Ui.Text(UiLanguage.T(lacking), Ui.TextStyle.Body, Palette.TextSecondary);
                said.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _mid.AddChild(said);
            }
            if (takesTime && !_key.StartsWith("race:"))
            {
                var hurry = new CheckBox { Name = "McraftHurry", Text = UiLanguage.T("Hurry (DC +10)"), ButtonPressed = _hurry, FocusMode = FocusModeEnum.None };
                hurry.Toggled += on => { _hurry = on; _hasQuote = false; AskQuote(); };
                _mid.AddChild(hurry);
            }
            if (Bool(picked, "takesMighty"))
            {
                _mid.AddChild(Ui.Text(UiLanguage.T("Composite bow strength rating"), Ui.TextStyle.Caption, Palette.TextSecondary));
                var rate = new OptionButton { Name = "McraftMighty", FocusMode = FocusModeEnum.None };
                for (int i = 0; i <= 4; i++) rate.AddItem(i == 0 ? UiLanguage.T("None (plain bow)") : $"+{i}");
                rate.Selected = Math.Clamp(_mighty, 0, 4);
                rate.ItemSelected += i => { _mighty = (int)i; _hasQuote = false; AskQuote(); };
                _mid.AddChild(rate);
            }
            var dragons = picked.TryGetProperty("dragon", out var dg) && dg.ValueKind == JsonValueKind.Array ? dg.EnumerateArray().ToList() : [];
            if (dragons.Count > 0)
            {
                _mid.AddChild(Ui.Text(UiLanguage.T("Dragoncraft"), Ui.TextStyle.Caption, Palette.TextSecondary));
                var dp = new OptionButton { Name = "McraftDragon", FocusMode = FocusModeEnum.None };
                dp.AddItem(UiLanguage.T("None"));
                var dkeys = new List<string> { "" };
                foreach (var d in dragons) { dp.AddItem(UiLanguage.T(Str(d, "name"))); dkeys.Add(Str(d, "key")); }
                if (!dkeys.Contains(_dragon)) _dragon = "";
                dp.Selected = dkeys.IndexOf(_dragon);
                dp.ItemSelected += i => { _dragon = dkeys[(int)i]; if (_dragon.Length > 0) _material = ""; _hasQuote = false; AskQuote(); RebuildSide(); };
                _mid.AddChild(dp);
                if (_dragon.Length > 0 && dragons.FirstOrDefault(d => Str(d, "key") == _dragon) is { ValueKind: JsonValueKind.Object } sel && Str(sel, "note").Length > 0)
                {
                    var dn = Ui.Text(Str(sel, "note"), Ui.TextStyle.Caption, Palette.TextMuted);
                    dn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    _mid.AddChild(dn);
                }
            }
            // the dragon: named by the maker (a part he brings says it itself)
            if ((_dragon.Length > 0 || Str(picked, "part") == "dragon") && _data.TryGetProperty("dragons", out var kinds))
            {
                _mid.AddChild(Ui.Text(UiLanguage.T("Which dragon"), Ui.TextStyle.Caption, Palette.TextSecondary));
                var kp = new OptionButton { Name = "McraftDragonKind", FocusMode = FocusModeEnum.None };
                kp.AddItem(UiLanguage.T("None"));
                var kkeys = new List<string> { "" };
                foreach (var d in kinds.EnumerateArray()) { kp.AddItem(UiLanguage.T(Str(d, "name"))); kkeys.Add(Str(d, "key")); }
                kp.Selected = Math.Max(0, kkeys.IndexOf(_dragonKind));
                kp.ItemSelected += i => { _dragonKind = kkeys[(int)i]; _hasQuote = false; AskQuote(); RebuildSide(); };
                _mid.AddChild(kp);
            }
            if (!plain && _dragon.Length == 0)
            {
                _mid.AddChild(Ui.Text(UiLanguage.T("Material"), Ui.TextStyle.Caption, Palette.TextSecondary));
                var pick = new OptionButton { Name = "McraftMaterial", FocusMode = FocusModeEnum.None };
                pick.AddItem(UiLanguage.T("Ordinary"));
                var keys = new List<string> { "" };
                string notes = "";
                bool wantArmor = Str(picked, "part") is "armor" or "shield";
                foreach (var m in _data.GetProperty("materials").EnumerateArray())
                {
                    // only what this kind of item may be made of (the table's Armor and Weap columns)
                    if (!(wantArmor ? Bool(m, "armor") : Bool(m, "weapon"))) continue;
                    string mk = Str(m, "key");
                    pick.AddItem(UiLanguage.T(Str(m, "name"))); keys.Add(mk);
                    if (mk == _material) notes = Str(m, "note");
                }
                if (!keys.Contains(_material)) _material = "";
                pick.Selected = Math.Max(0, keys.IndexOf(_material));
                pick.ItemSelected += i => { _material = keys[(int)i]; _hasQuote = false; AskQuote(); RebuildSide(); };
                pick.Disabled = classic;
                _mid.AddChild(pick);
                if (notes.Length > 0)
                {
                    var note = Ui.Text(notes, Ui.TextStyle.Caption, Palette.TextMuted);
                    note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    _mid.AddChild(note);
                }
            }
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Order"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
            _right.AddChild(CraftArt.InkText(name, CraftArt.Ink, 19, style: Ui.TextStyle.Title));
            _right.AddChild(CraftArt.Rule());
            if (_hasQuote) QuoteLines(takesTime);
            else _right.AddChild(CraftArt.InkText(UiLanguage.T("Asking…"), CraftArt.InkMuted, 14));
        }
        if (jobs.Count > 0)
        {
            _mid.AddChild(CraftArt.Heading(UiLanguage.T("Work in progress")));
            foreach (var j in jobs)
            {
                string part = UiLanguage.T(Int(j, "component") switch { 1 => "Masterwork part", 2 => "Dragoncraft component", _ => "The item" });
                var t = Ui.Text($"{Str(j, "name")} · {part} · {Int(j, "progress") / 10}/{Int(j, "price") / 10} {UiLanguage.T("gp worth")}", Ui.TextStyle.Caption, Palette.TextSecondary);
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _mid.AddChild(t);
            }
        }
    }

    void QuoteLines(bool takesTime)
    {
        int rank = Int(_quote, "rank"), dc = Int(_quote, "dc");
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Price"), $"{Int(_quote, "price") + Int(_quote, "masterworkGold")}"));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Raw materials (paid now)"), $"{Int(_quote, "rawGold")}", CraftArt.InkGold));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Craft check DC"), Int(_quote, "masterworkDc") > 0 ? $"{dc} / {Int(_quote, "masterworkDc")}" : $"{dc}"));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Your skill"), $"{rank}", rank < dc ? CraftArt.InkRed : null));
        if (Int(_quote, "dragonGp") > 0)
        {
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Dragoncraft component"), $"{Int(_quote, "dragonGp")}"));
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Dragoncraft DC"), $"{Int(_quote, "dragonDc")}"));
            _right.AddChild(CraftArt.InkText(UiLanguage.T(Bool(_quote, "ownPart") ? "Your dragon part is used up (a third off)." : "Bring the dragon part yourself to pay a third less."), CraftArt.InkMuted, 13));
        }
        if (Bool(_quote, "toolsRule")) _right.AddChild(CraftArt.Ledger(UiLanguage.T("Tools"), Int(_quote, "tools") switch { > 0 => UiLanguage.T("Masterwork +2"), < 0 => UiLanguage.T("None -2"), _ => UiLanguage.T("Ordinary") }, Int(_quote, "tools") < 0 ? CraftArt.InkRed : null));
        if (takesTime && !Bool(_quote, "instant")) _right.AddChild(CraftArt.Ledger(UiLanguage.T("Weeks (average)"), $"{Int(_quote, "weeks")}"));
        var problems = _quote.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        if (problems.Count > 0)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Still missing"), CraftArt.InkRed, 13, style: Ui.TextStyle.Heading));
            foreach (var p in problems) _right.AddChild(CraftArt.InkText("✗ " + CraftWindow.Problem(p), CraftArt.InkRed, 14));
        }
        _slip.Stamp(problems.Count > 0 ? ParchmentSlip.Seal.Missing : ParchmentSlip.Seal.Ready);
        var go = Ui.Primary(UiLanguage.T("Start work"), () => _session.Request("mcraft-start", new { key = _key, material = _material, masterwork = _masterwork, hurry = _hurry, mighty = _mighty, dragon = _dragon, dragonKind = _dragonKind }));
        go.Name = "McraftStart";
        go.Disabled = problems.Count > 0;
        go.CustomMinimumSize = new Vector2(150, 40);
        _slipFoot.AddChild(go);
    }

    void ShowClones()
    {
        var shown = _clones.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("id").GetUInt32() == _cloneId).Cast<JsonElement?>().FirstOrDefault();
        if (shown is { } sh) ShowModel(sh); else ClearStand();
        _mid.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{Int(_clones, "gold")}", Palette.Accent));
        var hint = Ui.Text(UiLanguage.T(_repair ? "Repairing is a Craft check at the DC it was made at, for a fifth of the item's price; missing by 5 or more ruins half the materials." : "A copy is a second making: a new plain item enchanted with the same abilities, at the book's price in gold, experience and days. Its special material is not copied."), Ui.TextStyle.Caption, Palette.TextMuted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _mid.AddChild(hint);
        _right.AddChild(CraftArt.InkText(UiLanguage.T("Order"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
        var it = _clones.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("id").GetUInt32() == _cloneId).Cast<JsonElement?>().FirstOrDefault();
        if (it is not { } c)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick an item on the left."), CraftArt.InkMuted, 14));
            return;
        }
        _right.AddChild(CraftArt.InkText(Str(c, "name"), CraftArt.Ink, 19, style: Ui.TextStyle.Title));
        _right.AddChild(CraftArt.Rule());
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Gold"), $"{Int(c, "gold")}", CraftArt.InkGold));
        if (_repair)
        {
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Craft check DC"), $"{Int(c, "dc")}"));
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Your skill"), $"{Int(c, "rank")}", Int(c, "rank") + 20 < Int(c, "dc") ? CraftArt.InkRed : null));
        }
        else
        {
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Experience"), $"{Int(c, "xp")}", CraftArt.InkXp));
            _right.AddChild(CraftArt.Ledger(UiLanguage.T("Days"), $"{Int(c, "days")}"));
        }
        var have = c.GetProperty("have").EnumerateArray().Select(h => h.GetString() ?? "").ToList();
        if (have.Count > 0)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T(_repair ? "Damage" : "Abilities copied"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
            foreach (var h in have) _right.AddChild(CraftArt.InkText("· " + h, CraftArt.Ink, 14));
        }
        var problems = c.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        if (problems.Count > 0)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Still missing"), CraftArt.InkRed, 13, style: Ui.TextStyle.Heading));
            foreach (var p in problems) _right.AddChild(CraftArt.InkText("✗ " + CraftWindow.Problem(p), CraftArt.InkRed, 14));
        }
        _slip.Stamp(problems.Count > 0 ? ParchmentSlip.Seal.Missing : ParchmentSlip.Seal.Ready);
        uint id = _cloneId;
        var go = Ui.Primary(UiLanguage.T(_repair ? "Repair" : "Make a copy"), () => _session.Request(_repair ? "mcraft-repair-do" : "mcraft-clone-start", new { item = id }));
        go.Name = _repair ? $"McraftRepair{id}" : $"McraftClone{id}";
        go.Disabled = problems.Count > 0;
        go.CustomMinimumSize = new Vector2(150, 40);
        _slipFoot.AddChild(go);
    }
}
