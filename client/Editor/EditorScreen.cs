using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module editor's screen: the module's areas, resources and the shown area's objects on
/// the left, the area in 3D in the middle, the chosen resource's or object's fields on the
/// right with a box to change the chosen field. Every change goes through the edit history;
/// the module file is written only by Save (EditorScreen.Save.cs).
/// </summary>
public partial class EditorScreen : Control
{
    public required GamePaths Paths;
    public required string ModulePath;
    /// <summary>The area to show first in place of the start area: the one shown before a test play.</summary>
    public string? StartArea;
    public string? ShownArea => _area?.ResRef;
    public required EditorStage Stage;
    /// <summary>Called when the user leaves the editor.</summary>
    public Action? Closed;
    /// <summary>Starts the game on the module file; the editor is gone while it runs and opened again after.</summary>
    public Action<string, string>? Play; // the module to play, the module to edit afterwards

    /// <summary>Most rows shown under one heading; a filter narrows the rest into reach.</summary>
    const int RowLimit = 400;

    ModuleFile? _module;
    ModuleIndex? _index;
    readonly CommandStack _history = new();
    readonly Dictionary<ulong, Action<TreeItem>> _lazy = new();
    readonly Dictionary<ulong, Action> _pick = new();

    AreaEntry? _area;
    List<AreaObject> _objects = [];
    AreaObject? _selectedObject;
    readonly Dictionary<AreaObject, TreeItem> _objectRows = new();
    readonly Dictionary<ulong, AreaObject> _objectPick = new();
    bool _selecting;

    Label _title = null!, _file = null!, _status = null!, _areaCaption = null!, _propertyTitle = null!;
    HBoxContainer _chips = null!;
    Tree _browser = null!, _objectTree = null!, _properties = null!;
    LineEdit _filter = null!;
    Control _view = null!;
    Button _undo = null!, _redo = null!, _save = null!;
    bool _orbiting, _panning;
    Vector2? _pressedAt;

    public override void _Ready()
    {
        Theme = GameTheme.Theme; // the root window's theme does not reach through the 3D main node
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var rows = Ui.VBox(0);
        rows.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rows.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(rows);
        rows.AddChild(TopBar());

        var middle = Ui.HBox(0);
        middle.SizeFlagsVertical = SizeFlags.ExpandFill;
        middle.MouseFilter = MouseFilterEnum.Ignore;
        rows.AddChild(middle);
        middle.AddChild(BrowserPanel());
        middle.AddChild(ViewArea());
        middle.AddChild(PropertyPanel());
        rows.AddChild(StatusBar());
        WireBlueprintDrag();

        Stage.Shown += OnAreaShown;
        _history.Changed += OnHistoryChanged;
        RefreshHistory();
        ClearEdit();
        GetTree().AutoAcceptQuit = false; // closing the window asks about unsaved changes first
        Open();
    }

    public override void _ExitTree()
    {
        Stage.Shown -= OnAreaShown;
        GetTree().AutoAcceptQuit = true;
        _module?.Dispose();
        _module = null;
    }

    // ---- layout ----

    Control TopBar()
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, (Palette.Bg1 with { A = 1 }).Blend(Palette.Line), 1, 16, 10));
        var row = Ui.HBox(Palette.Space2 * 2);
        bar.AddChild(row);

        // Names give way to the chips and buttons: a long module name is cut, never the controls.
        var names = Ui.VBox(0);
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var top = Ui.HBox(8);
        var kicker = Ui.Text("MODULE EDITOR", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        top.AddChild(kicker);
        _file = Data(Ui.Text("", Ui.TextStyle.Caption, Palette.TextMuted));
        _file.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _file.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _file.MouseFilter = MouseFilterEnum.Pass;
        top.AddChild(_file);
        names.AddChild(top);
        _title = Data(Ui.Text("", Ui.TextStyle.Heading, Palette.Text, 22));
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        names.AddChild(_title);
        row.AddChild(names);

        _chips = Ui.HBox(6);
        _chips.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_chips);

        _undo = Ui.Ghost("Undo", () => { if (!_saving) _history.Undo(); });
        _redo = Ui.Ghost("Redo", () => { if (!_saving) _history.Redo(); });
        _save = Ui.Primary("Save", () => Save());
        _save.TooltipText = "Ctrl+S";
        var close = Ui.Button("Close", Close);
        _play = Ui.Button("Test play", () => TestPlay(false));
        _play.TooltipText = T("Plays the module in the game, from its start. Leaving the game comes back to the editor.");
        _playHere = Ui.Button("Play here", () => TestPlay(true));
        _playHere.TooltipText = T("Plays the module in the game, starting in the shown area at the middle of the view. The module's own start is not changed.");
        foreach (var b in new[] { _undo, _redo, _play, _playHere, _save, close })
        {
            b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            b.FocusMode = FocusModeEnum.None;
            row.AddChild(b);
        }
        return bar;
    }

    Control BrowserPanel()
    {
        var panel = SidePanel(340);
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);
        _filter = new LineEdit { PlaceholderText = "Filter by name", ClearButtonEnabled = true };
        _filter.TextChanged += _ => { FillBrowser(); FillObjects(); };
        col.AddChild(_filter);
        _browser = MakeTree(1);
        _browser.SizeFlagsStretchRatio = 3;
        _browser.ItemSelected += () => Picked(_browser);
        _browser.ItemCollapsed += Expanded;
        col.AddChild(_browser);
        col.AddChild(AreaTools());

        var objects = Ui.VBox(Palette.Space2);
        objects.SizeFlagsVertical = SizeFlags.ExpandFill;
        objects.SizeFlagsStretchRatio = 2;
        _objectsPart = objects;
        col.AddChild(objects);
        col.AddChild(GroundPanel()); // in the objects' place while the ground is painted
        col = objects;
        col.AddChild(Ui.Section("Objects in this area"));
        _objectTree = MakeTree(1);
        _objectTree.ItemSelected += () =>
        {
            if (!_selecting && _objectTree.GetSelected() is { } item && _objectPick.TryGetValue(item.GetInstanceId(), out var o)) SelectObject(o, look: true);
        };
        col.AddChild(_objectTree);
        col.AddChild(ObjectTools());
        return panel;
    }

    Control ViewArea()
    {
        // Transparent: the 3D view shows through. It takes the mouse for the camera.
        _view = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop, FocusMode = FocusModeEnum.Click, ClipContents = true };
        _view.GuiInput += ViewInput;

        _areaCaption = Data(Ui.Overlay("", 20));
        _areaCaption.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        _areaCaption.Position = new Vector2(16, 12);
        _areaCaption.MouseFilter = MouseFilterEnum.Ignore;
        _view.AddChild(_areaCaption);

        var hint = Ui.Overlay("Click: pick   Drag a marker: move it   Right drag: turn   Middle drag or W A S D: pan   Wheel: zoom   F: whole area", 13, Palette.TextSecondary);
        hint.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        hint.Position = new Vector2(16, -30);
        hint.GrowVertical = GrowDirection.Begin;
        hint.MouseFilter = MouseFilterEnum.Ignore;
        _view.AddChild(hint);

        var corner = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        corner.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        corner.GrowHorizontal = GrowDirection.Begin;
        corner.AddThemeConstantOverride("margin_right", 14);
        corner.AddThemeConstantOverride("margin_top", 8);
        var tools = Ui.HBox(8);
        tools.MouseFilter = MouseFilterEnum.Ignore;
        corner.AddChild(tools);
        tools.AddChild(GroundToggle());
        tools.AddChild(LayerMenu());
        var light = new CheckButton { Text = "Work light", ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = "A plain light from the camera, so dark areas can be read. Off shows the area's own lighting." };
        light.Toggled += on => Stage.WorkLight = on;
        tools.AddChild(light);
        _view.AddChild(corner);
        _view.AddChild(ScriptPanel()); // over the area while a script is edited
        _view.AddChild(DialogPanel()); // or a conversation
        _view.AddChild(JournalPanel()); // or the journal
        _view.AddChild(StorePanel()); // or a store's goods
        _view.AddChild(EncounterPanel()); // or an encounter's creatures
        _view.AddChild(FactionPanel()); // or the module's factions
        _view.AddChild(TablePanel()); // or a 2DA of the module
        _view.AddChild(SheetPanel()); // or a creature's or an item's sheet
        return _view;
    }

    /// <summary>Which kinds of object show in the view: markers, outlines and models.</summary>
    MenuButton LayerMenu()
    {
        var menu = new MenuButton { Text = "Layers", Flat = false, FocusMode = FocusModeEnum.None, TooltipText = "Choose which kinds of object show in the view: their markers, outlines and models. Hidden kinds cannot be picked." };
        var popup = menu.GetPopup();
        popup.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        popup.HideOnCheckableItemSelection = false;
        foreach (var kind in Enum.GetValues<AreaObjectKind>())
        {
            popup.AddCheckItem(T(KindName(kind)), (int)kind);
            popup.SetItemChecked(popup.GetItemIndex((int)kind), true);
        }
        popup.IdPressed += id =>
        {
            int at = popup.GetItemIndex((int)id);
            bool shown = !popup.IsItemChecked(at);
            popup.SetItemChecked(at, shown);
            Stage.SetKindShown((AreaObjectKind)id, shown);
        };
        return menu;
    }

    Control StatusBar()
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, (Palette.Bg1 with { A = 1 }).Blend(Palette.Line), 1, 16, 6));
        _status = Data(Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary));
        _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        bar.AddChild(_status);
        return bar;
    }

    static PanelContainer SidePanel(int width)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        // Opaque: the 3D view runs under the side panels when the camera is close.
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0 with { A = 1 }, 0, (Palette.Bg0 with { A = 1 }).Blend(Palette.Line), 1, 12, 12));
        return panel;
    }

    /// <summary>A tree for module data: its rows are names from the module, never translated.</summary>
    static Tree MakeTree(int columns)
    {
        var tree = new Tree
        {
            Columns = columns, HideRoot = true, SizeFlagsVertical = SizeFlags.ExpandFill, SelectMode = Tree.SelectModeEnum.Row,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled, ScrollHorizontalEnabled = false,
        };
        tree.AddThemeStyleboxOverride("panel", Styles.Inset(4));
        tree.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        var selected = Styles.Box(Palette.AccentGlow, Palette.RadiusSmall, null, 0, 4, 2);
        tree.AddThemeStyleboxOverride("selected", selected);
        tree.AddThemeStyleboxOverride("selected_focus", selected);
        tree.AddThemeColorOverride("font_color", Palette.Text);
        tree.AddThemeColorOverride("font_selected_color", Palette.AccentBright);
        tree.AddThemeColorOverride("title_button_color", Palette.TextSecondary);
        tree.AddThemeColorOverride("guide_color", Palette.Line);
        tree.AddThemeFontOverride("font", Fonts.Ui);
        tree.AddThemeFontSizeOverride("font_size", 14);
        tree.AddThemeConstantOverride("v_separation", 3);
        return tree;
    }

    /// <summary>Marks a label as showing module data or already-translated text.</summary>
    static Label Data(Label label)
    {
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return label;
    }

    // ---- opening ----

    sealed record Opened(ModuleFile Module, ModuleIndex Index, ResMan? Resources, bool ReadOnly);

    void Open()
    {
        _title.Text = System.IO.Path.GetFileNameWithoutExtension(ModulePath);
        _file.Text = System.IO.Path.GetFileName(ModulePath);
        _file.TooltipText = ModulePath;
        _status.Text = T("Opening the module…");
        string path = ModulePath;
        var paths = Paths;
        _ = Task.Run(() =>
        {
            ModuleFile? module = null;
            ResMan? rm = null;
            try
            {
                module = ModuleFile.Open(path);
                rm = OpenResources(paths, path);
                var index = ModuleIndex.Build(module, Talk(rm));
                _ = module.Encoding; // surveyed here, off the main thread
                return (Opened: new Opened(module, index, rm, module.ReadOnly), Error: (string?)null);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException or ErfFormatException or GffFormatException)
            {
                module?.Dispose();
                rm?.Dispose();
                return (Opened: null, Error: e.Message);
            }
        }).ContinueWith(t => Callable.From(() =>
        {
            var (opened, error) = t.IsCompletedSuccessfully ? t.Result : (null, t.Exception?.GetBaseException().Message);
            if (!IsInsideTree()) { opened?.Module.Dispose(); opened?.Resources?.Dispose(); return; }
            if (opened == null) { _status.Text = F("The module could not be opened: {0}", error ?? ""); return; }
            Show(opened);
        }).CallDeferred());
    }

    /// <summary>The game's and the module's resources, for the 3D view and the talk table; null when they cannot be read.</summary>
    static ResMan? OpenResources(GamePaths paths, string path)
    {
        try { return ResMan.ForModule(paths, path); }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException)
        {
            GD.PrintErr("[editor] resources: " + e.Message); // names fall back to resource names; the view stays empty
            return null;
        }
    }

    static Func<uint, string?>? Talk(ResMan? rm) => rm == null ? null : id => rm.Talk.Get(id);

    void Show(Opened opened)
    {
        _module = opened.Module;
        _index = opened.Index;
        _readOnly = opened.ReadOnly;
        if (opened.Resources != null) Stage.Use(opened.Resources);
        if (_index.Name.Length > 0) _title.Text = _index.Name;

        _stock.Clear();
        RefreshChips();
        FillBrowser();
        ClearEdit();
        RefreshObjectTools();
        var enc = _module.Encoding;
        _status.Text = F("Module text counted: UTF-8 {0}, GBK {1}, Big5 {2}, either Chinese code page {3}, Western {4}.", enc.Utf8, enc.Gbk, enc.Big5, enc.GbkOrBig5, enc.Western);

        var first = (StartArea is { } wanted ? _index.Areas.FirstOrDefault(a => a.ResRef.Equals(wanted, StringComparison.OrdinalIgnoreCase)) : null)
            ?? _index.Areas.FirstOrDefault(a => a.ResRef.Equals(_index.EntryArea, StringComparison.OrdinalIgnoreCase)) ?? _index.Areas.FirstOrDefault();
        if (first != null) ShowArea(first);
    }

    void RefreshChips()
    {
        foreach (var c in _chips.GetChildren()) { _chips.RemoveChild(c); c.QueueFree(); }
        if (_module == null || _index == null) return;
        if (_readOnly) Chip(T("Read only"), Palette.Info, T("This file is opened to look at only: it is one of the game's own modules, or the system marks it read-only."));
        else if (_dirty || DraftsPending) Chip(T("Unsaved changes"), Palette.Warning);
        var enc = _module.Encoding;
        bool settled = enc.Certain || _encodingChosen;
        Chip(F("Text: {0}", EncodingName(_module.TextEncoding)) + (settled ? "" : " · " + T("uncertain")), settled ? Palette.TextSecondary : Palette.Warning,
            T("The encoding new and changed text is written in. Click to choose another."), _readOnly ? null : () => AskEncoding(EncodingQuestion(), null));
        Chip(F("{0} areas", _index.Areas.Count), Palette.TextSecondary);
        Chip(F("{0} resources", _module.Archive.Items.Count), Palette.TextSecondary);
        if (_index.Haks.Count > 0) Chip(F("{0} hak packs", _index.Haks.Count), Palette.TextSecondary);
        if (_index.Unreadable.Count > 0) Chip(F("{0} unreadable", _index.Unreadable.Count), Palette.Danger);
        if (_module.NameNeedsCare) Chip(T("File name not plain Latin"), Palette.Warning, T("Module files named with other than plain Latin letters have been seen to fail to save in play. Renaming the file avoids it."));
        _save.Disabled = !(_dirty || DraftsPending) || _readOnly || _saving;
        RefreshObjectTools();
    }

    void Chip(string text, Color color, string tooltip = "", Action? pressed = null)
    {
        var style = Styles.Box(color with { A = 0.12f }, 10, color with { A = 0.35f }, 1, 8, 2);
        if (pressed != null)
        {
            var button = new Button { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            foreach (var state in new[] { "normal", "pressed", "focus" }) button.AddThemeStyleboxOverride(state, style);
            button.AddThemeStyleboxOverride("hover", Styles.Box(color with { A = 0.24f }, 10, color with { A = 0.6f }, 1, 8, 2));
            foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color" }) button.AddThemeColorOverride(state, color);
            button.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
            button.Pressed += pressed;
            _chips.AddChild(button);
            return;
        }
        var label = Data(Ui.Text(text, Ui.TextStyle.Small, color));
        var chip = new PanelContainer { TooltipText = tooltip };
        chip.AddThemeStyleboxOverride("panel", style);
        chip.AddChild(label);
        _chips.AddChild(chip);
    }

    static string EncodingName(TextKind kind) => kind switch
    {
        TextKind.Utf8 or TextKind.Ascii or TextKind.Mixed => "UTF-8",
        TextKind.Gbk or TextKind.GbkOrBig5 => "GBK",
        TextKind.Big5 => "Big5",
        _ => "Windows-1252",
    };

    // ---- browser ----

    void FillBrowser()
    {
        if (_module == null || _index == null) return;
        _browser.Clear();
        Forget(_browser);
        var root = _browser.CreateItem();
        string filter = _filter.Text.Trim();
        bool Match(string a, string b = "") => filter.Length == 0 || a.Contains(filter, StringComparison.OrdinalIgnoreCase) || b.Contains(filter, StringComparison.OrdinalIgnoreCase);

        var areas = _index.Areas.Where(a => Match(a.Name, a.ResRef)).ToList();
        var areaHead = Heading(_browser, root, F("Areas ({0})", areas.Count));
        foreach (var area in areas.Take(RowLimit))
        {
            var item = _browser.CreateItem(areaHead);
            item.SetText(0, area.Name == area.ResRef ? area.ResRef : $"{area.Name}  ·  {area.ResRef}");
            item.SetTooltipText(0, F("{0} × {1} tiles, tileset {2}", area.Width, area.Height, area.Tileset));
            string resref = area.ResRef;
            _pick[item.GetInstanceId()] = () => { if (_index?.Areas.FirstOrDefault(a => a.ResRef == resref) is { } a) ShowArea(a); };
        }
        More(_browser, areaHead, areas.Count);

        FillBlueprints(root, filter);
        FillScripts(root, filter);
        FillDialogs(root, filter);

        var resHead = Heading(_browser, root, F("Resources ({0})", filter.Length == 0 ? _module.Archive.Items.Count : _index.ByType.Values.Sum(l => l.Count(i => Match(i.Name)))));
        resHead.Collapsed = filter.Length == 0;
        foreach (var (type, all) in _index.ByType)
        {
            var items = filter.Length == 0 ? all : all.Where(i => Match(i.Name)).ToList();
            if (items.Count == 0) continue;
            string ext = ResType.Extension(type) is { Length: > 0 } e ? e : type.ToString();
            var group = Heading(_browser, resHead, $"{ext}  ({items.Count})");
            group.Collapsed = true;
            Lazy(_browser, group, parent =>
            {
                foreach (var res in items.Take(RowLimit))
                {
                    var item = _browser.CreateItem(parent);
                    item.SetText(0, res.Name);
                    _pick[item.GetInstanceId()] = () => ShowResource(res, $"{res.Name}.{ext}");
                }
                More(_browser, parent, items.Count);
            });
        }
    }

    static TreeItem Heading(Tree tree, TreeItem parent, string text, Color? color = null)
    {
        var item = tree.CreateItem(parent);
        item.SetText(0, text);
        item.SetSelectable(0, false);
        item.SetCustomColor(0, color ?? Palette.Accent);
        return item;
    }

    static void More(Tree tree, TreeItem parent, int count)
    {
        if (count <= RowLimit) return;
        var more = tree.CreateItem(parent);
        more.SetText(0, F("… {0} more: narrow them with the filter", count - RowLimit));
        more.SetSelectable(0, false);
        more.SetCustomColor(0, Palette.TextMuted);
    }

    /// <summary>Fills the item's children only when it is first opened.</summary>
    void Lazy(Tree tree, TreeItem item, Action<TreeItem> fill)
    {
        tree.CreateItem(item); // a placeholder, so the item shows it can be opened
        item.Collapsed = true;
        _lazy[item.GetInstanceId()] = fill;
    }

    void Expanded(TreeItem item)
    {
        if (item.Collapsed || !_lazy.Remove(item.GetInstanceId(), out var fill)) return;
        foreach (var placeholder in item.GetChildren()) placeholder.Free();
        fill(item);
    }

    void Forget(Tree tree)
    {
        // Rows of a cleared tree are gone; their actions go with them.
        if (tree == _browser) { _pick.Clear(); _blueprintRows.Clear(); }
        foreach (var id in _lazy.Keys.Where(id => !IsInstanceIdValid(id)).ToList()) _lazy.Remove(id);
    }

    void Picked(Tree tree)
    {
        if (tree.GetSelected() is { } item && _pick.TryGetValue(item.GetInstanceId(), out var act)) act();
    }

    // ---- the shown area and its objects ----

    static string KindName(AreaObjectKind kind) => kind switch
    {
        AreaObjectKind.Creature => "Creatures",
        AreaObjectKind.Door => "Doors",
        AreaObjectKind.Encounter => "Encounters",
        AreaObjectKind.Item => "Items",
        AreaObjectKind.Placeable => "Placeables",
        AreaObjectKind.Sound => "Sounds",
        AreaObjectKind.Store => "Stores",
        AreaObjectKind.Trigger => "Triggers",
        _ => "Waypoints",
    };

    static string KindOne(AreaObjectKind kind) => kind switch
    {
        AreaObjectKind.Creature => "Creature",
        AreaObjectKind.Door => "Door",
        AreaObjectKind.Encounter => "Encounter",
        AreaObjectKind.Item => "Item",
        AreaObjectKind.Placeable => "Placeable",
        AreaObjectKind.Sound => "Sound",
        AreaObjectKind.Store => "Store",
        AreaObjectKind.Trigger => "Trigger",
        _ => "Waypoint",
    };

    void ShowArea(AreaEntry area, bool keepCamera = false)
    {
        if (_module == null) return;
        area = Fresh(area);
        _area = area;
        _areaCaption.Text = area.Name;
        if (!keepCamera) _quietShow = false; // a quiet reshow that this one overtakes never reports
        if (!_quietShow) _status.Text = F("Building {0}…", area.Name);
        FeedStage(area);
        if (!keepCamera)
        {
            HideScript();
            HideDialog();
            _reshown = null;
            _building = true;
            DropOutlineState();
            _selectedObject = null;
            _objects = [];
            if (area.Git != null)
            {
                try { _objects = AreaObjects.Read(_module.Gff(area.Git)); }
                catch (Exception e) when (e is GffFormatException or IOException) { GD.PrintErr($"[editor] {area.ResRef}.git: {e.Message}"); }
            }
            FillObjects();
            if (area.Are != null) ShowResource(area.Are, area.ResRef + ".are");
        }
        Stage.Show(area.ResRef, keepCamera);
    }

    void OnAreaShown(string resref, string? error)
    {
        var area = _index?.Areas.FirstOrDefault(a => a.ResRef == resref);
        _building = false;
        if (error == null)
        {
            Stage.SetObjects(_objects, _selectedObject);
            RefreshGround(); // the file's tiles lack unsaved changes
        }
        if (_quietShow) { _quietShow = false; return; } // shown again after a save, which reports for itself
        string note = _shownNote == null ? "" : _shownNote + " ";
        _shownNote = null;
        _status.Text = note + (error != null
            ? F("The area could not be shown: {0}", T(error))
            : F("{0}: {1} × {2} tiles, tileset {3}. {4} objects are marked; click a marker to see its fields.",
                area?.Name ?? resref, area?.Width ?? 0, area?.Height ?? 0, area?.Tileset ?? "", _objects.Count));
    }

    void FillObjects()
    {
        _objectTree.Clear();
        _objectRows.Clear();
        _objectPick.Clear();
        var root = _objectTree.CreateItem();
        if (_module == null) return;
        string filter = _filter.Text.Trim();
        foreach (var kind in Enum.GetValues<AreaObjectKind>())
        {
            var named = _objects.Where(o => o.Kind == kind).Select(o => (Object: o, Text: ObjectText(o)))
                .Where(o => filter.Length == 0 || o.Text.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count == 0) continue;
            var head = Heading(_objectTree, root, $"● {T(KindName(kind))}  ({named.Count})", EditorStage.KindColor(kind));
            head.Collapsed = named.Count > 12 && filter.Length == 0;
            foreach (var (o, text) in named.Take(RowLimit))
            {
                var item = _objectTree.CreateItem(head);
                item.SetText(0, text);
                _objectRows[o] = item;
                _objectPick[item.GetInstanceId()] = o;
            }
            More(_objectTree, head, named.Count);
        }
        if (_objects.Count == 0)
        {
            var none = _objectTree.CreateItem(root);
            none.SetText(0, T("No objects are placed in this area."));
            none.SetSelectable(0, false);
            none.SetCustomColor(0, Palette.TextMuted);
        }
        MarkObjectRow();
    }

    string ObjectText(AreaObject o)
    {
        string name = _module!.Text(o.Name);
        string tag = o.Tag.Length > 0 ? o.Tag : $"[{o.Index}]";
        return name.Length > 0 && name != tag ? $"{tag}  ·  {name}" : tag;
    }

    /// <summary>Marks the selected object's row in the list, without that counting as a pick.</summary>
    void MarkObjectRow()
    {
        if (_selectedObject == null || !_objectRows.TryGetValue(_selectedObject, out var row)) return;
        _selecting = true;
        if (row.GetParent() is { } head) head.Collapsed = false;
        row.Select(0);
        _objectTree.ScrollToItem(row);
        _selecting = false;
    }

    void SelectObject(AreaObject o, bool look)
    {
        if (_module == null || _area == null) return;
        HideScript();
        HideDialog();
        if (!ReferenceEquals(o.Node, _selectedObject?.Node)) DropOutlineState();
        _selectedObject = o;
        Stage.Selected = o;
        if (look) Stage.LookAt(o);
        MarkObjectRow();
        ShowStruct($"{T(KindOne(o.Kind))} [{o.Index}]" + (o.Tag.Length > 0 ? "  ·  " + o.Tag : "") + "  ·  " + _area.ResRef + ".git", o.Node);
        RefreshObjectTools();
    }

    // ---- camera and picking ----

    void ViewInput(InputEvent e)
    {
        if (_ground && GroundInput(e)) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b when _draft != null:
                // Drawing an outline: each click is a corner, a double click the end.
                if (b.Pressed && b.DoubleClick) FinishDraft();
                else if (b.Pressed) _pressedAt = b.GlobalPosition;
                else
                {
                    if (_pressedAt is { } down && down.DistanceTo(b.GlobalPosition) < 5) DraftClick(b.GlobalPosition);
                    _pressedAt = null;
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                if (b.Pressed)
                {
                    _pressedAt = b.GlobalPosition;
                    // A corner of the selected outline comes before the markers under it.
                    if (BeginPointPress(b.GlobalPosition) || BeginSpawnPress(b.GlobalPosition)) _dragging = null;
                    else BeginPress(b.GlobalPosition);
                }
                else if (EndPointPress() || EndSpawnPress()) { } // a corner or a spawn point was held: moved, or chosen
                else if (EndPress()) { } // a drag ended: the object is where it was let go
                else if (_pressedAt is { } at && at.DistanceTo(b.GlobalPosition) < 5 && Stage.Pick(b.GlobalPosition) is { } picked) SelectObject(picked, look: false);
                if (!b.Pressed) _pressedAt = null;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } b: _orbiting = b.Pressed; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } b: _panning = b.Pressed; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }: Stage.Zoom(0.88f); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }: Stage.Zoom(1.14f); break;
            case InputEventMouseMotion m when _pressedAt is { } from && (DragPoint(from, m.GlobalPosition) || DragSpawn(from, m.GlobalPosition) || Drag(from, m.GlobalPosition)): break;
            case InputEventMouseMotion m when _orbiting: Stage.Orbit(m.Relative.X * 0.006f, m.Relative.Y * 0.005f); break;
            case InputEventMouseMotion m when _panning: Stage.Pan(-m.Relative.X, m.Relative.Y); break;
            case InputEventMouseMotion m when _draft != null: DraftHover(m.GlobalPosition); break;
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit || Input.IsKeyPressed(Key.Ctrl)) return;
        float right = Input.GetAxis("ui_left", "ui_right") + (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0);
        float forward = Input.GetAxis("ui_down", "ui_up") + (Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0);
        // Arrow keys belong to a focused list.
        if (GetViewport().GuiGetFocusOwner() is Tree) { right -= Input.GetAxis("ui_left", "ui_right"); forward -= Input.GetAxis("ui_down", "ui_up"); }
        if (right != 0 || forward != 0) Stage.Pan(right * 600 * (float)delta, forward * 600 * (float)delta);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || _saving) return;
        var focus = GetViewport().GuiGetFocusOwner();
        // With a script over the area, the keys that act on the area and its objects rest.
        if ((_scriptPanel.Visible || _dialogPanel.Visible || _journalPanel.Visible) && !(key.CtrlPressed && key.Keycode is Key.S or Key.Z or Key.Y)) return;
        if (key.Keycode == Key.Escape && (CancelStroke() || CancelPointDrag() || CancelSpawnDrag() || CancelDrag() || CancelDraft())) GetViewport().SetInputAsHandled();
        else if (key.Keycode is Key.Enter or Key.KpEnter && FinishDraft()) GetViewport().SetInputAsHandled();
        else if (key.Keycode == Key.Backspace && DraftBack()) GetViewport().SetInputAsHandled();
        else if (key.Keycode == Key.D && key.CtrlPressed) { DuplicateSelected(); GetViewport().SetInputAsHandled(); }
        // Delete acts on the object only from the view or the object list, never from a field list.
        else if (key.Keycode == Key.Delete && (focus == _view || focus == _objectTree)) { DeleteSelected(); GetViewport().SetInputAsHandled(); }
        else if (_ground && key.Keycode is Key.Q or Key.E && !key.CtrlPressed) { TurnFeature(key.Keycode == Key.Q ? 1 : -1); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.Q && !key.CtrlPressed) { TurnSelected(TurnStep); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.E && !key.CtrlPressed) { TurnSelected(-TurnStep); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.S && key.CtrlPressed) { Save(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.F && !key.CtrlPressed) { Stage.Frame(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.Z && key.CtrlPressed) { if (key.ShiftPressed) _history.Redo(); else _history.Undo(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.Y && key.CtrlPressed) { _history.Redo(); GetViewport().SetInputAsHandled(); }
    }

    /// <summary>Development captures: narrows the lists to a name.</summary>
    public void TypeForCapture(string text)
    {
        _filter.Text = text;
        FillBrowser();
        FillObjects();
    }
}
