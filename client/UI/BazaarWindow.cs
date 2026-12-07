using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The Curio Bazaar (request 435): the Adventurer's Handbook's shop, which sells what no campaign does: the goods the new
/// systems ask for (a dragon's scale for the rebirth, crafting stock), the new weapons and armour, materials, components,
/// scrolls. The server keeps it as a store (tag ow_bazaar, filled from fork_bazaar.2da) and sends the usual
/// <c>store-open</c> with <c>bazaar: true</c> and, per ware, its <c>shelf</c> and <c>source</c>; this window answers it
/// instead of the ordinary store windows. Buying is the store's own <c>store-buy</c>.
/// Shelves on the left, the wares as cards in the middle (with a search), and on the right a turning stand and a
/// parchment bill: what it is, where it comes from, the price against your purse, and Buy.
/// </summary>
public partial class BazaarWindow : Control
{
    public required ClientSession Session;

    /// <summary>The shelves in the order shown, with their glyph and name (the server's codes, fork_bazaar.2da Shelf).</summary>
    public static readonly (string Code, string Icon, string Name, string Line)[] Shelves =
    [
        ("SYSTEM", "magic", "New systems", "What the new rules call for"),
        ("WEAPON", "weapon", "Weapons", "Arms no campaign sells"),
        ("ARMOR", "armor", "Armour & shields", "Mail, plate and bucklers"),
        ("MATERIAL", "power", "Materials", "Stock for the workshop"),
        ("COMPONENT", "potion", "Spell components", "Reagents and foci"),
        ("SCROLL", "scroll", "Scrolls", "Spells on paper"),
        ("EPIC", "spellbook", "Epic spell books", "For the greatest casters"),
        ("MISC", "bag", "Sundries", "Everything else"),
    ];

    public sealed record Ware(ItemEntry Item, string ResRef, string Shelf, string Source)
    {
        /// <summary>Where the spell of a scroll comes from (request 501): "ow" our new spells, "nwn" the original game's, "prc8" PRC8's; "" unknown.</summary>
        public string Origin { get; init; } = "";
    }

    /// <summary>The scroll shelf split by where its spells come from (the user, 12-06 "卷軸商店分類新增加的法術跟原有的法術 prc8的法術").</summary>
    static readonly (string Code, string Name)[] Origins = [("", "All spells"), ("ow", "New spells"), ("nwn", "Original spells"), ("prc8", "Old version spells")];
    string _origin = "";
    HFlowContainer _originBar = null!;

    /// <summary>The server marks PRC8's own shops' goods "PRC" (ForkBazaar.Prc); players never see "PRC" (the user, 12-05), so it reads 旧版.</summary>
    static string SourceText(string source) =>
        source.Equals("PRC", StringComparison.OrdinalIgnoreCase) || source.Equals("PRC8", StringComparison.OrdinalIgnoreCase)
            ? UiLanguage.T("Old version") : source;

    readonly List<Ware> _wares = new();
    public IReadOnlyList<Ware> Wares => _wares;
    uint _store;
    int _gold;
    string _shelf = "SYSTEM", _search = "";
    uint _chosen;
    int _count = 1;
    bool _serverClosed;
    /// <summary>The spell-component rule (request 443, J3): "book" the components themselves, "gold" paid from the purse,
    /// "prc" PRC8's old components; empty when the server doesn't say. Who may switch it: the player alone, or the host / DM.</summary>
    string _matmode = "";
    bool _canSetMatmode;
    VBoxContainer _matBar = null!;
    /// <summary>The shelf switches the player may tick (request 482, ApiLevel 129): store-open's switches, e.g. OW_BAZAAR_TECH.</summary>
    public sealed record Switch(string Name, string Label, bool On, bool CanSet);
    readonly List<Switch> _switches = new();
    HFlowContainer _switchBar = null!;
    public string Matmode => _matmode;

    PanelContainer _panel = null!;
    VBoxContainer _shelfList = null!;
    GridContainer _grid = null!;
    ScrollContainer _gridScroll = null!;
    Label _purse = null!, _shelfTitle = null!, _empty = null!;
    ParchmentSlip _slip = null!;
    HBoxContainer _slipFoot = null!;
    PanelContainer _standBox = null!;
    DM.DmBlueprintPreview? _stand;

    public string Shelf => _shelf;
    public uint Chosen => _chosen;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560, OffsetRight = 560, OffsetTop = -330, OffsetBottom = 330,
        };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        Build();
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>The handbook's shop card: ask the server to open the bazaar (it answers with store-open).</summary>
    public void Open() => Session.Request("bazaar");

    void Shut()
    {
        if (!Visible) return;
        Visible = false;
        if (!_serverClosed && _store != 0) Session.Request("store-close");
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "store-open":
            {
                using var doc = JsonDocument.Parse(m.Json);
                var d = doc.RootElement;
                if (!(d.TryGetProperty("bazaar", out var b) && b.ValueKind == JsonValueKind.True)) return;
                _store = d.TryGetProperty("store", out var sid) ? sid.GetUInt32() : m.Subject;
                _gold = d.TryGetProperty("playerGold", out var g) && g.TryGetInt32(out int pg) ? pg : 0;
                _matmode = d.TryGetProperty("matmode", out var mm) ? mm.GetString() ?? "" : "";
                _canSetMatmode = d.TryGetProperty("canSetMatmode", out var cm) && cm.ValueKind == JsonValueKind.True;
                _switches.Clear();
                if (d.TryGetProperty("switches", out var sws) && sws.ValueKind == JsonValueKind.Array)
                    foreach (var sw in sws.EnumerateArray())
                        _switches.Add(new Switch(sw.TryGetProperty("name", out var sn) ? sn.GetString() ?? "" : "",
                            sw.TryGetProperty("label", out var sl) ? sl.GetString() ?? "" : "",
                            sw.TryGetProperty("on", out var so) && so.ValueKind == JsonValueKind.True,
                            sw.TryGetProperty("canSet", out var sc) && sc.ValueKind == JsonValueKind.True));
                _wares.Clear();
                if (d.TryGetProperty("items", out var items))
                    foreach (var e in items.EnumerateArray())
                        _wares.Add(new Ware(ItemEntry.From(e),
                            e.TryGetProperty("resref", out var r) ? r.GetString() ?? "" : "",
                            e.TryGetProperty("shelf", out var s) ? (s.GetString() ?? "MISC").ToUpperInvariant() : "MISC",
                            SourceText(e.TryGetProperty("source", out var src) ? src.GetString() ?? "" : ""))
                        { Origin = e.TryGetProperty("spellOrigin", out var so2) ? (so2.GetString() ?? "").ToLowerInvariant() : "" });
                _serverClosed = false;
                if (!Visible)
                {
                    Visible = true;
                    MoveToFront();
                    _search = "";
                    _chosen = 0;
                    // Open on the first shelf that has wares, the new systems' first.
                    _shelf = Shelves.Select(x => x.Code).FirstOrDefault(c => _wares.Any(w => w.Shelf == c)) ?? "SYSTEM";
                }
                if (_chosen != 0 && _wares.All(w => w.Item.Id != _chosen)) _chosen = 0;
                Refresh();
                GD.Print($"[bazaar] open: {_wares.Count} wares on {_wares.Select(w => w.Shelf).Distinct().Count()} shelves, purse {_gold}");
                break;
            }
            case "store-close":
                if (_store != 0 && (m.Subject == _store || m.Json.Contains(_store.ToString())))
                {
                    _serverClosed = true;
                    Visible = false;
                }
                break;
        }
    }

    void Build()
    {
        var root = Ui.VBox(Palette.Space3);
        _panel.AddChild(root);
        var head = Ui.HBox(Palette.Space3);
        head.AddChild(CraftArt.Plate("chest", UiLanguage.T("Curio Bazaar"), UiLanguage.T("Wares no campaign sells")));
        head.AddChild(Ui.Spacer());
        var purse = Ui.HBox(6);
        purse.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (Icons.Get("gold", 32) is { } coin)
            purse.AddChild(new TextureRect { Texture = coin, CustomMinimumSize = new Vector2(18, 18), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Modulate = CraftArt.WaxGold, MouseFilter = MouseFilterEnum.Ignore });
        _purse = Ui.Text("", Ui.TextStyle.Strong, CraftArt.WaxGold, 16);
        purse.AddChild(_purse);
        head.AddChild(purse);
        // W027 / 705: mounts bought, stabled and trained live in their own panel (they aren't wares); PnP rules only.
        var mounts = Ui.Ghost(UiLanguage.T("Mounts"), () => MountShopWindow.Instance?.Open());
        mounts.Name = "BazaarMounts";
        mounts.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        mounts.TooltipText = UiLanguage.T("Buy a mount, stable it, or have it trained.");
        mounts.Visible = RulesInfo.Current is not { Classic: true } && MountShopWindow.Instance != null;
        VisibilityChanged += () => { if (IsInstanceValid(mounts)) mounts.Visible = RulesInfo.Current is not { Classic: true } && MountShopWindow.Instance != null; };
        head.AddChild(mounts);
        var close = Ui.Ghost(UiLanguage.T("Close"), Shut);
        close.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(close);
        root.AddChild(head);
        root.AddChild(new CraftArt.Stitching { CustomMinimumSize = new Vector2(0, 4) });
        // Shelf switches (request 482): wares the player chooses to have on sale.
        _switchBar = new HFlowContainer { Name = "BazaarSwitches", Visible = false };
        _switchBar.AddThemeConstantOverride("h_separation", Palette.Space4);
        root.AddChild(_switchBar);

        var cols = Ui.HBox(Palette.Space4);
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(cols);

        // Shelves.
        var left = new PanelContainer { CustomMinimumSize = new Vector2(230, 0) };
        left.AddThemeStyleboxOverride("panel", CraftArt.Pocket());
        cols.AddChild(left);
        var leftCol = Ui.VBox(Palette.Space2);
        left.AddChild(leftCol);
        leftCol.AddChild(CraftArt.Heading(UiLanguage.T("Shelves")));
        _shelfList = Ui.VBox(6);
        leftCol.AddChild(_shelfList);

        // Wares.
        var mid = Ui.VBox(Palette.Space2);
        mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        mid.SizeFlagsVertical = SizeFlags.ExpandFill;
        cols.AddChild(mid);
        var bar = Ui.HBox(Palette.Space2);
        _shelfTitle = Ui.Text("", Ui.TextStyle.Heading, Palette.Accent, 16);
        _shelfTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(_shelfTitle);
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search all shelves…"), CustomMinimumSize = new Vector2(220, 0), ClearButtonEnabled = true, Name = "BazaarSearch" };
        search.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.35f), 5, CraftArt.Stitch with { A = 0.5f }, 1, 8, 4));
        search.TextChanged += t => { _search = t.Trim(); FillShelves(); FillWares(); };
        bar.AddChild(search);
        mid.AddChild(bar);
        _matBar = Ui.VBox(Palette.Space1);
        _matBar.Name = "MatmodeBar";
        mid.AddChild(_matBar);
        _originBar = new HFlowContainer { Name = "ScrollOrigins", Visible = false };
        _originBar.AddThemeConstantOverride("h_separation", Palette.Space2);
        mid.AddChild(_originBar);
        var shelfBack = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        shelfBack.AddThemeStyleboxOverride("panel", CraftArt.Pocket(8));
        mid.AddChild(shelfBack);
        var stack = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
        shelfBack.AddChild(stack);
        _gridScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _gridScroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stack.AddChild(_gridScroll);
        _grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _grid.AddThemeConstantOverride("h_separation", 8);
        _grid.AddThemeConstantOverride("v_separation", 8);
        _gridScroll.AddChild(_grid);
        _empty = Ui.Text("", Ui.TextStyle.Body, Palette.TextMuted, 14);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _empty.GrowHorizontal = GrowDirection.Both;
        stack.AddChild(_empty);

        // The stand and the bill.
        var right = Ui.VBox(Palette.Space2);
        right.CustomMinimumSize = new Vector2(300, 0);
        right.SizeFlagsVertical = SizeFlags.ExpandFill;
        cols.AddChild(right);
        _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 170), Visible = false };
        _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, CraftArt.Stitch with { A = 0.5f }, 1, 2));
        right.AddChild(_standBox);
        _slip = new ParchmentSlip { SizeFlagsVertical = SizeFlags.ExpandFill };
        right.AddChild(_slip);
    }

    void FillSwitches()
    {
        foreach (var c in _switchBar.GetChildren()) { _switchBar.RemoveChild(c); c.QueueFree(); }
        _switchBar.Visible = _switches.Count > 0;
        foreach (var s in _switches)
        {
            var box = new CheckBox { Name = $"BazaarSwitch_{s.Name}", Text = s.Label.Length > 0 ? s.Label : s.Name, ButtonPressed = s.On, Disabled = !s.CanSet, FocusMode = FocusModeEnum.None };
            box.TooltipText = UiLanguage.T(s.CanSet ? "Ticked: these wares are on sale." : "Only the host or a DM can change this.");
            string name = s.Name;
            box.Toggled += on => Session.Request("bazaar-switch", new { name, on });
            _switchBar.AddChild(box);
        }
    }

    void Refresh()
    {
        _purse.Text = ItemUi.Gp(_gold);
        FillSwitches();
        FillShelves();
        FillWares();
        WriteBill();
    }

    static readonly (string Mode, string Name, string Line)[] Matmodes =
    [
        ("book", "By the book", "Spells use up the components themselves: carry the diamond, the pearl, the incense. Buy them on this shelf."),
        ("gold", "Simplified", "Costly components are paid from your purse as you cast: nothing to carry."),
        ("prc", "Old version", "The old component rules: the old component items on this shelf, used up as you cast."),
    ];

    /// <summary>Above the components shelf: which component rule this game plays, and the switch when this player may change it.</summary>
    void FillMatmode()
    {
        foreach (var c in _matBar.GetChildren()) { _matBar.RemoveChild(c); c.QueueFree(); }
        bool show = _shelf == "COMPONENT" && _search.Length == 0 && _matmode.Length > 0 && RulesInfo.Current is not { Classic: true };
        _matBar.Visible = show;
        if (!show) return;
        // Two lines (444 follow-up): the switch and the reminder button on top, the rule's words below at full width.
        var top = Ui.HBox(Palette.Space2);
        _matBar.AddChild(top);
        top.AddChild(Ui.Text(UiLanguage.T("Components:"), Ui.TextStyle.Caption, Palette.TextSecondary, 13));
        foreach (var (mode, name, line) in Matmodes)
        {
            bool on = mode == _matmode;
            var b = new Button { Text = UiLanguage.T(name), FocusMode = FocusModeEnum.None, ToggleMode = true, ButtonPressed = on, Name = "Matmode_" + mode,
                Disabled = !_canSetMatmode && !on, TooltipText = UiLanguage.T(line) };
            b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.35f), 5, CraftArt.Stitch with { A = 0.5f }, 1, 10, 3));
            b.AddThemeStyleboxOverride("pressed", Styles.Box(CraftArt.LeatherLight.Lerp(Palette.Accent, 0.3f), 5, Palette.AccentBright, 1, 10, 3));
            b.AddThemeStyleboxOverride("hover", Styles.Box(CraftArt.LeatherLight, 5, Palette.AccentBright, 1, 10, 3));
            b.AddThemeStyleboxOverride("disabled", Styles.Box(new Color(0, 0, 0, 0.2f), 5, CraftArt.Stitch with { A = 0.25f }, 1, 10, 3));
            string chosen = mode;
            b.Pressed += () =>
            {
                if (!_canSetMatmode || chosen == _matmode) { FillMatmode(); return; }
                Session.Request("bazaar-matmode", new { mode = chosen });
            };
            top.AddChild(b);
        }
        string now = Matmodes.FirstOrDefault(m => m.Mode == _matmode).Line ?? "";
        var said = Ui.Text(UiLanguage.T(now)
            + (_canSetMatmode ? "" : " " + UiLanguage.T("Only the host or a DM can change it.")), Ui.TextStyle.Small, Palette.TextSecondary, 12);
        said.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        said.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(Ui.Spacer());
        // Request 444: whoever ticked "Don't remind me again" on the missing-components card turns it back on here.
        var remind = Ui.Ghost("Remind me again", () => Session.Request("component-remind", new { off = false }));
        remind.Name = "ComponentRemindOn";
        remind.TooltipText = UiLanguage.T("Show the missing-components card again when a spell is held back for want of its components.");
        top.AddChild(remind);
        _matBar.AddChild(said);
    }

    void FillShelves()
    {
        foreach (var c in _shelfList.GetChildren()) { _shelfList.RemoveChild(c); c.QueueFree(); }
        foreach (var (code, icon, name, line) in Shelves)
        {
            int n = _wares.Count(w => w.Shelf == code);
            if (n == 0) continue;
            var tile = CraftArt.Recipe(icon, UiLanguage.T(name), UiLanguage.F("{0} · {1} wares", UiLanguage.T(line), n), () =>
            {
                _shelf = code;
                _chosen = 0;
                FillShelves();
                FillWares();
                WriteBill();
            }, chosen: code == _shelf && _search.Length == 0);
            tile.Name = "Shelf" + code;
            _shelfList.AddChild(tile);
        }
    }

    IEnumerable<Ware> Shown() => _search.Length > 0
        ? _wares.Where(w => ItemText.Clean(w.Item.Name).Contains(_search, StringComparison.OrdinalIgnoreCase)
            || w.Source.Contains(_search, StringComparison.OrdinalIgnoreCase))
        : _wares.Where(w => w.Shelf == _shelf && (_shelf != "SCROLL" || _origin.Length == 0 || w.Origin == _origin));

    /// <summary>On the scroll shelf, the chips that split it by the spells' origin (only when the server says where they come from).</summary>
    void FillOrigins()
    {
        foreach (var c in _originBar.GetChildren()) { _originBar.RemoveChild(c); c.QueueFree(); }
        var scrolls = _wares.Where(w => w.Shelf == "SCROLL").ToList();
        bool show = _shelf == "SCROLL" && _search.Length == 0 && scrolls.Any(w => w.Origin.Length > 0);
        _originBar.Visible = show;
        if (!show) { _origin = ""; return; }
        foreach (var (code, name) in Origins)
        {
            int n = code.Length == 0 ? scrolls.Count : scrolls.Count(w => w.Origin == code);
            if (code.Length > 0 && n == 0) continue;
            string chosen = code;
            var chip = Ui.Button($"{UiLanguage.T(name)}  {n}", () => { _origin = chosen; FillWares(); });
            chip.Name = "Origin" + (code.Length > 0 ? code : "all");
            chip.ToggleMode = true;
            chip.ButtonPressed = _origin == code;
            _originBar.AddChild(chip);
        }
    }

    void FillWares()
    {
        // Nothing chosen on this shelf: its first ware is, so it is lit in the list and stands in 3D.
        if (_chosen == 0 && Shown().FirstOrDefault() is { } first) { _chosen = first.Item.Id; _count = 1; }
        FillMatmode();
        FillOrigins();
        foreach (var c in _grid.GetChildren()) { _grid.RemoveChild(c); c.QueueFree(); }
        var shelf = Shelves.FirstOrDefault(s => s.Code == _shelf);
        _shelfTitle.Text = _search.Length > 0 ? UiLanguage.F("Found on every shelf: \"{0}\"", _search) : UiLanguage.T(shelf.Name ?? "Sundries");
        var list = Shown().OrderBy(w => w.Item.Price).ThenBy(w => ItemText.Clean(w.Item.Name)).ToList();
        foreach (var w in list) _grid.AddChild(Card(w));
        _empty.Text = list.Count == 0 ? UiLanguage.T(_search.Length > 0 ? "Nothing on the shelves by that name." : "This shelf is bare for now.") : "";
        _empty.Visible = list.Count == 0;
    }

    /// <summary>A ware on the shelf: its icon, its name in its rarity's colour, where it comes from, and the price.</summary>
    Control Card(Ware w)
    {
        bool chosen = w.Item.Id == _chosen;
        bool afford = w.Item.Price <= _gold;
        var b = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 64), SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Ware" + w.Item.Id };
        foreach (var (state, bg, edge) in new[] {
            ("normal", chosen ? CraftArt.LeatherLight.Lerp(Palette.Accent, 0.2f) : CraftArt.LeatherLight, chosen ? Palette.AccentBright : CraftArt.Stitch with { A = 0.35f }),
            ("hover", CraftArt.LeatherLight.Lightened(0.08f), Palette.AccentBright),
            ("pressed", CraftArt.LeatherLight.Darkened(0.2f), Palette.Accent),
            ("focus", CraftArt.LeatherLight, Palette.AccentBright) })
            b.AddThemeStyleboxOverride(state, Styles.Box(bg, 6, edge, 1, 8, 6));
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 8; row.OffsetRight = -8;
        if (Session.Content is { } content)
        {
            var icon = UiTheme.Icon(content, w.Item.Icon, w.Item.Stack, 44);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            icon.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(icon);
        }
        var words = Ui.VBox(0);
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        words.MouseFilter = MouseFilterEnum.Ignore;
        var name = Ui.Text(ItemText.Clean(w.Item.Name), Ui.TextStyle.Strong, ItemUi.NameColor(w.Item), 14);
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        words.AddChild(name);
        if (w.Source.Length > 0)
        {
            var src = Ui.Text(w.Source, Ui.TextStyle.Small, Palette.TextSecondary, 12);
            src.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            words.AddChild(src);
        }
        row.AddChild(words);
        var price = Ui.Text(ItemUi.Gp(w.Item.Price), Ui.TextStyle.Strong, afford ? CraftArt.WaxGold : Palette.Danger, 14);
        price.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(price);
        b.AddChild(row);
        b.TooltipText = " ";
        b.Pressed += () =>
        {
            if (_chosen != w.Item.Id) _count = 1;
            _chosen = w.Item.Id;
            FillWares();
            WriteBill();
        };
        return b;
    }

    /// <summary>The parchment on the right: the chosen ware's bill, or a word on the bazaar when none is chosen.</summary>
    void WriteBill()
    {
        _slip.Clear();
        _slipFoot = Ui.HBox(Palette.Space2);
        var w = _wares.FirstOrDefault(x => x.Item.Id == _chosen);
        // Every ware in 3D (the user, 12-07): with nothing chosen the shelf's first ware is, so the stand is never empty.
        if (w == null && Shown().FirstOrDefault() is { } first) { _chosen = first.Item.Id; _count = 1; w = first; }
        if (w == null)
        {
            ShowModel("");
            _slip.Body.AddChild(CraftArt.InkText(UiLanguage.T("The bazaar's ledger"), CraftArt.InkGold, 18, style: Ui.TextStyle.Title));
            _slip.Body.AddChild(CraftArt.Rule());
            _slip.Body.AddChild(CraftArt.InkText(UiLanguage.T("Every ware the new rules call for, and the arms, armour and stock no campaign sells, under one awning. Pick something on the shelves to see its bill.")));
            _slip.Body.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
            _slip.Body.AddChild(CraftArt.Ledger(UiLanguage.T("Wares in stock"), _wares.Count.ToString()));
            _slip.Body.AddChild(CraftArt.Ledger(UiLanguage.T("Your purse"), ItemUi.Gp(_gold), CraftArt.InkGold));
            _slip.Stamp(ParchmentSlip.Seal.None);
            return;
        }
        ShowModel(w.ResRef);
        var info = w.Item.Info;
        _slip.Body.AddChild(CraftArt.InkText(ItemText.Clean(w.Item.Name), CraftArt.Ink, 18, style: Ui.TextStyle.Title));
        string kind = info?.Type is { Length: > 0 } t ? t : "";
        string sub = string.Join(" · ", new[] { kind, w.Source }.Where(x => x.Length > 0));
        if (sub.Length > 0) _slip.Body.AddChild(CraftArt.InkText(sub, CraftArt.InkMuted, 13));
        _slip.Body.AddChild(CraftArt.Rule());

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var lines = Ui.VBox(3);
        lines.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(lines);
        _slip.Body.AddChild(scroll);
        if (info != null)
        {
            if (info.Damage.Length > 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Damage"), info.Damage + (info.DamageType.Length > 0 ? " " + info.DamageType : "")));
            if (info.Critical.Length > 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Critical"), info.Critical));
            if (info.HasArmor && info.AC >= 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Armour class"), info.AC.ToString()));
            if (info.MaxDex >= 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Max Dex bonus"), info.MaxDex.ToString()));
            if (info.CheckPenalty != 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Armour check penalty"), info.CheckPenalty.ToString()));
            if (info.SpellFailure > 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Arcane spell failure"), info.SpellFailure + "%"));
            if (info.Weight > 0) lines.AddChild(CraftArt.Ledger(UiLanguage.T("Weight"), ItemText.Weight(info.Weight)));
            foreach (var p in info.Properties)
                lines.AddChild(CraftArt.InkText("· " + p.Text, p.Bad ? CraftArt.InkRed : CraftArt.Ink, 14));
            foreach (var r in info.Requirements)
                lines.AddChild(CraftArt.InkText(UiLanguage.F("Needs: {0}", r.Text), r.Met ? CraftArt.InkMuted : CraftArt.InkRed, 13));
        }

        _slip.Body.AddChild(CraftArt.Rule());
        bool stacks = (info?.MaxStack ?? 1) > 1;
        int total = w.Item.Price * _count;
        _slip.Body.AddChild(CraftArt.Ledger(UiLanguage.T("Price"), ItemUi.Gp(w.Item.Price), CraftArt.InkGold));
        if (stacks || _count > 1)
        {
            var qty = Ui.HBox(6);
            qty.AddChild(CraftArt.InkText(UiLanguage.T("How many"), CraftArt.InkMuted, 14, wrap: false));
            qty.AddChild(Ui.Spacer());
            var less = Ui.Ghost("−", () => { _count = Math.Max(1, _count - 1); WriteBill(); });
            less.Disabled = _count <= 1;
            qty.AddChild(less);
            qty.AddChild(CraftArt.InkText(_count.ToString(), CraftArt.Ink, 16, wrap: false, style: Ui.TextStyle.Strong));
            var more = Ui.Ghost("+", () => { _count = Math.Min(99, _count + 1); WriteBill(); });
            more.Disabled = w.Item.Price * (_count + 1) > _gold;
            qty.AddChild(more);
            _slip.Body.AddChild(qty);
            _slip.Body.AddChild(CraftArt.Ledger(UiLanguage.T("Total"), ItemUi.Gp(total), CraftArt.InkGold));
        }
        bool afford = total <= _gold;
        _slip.Body.AddChild(CraftArt.Ledger(UiLanguage.T("Your purse"), ItemUi.Gp(_gold), afford ? CraftArt.Ink : CraftArt.InkRed));
        if (!afford) _slip.Body.AddChild(CraftArt.InkText(UiLanguage.F("Short by {0}.", ItemUi.Gp(total - _gold)), CraftArt.InkRed, 13));
        _slip.Body.AddChild(_slipFoot);
        _slipFoot.AddChild(Ui.Spacer());
        var buy = Ui.Primary(UiLanguage.T("Buy"), () => Buy(w));
        buy.Name = "BazaarBuy";
        buy.CustomMinimumSize = new Vector2(130, 38);
        buy.Disabled = !afford;
        _slipFoot.AddChild(buy);
        _slip.Stamp(afford ? ParchmentSlip.Seal.Ready : ParchmentSlip.Seal.Missing);
    }

    void Buy(Ware w)
    {
        // The store sells one at a time (a stack of the store's size each); the server answers each with a fresh store-open.
        for (int i = 0; i < _count; i++) Session.Request("store-buy", new { item = w.Item.Id });
        GD.Print($"[bazaar] buy {w.ResRef} x{_count}");
        _count = 1;
    }

    void ShowModel(string resref)
    {
        // Made on first use: the content isn't loaded yet when the HUD is built.
        if (_stand == null && Session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
        }
        _standBox.Visible = true;   // the frame stays: a stand-in of its kind where the ware has no model (DmBlueprintPreview.ShowItem)
        if (_stand == null) return;
        _stand.ShowItem(resref);
        GD.Print($"[bazaar] stand {resref}: model {_stand.HasModel}");
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Shut(); GetViewport().SetInputAsHandled(); }
    }
}
