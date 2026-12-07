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
    ParchmentSlip _slip = null!;
    HBoxContainer _slipFoot = null!;
    PanelContainer? _standBox;
    DM.DmBlueprintPreview? _stand;
    CharGen.CreaturePreview? _creatureStand;
    readonly List<JsonElement> _constructs = new();
    int _construct = -1;
    bool _rods;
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
    string _constructKey = "";   // the construct shown on the slip, kept when the page is asked for again
    readonly Dictionary<string, (int Hd, bool Larger)> _evolve = new();   // the extra hit dice and size chosen for each construct
    readonly List<(int Spell, string Name, int Level, bool Half)> _picks = new();
    List<(int Spell, string Name, int Level)> _spells = new();

    bool _wish;   // request 690: the page is a wish's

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
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        Session.NotifyReceived += OnNotify;
        // Request 690: putting the page away gives up the wish.
        VisibilityChanged += () => { if (!Visible && _wish) { _wish = false; Session.Request("wish-close"); } };
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>The HUD's Crafting button: the page that leads to every kind of making (the server answers with "enchant-pick").</summary>
    public void Open() => Session.Request("enchant-pick");

    // A forge, anvil or loom is for ordinary work with the Craft skill; any other station leads to every kind of making.
    void OpenStation(JsonElement d)
    {
        var kind = d.TryGetProperty("kind", out var k) ? k.GetString() : null;
        if (kind is "forge" or "anvil" or "loom") MundaneCraftWindow.Show(GetParent(), Session);
        else Open();
    }

    static string KindName(string kind) => kind switch
    {
        "ArmsArmor" => UiLanguage.T("Arms and armor"), "Ring" => UiLanguage.T("Ring"), "Wondrous" => UiLanguage.T("Wondrous item"), _ => kind,
    };

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        // A crafting station (request 395): the subject is the furniture, and only the one using it is told.
        if (m.Kind == "craft-open") { using (var d = JsonDocument.Parse(m.Json)) OpenStation(d.RootElement); return; }
        if (m.Subject != Session.ControlledId) return;
        switch (m.Kind)
        {
            case "mcraft-show": MundaneCraftWindow.Show(GetParent(), Session); break;
            case "enchant-pick": using (var d = JsonDocument.Parse(m.Json)) ShowPick(d.RootElement); break;
            case "enchant-item": using (var d = JsonDocument.Parse(m.Json)) ShowItem(d.RootElement); break;
            case "enchant-type": using (var d = JsonDocument.Parse(m.Json)) ShowType(d.RootElement); break;
            case "enchant-quote": _quote = JsonDocument.Parse(m.Json).RootElement.Clone(); BuildRight(); break;
            case "legacyforge-open": using (var d = JsonDocument.Parse(m.Json)) ShowLegacyForge(d.RootElement); break;
            case "legacyforge-quote": using (var d = JsonDocument.Parse(m.Json)) LegacyQuoted(d.RootElement); break;
            case "legacyforge-specials": using (var d = JsonDocument.Parse(m.Json)) LegacySpecials(d.RootElement); break;
            case "legacyforge-done": using (var d = JsonDocument.Parse(m.Json)) LegacyDone(d.RootElement); break;
            case "bind-open": using (var d = JsonDocument.Parse(m.Json)) ShowBind(d.RootElement); break;
            case "glyph-open": using (var d = JsonDocument.Parse(m.Json)) ShowGlyph(d.RootElement); break;
            case "rune-open": using (var d = JsonDocument.Parse(m.Json)) ShowRune(d.RootElement); break;
            case "relicdesign-open": using (var d = JsonDocument.Parse(m.Json)) ShowDesign(d.RootElement); break;
            case "relic-open": using (var d = JsonDocument.Parse(m.Json)) ShowRelic(d.RootElement); break;
            case "schema-open": using (var d = JsonDocument.Parse(m.Json)) ShowSchema(d.RootElement); break;
            case "guardian-open": using (var d = JsonDocument.Parse(m.Json)) ShowGuardian(d.RootElement); break;
            case "psi-open": using (var d = JsonDocument.Parse(m.Json)) ShowPsi(d.RootElement); break;
            case "special-open": using (var d = JsonDocument.Parse(m.Json)) ShowSpecial(d.RootElement); break;
            case "temple-open": using (var d = JsonDocument.Parse(m.Json)) ShowTemple(d.RootElement); break;
            case "phylactery-open": ShowPhylactery(); break;
            case "skull-open": using (var d = JsonDocument.Parse(m.Json)) ShowSkull(d.RootElement); break;
            case "contingent-open": using (var d = JsonDocument.Parse(m.Json)) ShowContingent(d.RootElement); break;
            case "staff-open": using (var d = JsonDocument.Parse(m.Json)) ShowStaff(d.RootElement); break;
            case "scepter-open": using (var d = JsonDocument.Parse(m.Json)) ShowStaff(d.RootElement, scepter: true); break;
            case "mithral-open": using (var d = JsonDocument.Parse(m.Json)) ShowMithral(d.RootElement); break;
            case "charm-open": using (var d = JsonDocument.Parse(m.Json)) ShowCharm(d.RootElement); break;
            case "construct-open": using (var d = JsonDocument.Parse(m.Json)) ShowConstructs(d.RootElement); break;
            case "enchant-started": Visible = false; break;
        }
    }

    // ------------------------------------------------------------------ frame

    VBoxContainer Column(Control into, int width, bool pocket = true)
    {
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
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

    void Frame(string subtitle, string icon = "wand")
    {
        foreach (var c in _panel.GetChildren()) c.QueueFree();
        var root = Ui.VBox(Palette.Space3);
        _panel.AddChild(root);
        var head = Ui.HBox(Palette.Space3);
        head.AddChild(CraftArt.Plate(icon, UiLanguage.T("Workshop"), subtitle));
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
        _left = Column(cols, 260);
        var mid = Ui.VBox(Palette.Space2);
        mid.CustomMinimumSize = new Vector2(330, 0);
        mid.SizeFlagsVertical = SizeFlags.ExpandFill;
        cols.AddChild(mid);
        _stand = null;
        _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 190), Visible = false };
        _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, CraftArt.Stitch with { A = 0.5f }, 1, 2));
        if (Session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
            _creatureStand = new CharGen.CreaturePreview { Content = content, Visible = false, TooltipText = UiLanguage.T("Drag to turn · wheel to zoom · double-click to reset") };
            _standBox.AddChild(_creatureStand);
        }
        mid.AddChild(_standBox);
        _middle = Column(mid, 330);
        _slip = new ParchmentSlip { CustomMinimumSize = new Vector2(290, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        cols.AddChild(_slip);
        _right = Column(_slip.Body, 250, pocket: false);
        _slipFoot = Ui.HBox(Palette.Space2);
        _slip.Body.AddChild(_slipFoot);
        ShowModel("item", null);   // every page has the stand: a stand-in of its kind until something is picked
        Visible = true;
        MoveToFront();
    }

    /// <summary>Item blueprints that stand in on a page when the thing being made has no model of its own; the first with a model is shown.</summary>
    IEnumerable<string> StandIns()
    {
        const string potion = OpenWinter.Game.Rules.ItemCreation.PotionBlueprint, scroll = OpenWinter.Game.Rules.ItemCreation.ScrollBlueprint, wand = OpenWinter.Game.Rules.ItemCreation.WandBlueprint;
        const string amulet = "nw_it_mneck020", gem = "nw_it_gem013", sword = "nw_wswls001";
        string first = _mode switch
        {
            "contingent" or "schema" or "glyph" => scroll,
            "psi" => _psiKind == 0 ? gem : _psiKind == 1 ? wand : scroll,
            "phylactery" or "temple" or "relic" or "special" => amulet,
            "skull" => "nw_it_msmlmisc06",
            "staff" => OpenWinter.Game.Rules.StaffMaking.Blueprint,
            "charm" => potion,
            _ => sword,
        };
        return [first, amulet, potion, wand, sword];
    }

    /// <summary>The ground itself for a rune circle or a glyph: a placeable by its appearance row.</summary>
    void ShowCircle(int appearance)
    {
        if (_stand == null || _standBox == null) return;
        if (_creatureStand != null) _creatureStand.Visible = false;
        _stand.Visible = true;
        _stand.ShowPlaceable(appearance);
        if (!_stand.HasModel) ShowModel("item", null);
    }

    /// <summary>The display stand above the middle column: the thing being made, turning slowly (an item or a creature blueprint).</summary>
    void ShowModel(string kind, string? resref)
    {
        if (_stand == null || _standBox == null) return;
        _standBox.Visible = true;
        if (kind == "creature" && !string.IsNullOrEmpty(resref) && _creatureStand != null && Session.Content is { } content)
        {
            // A golem: its blueprint's look, or else the appearance.2da row named after it; shown alive, as the familiars are.
            var look = DM.DmCreatureLook.FromUtc(content, resref);
            if (look == null)
            {
                string word = resref.Replace("nw_gol", "", StringComparison.OrdinalIgnoreCase);
                var table = content.Resources.TwoDA("appearance");
                for (int row = 0; row < table.RowCount && look == null; row++)
                {
                    string label = table.Get(row, "LABEL");
                    if (label.Contains("golem", StringComparison.OrdinalIgnoreCase) && label.Contains(word, StringComparison.OrdinalIgnoreCase))
                        look = new OpenWinter.Net.Appearance { Type = row };
                }
            }
            look ??= DM.DmCreatureLook.FromUtc(content, "nw_golstone");   // no look of its own: another golem stands in
            _stand.Visible = false;
            _creatureStand.Visible = look != null;
            if (look != null) _creatureStand.Show(look);
            else { _stand.Visible = true; _stand.ShowItem(""); }   // not even a golem: the frame stays
            GD.Print($"[craft] stand creature {resref}: look {(look == null ? "none" : look.Type.ToString())}");
            return;
        }
        if (_creatureStand != null) _creatureStand.Visible = false;
        _stand.Visible = true;
        // The thing itself by the shared order (armour worn, O5's stand-ins, its own or its kind's model), else a
        // stand-in of this page's kind, else the bag: the frame never goes (the user, 12-07: "全部的東西都要3d 預覽").
        bool shown = kind == "item" && !string.IsNullOrEmpty(resref) && _stand.ShowItem(resref, orBag: false);
        foreach (var candidate in shown ? [] : StandIns())
        {
            _stand.Show("item", candidate);
            if (_stand.HasModel) { shown = true; break; }
        }
        if (!shown) _stand.ShowItem("");
        GD.Print($"[craft] stand {kind} {resref}: model {_stand.HasModel}");
    }

    static Dictionary<uint, string> Looks(JsonElement d, string list) =>
        d.GetProperty(list).EnumerateArray().ToDictionary(x => x.GetProperty("id").GetUInt32(), x => Str(x, "resref"));

    static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>The slip's heading: the word "order" and what it's for.</summary>
    void SlipHead(string what)
    {
        _right.AddChild(CraftArt.InkText(UiLanguage.T("Order"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
        if (what.Length > 0) _right.AddChild(CraftArt.InkText(what, CraftArt.Ink, 19, style: Ui.TextStyle.Title));
        _right.AddChild(CraftArt.Rule());
    }

    void ClearSlip(ParchmentSlip.Seal seal = ParchmentSlip.Seal.None)
    {
        foreach (var c in _right.GetChildren()) c.QueueFree();
        foreach (var c in _slipFoot.GetChildren()) c.QueueFree();
        _slip.Stamp(seal);
    }

    // ------------------------------------------------------------------ step 1: the item

    void ShowPick(JsonElement d)
    {
        _item = 0; _chosen.Clear(); _quote = null; _type = -1;
        _mode = "item";
        _wish = d.TryGetProperty("wish", out var wished) && wished.GetBoolean();
        if (_wish) { ShowWish(d); return; }
        Frame(UiLanguage.T("Choose what to make"));
        _left.AddChild(CraftArt.Heading(UiLanguage.T("Recipes")));
        _left.AddChild(CraftArt.Recipe("potion", UiLanguage.T("Make a potion, scroll or wand"), UiLanguage.T("Spends a spell you have ready"), () => Session.Request("charm-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a staff"), UiLanguage.T("Several spells share its charges"), () => Session.Request("staff-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a scepter"), UiLanguage.T("One or two spells up to 7th circle share its charges"), () => Session.Request("scepter-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a contingent spell"), UiLanguage.T("A spell stored in a creature, let off when something happens to it"), () => Session.Request("contingent-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a minor schema"), UiLanguage.T("A spell of up to 6th circle, let off once a day by whoever reads it"), () => Session.Request("schema-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Sanctify a relic"), UiLanguage.T("One of your god's relics, made at caster level 20"), () => Session.Request("relic-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Unearth a legacy"), UiLanguage.T("Make one of your own items a legacy item, paid for with gold and part of yourself"), () => Session.Request("legacyforge-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Bind an elemental"), UiLanguage.T("A Khyber dragonshard holds an elemental in your weapon or armour"), () => Session.Request("bind-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Cut a rune circle"), UiLanguage.T("A circle cut into the ground that helps whoever stands in it"), () => Session.Request("rune-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Draw an aboleth glyph"), UiLanguage.T("An aboleth only: a spell or a master glyph drawn where you stand"), () => Session.Request("glyph-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Design a relic"), UiLanguage.T("Make one of your own items a relic of your god, with spells used a few times a day"), () => Session.Request("relicdesign-open")));
        _left.AddChild(CraftArt.Recipe("potion", UiLanguage.T("Make a power stone"), UiLanguage.T("A power you know, used once"), () => Session.Request("psi-open", new { kind = 0 })));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a dorje"), UiLanguage.T("A power you know, fifty charges"), () => Session.Request("psi-open", new { kind = 1 })));
        _left.AddChild(CraftArt.Recipe("potion", UiLanguage.T("Make a psionic tattoo"), UiLanguage.T("A power of up to 3rd circle that aims at a creature"), () => Session.Request("psi-open", new { kind = 2 })));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a psionic seal"), UiLanguage.T("A power or spell of up to 3rd circle in a mark, used once"), () => Session.Request("psi-open", new { kind = 3 })));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Make a special item"), UiLanguage.T("Items the books give one fixed way to make: the iceheart, the azure sigil"), () => Session.Request("special-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Command your armour to flare"), UiLanguage.T("Burning elemental armour only: flames hurt those who strike you"), () => Session.Request("elem-flare")));
        _left.AddChild(CraftArt.Recipe("cog", UiLanguage.T("Command your shield guardian"), UiLanguage.T("With its amulet on: shield you, hold a spell, cast it"), () => Session.Request("guardian-open")));
        _left.AddChild(CraftArt.Recipe("magic", UiLanguage.T("Become a whirlwind"), UiLanguage.T("Whirlwind elemental armour only: once a day; use it again to stop"), () => Session.Request("elem-whirl")));
        _left.AddChild(CraftArt.Recipe("cog", UiLanguage.T("Make a lich's phylactery"), UiLanguage.T("The vessel of a lich's life; needs caster level 11, 120,000 gold and 4,800 experience"), () => Session.Request("phylactery-open")));
        _left.AddChild(CraftArt.Recipe("potion", UiLanguage.T("Make a skull talisman"), UiLanguage.T("A spell in a runed skull; whoever breaks it is the spell's target"), () => Session.Request("skull-open")));
        _left.AddChild(CraftArt.Recipe("power", UiLanguage.T("Make a rod"), UiLanguage.T("Its powers come from the rod table"), () => Session.Request("rod-open")));
        _left.AddChild(CraftArt.Recipe("cog", UiLanguage.T("Make an item of a special material"), UiLanguage.T("Mithral, adamantine, cold iron or alchemical silver; the price is gold"), () => Session.Request("mithral-open")));
        _left.AddChild(CraftArt.Recipe("cog", UiLanguage.T("Make a construct"), UiLanguage.T("A golem that takes your orders"), () => Session.Request("construct-open")));
        // U line: ordinary weapons, armor and shields with the Craft skill (replaces PRC8's "normal items")
        var plain = CraftArt.Recipe("cog", UiLanguage.T("Craft an item"), UiLanguage.T("Ordinary weapons, armor and shields with the Craft skill"), () => { Visible = false; MundaneCraftWindow.Show(GetParent(), Session); });
        plain.Name = "CraftPlainHub";
        _left.AddChild(plain);
        // Request 500 (J3): traps in their own window, the ones you can't make grey with the reason (the user, 12-06).
        var trap = CraftArt.Recipe("trap", UiLanguage.T("Craft a trap"), UiLanguage.T("Traps and the other mundane crafts"), () => { Visible = false; TrapCraftWindow.Show(GetParent(), Session); });
        trap.Name = "CraftTrapHub";
        _left.AddChild(trap);
        CarriedItems(d);
        ClearSlip();
        SlipHead("");
        _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick a recipe on the left, or an item to give more abilities. The cost is written here before any work begins.")));
        _right.AddChild(CraftArt.InkText(UiLanguage.T("A weapon, armor or shield must be masterwork first; if it isn't, the work makes it so and you pay for that too."), CraftArt.InkMuted, 13));
    }

    /// <summary>Request 690: a wish's first step, a plain item out of nothing or one carried.</summary>
    void ShowWish(JsonElement d)
    {
        Frame(UiLanguage.T("A wish: make or improve a magic item"), "aura");
        Visible = true;
        _left.AddChild(CraftArt.Heading(UiLanguage.T("Conjure a new item")));
        foreach (var b in d.GetProperty("blanks").EnumerateArray())
        {
            int baseItem = b.GetProperty("baseItem").GetInt32();
            string resref = Str(b, "resref");
            var line = CraftArt.Line(Str(b, "name"), () => Session.Request("wish-conjure", new { baseItem }));
            line.MouseEntered += () => ShowModel("item", resref);
            _left.AddChild(line);
        }
        CarriedItems(d);
        ClearSlip();
        SlipHead("");
        _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick an item to give it abilities. It takes no feat, spells, gold or time; it takes twice the usual experience and 5,000 more. Closing the page gives up the wish.")));
    }

    void CarriedItems(JsonElement d)
    {
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Enchant what you carry")));
        var items = d.GetProperty("items").EnumerateArray().ToList();
        if (items.Count == 0)
            _middle.AddChild(Ui.Text(UiLanguage.T("Nothing you carry can be enchanted."), Ui.TextStyle.Body, Palette.TextSecondary));
        foreach (var it in items)
        {
            uint id = it.GetProperty("id").GetUInt32();
            string name = it.GetProperty("name").GetString() ?? "";
            string resref = Str(it, "resref");
            var line = CraftArt.Line(name, () => Session.Request("enchant-open", new { item = id }));
            line.Name = "CraftItem";
            line.MouseEntered += () => ShowModel("item", resref);
            _middle.AddChild(line);
        }
        if (items.Count > 0) ShowModel("item", Str(items[0], "resref"));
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
        Frame($"{_itemName} · {KindName(_kind)}", "aura");
        ShowModel("item", Str(d, "resref"));
        BuildLeft();
        BuildMiddle();
        BuildRight();
        RequestQuote();
    }

    List<(int Type, string Name)> _types = new();

    void BuildLeft()
    {
        foreach (var c in _left.GetChildren()) c.QueueFree();
        _left.AddChild(BackButton());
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
            var b = CraftArt.Line(name, () => Session.Request("enchant-type", new { item = _item, type = tp }), chosen: tp == _type);
            if (tp == _type) b.Disabled = true;
            _typesBox.AddChild(b);
        }
    }

    void BuildMiddle()
    {
        foreach (var c in _middle.GetChildren()) c.QueueFree();
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("To add")));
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
        _middle.AddChild(CraftArt.Heading(_typeName));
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
        if (_mode == "charm" && _charmSpell == null)
        {
            ClearSlip();
            SlipHead(KindLabel(_charmKind));
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick a spell on the left."), CraftArt.InkMuted, 14));
            return;
        }
        string title = _mode == "special" ? _runeName : _mode == "phylactery" ? UiLanguage.T("Lich's phylactery") : _mode == "bind" ? UiLanguage.T("Elemental-bound item") : _mode == "rune" || _mode == "glyph" ? _runeName : _mode == "design" ? UiLanguage.T("Designed relic") : _mode == "relic" ? _relicName : _mode == "schema" ? UiLanguage.T("Minor schema") : _mode == "psi" ? UiLanguage.T(_psiKind == 1 ? "Dorje" : _psiKind == 2 ? "Psionic tattoo" : _psiKind == 3 ? "Psionic seal" : "Power stone") : _mode == "skull" ? UiLanguage.T("Skull talisman") : _mode == "contingent" ? UiLanguage.T("Contingent spell") : _mode == "staff" ? UiLanguage.T(_scepter ? "Scepter" : "Staff") : _mode == "charm" ? $"{KindLabel(_charmKind)}: {_charmSpell?.Name}" : _itemName;
        if (_quote is not { } q || (_mode == "item" ? _chosen.Count == 0 : _mode == "charm" ? false : _mode == "contingent" ? _contSpell < 0 : _mode == "skull" || _mode == "special" || _mode == "phylactery" || _mode == "psi" || _mode == "schema" || _mode == "relic" || _mode == "design" || _mode == "rune" || _mode == "glyph" || _mode == "bind" ? _contSpell < 0 : _picks.Count == 0))
        {
            ClearSlip();
            SlipHead(title);
            foreach (var h in _mode is "staff" or "contingent" or "skull" or "special" or "phylactery" or "psi" or "schema" or "relic" or "design" or "rune" or "glyph" or "bind" ? [] : _have) _right.AddChild(CraftArt.InkText("· " + h, CraftArt.InkMuted, 13));
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Choose abilities to see the cost."), CraftArt.InkMuted, 14));
            return;
        }
        var problems = q.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        var needs = q.GetProperty("spells").EnumerateArray().Select(g => string.Join(UiLanguage.T(" or "), g.EnumerateArray().Select(x => x.GetString() ?? ""))).ToList();
        WriteSlip(title, _mode is "staff" or "contingent" or "skull" or "special" or "phylactery" or "psi" or "schema" or "relic" or "design" or "rune" or "glyph" or "bind" ? [] : _have, q.GetProperty("market").GetInt64(), q.GetProperty("masterworkGold").GetInt32(), q.GetProperty("gold").GetInt32(),
            q.GetProperty("xp").GetInt32(), q.GetProperty("days").GetInt32(), q.GetProperty("casterLevel").GetInt32(), needs, [], problems, () =>
        {
            if (_mode == "charm") Session.Request("charm-start", new { kind = _charmKind, spell = _charmSpell!.Value.Spell });
            else if (_mode == "contingent") Session.Request("contingent-start", ContingentArgs());
            else if (_mode == "special") Session.Request("special-start", new { item = _runeLabel });
            else if (_mode == "phylactery") Session.Request("phylactery-start");
            else if (_mode == "skull") Session.Request("skull-start", SkullArgs());
            else if (_mode == "bind") Session.Request("bind-start", new { item = _bindItem, prop = _bindProp });
            else if (_mode == "rune") Session.Request("rune-start", new { ring = _runeLabel });
            else if (_mode == "glyph") Session.Request("glyph-start", new { glyph = _runeLabel });
            else if (_mode == "design") Session.Request("relicdesign-start", DesignArgs());
            else if (_mode == "relic") Session.Request("relic-start", new { relic = _relicCode });
            else if (_mode == "schema") Session.Request("schema-start", new { spell = _contSpell });
            else if (_mode == "psi") Session.Request("psi-start", PsiArgs());
            else if (_mode == "staff") Session.Request(_scepter ? "scepter-start" : "staff-start", new { picks = PickWire() });
            else Session.Request("enchant-start", new { item = _item, props = _chosen.Select(c => c.Wire).ToArray() });
        });
    }

    /// <summary>The order written out: what, the ledger (price, gold, experience, days), the spells it needs, what's missing, and the seal.</summary>
    void WriteSlip(string title, IEnumerable<string> have, long market, int masterwork, int gold, int xp, int days, int casterLevel,
        IReadOnlyList<string> needs, IReadOnlyList<string> absent, IReadOnlyList<string> problems, Action start)
    {
        ClearSlip(problems.Count > 0 ? ParchmentSlip.Seal.Missing : ParchmentSlip.Seal.Ready);
        SlipHead(title);
        foreach (var h in have) _right.AddChild(CraftArt.InkText("· " + h, CraftArt.InkMuted, 13));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Market price"), UiLanguage.F("{0} gp", market)));
        if (masterwork > 0) _right.AddChild(CraftArt.Ledger(UiLanguage.T("Masterwork"), UiLanguage.F("{0} gp", masterwork)));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Gold"), UiLanguage.F("{0} gp", gold), CraftArt.InkGold));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Experience"), UiLanguage.F("{0} XP", xp), CraftArt.InkXp));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Time"), days > 0 ? UiLanguage.F("{0} days of work", days) : UiLanguage.T("Done at once")));
        _right.AddChild(CraftArt.Ledger(UiLanguage.T("Caster level"), $"{casterLevel}"));
        if (needs.Count > 0 || absent.Count > 0)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Needs each day"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
            foreach (var n in needs) _right.AddChild(CraftArt.InkText("· " + n, CraftArt.Ink, 14));
            if (absent.Count > 0) _right.AddChild(CraftArt.InkText(UiLanguage.F("Not in the game yet: {0}", string.Join("、", absent)), CraftArt.InkMuted, 12));
        }
        if (problems.Count > 0)
        {
            _right.AddChild(CraftArt.Rule());
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Still missing"), CraftArt.InkRed, 13, style: Ui.TextStyle.Heading));
            foreach (var p in problems) _right.AddChild(CraftArt.InkText("✗ " + CraftWindow.Problem(p), CraftArt.InkRed, 14));
        }
        var go = Ui.Primary(UiLanguage.T("Start work"), start);
        go.Disabled = problems.Count > 0;
        go.CustomMinimumSize = new Vector2(150, 40);
        _slipFoot.AddChild(go);
    }

    Button BackButton()
    {
        var b = Ui.Ghost("‹ " + UiLanguage.T("Back to the recipes"), () => Session.Request("enchant-pick"));
        b.Alignment = HorizontalAlignment.Left;
        return b;
    }

    // ------------------------------------------------------------------ mithral

    // The special materials (DMG 3.5 pp.283-284), the request's key and the page's words for each.
    static readonly (string Key, string Name, string[] Lines)[] Materials =
    [
        ("mithral", "Mithral",
        [
            "Mithral armor counts as one category lighter for movement; its check penalty is 3 less, spell failure 10% less and maximum Dexterity 2 more.",
            "Anything of mithral weighs half and counts as masterwork (the cost is included).",
            "The price is paid in gold: armor 1,000 / 4,000 / 9,000 (light, medium, heavy), a shield 1,000, any other item 500 per pound.",
        ]),
        ("adamantine", "Adamantine",
        [
            "An adamantine weapon gets past damage reduction that adamantine overcomes and is harder to break.",
            "Adamantine armor and weapons count as masterwork (the cost is included).",
            "The price is paid in gold: armor 5,000 / 10,000 / 15,000 (light, medium, heavy), a metal weapon 3,000. The book gives no price for a shield.",
        ]),
        ("coldiron", "Cold iron",
        [
            "A cold iron weapon gets past damage reduction that cold iron overcomes (fey and demons).",
            "Only a metal weapon. It costs twice as much: the price is paid in gold, the weapon's own price again, and 2,000 more if it is already magic.",
        ]),
        ("silver", "Alchemical silver",
        [
            "An alchemical silver weapon gets past damage reduction that silver overcomes (devils and lycanthropes).",
            "Only a metal weapon. The price is paid in gold: a light weapon 20, a one-handed weapon 90, a two-handed weapon 180.",
        ]),
    ];

    void ShowMithral(JsonElement d)
    {
        _mode = "mithral"; _item = 0; _quote = null;
        string material = d.TryGetProperty("material", out var materialElement) ? materialElement.GetString() ?? "mithral" : "mithral";
        var all = Materials.ToList();
        if (d.TryGetProperty("others", out var othersElement) && othersElement.ValueKind == JsonValueKind.Array)
            foreach (var o in othersElement.EnumerateArray())
                all.Add((o.GetProperty("key").GetString() ?? "", o.GetProperty("name").GetString() ?? "",
                    ["The price is what the material table adds to the item's price (gold); an item can be of only one special material."]));
        var current = all.FirstOrDefault(m => m.Key == material);
        if (current.Key == null) current = all[0];
        bool fresh = d.TryGetProperty("fresh", out var freshElement) && freshElement.GetBoolean();
        Frame(UiLanguage.T("Make an item of a special material"));
        _left.AddChild(Ui.Button(UiLanguage.T("Back"), () => Session.Request("enchant-pick")));
        foreach (var m in all)
        {
            string key = m.Key;
            var tab = Ui.Button(UiLanguage.T(m.Name), () => Session.Request("mithral-open", new { material = key, fresh }));
            tab.Disabled = key == current.Key;
            _left.AddChild(tab);
        }
        string otherKey = current.Key;
        _left.AddChild(Ui.Button(UiLanguage.T(fresh ? "Remake an item I carry" : "Make a new item"), () => Session.Request("mithral-open", new { material = otherKey, fresh = !fresh })));
        _middle.AddChild(Ui.Section(UiLanguage.T("Choose an item")));
        var hint = Ui.Text(UiLanguage.T(fresh ? "This page makes a new armor, shield or weapon of the material. The price shown is the plain item's own price plus the material's extra." : "This page remakes an armor, shield or weapon you carry. Get the plain item first; the price shown is only the extra the material costs."), Ui.TextStyle.Caption, Palette.TextMuted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _middle.AddChild(hint);
        var items = d.GetProperty("items").EnumerateArray().ToList();
        bool classic = d.TryGetProperty("classic", out var classicFlag) && classicFlag.GetBoolean();
        if (items.Count == 0)
        {
            var none = Ui.Text(UiLanguage.T(classic ? "Working special materials follows the tabletop rules; this game is using the classic ones." : fresh ? "No plain item to make from was found." : "You carry no armor, shield or weapon."), Ui.TextStyle.Body, Palette.TextSecondary);
            none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _middle.AddChild(none);
        }
        foreach (var it in items)
        {
            uint id = fresh ? 0 : it.GetProperty("id").GetUInt32();
            int baseItem = fresh ? it.GetProperty("baseItem").GetInt32() : -1;
            int gold = it.GetProperty("gold").GetInt32();
            string why = it.TryGetProperty("why", out var whyElement) ? whyElement.GetString() ?? "" : "";
            string key = current.Key;
            var b = Ui.Button(why.Length > 0 ? $"{it.GetProperty("name").GetString()}  ({UiLanguage.T(why)})" : $"{it.GetProperty("name").GetString()}  ({gold})", () => { if (fresh) Session.Request("mithral-make", new { baseItem, material = key, fresh = true }); else Session.Request("mithral-make", new { item = id, material = key }); });
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            b.Disabled = !it.GetProperty("afford").GetBoolean();
            string look = Str(it, "resref");
            b.MouseEntered += () => ShowModel("item", look);
            _middle.AddChild(b);
        }
        if (items.Count > 0) ShowModel("item", Str(items[0], "resref"));
        _right.AddChild(Ui.Section(UiLanguage.T(current.Name)));
        _right.AddChild(Ui.Stat(UiLanguage.T("Gold"), $"{d.GetProperty("gold").GetInt32()}", Palette.Accent));
        foreach (var line in current.Lines.Append("An item can be of only one special material."))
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
        Frame(UiLanguage.T("Make a potion, scroll or wand"), "potion");
        _left.AddChild(BackButton());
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
                box.AddChild(CraftArt.Line(spell.Name, () => { _charmSpell = spell; Fill(); BuildCharmMiddle(); RequestCharmQuote(); },
                    chosen: _charmSpell?.Spell == spell.Spell, badge: UiLanguage.F("Circle {0}", spell.Level)));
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
        ShowModel("item", _charmKind switch { "Potion" => OpenWinter.Game.Rules.ItemCreation.PotionBlueprint, "Scroll" => OpenWinter.Game.Rules.ItemCreation.ScrollBlueprint, _ => OpenWinter.Game.Rules.ItemCreation.WandBlueprint });
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("What to make")));
        foreach (var (k, icon, sub) in new[] { ("Potion", "potion", "Spell level 3 or lower"), ("Scroll", "scroll", "Any spell you can cast"), ("Wand", "wand", "Spell level 4 or lower, 50 charges") })
        {
            string kind = k;
            var b = CraftArt.Recipe(icon, KindLabel(kind), UiLanguage.T(sub), () => { _charmKind = kind; BuildCharmMiddle(); RequestCharmQuote(); }, chosen: _charmKind == kind);
            b.Disabled = !_blanks.Contains(kind);
            if (b.Disabled) b.TooltipText = UiLanguage.T("You need a blank item of that kind.");
            _middle.AddChild(b);
        }
        if (_blanks.Length == 0) _middle.AddChild(Ui.Text(UiLanguage.T("You carry no blank potion, scroll or wand."), Ui.TextStyle.Caption, Palette.Danger));
        var note = Ui.Text(UiLanguage.T("The spell you pick is used up from those you have ready, as if you had cast it."), Ui.TextStyle.Caption, Palette.TextMuted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _middle.AddChild(note);
    }

    void RequestCharmQuote()
    {
        if (_charmSpell is { } s) Session.Request("charm-quote", new { kind = _charmKind, spell = s.Spell });
        BuildRight();
    }

    // ------------------------------------------------------------------ a staff

    string[] PickWire() => _picks.Select(p => $"{p.Spell}:{(p.Half ? 1 : 0)}").ToArray();

    bool _scepter;

    void ShowStaff(JsonElement d, bool scepter = false)
    {
        _scepter = scepter;
        _mode = "staff"; _item = 0; _picks.Clear(); _quote = null; _filter = "";
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        Frame(UiLanguage.T(scepter ? "Make a scepter" : "Make a staff"), "magic");
        ShowModel("item", OpenWinter.Game.Rules.StaffMaking.Blueprint);
        _left.AddChild(BackButton());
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
                box.AddChild(CraftArt.Line(spell.Name, () =>
                {
                    if (_picks.Any(p => p.Spell == spell.Spell)) return;
                    _picks.Add((spell.Spell, spell.Name, spell.Level, false));
                    Fill(); BuildStaffMiddle(); RequestStaffQuote();
                }, chosen: _picks.Any(p => p.Spell == spell.Spell), badge: UiLanguage.F("Circle {0}", spell.Level)));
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
        _middle.AddChild(CraftArt.Heading(UiLanguage.T(_scepter ? "Spells in the scepter" : "Spells in the staff")));
        if (_picks.Count == 0) _middle.AddChild(Ui.Text(UiLanguage.T("Pick the spells on the left. Each one uses a charge; at half cost it takes two."), Ui.TextStyle.Caption, Palette.TextMuted));
        for (int i = 0; i < _picks.Count; i++)
        {
            int at = i;
            var p = _picks[i];
            var row = Ui.HBox(Palette.Space2);
            var t = Ui.Text(UiLanguage.F("Circle {0}", p.Level) + "   " + p.Name, Ui.TextStyle.Body, Palette.Text);
            t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(t);
            var half = new CheckBox { Text = UiLanguage.T("Half cost"), ButtonPressed = p.Half, FocusMode = FocusModeEnum.None };
            half.Toggled += on => { _picks[at] = (p.Spell, p.Name, p.Level, on); RequestStaffQuote(); };
            if (!_scepter) row.AddChild(half);
            row.AddChild(Ui.Ghost("×", () => { _picks.RemoveAt(at); BuildStaffMiddle(); RequestStaffQuote(); }));
            _middle.AddChild(row);
        }
    }

    void RequestStaffQuote() => Session.Request(_scepter ? "scepter-quote" : "staff-quote", new { picks = PickWire() });

    // ------------------------------------------------------------------ a contingent spell

    int _contSpell = -1, _contCondition = 0, _contPct = 50;
    uint _contCarrier;

    object ContingentArgs() => new { spell = _contSpell, carrier = _contCarrier, condition = _contCondition, value = _contPct };
    void RequestContingentQuote() => Session.Request("contingent-quote", ContingentArgs());

    void ShowContingent(JsonElement d)
    {
        _mode = "contingent"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _contCondition = 0;
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        var carriers = d.GetProperty("carriers").EnumerateArray().Select(c => (Id: c.GetProperty("id").GetUInt32(), Name: c.GetProperty("name").GetString() ?? "", Carrying: c.GetProperty("carrying").GetInt32(), Dice: c.GetProperty("dice").GetInt32())).ToList();
        var conditions = d.GetProperty("conditions").EnumerateArray().Select(c => (Id: c.GetProperty("condition").GetInt32(), Name: c.GetProperty("name").GetString() ?? "")).ToList();
        _contCarrier = carriers.Count > 0 ? carriers[0].Id : 0;
        Frame(UiLanguage.T("Make a contingent spell"), "magic");
        _left.AddChild(BackButton());
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to store."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var spell = sp;
                box.AddChild(CraftArt.Line(spell.Name, () => { _contSpell = spell.Spell; Fill(); RequestContingentQuote(); },
                    chosen: _contSpell == spell.Spell, badge: UiLanguage.F("Circle {0}", spell.Level)));
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Who carries it")));
        foreach (var c in carriers)
        {
            var carrier = c;
            string label = (carrier.Name.Length == 0 ? UiLanguage.T("Yourself") : carrier.Name) + $"  ({carrier.Carrying}/{carrier.Dice})";
            var b = Ui.Button(label, () => { _contCarrier = carrier.Id; RequestContingentQuote(); });
            b.Alignment = HorizontalAlignment.Left;
            _middle.AddChild(b);
        }
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("When it goes off")));
        foreach (var c in conditions)
        {
            var cond = c;
            var b = Ui.Button(UiLanguage.T(cond.Name), () => { _contCondition = cond.Id; RequestContingentQuote(); });
            b.Alignment = HorizontalAlignment.Left;
            b.ClipText = true;
            _middle.AddChild(b);
        }
        var pct = new SpinBox { MinValue = 1, MaxValue = 99, Value = _contPct, Suffix = "%" };
        pct.ValueChanged += v => { _contPct = (int)v; RequestContingentQuote(); };
        _middle.AddChild(Ui.Text(UiLanguage.T("Share of hit points (for the first condition)"), Ui.TextStyle.Caption, Palette.TextMuted));
        _middle.AddChild(pct);
        BuildRight();
    }

    // ------------------------------------------------------------------ a lich's phylactery

    void ShowPhylactery()
    {
        _mode = "phylactery"; _item = 0; _quote = null; _filter = ""; _contSpell = 0;
        Frame(UiLanguage.T("Make a lich's phylactery"), "cog");
        _left.AddChild(BackButton());
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Lich's phylactery")));
        _middle.AddChild(Ui.Text(UiLanguage.T("A small vessel that holds a lich's life force. Needs Craft Wondrous Item and caster level 11."), Ui.TextStyle.Caption, Palette.TextSecondary));
        BuildRight();
        Session.Request("phylactery-quote");
    }

    // ------------------------------------------------------------------ a skull talisman

    int _skullSize = 1;

    object SkullArgs() => new { spell = _contSpell, size = _skullSize };
    void RequestSkullQuote() => Session.Request("skull-quote", SkullArgs());

    void ShowSkull(JsonElement d)
    {
        _mode = "skull"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _skullSize = 1;
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        var skulls = d.GetProperty("skulls").EnumerateArray().Select(k => (Size: k.GetProperty("size").GetInt32(), Name: k.GetProperty("name").GetString() ?? "", Max: k.GetProperty("maxLevel").GetInt32())).ToList();
        Frame(UiLanguage.T("Make a skull talisman"), "potion");
        _left.AddChild(BackButton());
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to store."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var spell = sp;
                box.AddChild(CraftArt.Line(spell.Name, () => { _contSpell = spell.Spell; Fill(); RequestSkullQuote(); },
                    chosen: _contSpell == spell.Spell, badge: UiLanguage.F("Circle {0}", spell.Level)));
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Size of the skull")));
        foreach (var k in skulls)
        {
            var skull = k;
            var b = Ui.Button($"{UiLanguage.T(skull.Name)}  ({UiLanguage.F("Circle {0}", skull.Max)})", () => { _skullSize = skull.Size; RequestSkullQuote(); });
            b.Alignment = HorizontalAlignment.Left;
            _middle.AddChild(b);
        }
        BuildRight();
    }

    // ------------------------------------------------------------------ an elemental-bound item

    uint _bindItem;
    string _bindProp = "";
    readonly HashSet<string> _vessels = new();

    void BindQuote()
    {
        // a vessel is built whole, so it needs no item of yours picked
        _contSpell = _bindProp.Length > 0 && (_bindItem != 0 || _vessels.Contains(_bindProp)) ? 0 : -1;
        if (_contSpell == 0) Session.Request("bind-quote", new { item = _bindItem, prop = _bindProp }); else BuildRight();
    }

    void ShowBind(JsonElement d)
    {
        _mode = "bind"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _bindItem = 0; _bindProp = "";
        var looks = Looks(d, "items");
        var items = d.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("id").GetUInt32(), x.GetProperty("name").GetString() ?? "")).ToList();
        var props = d.GetProperty("props").EnumerateArray().Select(x => (x.GetProperty("label").GetString() ?? "", x.GetProperty("name").GetString() ?? "", x.GetProperty("armor").GetBoolean(), x.GetProperty("price").GetInt32())).ToList();
        _vessels.Clear();
        foreach (var x in d.GetProperty("props").EnumerateArray())
            if (x.TryGetProperty("vessel", out var v) && v.GetBoolean()) _vessels.Add(x.GetProperty("label").GetString() ?? "");
        Frame(UiLanguage.T("Bind an elemental"), "magic");
        _left.AddChild(BackButton());
        _left.AddChild(CraftArt.Heading(UiLanguage.T("Your weapon or armour")));
        var itemBox = Ui.VBox(Palette.Space1);
        _left.AddChild(itemBox);
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Elemental")));
        var propBox = Ui.VBox(Palette.Space1);
        _middle.AddChild(propBox);
        void Fill()
        {
            foreach (var c in itemBox.GetChildren()) c.QueueFree();
            foreach (var c in propBox.GetChildren()) c.QueueFree();
            if (items.Count == 0) itemBox.AddChild(Ui.Text(UiLanguage.T("You carry no weapon or armour to bind an elemental into."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var it in items)
            {
                var item = it;
                itemBox.AddChild(CraftArt.Line(item.Item2, () => { _bindItem = item.Item1; ShowModel("item", looks.GetValueOrDefault(item.Item1)); Fill(); BindQuote(); }, chosen: _bindItem == item.Item1));
            }
            if (props.Count == 0) propBox.AddChild(Ui.Text(UiLanguage.T("No elemental can be bound yet."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var pr in props)
            {
                var prop = pr;
                propBox.AddChild(CraftArt.Line(prop.Item2, () => { _bindProp = prop.Item1; Fill(); BindQuote(); }, chosen: _bindProp == prop.Item1,
                    badge: UiLanguage.T(_vessels.Contains(prop.Item1) ? "Vessel" : prop.Item3 ? "Armour" : "Weapon")));
            }
        }
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ a temple identifies relics

    void ShowTemple(JsonElement d)
    {
        _mode = "temple"; _item = 0; _quote = null; _filter = ""; _contSpell = -1;
        uint npc = d.GetProperty("npc").GetUInt32();
        int fee = d.GetProperty("fee").GetInt32();
        var items = d.GetProperty("items").EnumerateArray().Select(x => (Id: x.GetProperty("id").GetUInt32(), Name: x.GetProperty("name").GetString() ?? "")).ToList();
        Frame(UiLanguage.T("Temple identification"), "magic");
        _middle.AddChild(Ui.Text(UiLanguage.F("The temple identifies one relic for {0} gold. This price is not from the books.", fee), Ui.TextStyle.Caption, Palette.TextSecondary));
        if (items.Count == 0) _left.AddChild(Ui.Text(UiLanguage.T("You carry no unidentified relic."), Ui.TextStyle.Caption, Palette.TextSecondary));
        foreach (var it in items)
        {
            var item = it;
            _left.AddChild(CraftArt.Line(item.Name, () => Session.Request("temple-identify", new { npc, item = item.Id }), chosen: false, badge: UiLanguage.F("{0} gp", fee)));
        }
    }

    // ------------------------------------------------------------------ a special item

    void ShowSpecial(JsonElement d)
    {
        _mode = "special"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _runeLabel = ""; _runeName = "";
        var items = d.GetProperty("items").EnumerateArray().Select(x => (Label: x.GetProperty("label").GetString() ?? "", Name: x.GetProperty("name").GetString() ?? "", Price: x.GetProperty("price").GetInt32())).ToList();
        var looks = d.GetProperty("items").EnumerateArray().Select(x => Str(x, "resref")).ToList();
        Frame(UiLanguage.T("Make a special item"), "magic");
        _left.AddChild(BackButton());
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (items.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("There is no special item to make."), Ui.TextStyle.Caption, Palette.TextSecondary));
            for (int i = 0; i < items.Count; i++)
            {
                int row = i;
                var it = items[i];
                box.AddChild(CraftArt.Line(UiLanguage.T(it.Name), () => { _runeLabel = it.Label; _runeName = UiLanguage.T(it.Name); _contSpell = row; ShowModel("item", looks[row]); Fill(); Session.Request("special-quote", new { item = it.Label }); },
                    chosen: _contSpell == row, badge: UiLanguage.F("{0} gp", it.Price)));
            }
        }
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ a rune circle

    string _runeLabel = "", _runeName = "";

    void ShowRune(JsonElement d)
    {
        _mode = "rune"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _runeLabel = ""; _runeName = "";
        var rings = d.GetProperty("rings").EnumerateArray().Select(x => (x.GetProperty("label").GetString() ?? "", x.GetProperty("name").GetString() ?? "", x.GetProperty("price").GetInt32(), x.GetProperty("radius").GetInt32())).ToList();
        var looks = d.GetProperty("rings").EnumerateArray().Select(x => x.TryGetProperty("appearance", out var a) ? a.GetInt32() : OpenWinter.Game.Rules.ForkRuneCircle.DefaultAppearance).ToList();
        Frame(UiLanguage.T("Cut a rune circle"), "magic");
        ShowCircle(looks.Count > 0 ? looks[0] : OpenWinter.Game.Rules.ForkRuneCircle.DefaultAppearance);
        _left.AddChild(BackButton());
        _left.AddChild(Ui.Text(UiLanguage.T("Needs the Craft Rune Circle feat and caster level 5; some circles only their own people can cut."), Ui.TextStyle.Caption, Palette.TextSecondary));
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (rings.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("There is no rune circle to cut."), Ui.TextStyle.Caption, Palette.TextSecondary));
            for (int i = 0; i < rings.Count; i++)
            {
                int row = i;
                var ring = rings[i];
                box.AddChild(CraftArt.Line(ring.Item2, () => { _runeLabel = ring.Item1; _runeName = ring.Item2; _contSpell = row; ShowCircle(looks[row]); Fill(); Session.Request("rune-quote", new { ring = ring.Item1 }); },
                    chosen: _contSpell == row, badge: UiLanguage.F("{0} ft", ring.Item4)));
            }
        }
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ an aboleth glyph

    void ShowGlyph(JsonElement d)
    {
        _mode = "glyph"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _runeLabel = ""; _runeName = "";
        var glyphs = d.GetProperty("glyphs").EnumerateArray().Select(x => (x.GetProperty("key").GetString() ?? "", x.GetProperty("name").GetString() ?? "")).ToList();
        Frame(UiLanguage.T("Draw an aboleth glyph"), "magic");
        ShowCircle(OpenWinter.Game.Rules.ForkRuneCircle.DefaultAppearance);
        _left.AddChild(BackButton());
        _left.AddChild(Ui.Text(UiLanguage.T("Needs: an aboleth, the Craft Aboleth Glyph feat, caster level 5."), Ui.TextStyle.Caption, Palette.TextSecondary));
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (glyphs.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("There is no glyph to draw."), Ui.TextStyle.Caption, Palette.TextSecondary));
            for (int i = 0; i < glyphs.Count; i++)
            {
                int row = i;
                var g = glyphs[i];
                box.AddChild(CraftArt.Line(g.Item2, () => { _runeLabel = g.Item1; _runeName = g.Item2; _contSpell = row; Fill(); Session.Request("glyph-quote", new { glyph = g.Item1 }); }, chosen: _contSpell == row));
            }
        }
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ a designed relic

    uint _designItem;
    int _designTab;
    sealed class DesignTier { public int Slot = 5; public readonly Dictionary<int, int> Uses = new(); public readonly Dictionary<string, int> Abilities = new(); }
    readonly List<DesignTier> _designTiers = new();
    List<(int Slot, string Code, string Name, string Kind, int Max, string Text)> _designCatalog = new();

    object DesignArgs() => new
    {
        item = _designItem,
        tiers = string.Join(';', _designTiers.Select(t => $"{t.Slot}|{string.Join(',', t.Uses.Where(u => u.Value > 0).Select(u => $"{u.Key}:{u.Value}"))}|{string.Join(',', t.Abilities.Where(u => u.Value > 0).Select(u => $"{u.Key}:{u.Value}"))}")),
    };

    // A choice the new slot no longer shows would still be sent, with nothing on screen to take it back.
    void DropWhatTheSlotCannotHold(DesignTier tier)
    {
        foreach (var spell in tier.Uses.Keys.ToList())
            if (tier.Slot < 5 || _spells.Any(x => x.Item1 == spell && x.Item3 > tier.Slot - 1)) tier.Uses.Remove(spell);
        foreach (var code in tier.Abilities.Keys.ToList())
        {
            int max = _designCatalog.Where(x => x.Slot == tier.Slot && x.Code == code).Select(x => x.Max).FirstOrDefault();
            if (max <= 0) tier.Abilities.Remove(code);
            else tier.Abilities[code] = Math.Min(tier.Abilities[code], max);
        }
    }

    void DesignQuote()
    {
        _contSpell = _designItem != 0 ? 0 : -1;
        if (_designItem != 0) Session.Request("relicdesign-quote", DesignArgs()); else BuildRight();
    }

    void ShowDesign(JsonElement d)
    {
        _mode = "design"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _designItem = 0; _designTab = 0;
        _designTiers.Clear();
        _designTiers.Add(new DesignTier());
        var looks = Looks(d, "items");
        var items = d.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("id").GetUInt32(), x.GetProperty("name").GetString() ?? "")).ToList();
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        _designCatalog = d.GetProperty("abilities").EnumerateArray().Select(x => (x.GetProperty("slot").GetInt32(), x.GetProperty("code").GetString() ?? "", x.GetProperty("name").GetString() ?? "",
            x.GetProperty("kind").GetString() ?? "", x.GetProperty("max").GetInt32(), x.GetProperty("text").GetString() ?? "")).ToList();
        Frame(UiLanguage.T("Design a relic"), "magic");
        _left.AddChild(BackButton());
        AddRelicRules();
        _left.AddChild(CraftArt.Heading(UiLanguage.T("Your item")));
        var itemBox = Ui.VBox(Palette.Space1);
        _left.AddChild(itemBox);
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Tiers of the relic")));
        var tabBox = Ui.VBox(Palette.Space1);
        _middle.AddChild(tabBox);
        var tierBox = Ui.VBox(Palette.Space1);
        _middle.AddChild(tierBox);
        void Fill()
        {
            foreach (var c in itemBox.GetChildren()) c.QueueFree();
            foreach (var c in tabBox.GetChildren()) c.QueueFree();
            foreach (var c in tierBox.GetChildren()) c.QueueFree();
            if (items.Count == 0) itemBox.AddChild(Ui.Text(UiLanguage.T("You carry nothing to make a relic of."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var it in items)
            {
                var item = it;
                itemBox.AddChild(CraftArt.Line(item.Item2, () => { _designItem = item.Item1; ShowModel("item", looks.GetValueOrDefault(item.Item1)); Fill(); DesignQuote(); }, chosen: _designItem == item.Item1));
            }
            for (int i = 0; i < _designTiers.Count; i++)
            {
                int tab = i;
                tabBox.AddChild(CraftArt.Line(UiLanguage.F("Tier {0}", i + 1), () => { _designTab = tab; Fill(); }, chosen: _designTab == i));
            }
            if (_designTiers.Count < 2)
                tabBox.AddChild(Ui.Button(UiLanguage.T("Add a second tier"), () => { _designTiers.Add(new DesignTier { Slot = _designTiers[0].Slot }); _designTab = 1; Fill(); DesignQuote(); }));
            else
                tabBox.AddChild(Ui.Button(UiLanguage.T("Drop the second tier"), () => { _designTiers.RemoveAt(1); _designTab = 0; Fill(); DesignQuote(); }));
            var tier = _designTiers[_designTab];
            for (int slot = 3; slot <= 8; slot++)
            {
                int sl = slot;
                var b = Ui.Button(UiLanguage.F("Slot {0}", sl) + (tier.Slot == sl ? "  ✓" : ""), () => { tier.Slot = sl; DropWhatTheSlotCannotHold(tier); Fill(); DesignQuote(); });
                b.Alignment = HorizontalAlignment.Left;
                tierBox.AddChild(b);
            }
            if (tier.Slot >= 5)
            {
                tierBox.AddChild(CraftArt.Heading(UiLanguage.F("Spells (levels times uses up to {0})", tier.Slot * tier.Slot / 2)));
                if (_spells.Count == 0) tierBox.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to put in."), Ui.TextStyle.Caption, Palette.TextSecondary));
                foreach (var sp in _spells.Where(x => x.Item3 <= tier.Slot - 1))
                {
                    var spell = sp;
                    int uses = tier.Uses.GetValueOrDefault(spell.Item1);
                    tierBox.AddChild(CraftArt.Line(spell.Item2, () => { tier.Uses[spell.Item1] = (uses + 1) % 4; Fill(); DesignQuote(); },
                        chosen: uses > 0, badge: uses > 0 ? UiLanguage.F("{0} a day", uses) : UiLanguage.F("Circle {0}", spell.Item3)));
                }
            }
            var here = _designCatalog.Where(x => x.Slot == tier.Slot).ToList();
            if (here.Count > 0) tierBox.AddChild(CraftArt.Heading(UiLanguage.T("Abilities")));
            foreach (var ab in here)
            {
                var a = ab;
                int value = tier.Abilities.GetValueOrDefault(a.Code);
                tierBox.AddChild(CraftArt.Line(a.Name, () => { tier.Abilities[a.Code] = (value + 1) % (a.Max + 1); Fill(); DesignQuote(); },
                    chosen: value > 0, badge: value > 0 ? $"+{value}" : $"≤{a.Max}"));
                if (value > 0 && a.Text.Length > 0) tierBox.AddChild(Wrapped(a.Text));
            }
        }
        Fill();
        BuildRight();
    }

    // A description in a narrow column: unwrapped it would stretch the column to the whole line.
    static Label Wrapped(string text)
    {
        var label = Ui.Text(text, Ui.TextStyle.Caption, Palette.TextSecondary);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    // ------------------------------------------------------------------ a relic

    string _relicCode = "", _relicName = "";
    List<(string Code, string Name, int Price, string Text)> _relics = new();

    // ------------------------------------------------------------------ relics: the short hint, the long one, the rules

    static readonly string[] RelicRules =
    [
        "A relic's base effect works for anyone of its god's alignment or one step from it.",
        "Its relic powers work only for a worshipper with the divine connection: give up a spell slot of the tier's level until you rest (a paladin only a slot of level 4 or more).",
        "With the feat True Believer, a character of high enough level has the connection without giving up a slot.",
        "Making one takes Sanctify Relic and the feat for that kind of item: half the price in gold, 1/25 in experience, a day for each 1,000 gp, at caster level 20.",
        "These are the tabletop rules; under the classic rules a relic is an item like any other.",
    ];

    /// <summary>A button that lays the rules of relics out in the middle column, and takes them away again.</summary>
    void AddRelicRules()
    {
        var box = Ui.VBox(Palette.Space2);
        bool open = false;
        _left.AddChild(CraftArt.Line(UiLanguage.T("Relic rules"), () =>
        {
            open = !open;
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (!open) return;
            box.AddChild(CraftArt.Heading(UiLanguage.T("Relic rules")));
            foreach (var line in RelicRules) box.AddChild(Wrapped(UiLanguage.T(line)));
        }));
        _middle.AddChild(box);
    }

    /// <summary>Two stages: resting the pointer gives the name, price and first line; with Shift held, everything.</summary>
    static Control RelicTip(string name, int price, string basics, string text)
    {
        var all = string.Join(System.Environment.NewLine + System.Environment.NewLine, new[] { basics, text }.Where(x => x.Length > 0));
        if (Input.IsKeyPressed(Key.Shift)) return Tip.Card(name, UiLanguage.F("{0} gp", price), all, width: 440);
        var first = all.Split('\n')[0].Trim();
        return Tip.Card(name, UiLanguage.F("{0} gp", price), first.Length > 0 ? Tip.Trim(first, 90) : null, footer: UiLanguage.T("Hold Shift, then point at it, for the full text"));
    }

    void ShowRelic(JsonElement d)
    {
        _mode = "relic"; _item = 0; _quote = null; _filter = ""; _contSpell = -1; _relicCode = ""; _relicName = "";
        _relics = d.GetProperty("relics").EnumerateArray().Select(x => (x.GetProperty("code").GetString() ?? "", x.GetProperty("name").GetString() ?? "", x.GetProperty("price").GetInt32(), x.GetProperty("text").GetString() ?? "")).ToList();
        var basics = d.GetProperty("relics").EnumerateArray().Select(x => x.TryGetProperty("basic", out var b) ? string.Join(System.Environment.NewLine, b.EnumerateArray().Select(l => "· " + l.GetString())) : "").ToList();
        var looks = d.GetProperty("relics").EnumerateArray().Select(x => Str(x, "resref")).ToList();
        Frame(UiLanguage.T("Sanctify a relic"), "magic");
        _left.AddChild(BackButton());
        AddRelicRules();
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_relics.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("Your god has no relic you can make."), Ui.TextStyle.Caption, Palette.TextSecondary));
            for (int i = 0; i < _relics.Count; i++)
            {
                int row = i;
                var relic = _relics[i];
                var line = CraftArt.Line(relic.Name, () => { _relicCode = relic.Code; _relicName = relic.Name; _contSpell = row; ShowModel("item", looks[row]); Fill(); Session.Request("relic-quote", new { relic = relic.Code }); },
                    chosen: _contSpell == row, badge: $"{relic.Price}");
                if (line is TipButton tip) tip.Tooltip = () => RelicTip(relic.Name, relic.Price, basics[row], relic.Text);
                box.AddChild(line);
                if (_contSpell == row && basics[row].Length > 0) box.AddChild(Wrapped(UiLanguage.T("Base effect:") + System.Environment.NewLine + basics[row]));
                if (_contSpell == row && relic.Text.Length > 0) box.AddChild(Wrapped(relic.Text));
            }
        }
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ a minor schema

    void ShowSchema(JsonElement d)
    {
        _mode = "schema"; _item = 0; _quote = null; _filter = ""; _contSpell = -1;
        _spells = d.GetProperty("spells").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        Frame(UiLanguage.T("Make a minor schema"), "magic");
        _left.AddChild(BackButton());
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search spells"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You have no spell ready to etch."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var spell = sp;
                box.AddChild(CraftArt.Line(spell.Name, () => { _contSpell = spell.Spell; Fill(); Session.Request("schema-quote", new { spell = _contSpell }); },
                    chosen: _contSpell == spell.Spell, badge: UiLanguage.F("Circle {0}", spell.Level)));
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        BuildRight();
    }

    // ------------------------------------------------------------------ a psionic item

    int _psiKind;
    uint _sealTarget;   // a psionic seal: the door or chest it is cut on (0 = carried)

    object PsiArgs() => new { spell = _contSpell, kind = _psiKind, target = _sealTarget };

    void ShowPsi(JsonElement d)
    {
        _psiKind = d.GetProperty("kind").GetInt32();
        _sealTarget = 0;
        var marks = d.TryGetProperty("marks", out var m) ? m.EnumerateArray().Select(x => (Id: x.GetProperty("id").GetUInt32(), Name: Str(x, "name"))).ToList() : new();
        _mode = "psi"; _item = 0; _quote = null; _filter = ""; _contSpell = -1;
        _spells = d.GetProperty("powers").EnumerateArray().Select(x => (x.GetProperty("spell").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("level").GetInt32())).ToList();
        var sealSpells = d.GetProperty("powers").EnumerateArray().Where(x => x.TryGetProperty("isSpell", out var v) && v.ValueKind == JsonValueKind.True).Select(x => x.GetProperty("spell").GetInt32()).ToHashSet();
        string title = _psiKind == 1 ? "Make a dorje" : _psiKind == 2 ? "Make a psionic tattoo" : _psiKind == 3 ? "Make a psionic seal" : "Make a power stone";
        Frame(UiLanguage.T(title), "potion");
        _left.AddChild(BackButton());
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search powers"), ClearButtonEnabled = true };
        _left.AddChild(search);
        var box = Ui.VBox(Palette.Space1);
        _left.AddChild(box);
        void Fill()
        {
            foreach (var c in box.GetChildren()) c.QueueFree();
            if (_spells.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("You know no power to put in."), Ui.TextStyle.Caption, Palette.TextSecondary));
            foreach (var sp in _spells.Where(x => search.Text.Length == 0 || x.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
            {
                var power = sp;
                box.AddChild(CraftArt.Line(power.Name, () => { _contSpell = power.Spell; Fill(); Session.Request("psi-quote", PsiArgs()); },
                    chosen: _contSpell == power.Spell, badge: UiLanguage.F(sealSpells.Contains(power.Spell) ? "Level {0} spell" : "Level {0}", power.Level)));
            }
        }
        search.TextChanged += _ => Fill();
        Fill();
        if (_psiKind == 3)
        {
            _middle.AddChild(CraftArt.Heading(UiLanguage.T("Where it goes")));
            var where = Ui.VBox(Palette.Space1);
            _middle.AddChild(where);
            void FillWhere()
            {
                foreach (var c in where.GetChildren()) c.QueueFree();
                foreach (var mark in marks.Prepend((Id: 0u, Name: UiLanguage.T("Keep it on you"))))
                {
                    var at = mark;
                    where.AddChild(CraftArt.Line(at.Name, () => { _sealTarget = at.Id; FillWhere(); if (_contSpell >= 0) Session.Request("psi-quote", PsiArgs()); }, chosen: _sealTarget == at.Id));
                }
                if (marks.Count == 0) where.AddChild(Wrapped(UiLanguage.T("Stand by a door or a chest to cut the seal on it.")));
            }
            FillWhere();
        }
        BuildRight();
    }

    // ------------------------------------------------------------------ a construct

    void AskConstructs() => Session.Request("construct-open", new { evolve = _evolve.Select(e => $"{e.Key}:{e.Value.Hd}:{(e.Value.Larger ? 1 : 0)}").ToArray(), spells = _grisPicks.Where(x => x >= 0).ToArray() });

    void ShowConstructs(JsonElement d)
    {
        string keep = _mode == "construct" ? _constructKey : "";
        _mode = "construct"; _item = 0; _quote = null; _construct = -1;
        _rods = d.TryGetProperty("rods", out var rodFlag) && rodFlag.GetBoolean();
        _constructs.Clear();
        _constructs.AddRange(d.GetProperty("constructs").EnumerateArray().Select(k => k.Clone()));
        Frame(UiLanguage.T(_rods ? "Make a rod" : "Make a construct"), _rods ? "power" : "cog");
        _left.AddChild(BackButton());
        var about = Ui.Text(UiLanguage.T(_rods ? "A rod is made like a magic item. What it does comes from the game's rod table." : "A construct is made like a magic item. The golem then takes your orders."), Ui.TextStyle.Caption, Palette.TextSecondary);
        about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _left.AddChild(about);
        if (_rods) ShowModel("item", OpenWinter.Game.Rules.RodMaking.Blueprint);
        else if (_constructs.Count > 0) ShowModel("creature", BlueprintOf(_constructs[0]));
        if (keep.Length > 0 && !_rods)
            for (int i = 0; i < _constructs.Count; i++)
            {
                var ke = _constructs[i].GetProperty("key");
                if ((ke.ValueKind == JsonValueKind.Number ? ke.GetInt32().ToString() : ke.GetString()) == keep) _construct = i;
            }
        FillConstructs();
        if (_construct >= 0) { WriteConstruct(); return; }
        ClearSlip();
        SlipHead(UiLanguage.T(_rods ? "Make a rod" : "Make a construct"));
        _right.AddChild(CraftArt.InkText(UiLanguage.T(_constructs.Count == 0 ? "No rods can be made yet." : "Pick one in the middle to see its cost."), CraftArt.InkMuted, 14));
    }

    void FillConstructs()
    {
        foreach (var c in _middle.GetChildren()) c.QueueFree();
        _middle.AddChild(CraftArt.Heading(UiLanguage.T(_rods ? "Rods" : "Constructs")));
        if (_constructs.Count == 0) _middle.AddChild(Ui.Text(UiLanguage.T("No rods can be made yet."), Ui.TextStyle.Body, Palette.TextSecondary));
        for (int i = 0; i < _constructs.Count; i++)
        {
            int at = i;
            var k = _constructs[i];
            bool ready = k.GetProperty("problems").GetArrayLength() == 0;
            var b = CraftArt.Line(UiLanguage.T(k.GetProperty("name").GetString() ?? ""), () => { _construct = at; if (!_rods) ShowModel("creature", BlueprintOf(_constructs[at])); FillConstructs(); WriteConstruct(); }, chosen: at == _construct,
                badge: ready ? "◆" : "◇");
            b.TooltipText = UiLanguage.F("Market price {0} gp", k.GetProperty("price").GetInt32());
            _middle.AddChild(b);
        }
    }

    static string BlueprintOf(JsonElement k)
    {
        var key = k.GetProperty("key");
        return OpenWinter.Game.Rules.ConstructMaking.Find(key.ValueKind == JsonValueKind.Number ? key.GetInt32().ToString() : key.GetString() ?? "")?.Blueprint ?? "";
    }

    void WriteConstruct()
    {
        if (_construct < 0 || _construct >= _constructs.Count) return;
        var k = _constructs[_construct];
        var keyElement = k.GetProperty("key");
        string key = keyElement.ValueKind == JsonValueKind.Number ? keyElement.GetInt32().ToString() : keyElement.GetString() ?? "";
        var needs = k.GetProperty("spells").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
        var problems = k.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
        bool rods = _rods;
        _evolve.TryGetValue(key, out var ev);
        WriteSlip(UiLanguage.T(k.GetProperty("name").GetString() ?? ""), [], k.GetProperty("price").GetInt32(), 0, k.GetProperty("gold").GetInt32(), k.GetProperty("xp").GetInt32(),
            k.GetProperty("days").GetInt32(), k.GetProperty("casterLevel").GetInt32(), needs, k.GetProperty("waived").EnumerateArray().Select(x => x.GetString() ?? "").ToList(), problems,
            rods ? () => Session.Request("rod-start", new { key = int.Parse(key) })
                 : () => Session.Request("construct-start", new { key, extraHd = ev.Hd, larger = ev.Larger ? 1 : 0, spells = _grisPicks.Where(x => x >= 0).ToArray() }));
        if (rods) return;
        _constructKey = key;
        _right.AddChild(CraftArt.Rule());
        if (k.TryGetProperty("maxExtra", out var maxExtra) && maxExtra.GetInt32() > 0)
        {
            var row = Ui.HBox(Palette.Space2);
            row.AddChild(CraftArt.InkText(UiLanguage.T("Extra hit dice"), CraftArt.InkMuted, 13));
            var spin = new SpinBox { MinValue = 0, MaxValue = maxExtra.GetInt32(), Value = ev.Hd, Step = 1 };
            spin.ValueChanged += v => { _evolve[key] = ((int)v, _evolve.GetValueOrDefault(key).Larger); AskConstructs(); };
            row.AddChild(spin);
            if (k.GetProperty("canLarger").GetBoolean())
            {
                var big = new CheckBox { Text = UiLanguage.T("A size larger"), ButtonPressed = ev.Larger, FocusMode = FocusModeEnum.None };
                big.Toggled += on => { _evolve[key] = (_evolve.GetValueOrDefault(key).Hd, on); AskConstructs(); };
                row.AddChild(big);
            }
            _right.AddChild(row);
        }
        if (key == "grisgol" && k.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
        {
            _right.AddChild(CraftArt.InkText(UiLanguage.T("Its ten spells, one of each level (from those you have ready):"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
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
                _right.AddChild(pick);
            }
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
