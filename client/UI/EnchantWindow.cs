using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 附魔物品页（W005 第三期）：从自己身上挑一件武器、护甲、戒指或可穿戴的物品，挑要加的能力，右边的「订制单」算金币、
/// 经验、工期和做不成的原因，按「开始制作」开工。所有数字与条件都由服务端算（ItemEnchanting），这里只摆。
/// 左：先是可附魔的物品，选定后是能加的能力种类；中：这一种能力的取值与已选清单；右：订制单。Esc 或「关闭」收起。
/// </summary>
public partial class EnchantWindow : Control
{
    public required ClientSession Session;

    PanelContainer _panel = null!;
    VBoxContainer _left = null!, _middle = null!, _right = null!;
    uint _item;
    string _itemName = "", _kind = "";
    readonly List<(string Wire, string Text)> _chosen = new();
    string[] _have = [];
    JsonElement? _quote;
    int _masterworkGold;
    // the type being set up
    int _type = -1;
    OptionButton? _sub, _cost, _param;
    string _typeName = "";
    string _filter = "";
    string _mode = "item";   // item | staff | construct | charm (a potion, scroll or wand)
    string _charmKind = "Potion";
    (int Spell, string Name, int Level)? _charmSpell;
    string[] _blanks = [];
    readonly int[] _grisPicks = Enumerable.Repeat(-1, 10).ToArray();   // the grisgol's ten spells, by level (-1: none yet)
    readonly Dictionary<string, (int Hd, bool Larger)> _evolve = new();   // the extra hit dice and size chosen for each construct
    readonly List<(int Spell, string Name, int Level, bool Half)> _picks = new();
    List<(int Spell, string Name, int Level)> _spells = new();

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -480, OffsetRight = 480, OffsetTop = -270, OffsetBottom = 270,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Window(20));
        AddChild(_panel);
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>The HUD's Crafting button: the page that leads to every kind of making (the server answers with "enchant-pick").</summary>
    public void Open() => Session.Request("enchant-pick");

    static string KindName(string kind) => kind switch
    {
        "ArmsArmor" => UiLanguage.T("Arms and armor"), "Ring" => UiLanguage.T("Ring"), "Wondrous" => UiLanguage.T("Wondrous item"), _ => kind,
    };

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Subject != Session.ControlledId) return;
        switch (m.Kind)
        {
            case "enchant-pick": using (var d = JsonDocument.Parse(m.Json)) ShowPick(d.RootElement); break;
            case "enchant-item": using (var d = JsonDocument.Parse(m.Json)) ShowItem(d.RootElement); break;
            case "enchant-type": using (var d = JsonDocument.Parse(m.Json)) ShowType(d.RootElement); break;
            case "enchant-quote": _quote = JsonDocument.Parse(m.Json).RootElement.Clone(); BuildRight(); break;
            case "staff-open": using (var d = JsonDocument.Parse(m.Json)) ShowStaff(d.RootElement); break;
            case "mithral-open": using (var d = JsonDocument.Parse(m.Json)) ShowMithral(d.RootElement); break;
            case "charm-open": using (var d = JsonDocument.Parse(m.Json)) ShowCharm(d.RootElement); break;
            case "construct-open": using (var d = JsonDocument.Parse(m.Json)) ShowConstructs(d.RootElement); break;
            case "enchant-started": Visible = false; break;
        }
    }

    // ------------------------------------------------------------------ frame

    VBoxContainer Column(Control into, int width)
    {
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var box = Ui.VBox(Palette.Space2);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(box);
        into.AddChild(scroll);
        return box;
    }

    void Frame(string subtitle)
    {
        foreach (var c in _panel.GetChildren()) c.QueueFree();
        var root = Ui.VBox(Palette.Space3);
        _panel.AddChild(root);
        var head = Ui.HBox(Palette.Space3);
        head.AddChild(Ui.Text(UiLanguage.T("Enchant an item"), Ui.TextStyle.Title, Palette.AccentBright, 22));
        head.AddChild(Ui.Text(subtitle, Ui.TextStyle.Caption, Palette.TextMuted));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Button(UiLanguage.T("Close"), () => Visible = false));
        root.AddChild(head);
        var cols = Ui.HBox(Palette.Space4);
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(cols);
        _left = Column(cols, 260);
        _middle = Column(cols, 340);
        _right = Column(cols, 270);
        Visible = true;
        MoveToFront();
    }

    // ------------------------------------------------------------------ step 1: the item

    void ShowPick(JsonElement d)
    {
        _item = 0; _chosen.Clear(); _quote = null; _type = -1;
        _mode = "item";
        Frame(UiLanguage.T("Choose an item"));
        _left.AddChild(Ui.Button(UiLanguage.T("Crafting skills (hub)"), () => { Visible = false; Session.Request("craft"); }));
        _left.AddChild(Ui.Button(UiLanguage.T("Make a potion, scroll or wand"), () => Session.Request("charm-open")));
        _left.AddChild(Ui.Button(UiLanguage.T("Make an item of mithral"), () => Session.Request("mithral-open")));
        _left.AddChild(Ui.Button(UiLanguage.T("Make a staff"), () => Session.Request("staff-open")));
        _left.AddChild(Ui.Button(UiLanguage.T("Make a construct"), () => Session.Request("construct-open")));
        _left.AddChild(Ui.Button(UiLanguage.T("Make a rod"), () => Session.Request("rod-open")));
        var items = d.GetProperty("items").EnumerateArray().ToList();
        if (items.Count == 0)
        {
            _left.AddChild(Ui.Text(UiLanguage.T("Nothing you carry can be enchanted."), Ui.TextStyle.Body, Palette.TextSecondary));
            return;
        }
        foreach (var it in items)
        {
            uint id = it.GetProperty("id").GetUInt32();
            string name = it.GetProperty("name").GetString() ?? "";
            var b = Ui.Button(name, () => Session.Request("enchant-open", new { item = id }));
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            _left.AddChild(b);
        }
        _middle.AddChild(Ui.Text(UiLanguage.T("Pick the item to give more abilities."), Ui.TextStyle.Secondary));
        _right.AddChild(Ui.Text(UiLanguage.T("A weapon, armor or shield must be masterwork first; if it isn't, the work makes it so and you pay for that too."), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    // ------------------------------------------------------------------ step 2: the abilities

    void ShowItem(JsonElement d)
    {
        _mode = "item";
        _item = d.GetProperty("item").GetUInt32();
        _itemName = d.GetProperty("name").GetString() ?? "";
        _kind = d.GetProperty("kind").GetString() ?? "";
        _masterworkGold = d.GetProperty("masterworkGold").GetInt32();
        _have = d.GetProperty("have").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        _chosen.Clear(); _quote = null; _type = -1; _filter = "";
        _types = d.GetProperty("types").EnumerateArray().Select(t => (t.GetProperty("type").GetInt32(), t.GetProperty("name").GetString() ?? "")).ToList();
        Frame($"{_itemName} · {KindName(_kind)}");
        BuildLeft();
        BuildMiddle();
        BuildRight();
        RequestQuote();
    }

    List<(int Type, string Name)> _types = new();

    void BuildLeft()
    {
        foreach (var c in _left.GetChildren()) c.QueueFree();
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search abilities"), Text = _filter, ClearButtonEnabled = true };
        search.TextChanged += t => { _filter = t; FillTypes(); };
        _left.AddChild(search);
        _typesBox = Ui.VBox(Palette.Space1);
        _left.AddChild(_typesBox);
        FillTypes();
    }

    VBoxContainer _typesBox = null!;

    void FillTypes()
    {
        foreach (var c in _typesBox.GetChildren()) c.QueueFree();
        foreach (var (type, name) in _types.Where(t => _filter.Length == 0 || t.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase)))
        {
            int tp = type;
            var b = Ui.Button(name, () => Session.Request("enchant-type", new { item = _item, type = tp }));
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            if (tp == _type) b.Disabled = true;
            _typesBox.AddChild(b);
        }
    }

    void BuildMiddle()
    {
        foreach (var c in _middle.GetChildren()) c.QueueFree();
        _middle.AddChild(Ui.Section(UiLanguage.T("To add")));
        if (_chosen.Count == 0) _middle.AddChild(Ui.Text(UiLanguage.T("Nothing chosen yet. Pick a kind of ability on the left."), Ui.TextStyle.Caption, Palette.TextMuted));
        for (int i = 0; i < _chosen.Count; i++)
        {
            int at = i;
            var row = Ui.HBox(Palette.Space2);
            var t = Ui.Text(_chosen[i].Text, Ui.TextStyle.Body, Palette.Text);
            t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(t);
            row.AddChild(Ui.Ghost("×", () => { _chosen.RemoveAt(at); BuildMiddle(); RequestQuote(); }));
            _middle.AddChild(row);
        }
        if (_type >= 0) _middle.AddChild(_pickerBox ??= Ui.VBox(Palette.Space2));
        else _pickerBox = null;
    }

    VBoxContainer? _pickerBox;

    OptionButton Picker(string label, JsonElement rows)
    {
        var box = Ui.VBox(Palette.Space1);
        box.AddChild(Ui.Text(label, Ui.TextStyle.Caption, Palette.TextMuted));
        var o = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false };
        foreach (var r in rows.EnumerateArray())
        {
            o.AddItem(r.GetProperty("name").GetString() ?? "");
            o.SetItemMetadata(o.ItemCount - 1, r.GetProperty("row").GetInt32());
        }
        box.AddChild(o);
        _pickerBox!.AddChild(box);
        return o;
    }

    int Value(OptionButton? o) => o == null || o.ItemCount == 0 ? 0 : (int)o.GetItemMetadata(o.Selected);

    void ShowType(JsonElement d)
    {
        _type = d.GetProperty("type").GetInt32();
        _typeName = d.GetProperty("name").GetString() ?? "";
        int costTable = d.GetProperty("costTable").GetInt32(), paramTable = d.GetProperty("paramTable").GetInt32();
        _pickerBox = null;
        BuildMiddle();
        _pickerBox = Ui.VBox(Palette.Space2);
        _middle.AddChild(Ui.Section(_typeName));
        _middle.AddChild(_pickerBox);
        var subs = d.GetProperty("subs"); var costs = d.GetProperty("costs"); var pars = d.GetProperty("params");
        _sub = subs.GetArrayLength() > 0 ? Picker(UiLanguage.T("Kind"), subs) : null;
        _cost = costs.GetArrayLength() > 0 ? Picker(UiLanguage.T("Ability strength"), costs) : null;
        _param = pars.GetArrayLength() > 0 ? Picker(UiLanguage.T("Detail"), pars) : null;
        var add = Ui.Primary(UiLanguage.T("Add"), () =>
        {
            var p = new[] { _type, _sub == null ? 0 : Value(_sub), costTable > 0 ? costTable : 0, _cost == null ? 0 : Value(_cost), paramTable >= 0 ? paramTable : 255, _param == null ? 0 : Value(_param) };
            string text = string.Join(" ", new[] { _typeName, _sub?.GetItemText(_sub.Selected), _cost?.GetItemText(_cost.Selected), _param?.GetItemText(_param.Selected) }.Where(s => !string.IsNullOrEmpty(s)));
            _chosen.Add((string.Join(',', p), text));
            _type = -1;
            FillTypes();
            BuildMiddle();
            RequestQuote();
        });
        _pickerBox.AddChild(add);
        FillTypes();
    }

    void RequestQuote() => Session.Request("enchant-quote", new { item = _item, props = _chosen.Select(c => c.Wire).ToArray() });

    // ------------------------------------------------------------------ the order slip

    void BuildRight()
    {
        if (_mode == "construct") return;
        if (_mode == "item" && _item == 0) return;
        if (_mode == "charm" && _charmSpell == null) { foreach (var c in _right.GetChildren()) c.QueueFree(); _right.AddChild(Ui.Section(UiLanguage.T("Order"))); _right.AddChild(Ui.Text(UiLanguage.T("Choose abilities to see the cost."), Ui.TextStyle.Caption, Palette.TextSecondary)); return; }
        foreach (var c in _right.GetChildren()) c.QueueFree();
        _right.AddChild(Ui.Section(UiLanguage.T("Order")));
        _right.AddChild(Ui.Text(_mode == "staff" ? UiLanguage.T("Staff") : _mode == "charm" ? $"{KindLabel(_charmKind)}: {_charmSpell?.Name}" : _itemName, Ui.TextStyle.Strong, Palette.AccentBright));
        foreach (var h in _mode == "staff" ? [] : _have) _right.AddChild(Ui.Text(h, Ui.TextStyle.Caption, Palette.TextMuted));
        if (_quote is not { } q || (_mode == "item" ? _chosen.Count == 0 : _mode == "charm" ? false : _picks.Count == 0))
        {
            _right.AddChild(Ui.Text(UiLanguage.T("Choose abilities to see the cost."), Ui.TextStyle.Caption, Palette.TextSecondary));
            return;
        }
        _right.AddChild(Ui.Stat(UiLanguage.T("Market price"), $"{q.GetProperty("market").GetInt64()}"));
        int mw = q.GetProperty("masterworkGold").GetInt32();
        if (mw > 0) _right.AddChild(Ui.Stat(UiLanguage.T("Masterwork"), $"{mw}"));
        _right.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{q.GetProperty("gold").GetInt32()}", Palette.Accent));
        _right.AddChild(Ui.Stat(UiLanguage.T("Experience"), $"{q.GetProperty("xp").GetInt32()}", Palette.Xp));
        int days = q.GetProperty("days").GetInt32();
        _right.AddChild(Ui.Stat(UiLanguage.T("Time"), days > 0 ? UiLanguage.F("{0} days of work", days) : UiLanguage.T("Done at once")));
        _right.AddChild(Ui.Stat(UiLanguage.T("Caster level"), $"{q.GetProperty("casterLevel").GetInt32()}"));
        foreach (var g in q.GetProperty("spells").EnumerateArray())
        {
            string names = string.Join(UiLanguage.T(" or "), g.EnumerateArray().Select(x => x.GetString() ?? ""));
            _right.AddChild(Ui.Text(UiLanguage.F("Needs each day: {0}", names), Ui.TextStyle.Caption, Palette.TextSecondary));
        }
        var problems = q.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        foreach (var p in problems)
        {
            var t = Ui.Text(CraftWindow.Problem(p), Ui.TextStyle.Body, Palette.Danger);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _right.AddChild(t);
        }
        var start = Ui.Primary(UiLanguage.T("Start work"), () =>
        {
            if (_mode == "charm") Session.Request("charm-start", new { kind = _charmKind, spell = _charmSpell!.Value.Spell });
            else if (_mode == "staff") Session.Request("staff-start", new { picks = PickWire() });
            else Session.Request("enchant-start", new { item = _item, props = _chosen.Select(c => c.Wire).ToArray() });
        });
        start.Disabled = problems.Count > 0;
        _right.AddChild(start);
    }

    // ------------------------------------------------------------------ mithral

    void ShowMithral(JsonElement d)
    {
        _mode = "mithral"; _item = 0; _quote = null;
        Frame(UiLanguage.T("Make an item of mithral"));
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        _middle.AddChild(Ui.Section(UiLanguage.T("Choose an item")));
        var items = d.GetProperty("items").EnumerateArray().ToList();
        if (items.Count == 0) _middle.AddChild(Ui.Text(UiLanguage.T("You carry no armor, shield or metal weapon to make of mithral."), Ui.TextStyle.Body, Palette.TextSecondary));
        foreach (var it in items)
        {
            uint id = it.GetProperty("id").GetUInt32();
            int gold = it.GetProperty("gold").GetInt32();
            var b = Ui.Button($"{it.GetProperty("name").GetString()}  ({gold})", () => Session.Request("mithral-make", new { item = id }));
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            b.Disabled = !it.GetProperty("afford").GetBoolean();
            _middle.AddChild(b);
        }
        _right.AddChild(Ui.Section(UiLanguage.T("Mithral")));
        _right.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{d.GetProperty("gold").GetInt32()}", Palette.Accent));
        foreach (var line in new[]
        {
            "Mithral armor counts as one category lighter for movement; its check penalty is 3 less, spell failure 10% less and maximum Dexterity 2 more.",
            "Anything of mithral weighs half and counts as masterwork (the cost is included).",
            "The price is paid in gold: armor 1,000 / 4,000 / 9,000 (light, medium, heavy), a shield 1,000, any other item 500 per pound.",
        })
        {
            var t = Ui.Text(UiLanguage.T(line), Ui.TextStyle.Caption, Palette.TextMuted);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _right.AddChild(t);
        }
    }

    // ------------------------------------------------------------------ a potion, scroll or wand

    static string KindLabel(string kind) => kind switch { "Potion" => UiLanguage.T("Potion"), "Scroll" => UiLanguage.T("Scroll"), "Wand" => UiLanguage.T("Wand"), _ => kind };

    void ShowCharm(JsonElement d)
    {
        _mode = "charm"; _item = 0; _quote = null; _charmSpell = null;
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        _blanks = d.GetProperty("blanks").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        if (!_blanks.Contains(_charmKind) && _blanks.Length > 0) _charmKind = _blanks[0];
        Frame(UiLanguage.T("Make a potion, scroll or wand"));
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to put in an item."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var spell = sp;
                var b = Ui.Button($"{spell.Level}  {spell.Name}", () => { _charmSpell = spell; BuildCharmMiddle(); RequestCharmQuote(); });
                b.Alignment = HorizontalAlignment.Left;
                b.ClipText = true;
                box.AddChild(b);
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        BuildCharmMiddle();
        BuildRight();
    }

    void BuildCharmMiddle()
    {
        foreach (var c in _middle.GetChildren()) c.QueueFree();
        _middle.AddChild(Ui.Section(UiLanguage.T("What to make")));
        var kinds = Ui.HBox(Palette.Space2);
        foreach (var k in new[] { "Potion", "Scroll", "Wand" })
        {
            string kind = k;
            var b = _charmKind == kind ? Ui.Primary(KindLabel(kind), () => { }) : Ui.Button(KindLabel(kind), () => { _charmKind = kind; BuildCharmMiddle(); RequestCharmQuote(); });
            b.Disabled = !_blanks.Contains(kind);
            kinds.AddChild(b);
        }
        _middle.AddChild(kinds);
        if (_blanks.Length == 0) _middle.AddChild(Ui.Text(UiLanguage.T("You carry no blank potion, scroll or wand."), Ui.TextStyle.Caption, Palette.Danger));
        _middle.AddChild(Ui.Text(_charmSpell is { } s ? $"{s.Level}  {s.Name}" : UiLanguage.T("Pick a spell on the left."), Ui.TextStyle.Body, Palette.Text));
        _middle.AddChild(Ui.Text(UiLanguage.T("The spell you pick is used up from those you have ready, as if you had cast it."), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    void RequestCharmQuote()
    {
        if (_charmSpell is { } s) Session.Request("charm-quote", new { kind = _charmKind, spell = s.Spell });
        BuildRight();
    }

    // ------------------------------------------------------------------ a staff

    string[] PickWire() => _picks.Select(p => $"{p.Spell}:{(p.Half ? 1 : 0)}").ToArray();

    void ShowStaff(JsonElement d)
    {
        _mode = "staff"; _item = 0; _picks.Clear(); _quote = null; _filter = "";
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        Frame(UiLanguage.T("Make a staff"));
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to put in a staff."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var spell = sp;
                var b = Ui.Button($"{spell.Level}  {spell.Name}", () =>
                {
                    if (_picks.Any(p => p.Spell == spell.Spell)) return;
                    _picks.Add((spell.Spell, spell.Name, spell.Level, false));
                    BuildStaffMiddle(); RequestStaffQuote();
                });
                b.Alignment = HorizontalAlignment.Left;
                b.ClipText = true;
                box.AddChild(b);
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        BuildStaffMiddle();
        BuildRight();
    }

    void BuildStaffMiddle()
    {
        foreach (var c in _middle.GetChildren()) c.QueueFree();
        _middle.AddChild(Ui.Section(UiLanguage.T("Spells in the staff")));
        if (_picks.Count == 0) _middle.AddChild(Ui.Text(UiLanguage.T("Pick the spells on the left. Each one uses a charge; at half cost it takes two."), Ui.TextStyle.Caption, Palette.TextMuted));
        for (int i = 0; i < _picks.Count; i++)
        {
            int at = i;
            var p = _picks[i];
            var row = Ui.HBox(Palette.Space2);
            var t = Ui.Text($"{p.Level}  {p.Name}", Ui.TextStyle.Body, Palette.Text);
            t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(t);
            var half = new CheckBox { Text = UiLanguage.T("Half cost"), ButtonPressed = p.Half, FocusMode = FocusModeEnum.None };
            half.Toggled += on => { _picks[at] = (p.Spell, p.Name, p.Level, on); RequestStaffQuote(); };
            row.AddChild(half);
            row.AddChild(Ui.Ghost("×", () => { _picks.RemoveAt(at); BuildStaffMiddle(); RequestStaffQuote(); }));
            _middle.AddChild(row);
        }
    }

    void RequestStaffQuote() => Session.Request("staff-quote", new { picks = PickWire() });

    // ------------------------------------------------------------------ a construct

    void AskConstructs() => Session.Request("construct-open", new { evolve = _evolve.Select(e => $"{e.Key}:{e.Value.Hd}:{(e.Value.Larger ? 1 : 0)}").ToArray(), spells = _grisPicks.Where(x => x >= 0).ToArray() });

    void ShowConstructs(JsonElement d)
    {
        _mode = "construct"; _item = 0; _quote = null;
        bool rods = d.TryGetProperty("rods", out var rodFlag) && rodFlag.GetBoolean();
        Frame(UiLanguage.T(rods ? "Make a rod" : "Make a construct"));
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        foreach (var k in d.GetProperty("constructs").EnumerateArray())
        {
            var keyElement = k.GetProperty("key");
            string key = keyElement.ValueKind == JsonValueKind.Number ? keyElement.GetInt32().ToString() : keyElement.GetString() ?? "";
            var card = Ui.VBox(Palette.Space1);
            card.AddChild(Ui.Text(UiLanguage.T(k.GetProperty("name").GetString() ?? ""), Ui.TextStyle.Strong, Palette.AccentBright));
            card.AddChild(Ui.Stat(UiLanguage.T("Market price"), $"{k.GetProperty("price").GetInt32()}"));
            card.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{k.GetProperty("gold").GetInt32()}", Palette.Accent));
            card.AddChild(Ui.Stat(UiLanguage.T("Experience"), $"{k.GetProperty("xp").GetInt32()}", Palette.Xp));
            int days = k.GetProperty("days").GetInt32();
            card.AddChild(Ui.Stat(UiLanguage.T("Time"), days > 0 ? UiLanguage.F("{0} days of work", days) : UiLanguage.T("Done at once")));
            card.AddChild(Ui.Stat(UiLanguage.T("Caster level"), $"{k.GetProperty("casterLevel").GetInt32()}"));
            var spells = string.Join(UiLanguage.T(", "), k.GetProperty("spells").EnumerateArray().Select(x => x.GetString() ?? ""));
            if (spells.Length > 0)
            {
                var t = Ui.Text(UiLanguage.F("Needs each day: {0}", spells), Ui.TextStyle.Caption, Palette.TextSecondary);
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                card.AddChild(t);
            }
            if (k.GetProperty("waived").GetArrayLength() > 0)
            {
                var t = Ui.Text(UiLanguage.F("Not asked yet (the game has no such spell): {0}", k.GetProperty("waived").GetArrayLength()), Ui.TextStyle.Caption, Palette.TextMuted);
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                card.AddChild(t);
            }
            var problems = k.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
            foreach (var p in problems)
            {
                var t = Ui.Text(CraftWindow.Problem(p), Ui.TextStyle.Body, Palette.Danger);
                t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                card.AddChild(t);
            }
            _evolve.TryGetValue(key, out var ev);
            if (!rods && k.TryGetProperty("maxExtra", out var maxExtra) && maxExtra.GetInt32() > 0)
            {
                var row = Ui.HBox(Palette.Space2);
                row.AddChild(Ui.Text(UiLanguage.T("Extra hit dice"), Ui.TextStyle.Caption, Palette.TextSecondary));
                var spin = new SpinBox { MinValue = 0, MaxValue = maxExtra.GetInt32(), Value = ev.Hd, Step = 1 };
                spin.ValueChanged += v => { _evolve[key] = ((int)v, _evolve.GetValueOrDefault(key).Larger); AskConstructs(); };
                row.AddChild(spin);
                if (k.GetProperty("canLarger").GetBoolean())
                {
                    var big = new CheckBox { Text = UiLanguage.T("A size larger"), ButtonPressed = ev.Larger, FocusMode = FocusModeEnum.None };
                    big.Toggled += on => { _evolve[key] = (_evolve.GetValueOrDefault(key).Hd, on); AskConstructs(); };
                    row.AddChild(big);
                }
                card.AddChild(row);
            }
            if (!rods && key == "grisgol" && k.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
            {
                card.AddChild(Ui.Text(UiLanguage.T("Its ten spells, one of each level (from those you have ready):"), Ui.TextStyle.Caption, Palette.TextSecondary));
                int level = 0;
                foreach (var spellsOfLevel in choices.EnumerateArray())
                {
                    int lv = level++;
                    var pick = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    pick.AddItem($"{lv}  —");
                    pick.SetItemMetadata(0, -1);
                    int selected = 0;
                    foreach (var sp in spellsOfLevel.EnumerateArray())
                    {
                        pick.AddItem($"{lv}  {sp.GetProperty("name").GetString()}");
                        pick.SetItemMetadata(pick.ItemCount - 1, sp.GetProperty("spell").GetInt32());
                        if (_grisPicks[lv] == sp.GetProperty("spell").GetInt32()) selected = pick.ItemCount - 1;
                    }
                    pick.Select(selected);
                    pick.ItemSelected += i => { _grisPicks[lv] = (int)pick.GetItemMetadata((int)i); AskConstructs(); };
                    card.AddChild(pick);
                }
            }
            Action go = rods ? () => Session.Request("rod-start", new { key = int.Parse(key) }) : () => Session.Request("construct-start", new { key, extraHd = ev.Hd, larger = ev.Larger ? 1 : 0, spells = _grisPicks.Where(x => x >= 0).ToArray() });
            var start = Ui.Primary(UiLanguage.T("Start work"), go);
            start.Disabled = problems.Count > 0;
            card.AddChild(start);
            card.AddChild(new HSeparator());
            _middle.AddChild(card);
        }
        if (!d.GetProperty("constructs").EnumerateArray().Any()) _middle.AddChild(Ui.Text(UiLanguage.T("No rods can be made yet."), Ui.TextStyle.Body, Palette.TextSecondary));
        _right.AddChild(Ui.Text(UiLanguage.T(rods ? "A rod is made like a magic item. What it does comes from the game's rod table." : "A construct is made like a magic item. The golem then takes your orders."), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
