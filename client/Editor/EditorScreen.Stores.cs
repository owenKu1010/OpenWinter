using System.Globalization;
using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A store's goods: its five pages as a tree over the 3D view, each with the items it sells,
/// and the store's prices and purse in a strip below. It works on the store whose fields the
/// property panel shows: a store placed in an area, or a store blueprint of the module.
/// </summary>
public partial class EditorScreen
{
    /// <summary>One row of the goods tree: a page, or an entry of it (<c>Index</c> negative for the page itself).</summary>
    readonly record struct GoodsRow(uint Page, int Index, GffStruct? Goods);

    readonly Dictionary<ulong, GoodsRow> _goodsRows = [];
    readonly Dictionary<string, (string Name, int BaseItem)?> _itemsKnown = new(StringComparer.OrdinalIgnoreCase);
    GffStruct? _shop;
    string _storeTitle = "";
    /// <summary>True for a store placed in an area: its goods are whole items, not names of blueprints.</summary>
    bool _storePlaced;
    ErfItem? _storeItem;
    Control _storePanel = null!;
    Tree _goods = null!;
    Label _storeName = null!, _storeState = null!;
    readonly LineEdit[] _storeNumbers = new LineEdit[StoreEdit.Numbers.Length];
    CheckBox _storeBlack = null!;
    Button _openStore = null!, _addGoods = null!, _removeGoods = null!, _infiniteGoods = null!, _applyStore = null!, _willNot = null!, _willOnly = null!, _goodsUp = null!, _goodsDown = null!, _goodsPage = null!;
    List<(int Row, string Name)>? _baseItems;
    (uint Page, int Index) _goodsAt = (0, -1);
    bool _fillingGoods;

    static readonly (string Label, string Tooltip)[] StoreNumberBoxes =
    [
        ("Sells at %", "What the store asks for an item, in percent of its worth."),
        ("Buys at %", "What the store pays for an item, in percent of its worth."),
        ("Gold", "The gold the store has to buy with; -1: it never runs out."),
        ("Pays at most", "The most the store pays for one item; -1: no limit."),
        ("Identifies for", "What the store asks to identify an item; -1: it does not identify."),
        ("Stolen at %", "What a black market pays for stolen items, in percent of their worth."),
    ];

    // ---- layout ----

    Control StorePanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _storePanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("STORE", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _storeName = Data(Ui.Text("", Ui.TextStyle.Strong));
        head.AddChild(_storeName);
        _storeState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _storeState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _storeState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_storeState);
        var back = Ui.Button("Back to the area", HideStore);
        back.TooltipText = "Shows the area again.";
        Small(back, head);

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _addGoods = Ui.Ghost("Add goods…", AddGoods);
        _addGoods.TooltipText = "Insert. Puts an item into the store by the name of its blueprint, from the module or from the game.";
        _removeGoods = Ui.Ghost("Remove", RemoveGoods);
        _removeGoods.TooltipText = "Delete. Takes the chosen item out of the store.";
        _infiniteGoods = Ui.Ghost("Never runs out", ToggleInfinite);
        _infiniteGoods.TooltipText = "The store keeps the chosen item however often it is bought; pressed again, it sells the one it has.";
        _willNot = Ui.Ghost("Will not buy…", () => ChooseBuying(StoreEdit.WillNot));
        _willNot.TooltipText = "The kinds of item the store does not buy from the player.";
        _willOnly = Ui.Ghost("Will only buy…", () => ChooseBuying(StoreEdit.WillOnly));
        _willOnly.TooltipText = "When this list has kinds of item, the store buys no others.";
        _goodsUp = Ui.Ghost("Move up", () => MoveGoods(-1));
        _goodsUp.TooltipText = "Puts the chosen item one place earlier on its page.";
        _goodsDown = Ui.Ghost("Move down", () => MoveGoods(1));
        _goodsDown.TooltipText = "Puts the chosen item one place later on its page.";
        _goodsPage = Ui.Ghost("To page…", MoveGoodsToPage);
        _goodsPage.TooltipText = "Puts the chosen item at the end of another page of the store.";
        foreach (var b in new[] { _addGoods, _removeGoods, _infiniteGoods, _goodsUp, _goodsDown, _goodsPage, _willNot, _willOnly }) Small(b, tools);
        _willNot.AutoTranslateMode = _willOnly.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // their text carries a count

        _goods = MakeTree(2);
        _goods.SetColumnExpandRatio(0, 5);
        _goods.SetColumnExpandRatio(1, 2);
        _goods.SetColumnClipContent(0, true);
        _goods.SetColumnClipContent(1, true);
        _goods.SelectMode = Tree.SelectModeEnum.Multi;
        _goods.MultiSelected += (_, _, _) => { if (!_fillingGoods) GoodsChosen(); };
        // Goods dragged onto others of the same page go there; Ctrl or Shift chooses several.
        _goods.SetDragForwarding(Callable.From<Vector2, Variant>(GoodsDragData), Callable.From<Vector2, Variant, bool>((at, data) => GoodsDropOnto(at, data) >= 0),
            Callable.From<Vector2, Variant>(DropGoods));
        _goods.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Delete) { RemoveGoods(); _goods.AcceptEvent(); }
            else if (key.Keycode == Key.Insert) { AddGoods(); _goods.AcceptEvent(); }
        };
        col.AddChild(_goods);

        // Two rows of three: six boxes in one row are wider than the view on a small window.
        var row = Ui.HBox(8);
        col.AddChild(row);
        for (int i = 0; i < _storeNumbers.Length; i++)
        {
            if (i == 3) { row = Ui.HBox(8); col.AddChild(row); }
            row.AddChild(Ui.Text(StoreNumberBoxes[i].Label, Ui.TextStyle.Small, Palette.TextSecondary));
            var box = new LineEdit { CustomMinimumSize = new Vector2(56, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = T(StoreNumberBoxes[i].Tooltip), AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            box.AddThemeFontSizeOverride("font_size", 14);
            box.TextSubmitted += _ => ApplyStore();
            row.AddChild(box);
            _storeNumbers[i] = box;
        }
        _storeBlack = new CheckBox { Text = T("Black market"), TooltipText = T("The store buys stolen items."), FocusMode = FocusModeEnum.None };
        _storeBlack.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(_storeBlack);
        _applyStore = Ui.Primary("Apply", ApplyStore);
        _applyStore.TooltipText = "Enter in the boxes.";
        Small(_applyStore, row);
        return panel;
    }

    /// <summary>The button under the list of areas that shows the goods of the store in the property panel.</summary>
    Button StoreTool(Container row) =>
        _openStore = Tool(row, "Store goods…", () => OpenStore(), "Shows what the chosen store sells, page by page, and its prices. Choose a store in the area or a store blueprint first.");

    void RefreshStoreTools()
    {
        if (_openStore == null || _storePanel == null) return; // the screen is still being built
        _openStore.Disabled = _module == null || _storePanel.Visible || _shownNode is not { } shown || !StoreEdit.IsStore(shown);
        bool open = _module != null && !_readOnly && !_saving && _storePanel.Visible && _shop != null;
        var row = ChosenGoods();
        _addGoods.Disabled = !open;
        _removeGoods.Disabled = _infiniteGoods.Disabled = _goodsPage.Disabled = !open || row is not { Index: >= 0 };
        _goodsUp.Disabled = !open || row is not { Index: > 0 };
        _goodsDown.Disabled = !open || row is not { Index: >= 0 } || row.Value.Index >= StoreEdit.GoodsOf(_shop!, row.Value.Page).Count - 1;
        _applyStore.Disabled = _willNot.Disabled = _willOnly.Disabled = !open;
        foreach (var box in _storeNumbers) box.Editable = open;
        _storeBlack.Disabled = !open;
    }

    // ---- showing a store ----

    /// <summary>Shows the goods of the store whose fields the property panel shows. False when it shows no store.</summary>
    bool OpenStore()
    {
        if (_module == null || _shownNode is not { } node || !StoreEdit.IsStore(node)) return false;
        string title = _shownTitle;
        bool placed = _selectedObject != null && ReferenceEquals(_selectedObject.Node, node);
        var item = placed ? null : _module.Archive.Items.FirstOrDefault(i => i.Type == StoreEdit.Utm && _module.Opened(i) is { } doc && ReferenceEquals(doc.Root, node));
        HideScript();
        HideDialog();
        _shop = node;
        _storeTitle = title;
        _storePlaced = placed;
        _storeItem = item;
        _storePanel.Visible = true;
        _storeName.Text = title;
        _goodsAt = (0, -1);
        FillGoods();
        _goods.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideStore()
    {
        if (!_storePanel.Visible) return;
        _storePanel.Visible = false;
        _shop = null;
        _storeItem = null;
        _goodsRows.Clear();
        RefreshStoreTools();
        _view.GrabFocus();
    }

    /// <summary>An item blueprint's name and base item, from the module or else the game; null when there is no such blueprint.</summary>
    (string Name, int BaseItem)? ItemBlueprint(string resRef, out GffStruct? root)
    {
        root = null;
        if (_module == null || resRef.Length == 0) return null;
        try
        {
            if (_module.Archive.Find(resRef, StoreEdit.Uti) is { } item) root = _module.Gff(item).Root;
            else if (Stage.Read(rm => rm.Read(resRef, StoreEdit.Uti)) is { } bytes) root = GffDocument.Load(bytes).Root;
        }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { root = null; }
        if (root == null) return null;
        return (ItemName(root), unchecked((int)root.GetUInt("BaseItem")));
    }

    string ItemName(GffStruct item) => _module!.Text(item.Find("LocalizedName")?.Value as GffLocString, id => Stage.Read(rm => rm.TlkString(id))).ReplaceLineEndings(" ");

    /// <summary>What a row says of an entry of goods: the item's name and the blueprint it is or came from.</summary>
    string GoodsText(GffStruct goods)
    {
        string resRef = Encoding.Latin1.GetString(StoreEdit.ResRefOf(goods));
        string name;
        if (goods.Find(StoreEdit.Res) != null)
        {
            if (!_itemsKnown.TryGetValue(resRef, out var known)) _itemsKnown[resRef] = known = ItemBlueprint(resRef, out _);
            name = known?.Name ?? T("(no such item blueprint)");
        }
        else name = ItemName(goods);
        if (name.Length == 0) name = T("(no name)");
        return resRef.Length > 0 ? name + "  ·  " + resRef : name;
    }

    /// <summary>Builds the tree anew from the store and chooses the row at <see cref="_goodsAt"/>, or the nearest one there is.</summary>
    void FillGoods()
    {
        if (_module == null || _shop is not { } store) return;
        _fillingGoods = true;
        _goods.Clear();
        _goodsRows.Clear();
        var hidden = _goods.CreateItem();
        int all = 0;
        TreeItem? chosen = null;
        var pages = Enumerable.Range(0, StoreEdit.PageNames.Length).Select(p => (uint)p).Concat(store.GetList(StoreEdit.Pages).Select(p => p.Id)).Distinct();
        foreach (uint page in pages)
        {
            var goods = StoreEdit.GoodsOf(store, page);
            var head = _goods.CreateItem(hidden);
            head.SetText(0, PageName(page));
            head.SetCustomColor(0, Palette.Accent);
            head.SetText(1, F("{0} items", goods.Count));
            head.SetCustomColor(1, Palette.TextMuted);
            _goodsRows[head.GetInstanceId()] = new GoodsRow(page, -1, null);
            if (page == _goodsAt.Page) chosen = head;
            all += goods.Count;
            for (int i = 0; i < goods.Count; i++)
            {
                var row = _goods.CreateItem(head);
                row.SetText(0, GoodsText(goods[i]));
                if (goods[i].GetUInt(StoreEdit.Infinite) != 0) { row.SetText(1, T("never runs out")); row.SetCustomColor(1, Palette.TextMuted); }
                _goodsRows[row.GetInstanceId()] = new GoodsRow(page, i, goods[i]);
                if (page == _goodsAt.Page && (i == _goodsAt.Index || i == goods.Count - 1 && _goodsAt.Index >= goods.Count)) chosen = row;
            }
        }
        _storeState.Text = F("{0} items", all) + "  ·  " + T(StoreEdit.ByBlueprint(store, _storePlaced) ? "goods by the name of their blueprint" : "goods held as whole items");
        for (int i = 0; i < _storeNumbers.Length; i++)
            _storeNumbers[i].Text = store.Find(StoreEdit.Numbers[i]) == null ? "" : unchecked((int)store.GetUInt(StoreEdit.Numbers[i])).ToString(CultureInfo.InvariantCulture);
        _storeBlack.ButtonPressed = store.GetUInt("BlackMarket") != 0;
        _willNot.Text = F("Will not buy ({0})…", store.GetList(StoreEdit.WillNot).Count);
        _willOnly.Text = F("Will only buy ({0})…", store.GetList(StoreEdit.WillOnly).Count);
        if (chosen != null)
        {
            chosen.Select(0);
            _goods.ScrollToItem(chosen);
        }
        _fillingGoods = false;
        var wanted = _goodsAt;
        GoodsChosen();
        _goodsAt = wanted;
    }

    static string PageName(uint page) => page < StoreEdit.PageNames.Length ? T(StoreEdit.PageNames[page]) : F("Page {0}", page);

    GoodsRow? ChosenGoods() =>
        _storePanel.Visible && _goods.GetSelected() is { } item && _goodsRows.TryGetValue(item.GetInstanceId(), out var row) ? row : null;

    /// <summary>A row was chosen: the property panel shows the item's fields, or the store's.</summary>
    void GoodsChosen()
    {
        if (_module == null || _shop == null) return;
        var row = ChosenGoods();
        if (row is { } r) _goodsAt = (r.Page, r.Index);
        if (row is { Goods: { } goods }) ShowStruct(_storeTitle + "  ·  " + PageName(row.Value.Page) + " " + (row.Value.Index + 1), goods);
        else ShowStruct(_storeTitle, _shop);
        RefreshStoreTools();
    }

    // ---- changes ----

    bool StoreOpenToChange => _module != null && !_readOnly && !_saving && _storePanel.Visible && _shop != null;

    /// <summary>The page the game shows a base item on, as baseitems.2da's StorePanel gives it; miscellaneous when it gives none.</summary>
    uint PageOfBaseItem(int baseItem) =>
        Stage.Read(rm => rm.TwoDA("baseitems").GetInt(baseItem, "StorePanel", 4)) switch { 0 => 0u, 1 => 4u, 2 => 2u, 3 => 3u, _ => 1u };

    void AddGoods()
    {
        if (!StoreOpenToChange) return;
        var form = _form = EditorForm.Show(this, "Add goods", "Add");
        var name = form.Row("Item blueprint", new LineEdit { PlaceholderText = T("the blueprint's name, as in the list of items"), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16 });
        PickList(form, name, AreaObjectKind.Item, () => Say());
        var page = form.Row("Page", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        page.AddItem(T("By the item's kind"));
        foreach (string p in StoreEdit.PageNames) page.AddItem(T(p));
        var infinite = form.Row("Stock", new CheckBox { Text = T("Never runs out"), FocusMode = FocusModeEnum.None });
        void Say()
        {
            string typed = name.Text.Trim();
            if (typed.Length == 0) { form.Note(T("Type the name of an item blueprint of the module or of the game.")); return; }
            if (ItemBlueprint(typed, out _) is { } found) form.Note(F("{0}: goes on the page {1}.", found.Name.Length > 0 ? found.Name : typed, PageName(PageOfBaseItem(found.BaseItem))));
            else form.Note(F("Neither the module nor the game has an item blueprint named {0}.", typed), true);
        }
        name.TextChanged += _ => Say();
        Say();
        form.Accept = () =>
        {
            if (!StoreOpenToChange || _shop is not { } store) return T("The store is no longer shown.");
            string typed = name.Text.Trim().ToLowerInvariant();
            if (ItemBlueprint(typed, out var root) is not { } found || root == null) return F("Neither the module nor the game has an item blueprint named {0}.", typed);
            uint to = page.Selected > 0 ? (uint)(page.Selected - 1) : PageOfBaseItem(found.BaseItem);
            byte[] resRef = Encoding.Latin1.GetBytes(typed);
            var goods = StoreEdit.ByBlueprint(store, _storePlaced) ? StoreEdit.Listing(resRef) : StoreEdit.Stocked(root, resRef);
            _goodsAt = (to, StoreEdit.GoodsOf(store, to).Count);
            _history.Do(StoreEdit.Add(store, to, goods, infinite.ButtonPressed, "Add goods\t" + typed));
            _status.Text = F("{0} added to the page {1}. Not saved yet.", found.Name.Length > 0 ? found.Name : typed, PageName(to));
            return null;
        };
        name.GrabFocus();
    }

    void RemoveGoods()
    {
        if (!StoreOpenToChange || ChosenGoods() is not { Index: >= 0 } row) return;
        if (ChosenGoodsAll() is { Count: > 1 } many)
        {
            var parts = many.OrderDescending().Select(i => StoreEdit.Remove(_shop!, row.Page, i, "Remove goods")).OfType<IEditCommand>().ToList();
            _history.Do(new CompositeCommand("Remove goods", parts));
            _status.Text = F("{0} items taken out of the store. Not saved yet.", parts.Count);
            return;
        }
        if (StoreEdit.Remove(_shop!, row.Page, row.Index, "Remove goods") is not { } command) return;
        _history.Do(command);
        _status.Text = T("Item taken out of the store. Not saved yet.");
    }

    void ToggleInfinite()
    {
        if (!StoreOpenToChange || ChosenGoods() is not { Index: >= 0, Goods: { } goods } row) return;
        bool on = goods.GetUInt(StoreEdit.Infinite) == 0;
        if (StoreEdit.SetInfinite(_shop!, row.Page, row.Index, on, "Change goods") is not { } command) return;
        _history.Do(command);
        _status.Text = T(on ? "The store never runs out of this item. Not saved yet." : "The store sells the one it has of this item. Not saved yet.");
    }

    /// <summary>Puts the numbers of the strip into the store, as one change.</summary>
    void ApplyStore()
    {
        if (!StoreOpenToChange) return;
        var numbers = new int?[_storeNumbers.Length];
        for (int i = 0; i < numbers.Length; i++)
        {
            string typed = _storeNumbers[i].Text.Trim();
            if (typed.Length == 0) continue; // a number the store does not have stays out
            if (!int.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) || n < -1)
            {
                _status.Text = F("{0}: type a whole number, or -1.", T(StoreNumberBoxes[i].Label));
                return;
            }
            numbers[i] = n;
        }
        var parts = StoreEdit.SetNumbers(_shop!, numbers, _storeBlack.ButtonPressed, "Change store");
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the store already holds this."); return; }
        _history.Do(new CompositeCommand("Change store", parts));
        _status.Text = T("Store changed. Not saved yet.");
    }

    // ---- what the store buys ----

    /// <summary>The kinds of item of baseitems.2da that have a name, by the name they show.</summary>
    List<(int Row, string Name)> BaseItems() => _baseItems ??= Stage.Read(rm =>
    {
        var table = rm.TwoDA("baseitems");
        var all = new List<(int Row, string Name)>();
        for (int row = 0; row < table.RowCount; row++)
        {
            string label = table.Get(row, "label");
            if (label.Length == 0) continue;
            string name = table.IsEmpty(row, "Name") ? "" : rm.TlkString((uint)table.GetInt(row, "Name")) ?? "";
            all.Add((row, name.Length > 0 ? name : label));
        }
        return all.OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }) ?? [];

    /// <summary>A form with every kind of item, those of the list ticked; taking it makes the list hold the ticked ones.</summary>
    void ChooseBuying(string list)
    {
        if (!StoreOpenToChange || _shop is not { } store) return;
        bool only = list == StoreEdit.WillOnly;
        var form = _form = EditorForm.Show(this, only ? "Will only buy" : "Will not buy", "Apply");
        var kinds = BaseItems();
        var had = StoreEdit.Buying(store, list);
        var box = form.Row("Kinds of item", new ItemList { CustomMinimumSize = new Vector2(280, 300), SelectMode = ItemList.SelectModeEnum.Toggle, AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        box.AddThemeFontSizeOverride("font_size", 14);
        foreach (var (row, name) in kinds)
        {
            int at = box.AddItem(name);
            if (had.Contains(row)) box.Select(at, false);
        }
        var unknown = had.Where(b => kinds.All(k => k.Row != b)).Distinct().ToList(); // kinds the table does not name stay in the list
        void Say() => form.Note(F(only ? "{0} kinds ticked. With none ticked the store buys every kind." : "{0} kinds ticked: the store does not buy these.", box.GetSelectedItems().Length)
            + (unknown.Count > 0 ? " " + F("{0} more that the game's table does not name are kept.", unknown.Count) : ""));
        box.MultiSelected += (_, _) => Say();
        Say();
        form.Accept = () =>
        {
            if (!StoreOpenToChange || !ReferenceEquals(_shop, store)) return T("The store is no longer shown.");
            var wanted = box.GetSelectedItems().Select(i => kinds[i].Row).Concat(unknown).ToList();
            var parts = StoreEdit.SetBuying(store, list, wanted, "Change store");
            if (parts.Count == 0) return null;
            _history.Do(new CompositeCommand("Change store", parts));
            _status.Text = F(only ? "The store buys only {0} kinds of item now. Not saved yet." : "The store does not buy {0} kinds of item now. Not saved yet.", wanted.Count);
            return null;
        };
    }

    /// <summary>The goods chosen on the page of the row with the focus, by their place on it.</summary>
    List<int> ChosenGoodsAll()
    {
        var all = new List<int>();
        if (ChosenGoods() is not { Index: >= 0 } focus) return all;
        for (var item = _goods.GetNextSelected(null); item != null; item = _goods.GetNextSelected(item))
            if (_goodsRows.TryGetValue(item.GetInstanceId(), out var row) && row.Page == focus.Page && row.Index >= 0) all.Add(row.Index);
        if (all.Count == 0) all.Add(focus.Index);
        return all;
    }

    Variant GoodsDragData(Vector2 at)
    {
        if (!StoreOpenToChange || ChosenGoods() is not { Index: >= 0 } || ChosenGoodsAll() is not { Count: > 0 } all) return default;
        _goods.SetDropModeFlags((int)Tree.DropModeFlagsEnum.OnItem);
        _goods.SetDragPreview(Ui.Text(F("{0} items", all.Count), Ui.TextStyle.Small, Palette.TextSecondary));
        return true;
    }

    int GoodsDropOnto(Vector2 at, Variant data)
    {
        if (data.VariantType != Variant.Type.Bool || !StoreOpenToChange || ChosenGoods() is not { Index: >= 0 } focus) return -1;
        return _goods.GetItemAtPosition(at) is { } item && _goodsRows.TryGetValue(item.GetInstanceId(), out var row) && row.Page == focus.Page && row.Index >= 0
            && !ChosenGoodsAll().Contains(row.Index) ? row.Index : -1;
    }

    void DropGoods(Vector2 at, Variant data)
    {
        _goods.SetDropModeFlags((int)Tree.DropModeFlagsEnum.Disabled);
        int onto = GoodsDropOnto(at, data);
        if (onto < 0 || ChosenGoods() is not { } focus) return;
        var list = StoreEdit.GoodsOf(_shop!, focus.Page);
        if (ListOrder.Drop(list, ChosenGoodsAll(), onto, "Move goods") is not { } command) return;
        var moved = focus.Goods;
        _history.Do(command);
        _goodsAt = (focus.Page, moved == null ? onto : list.IndexOf(moved));
        SyncStore();
        _status.Text = T("Items moved. Not saved yet.");
    }

    void MoveGoods(int by)
    {
        if (!StoreOpenToChange || ChosenGoods() is not { Index: >= 0 } row) return;
        if (ChosenGoodsAll() is { Count: > 1 } many)
        {
            if (ListOrder.Step(StoreEdit.GoodsOf(_shop!, row.Page), many, by, "Move goods") is not { } step) return;
            _goodsAt = (row.Page, row.Index + by);
            _history.Do(step);
            _status.Text = F("{0} items moved. Not saved yet.", many.Count);
            return;
        }
        if (StoreEdit.Move(_shop!, row.Page, row.Index, by, "Move goods") is not { } command) return;
        _goodsAt = (row.Page, row.Index + by);
        _history.Do(command);
        _status.Text = T("Item moved. Not saved yet.");
    }

    void MoveGoodsToPage()
    {
        if (!StoreOpenToChange || _shop is not { } store || ChosenGoods() is not { Index: >= 0, Goods: { } goods } row) return;
        var form = _form = EditorForm.Show(this, "Move to a page", "Move");
        var page = form.Row("Page", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        var pages = Enumerable.Range(0, StoreEdit.PageNames.Length).Select(p => (uint)p).Where(p => p != row.Page).ToList();
        foreach (uint p in pages) page.AddItem(PageName(p));
        form.Note(F("Now on the page {0}. It goes to the end of the page chosen.", PageName(row.Page)));
        form.Accept = () =>
        {
            if (!StoreOpenToChange || !ReferenceEquals(_shop, store)) return T("The store is no longer shown.");
            uint to = pages[Math.Clamp(page.Selected, 0, pages.Count - 1)];
            int now = StoreEdit.GoodsOf(store, row.Page).IndexOf(goods);
            if (StoreEdit.MoveToPage(store, row.Page, now, to, "Move goods") is not { } command) return T("The item is no longer on its page.");
            _goodsAt = (to, StoreEdit.GoodsOf(store, to).Count);
            _history.Do(command);
            _status.Text = F("Item moved to the page {0}. Not saved yet.", PageName(to));
            return null;
        };
    }

    // ---- after a change of the history ----

    /// <summary>The store's goods may be others now, or the store gone: the rows are built anew.</summary>
    void SyncStore()
    {
        if (_module == null || !_storePanel.Visible || _shop == null) { RefreshStoreTools(); return; }
        bool there = _storePlaced ? _selectedObject != null && ReferenceEquals(_selectedObject.Node, _shop)
            : _storeItem != null && _module.Archive.Items.Contains(_storeItem) && _module.Opened(_storeItem) is { } doc && ReferenceEquals(doc.Root, _shop);
        if (!there) { HideStore(); return; }
        FillGoods();
    }

    // ---- development runs ----

    public bool DevOpenStore() => OpenStore();
    public Tree DevGoodsTree => _goods;
    public void DevHideStore() => HideStore();
    public string DevStore => !_storePanel.Visible || _shop == null ? "hidden"
        : $"{_storeName.Text}; {_storeState.Text}; at {_goodsAt}; numbers {string.Join(",", _storeNumbers.Select(b => b.Text))} black {_storeBlack.ButtonPressed}";
    public bool DevChooseGoods(uint page, int index = -1)
    {
        foreach (var (id, row) in _goodsRows)
        {
            if (row.Page != page || row.Index != index || InstanceFromId(id) is not TreeItem item) continue;
            item.Select(0);
            GoodsChosen();
            return true;
        }
        return false;
    }
    public void DevAddGoods() => AddGoods();
    public void DevChooseBuying(bool only) => ChooseBuying(only ? StoreEdit.WillOnly : StoreEdit.WillNot);
    public string DevBuying => _shop == null ? "" : $"{_willNot.Text} {string.Join(",", StoreEdit.Buying(_shop, StoreEdit.WillNot))}; {_willOnly.Text} {string.Join(",", StoreEdit.Buying(_shop, StoreEdit.WillOnly))}";
    public void DevRemoveGoods() => RemoveGoods();
    public void DevMoveGoods(int by) => MoveGoods(by);
    public void DevMoveGoodsToPage() => MoveGoodsToPage();
    public void DevToggleInfinite() => ToggleInfinite();
    public void DevStoreType(int box, string text, bool? black = null)
    {
        _storeNumbers[box].Text = text;
        if (black is { } b) _storeBlack.ButtonPressed = b;
        ApplyStore();
    }
    /// <summary>Development: the tree as text.</summary>
    public string DevGoods(int limit = 40)
    {
        var sb = new StringBuilder();
        int n = 0;
        void Walk(TreeItem item, int depth)
        {
            foreach (var child in item.GetChildren())
            {
                if (n++ >= limit) return;
                sb.Append(' ', depth * 2).Append(child.GetText(0));
                if (child.GetText(1).Length > 0) sb.Append("  [").Append(child.GetText(1)).Append(']');
                sb.Append(" | ");
                Walk(child, depth + 1);
            }
        }
        if (_goods.GetRoot() is { } root) Walk(root, 0);
        return sb.ToString();
    }
}
