using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 天生物品（使用者 12-06「物品栏是不是应该可以直接整一个视窗可以看皮肤物品和天生武器物品」）：生物的四个隐藏格——皮肤（17）、
/// 左右爪（14、15）、啃咬（16）——放的是种族、职业、变身给的天生护甲与天生武器，原版看不到。这个窗只看不改：图示、名字、
/// 属性逐行。资料来自 inventory-open 的 equipped（服务端本来就送这几格），背包每次刷新时跟着刷新。
/// </summary>
public partial class NaturalItemsWindow : UiTheme.Window
{
    static readonly (int Slot, string Name, string Line)[] Slots =
    [
        (17, "Skin", "Natural armor and the abilities of your body."),
        (14, "Left claw", "A natural weapon."),
        (15, "Right claw", "A natural weapon."),
        (16, "Bite", "A natural weapon."),
    ];

    InventoryPanel _inv = null!;
    VBoxContainer _list = null!;

    public static NaturalItemsWindow Create(InventoryPanel inv)
    {
        var w = Create<NaturalItemsWindow>(UiLanguage.T("Natural items"), new Vector2(420, 460), "animal");
        w._inv = inv;
        w.MinSize = new Vector2(360, 220);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._list = Ui.VBox(Palette.Space3);
        w._list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._list);
        w.Body.AddChild(scroll);
        inv.Changed += () => { if (IsInstanceValid(w) && w.Visible) w.Refresh(); };
        return w;
    }

    /// <summary>Any of the four hidden slots holds something.</summary>
    public static bool Any(InventoryPanel inv) => Slots.Any(s => inv.Equipped.ContainsKey(s.Slot)) || inv.Natural.Count > 0;

    public void Open()
    {
        Refresh();
        Visible = true;
        WindowStack.Activate(this);
    }

    public void Refresh()
    {
        if (!IsInstanceValid(_list)) return;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        var intro = Ui.Text("What your race, class or shape gives your body: natural armor and natural weapons. They can't be taken off.", Ui.TextStyle.Caption, Palette.TextSecondary);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _list.AddChild(intro);
        bool any = false;
        foreach (var (slot, name, line) in Slots)
        {
            if (!_inv.Equipped.TryGetValue(slot, out var item)) continue;
            any = true;
            _list.AddChild(Card(slot, name, line, item));
        }
        // The race's, feats' or class's natural weapons (a dragon's bite and claws): no slot holds them, the server makes them for each attack.
        int n = 0;
        foreach (var (item, count, secondary) in _inv.Natural)
        {
            any = true;
            string kind = UiLanguage.T(secondary ? "Secondary natural weapon" : "Primary natural weapon") + (count > 1 ? $" ×{count}" : "");
            _list.AddChild(Card(100 + n++, kind, "A natural weapon.", item));
        }
        if (!any) _list.AddChild(Ui.Text("Nothing: your body carries no natural armor or natural weapons right now.", Ui.TextStyle.Body, Palette.TextMuted));
    }

    Control Card(int slot, string name, string line, ItemEntry item)
    {
        var card = new PanelContainer { Name = $"Natural{slot}" };
        card.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, 12, 10));
        var row = Ui.HBox(10);
        card.AddChild(row);
        if (_inv.Session.Content is { } content)
        {
            var icon = UiTheme.Icon(content, item.Icon, item.Stack, 48);
            icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(icon);
        }
        var col = Ui.VBox(4);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        var head = Ui.HBox(8);
        var title = Ui.Text(item.Name.Length > 0 ? item.Name : UiLanguage.T(name), Ui.TextStyle.Strong);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        head.AddChild(title);
        head.AddChild(Ui.Text(name, Ui.TextStyle.Caption, Palette.Accent));
        col.AddChild(head);
        var props = item.Info?.Properties ?? [];
        if (props.Count == 0) col.AddChild(Ui.Text(line, Ui.TextStyle.Caption, Palette.TextMuted));
        foreach (var p in props)
        {
            var l = Ui.Text("· " + p.Text, Ui.TextStyle.Body, p.Bad ? Palette.Danger : Palette.Text);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.AddChild(l);
        }
        return card;
    }
}
