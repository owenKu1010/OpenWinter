using OpenWinter.Client.UI.Kit;
using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// The DM creator: the module's custom and the game's standard blueprint palettes by kind
/// (creatures, items, placeables, encounters, waypoints, triggers, sounds, stores), with search.
/// Picking a blueprint and pressing Place (or double-clicking) enters placement mode: the next
/// click on the ground creates it there; an item clicked onto a creature goes into its inventory.
/// </summary>
public partial class DmCreatorWindow : UiTheme.Window
{
    public ClientSession Session = null!;
    public Interaction Interaction = null!;
    /// <summary>The blueprint currently picked (kind, resref, name), also used by "Give selected item".</summary>
    public (string Kind, string ResRef, string Name)? Selected { get; private set; }

    static readonly (string Key, string Title)[] Kinds =
    {
        ("creature", "Creatures"), ("item", "Items"), ("placeable", "Placeables"), ("encounter", "Encounters"),
        ("waypoint", "Waypoints"), ("trigger", "Triggers"), ("sound", "Sounds"), ("store", "Stores"),
    };

    readonly Dictionary<string, JsonElement> _palettes = new();
    OptionButton _kind = null!;
    LineEdit _search = null!;
    Tree _tree = null!;
    Label _status = null!;
    Button _place = null!;
    DmBlueprintPreview? _preview;
    VBoxContainer _side = null!;

    /// <summary>視窗建好時遊戲內容可能還沒載入（Session.Content 為空），所以預覽等有內容了才建。</summary>
    DmBlueprintPreview? EnsurePreview()
    {
        if (_preview != null || Session.Content is not { } content) return _preview;
        _preview = DmBlueprintPreview.Make(content);
        _preview.Visible = false;
        _side.AddChild(_preview);
        _side.MoveChild(_preview, 0);
        return _preview;
    }

    public static DmCreatorWindow Create(ClientSession session, Interaction interaction)
    {
        var w = Create<DmCreatorWindow>("Creator", new Vector2(780, 620));
        w.Session = session;
        w.Interaction = interaction;
        w.AnchorLeft = w.AnchorRight = 1;
        w.OffsetLeft = -800; w.OffsetRight = -20; w.OffsetTop = 70;
        return w;
    }

    public override void _Ready()
    {
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 6);
        Body.AddChild(top);
        _kind = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(130, 0) };
        foreach (var (_, title) in Kinds) _kind.AddItem(title);
        _kind.ItemSelected += _ => Load();
        top.AddChild(_kind);
        _search = new LineEdit { PlaceholderText = "Search name or resref (English works too)", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
        _search.TextChanged += _ => Rebuild();
        _search.FocusEntered += () => ChatInputGuard(true);
        _search.FocusExited += () => ChatInputGuard(false);
        top.AddChild(_search);

        _tree = new Tree { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, HideRoot = true, SelectMode = Tree.SelectModeEnum.Single };
        _tree.AddThemeStyleboxOverride("panel", UiTheme.Frame(UiTheme.Slot, 4));
        _tree.AddThemeColorOverride("font_color", UiTheme.Text);
        _tree.AddThemeFontSizeOverride("font_size", Palette.Scaled(14));
        _tree.AddThemeConstantOverride("icon_max_width", Palette.Scaled(22));
        _tree.ItemSelected += OnSelected;
        _tree.ItemActivated += () => { OnSelected(); Place(); };

        // 分類樹在左，選中的藍圖在右邊用 3D 畫出來：城主先看清楚要放什麼，再按 Place。
        var mid = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        mid.AddThemeConstantOverride("separation", 8);
        Body.AddChild(mid);
        mid.AddChild(_tree);

        _side = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0) };
        _side.AddThemeConstantOverride("separation", 4);
        mid.AddChild(_side);
        EnsurePreview();
        var hint = UiTheme.Label(UiLanguage.T("物品、可放置物與生物會顯示模型；其他藍圖沒有模型可看。"), 12, UiTheme.Muted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _side.AddChild(hint);

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 8);
        Body.AddChild(bottom);
        _status = UiTheme.Label("", 13, UiTheme.Muted);
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status.ClipText = true;
        bottom.AddChild(_status);
        _place = new Button { Text = "Place", Disabled = true, CustomMinimumSize = new Vector2(90, 0) };
        _place.Pressed += Place;
        bottom.AddChild(_place);
        Session.NotifyReceived += OnNotify;
    }

    static void ChatInputGuard(bool typing) => ChatInput.Typing = typing;

    public void Open(string kind = "creature")
    {
        Visible = true;
        int i = Array.FindIndex(Kinds, k => k.Key == kind);
        if (i >= 0 && _kind.Selected != i) _kind.Select(i);
        Load();
    }

    public void Search(string text)
    {
        _search.Text = text;
        Rebuild();
    }

    string Kind => Kinds[Math.Max(0, _kind.Selected)].Key;

    void Load()
    {
        if (_palettes.ContainsKey(Kind)) { Rebuild(); return; }
        _tree.Clear();
        _status.Text = "Loading palette...";
        Session.Request("dm-palette", new { kind = Kind });
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "dm-palette") return;
        var root = JsonDocument.Parse(m.Json).RootElement;
        _palettes[root.GetProperty("kind").GetString() ?? ""] = root.GetProperty("tree").Clone();
        if (root.GetProperty("kind").GetString() == Kind) Rebuild();
    }

    /// <summary>Fills the tree; with a search term, only matching blueprints (and their categories), expanded.</summary>
    void Rebuild()
    {
        _tree.Clear();
        if (!_palettes.TryGetValue(Kind, out var tree)) return;
        string q = _search.Text.Trim();
        var root = _tree.CreateItem();
        int shown = 0;
        foreach (var node in tree.EnumerateArray()) shown += Add(root, node, q, depth: 0);
        _status.Text = shown == 0 ? "Nothing matches." : UiLanguage.F("{0} blueprints", shown);
    }

    int Add(TreeItem parent, JsonElement node, string q, int depth)
    {
        string name = node.GetProperty("n").GetString() ?? "";
        if (node.TryGetProperty("r", out var r))
        {
            string resref = r.GetString() ?? "";
            // 名稱是中文 TLK 字串：英文關鍵字另比對藍圖的英文名（DmEnglishNames），"goblin"、"chest" 才搜得到。
            bool english = q.Length > 0 && DmEnglishNames.Wanted(q) && Session.Content != null;
            if (q.Length > 0 && !name.Contains(q, StringComparison.OrdinalIgnoreCase) && !resref.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !(english && DmEnglishNames.Matches(Session.Content!, Kind, resref, q))) return 0;
            var item = _tree.CreateItem(parent);
            float cr = node.TryGetProperty("cr", out var c) ? c.GetSingle() : -1;
            item.SetText(0, cr >= 0 ? $"{name}   (CR {cr:0.##})" : name);
            string englishName = english ? DmEnglishNames.Name(Session.Content!, Kind, resref) : "";
            item.SetTooltipText(0, englishName.Length > 0 && englishName != name ? $"{resref} · {englishName}" : resref);
            item.SetMetadata(0, resref + "|" + name);
            // 物品有自己的 2D 圖示（i + resref），讓分類清單一眼看得出是什麼。
            if (Kind == "item" && Session.Content is { } content
                && CharGen.ChargenModel.Icon(content, "i" + resref) is { } icon)
                item.SetIcon(0, icon);
            return 1;
        }
        var cat = _tree.CreateItem(parent);
        cat.SetCustomColor(0, UiTheme.Title);
        cat.SetSelectable(0, false);
        int count = 0;
        foreach (var child in node.GetProperty("c").EnumerateArray()) count += Add(cat, child, q, depth + 1);
        if (count == 0) { parent.RemoveChild(cat); cat.Free(); return 0; }
        cat.SetText(0, $"{UiLanguage.T(name)}  ({count})");
        cat.Collapsed = q.Length == 0 && depth > 1;
        return count;
    }

    void OnSelected()
    {
        var item = _tree.GetSelected();
        if (item == null || item.GetMetadata(0).VariantType != Variant.Type.String) return;
        var parts = item.GetMetadata(0).AsString().Split('|', 2);
        Selected = (Kind, parts[0], parts.Length > 1 ? parts[1] : parts[0]);
        _place.Disabled = false;
        _status.Text = $"{Selected.Value.Name} ({parts[0]})";

        if (EnsurePreview() == null) return;
        if (Kind is "item" or "placeable" or "creature")
        {
            _preview!.Visible = true;
            _preview!.Show(Kind, parts[0], Selected.Value.Name);
        }
        else
        {
            _preview!.Visible = false;
        }
    }

    /// <summary>Shows a blueprint in the preview without the palette (captures, when the palette is empty).</summary>
    public void ForcePreview(string kind, string resref, string name)
    {
        Selected = (kind, resref, name);
        if (EnsurePreview() == null) return;
        _preview!.Visible = true;
        _preview.Show(kind, resref, name);
    }

    /// <summary>Selects the first visible blueprint (captures).</summary>
    public void SelectFirst()
    {
        var item = _tree.GetRoot();
        while (item != null && item.GetMetadata(0).VariantType != Variant.Type.String)
        {
            item.Collapsed = false;
            item = item.GetFirstChild();
        }
        if (item == null) return;
        item.Select(0);
        _tree.ScrollToItem(item);
        OnSelected();
    }

    /// <summary>Placement mode: the next click places the selected blueprint.</summary>
    public void Place()
    {
        if (Selected is not { } sel) return;
        _status.Text = UiLanguage.F("Click to place {0} (right-click cancels)", sel.Name);
        // The original's create cursor (MOUSECURSOR_CREATE) while placing.
        HudParts.Cursors.TargetCursor = HudParts.Cursors.BadTargetCursor = 47;
        Interaction.Targeting = (target, ground) =>
        {
            Interaction.Targeting = null;
            _status.Text = $"{sel.Name} ({sel.ResRef})";
            if (sel.Kind == "item" && target is { Kind: ObjectKind.Creature or ObjectKind.Placeable })
                Session.Request("dm-spawn", new { kind = sel.Kind, resref = sel.ResRef, into = target.ObjectId });
            else if (ground is { } g)
                SpawnAt(g);
        };
    }

    /// <summary>Creates the selected blueprint at a point (area coordinates).</summary>
    public void SpawnAt(System.Numerics.Vector3 g)
    {
        if (Selected is not { } sel) return;
        Session.Request("dm-spawn", new { kind = sel.Kind, resref = sel.ResRef, pos = new[] { g.X, g.Y, g.Z }, facing = 0f });
    }
}
