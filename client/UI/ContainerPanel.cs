using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The loot window for chests, barrels and corpses. Classic view: the container's grid (items at
/// their cells, 6 wide, as many rows as it holds); Modern view: uniform slots. Click an item (or drag
/// it to a backpack cell) to take it, "Take all" for everything; drag backpack items onto it to put
/// them in, onto a cell of your choosing. Closes when the server says so (walked away).
/// </summary>
public partial class ContainerPanel : UiTheme.Window
{
    public ClientSession Session = null!;
    public InventoryPanel Inventory = null!;
    public Action<uint>? Examine;

    const int ModernColumns = 5, SlotSize = 56;
    const float Cell = 52;
    GridContainer _uniform = null!;
    ItemGrid _grid = null!;
    Control _classic = null!, _modern = null!;
    Label _count = null!;
    Button _takeAll = null!;
    List<ItemEntry> _items = new();
    // 队友窗口：它身上穿着的装备（槽位索引 → 物品），以及纸娃娃要显示的槽位
    readonly Dictionary<int, ItemEntry> _equipped = new();
    int[] _bodySlots = Array.Empty<int>();
    VBoxContainer _wear = null!;
    string _wearName = "";
    uint _container;
    GridSpec _spec = new(6, 6, 0);
    bool _serverClosed, _placed;

    public static ContainerPanel Create(ClientSession session, InventoryPanel inventory)
    {
        var p = Create<ContainerPanel>("Container", new Vector2(0, 0));
        p.Session = session;
        p.Inventory = inventory;
        return p;
    }

    public override void _Ready()
    {
        // Classic: the container's own grid.
        _grid = new ItemGrid { Cell = Cell, DragSource = "container", MinRows = 6 };
        _grid.AcceptsFrom = d => d.Source is "pack" or "bag" or "container";
        _grid.Dropped = (d, x, y) =>
        {
            if (d.Source == "container") Session.Request("item-move", new { item = d.Item.Id, x, y, target = _container });
            else Session.Request("container-put", new { item = d.Item.Id, x, y });
        };
        _grid.Clicked = Take;
        _grid.ContextRequested = (i, _) => Examine?.Invoke(i.Id);
        _grid.TooltipExtra = _ => new ItemTooltip.Extra { Hint = "Click or drag to your backpack to take  ·  right-click to examine" };
        var classicScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(6 * Cell + 12 + 10, 6 * Cell + 12) };
        var well = new PanelContainer();
        well.AddThemeStyleboxOverride("panel", Styles.Inset(6));
        well.AddChild(_grid);
        classicScroll.AddChild(well);
        _classic = classicScroll;
        // 左右两栏：左边是（队友窗口才有的）人物纸娃娃 + 装备槽，右边是背包格子
        var columns = Ui.HBox(16);
        columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(columns);

        // 队友的装备：纸娃娃在左、槽位绕着它（和自己背包面板同一套排布）
        _wear = Ui.VBox(0);
        _wear.Visible = false;
        columns.AddChild(_wear);
        columns.AddChild(classicScroll);

        // Modern: uniform slots.
        var area = new ItemDropArea();
        area.AddThemeStyleboxOverride("panel", Styles.Inset(8));
        area.CanAccept = d => d.Source is "pack" or "bag";
        area.Accept = d => Session.Request("container-put", new { item = d.Item.Id });
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(ModernColumns * SlotSize + (ModernColumns - 1) * 6 + 10, 3 * SlotSize + 2 * 6) };
        area.AddChild(scroll);
        _uniform = new GridContainer { Columns = ModernColumns };
        _uniform.AddThemeConstantOverride("h_separation", 6);
        _uniform.AddThemeConstantOverride("v_separation", 6);
        scroll.AddChild(_uniform);
        _modern = area;
        columns.AddChild(area);

        var foot = Ui.HBox(8);
        _count = Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted);
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(_count);
        _takeAll = Ui.Primary("Take all", () => Session.Request("container-take-all"));
        _takeAll.CustomMinimumSize = new Vector2(110, 34);
        _takeAll.TooltipText = "Move everything into your inventory";
        foot.AddChild(_takeAll);
        Body.AddChild(foot);

        Closed += () =>
        {
            Inventory.PutHandler = null;
            if (!_serverClosed) Session.Request("container-close");
            _serverClosed = false;
        };
        VisibilityChanged += () =>
        {
            if (!Visible || _placed) return;
            _placed = true;
            // At the left, so it sits beside the inventory window (which opens at the right).
            Callable.From(() =>
            {
                var view = GetViewportRect().Size;
                var size = GetCombinedMinimumSize();
                Position = new Vector2(24, Math.Max(16, (view.Y - size.Y) / 2 - 40));
            }).CallDeferred();
        };
        InventorySettings.Changed += OnViewChanged;
        Session.NotifyReceived += OnNotify;
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "container-open":
            {
                using var doc = JsonDocument.Parse(m.Json);
                var d = doc.RootElement;
                TitleLabel.Text = d.GetProperty("name").GetString() is { Length: > 0 } n ? NwnText.Strip(n) : "Container";
                _container = d.TryGetProperty("container", out var c) ? c.GetUInt32() : m.Subject;
                _spec = GridSpec.From(d, "grid", _spec);
                _items = d.GetProperty("items").EnumerateArray().Select(e => ItemEntry.From(e)).ToList();
                // 队友窗口额外带上的装备（其它容器没有这一段）
                _equipped.Clear();
                _bodySlots = Array.Empty<int>();
                if (d.TryGetProperty("equipment", out var eq) && eq.ValueKind == JsonValueKind.Object)
                {
                    if (eq.TryGetProperty("slots", out var sl) && sl.ValueKind == JsonValueKind.Array)
                        _bodySlots = sl.EnumerateArray().Select(x => x.GetInt32()).ToArray();
                    if (eq.TryGetProperty("items", out var it) && it.ValueKind == JsonValueKind.Array)
                        foreach (var e in it.EnumerateArray())
                            if (e.TryGetProperty("slot", out var s) && s.TryGetInt32(out int slotIndex))
                                _equipped[slotIndex] = ItemEntry.From(e);
                    _wearName = d.TryGetProperty("name", out var wn) && wn.ValueKind == JsonValueKind.String ? wn.GetString() ?? "" : "";
                }
                Fill();
                // A window whose CanvasLayer was hidden and shown again (the menu's clean screenshot) can
                // keep Visible=true while the engine holds it out of the visible tree; a real false -> true
                // makes it show in that case as well as for a fresh open.
                if (Visible && !IsVisibleInTree()) Visible = false;
                Visible = true;
                Inventory.PutHandler = item => Session.Request("container-put", new { item = item.Id });
                if (Inventory.Visible) Session.Request("inventory");
                break;
            }
            case "container-close":
                _serverClosed = true;
                Close();
                break;
        }
    }

    void Take(ItemEntry item) => Session.Request("container-take", new { item = item.Id });

    void Fill()
    {
        var content = Session.Content;
        bool modern = InventorySettings.ModernView;
        _classic.Visible = !modern;
        _modern.Visible = modern;
        if (!modern)
        {
            _grid.Holder = _container;
            _grid.Spec = _spec;
            _grid.SetItems(_items, content);
        }
        else
        {
            foreach (var c in _uniform.GetChildren()) { _uniform.RemoveChild(c); c.QueueFree(); }
            foreach (var item in _items)
            {
                var slot = ItemSlot.Create(SlotSize);
                slot.SetItem(item, content);
                slot.DragSource = "container";
                slot.GridHolder = _container;
                slot.Clicked = Take;
                slot.ContextRequested = (i, _) => Examine?.Invoke(i.Id);
                slot.CanAccept = d => d.Source is "pack" or "bag";
                slot.Accept = d => Session.Request("container-put", new { item = d.Item.Id });
                slot.TooltipExtra = _ => new ItemTooltip.Extra { Hint = "Click or drag to your inventory to take  ·  right-click to examine" };
                _uniform.AddChild(slot);
            }
            int cells = Math.Max(ModernColumns * 3, (_items.Count + ModernColumns - 1) / ModernColumns * ModernColumns);
            for (int i = _items.Count; i < cells; i++)
            {
                var empty = ItemSlot.Create(SlotSize);
                empty.CanAccept = d => d.Source is "pack" or "bag";
                empty.Accept = d => Session.Request("container-put", new { item = d.Item.Id });
                _uniform.AddChild(empty);
            }
        }
        _count.Text = _items.Count == 0 ? "Empty" : _items.Count == 1 ? "1 item" : $"{_items.Count} items";
        _takeAll.Disabled = _items.Count == 0;
        FillWear();
        Callable.From(() => { if (IsInsideTree()) ResetSize(); }).CallDeferred();
    }

    /// <summary>槽位索引（EquipSlot 位序）→ 中文名。</summary>
    static readonly (int Slot, string Icon, string Label)[] WearLeft =
        [(0, "helm", UiLanguage.T("Head")), (9, "amulet", UiLanguage.T("Amulet")), (6, "cloak", UiLanguage.T("Cloak")), (1, "armor", UiLanguage.T("Body")), (10, "belt", UiLanguage.T("Belt"))];
    static readonly (int Slot, string Icon, string Label)[] WearRight =
        [(3, "gloves", UiLanguage.T("Gloves")), (8, "ring", UiLanguage.T("Right ring")), (7, "ring", UiLanguage.T("Left ring")), (2, "boots", UiLanguage.T("Boots"))];
    static readonly (int Slot, string Icon, string Label)[] WearWeapons =
        [(4, "weapon", UiLanguage.T("Right hand")), (5, "offhand", UiLanguage.T("Left hand"))];
    static readonly (int Slot, string Icon, string Label)[] WearAmmo =
        [(11, "arrows", UiLanguage.T("Arrows")), (13, "bolts", UiLanguage.T("Bolts")), (12, "bullets", UiLanguage.T("Bullets"))];

    /// <summary>
    /// 队友的纸娃娃：和自己背包面板同一套排布（中列 3D 模型，左右两列装备槽，下面武器/弹药两行）。
    /// 槽里有东西点一下卸下；空槽从背包拖一件上去就是换上。
    /// </summary>
    void FillWear()
    {
        foreach (var c in _wear.GetChildren()) { _wear.RemoveChild(c); c.QueueFree(); }
        _wear.Visible = _bodySlots.Length > 0;
        if (_bodySlots.Length == 0) return;

        var card = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        var style = Styles.Card(14);
        style.BgColor = Palette.Bg2 with { A = 0.7f };
        card.AddThemeStyleboxOverride("panel", style);
        var v = Ui.VBox(10);
        card.AddChild(v);

        var title = Ui.Text(_wearName, Ui.TextStyle.Title, Palette.AccentBright, 18);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.ClipText = true;
        v.AddChild(title);

        var middle = Ui.HBox(10);
        middle.SizeFlagsVertical = SizeFlags.ExpandFill;
        v.AddChild(middle);
        middle.AddChild(SlotColumn(WearLeft));
        middle.AddChild(new PaperDollPreview
        {
            Session = Session, Subject = _container,
            CustomMinimumSize = new Vector2(170, 280),
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
        });
        middle.AddChild(SlotColumn(WearRight));

        var bottom = Ui.HBox(8);
        bottom.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var (slot, icon, label) in WearWeapons) bottom.AddChild(Slot(slot, icon, label, 46));
        bottom.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0), MouseFilter = MouseFilterEnum.Ignore });
        var ammo = Ui.HBox(6);
        ammo.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        foreach (var (slot, icon, label) in WearAmmo) ammo.AddChild(Slot(slot, icon, label, 40));
        bottom.AddChild(ammo);
        v.AddChild(bottom);

        _wear.AddChild(card);

        Control SlotColumn((int Slot, string Icon, string Label)[] slots)
        {
            var col = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 8);
            for (int i = 0; i < slots.Length; i++)
            {
                if (i > 0) col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
                var (slot, icon, label) = slots[i];
                col.AddChild(Slot(slot, icon, label, 46));
            }
            return col;
        }

        ItemSlot Slot(int slot, string icon, string label, int size)
        {
            var s = ItemSlot.Create(size, icon, label);
            s.EquipSlot = slot;
            if (_equipped.TryGetValue(slot, out var item))
            {
                s.SetItem(item, Session.Content);
                s.Clicked = worn => Session.Request("container-unequip", new { item = worn.Id });
                s.DoubleClicked = worn => Session.Request("container-unequip", new { item = worn.Id });
                s.TooltipExtra = _ => new ItemTooltip.Extra { Hint = label + UiLanguage.T(": click to take off") };
            }
            else
            {
                s.SetItem(null, Session.Content);
                s.CanAccept = d => d.Source is "container";
                s.Accept = d => Session.Request("container-equip", new { item = d.Item.Id, slot });
                s.TooltipExtra = _ => new ItemTooltip.Extra { Hint = label + UiLanguage.T(": empty (drag one up from the backpack)") };
            }
            return s;
        }
    }

    void OnViewChanged() { if (Visible) Fill(); }

    // The view setting outlives this panel (a new game builds a new one): stop listening when it goes.
    public override void _ExitTree() => InventorySettings.Changed -= OnViewChanged;
}
