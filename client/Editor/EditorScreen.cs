using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module editor's screen: the module's areas and resources on the left, the chosen area
/// in 3D in the middle, the chosen resource's fields on the right. This stage of the editor
/// only shows; the module file is opened for reading and nothing here writes to it.
/// </summary>
public partial class EditorScreen : Control
{
    public required GamePaths Paths;
    public required string ModulePath;
    public required EditorStage Stage;
    /// <summary>Called when the user leaves the editor.</summary>
    public Action? Closed;

    /// <summary>Most rows shown under one heading; a filter narrows the rest into reach.</summary>
    const int RowLimit = 400;

    ModuleFile? _module;
    ModuleIndex? _index;
    readonly CommandStack _history = new();
    readonly Dictionary<ulong, Action<TreeItem>> _lazy = new();
    readonly Dictionary<ulong, Action> _pick = new();

    Label _title = null!, _file = null!, _status = null!, _areaCaption = null!, _propertyTitle = null!, _textVerdict = null!;
    HBoxContainer _chips = null!;
    Tree _browser = null!, _properties = null!;
    LineEdit _filter = null!, _textProbe = null!;
    Control _view = null!;
    Button _undo = null!, _redo = null!;
    bool _orbiting, _panning;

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

        Stage.Shown += OnAreaShown;
        _history.Changed += RefreshHistory;
        RefreshHistory();
        Open();
    }

    public override void _ExitTree()
    {
        Stage.Shown -= OnAreaShown;
        _module?.Dispose();
        _module = null;
    }

    // ---- layout ----

    Control TopBar()
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1, 0, Palette.Line, 1, 16, 10));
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

        _undo = Ui.Ghost("Undo", () => _history.Undo());
        _redo = Ui.Ghost("Redo", () => _history.Redo());
        var close = Ui.Button("Close", Close);
        foreach (var b in new[] { _undo, _redo, close })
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
        _filter.TextChanged += _ => FillBrowser();
        col.AddChild(_filter);
        _browser = MakeTree(1);
        _browser.ItemSelected += () => Picked(_browser);
        _browser.ItemCollapsed += Expanded;
        col.AddChild(_browser);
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

        var hint = Ui.Overlay("Right drag: turn   Middle drag or W A S D: move   Wheel: zoom   F: whole area", 13, Palette.TextSecondary);
        hint.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        hint.Position = new Vector2(16, -30);
        hint.GrowVertical = GrowDirection.Begin;
        hint.MouseFilter = MouseFilterEnum.Ignore;
        _view.AddChild(hint);

        var light = new CheckButton { Text = "Work light", ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = "A plain light from the camera, so dark areas can be read. Off shows the area's own lighting." };
        light.Toggled += on => Stage.WorkLight = on;
        var corner = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        corner.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        corner.GrowHorizontal = GrowDirection.Begin;
        corner.AddThemeConstantOverride("margin_right", 14);
        corner.AddThemeConstantOverride("margin_top", 8);
        corner.AddChild(light);
        _view.AddChild(corner);
        return _view;
    }

    Control PropertyPanel()
    {
        var panel = SidePanel(420);
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);
        _propertyTitle = Data(Ui.Text("", Ui.TextStyle.Strong));
        _propertyTitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        col.AddChild(_propertyTitle);
        _properties = MakeTree(3);
        _properties.ColumnTitlesVisible = true;
        _properties.SetColumnTitle(0, T("Field"));
        _properties.SetColumnTitle(1, T("Type"));
        _properties.SetColumnTitle(2, T("Field value"));
        for (int c = 0; c < 3; c++) _properties.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
        _properties.SetColumnExpand(1, false);
        _properties.SetColumnCustomMinimumWidth(1, 76);
        _properties.SetColumnExpandRatio(0, 5);
        _properties.SetColumnExpandRatio(2, 6);
        _properties.ItemCollapsed += Expanded;
        col.AddChild(_properties);

        // What a typed text would be stored as: the check the editor makes before writing any text.
        col.AddChild(Ui.Section("Text check"));
        _textProbe = new LineEdit { PlaceholderText = "Type text to see how this module would store it", ClearButtonEnabled = true };
        _textProbe.TextChanged += _ => RefreshTextVerdict();
        col.AddChild(_textProbe);
        _textVerdict = Data(Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary));
        _textVerdict.AutowrapMode = TextServer.AutowrapMode.Arbitrary; // Chinese has no spaces to break at
        _textVerdict.CustomMinimumSize = new Vector2(0, 44);
        col.AddChild(_textVerdict);
        return panel;
    }

    Control StatusBar()
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1, 0, Palette.Line, 1, 16, 6));
        _status = Data(Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary));
        _status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        bar.AddChild(_status);
        return bar;
    }

    static PanelContainer SidePanel(int width)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, 0, Palette.Line, 1, 12, 12));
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

    sealed record Opened(ModuleFile Module, ModuleIndex Index, EncodingVerdict Encoding);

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
            try
            {
                module = ModuleFile.Open(path);
                Func<uint, string?>? talk = null;
                try
                {
                    var rm = ResMan.ForModule(paths, path);
                    talk = id => rm.Talk.Get(id);
                }
                catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException)
                {
                    GD.PrintErr("[editor] talk table: " + e.Message); // names fall back to resource names
                }
                var index = ModuleIndex.Build(module, talk);
                return (Opened: new Opened(module, index, module.Encoding), Error: (string?)null);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException or ErfFormatException or GffFormatException)
            {
                module?.Dispose();
                return (Opened: null, Error: e.Message);
            }
        }).ContinueWith(t => Callable.From(() =>
        {
            var (opened, error) = t.IsCompletedSuccessfully ? t.Result : (null, t.Exception?.GetBaseException().Message);
            if (!IsInsideTree()) { opened?.Module.Dispose(); return; }
            if (opened == null) { _status.Text = F("The module could not be opened: {0}", error ?? ""); return; }
            Show(opened);
        }).CallDeferred());
    }

    void Show(Opened opened)
    {
        _module = opened.Module;
        _index = opened.Index;
        if (_index.Name.Length > 0) _title.Text = _index.Name;

        foreach (var c in _chips.GetChildren()) c.QueueFree();
        Chip(T("Read-only preview"), Palette.Info);
        var enc = opened.Encoding;
        Chip(F("Text: {0}", EncodingName(_module.TextEncoding)) + (enc.Certain ? "" : " · " + T("uncertain")), enc.Certain ? Palette.TextSecondary : Palette.Warning);
        Chip(F("{0} areas", _index.Areas.Count), Palette.TextSecondary);
        Chip(F("{0} resources", _module.Archive.Items.Count), Palette.TextSecondary);
        if (_index.Haks.Count > 0) Chip(F("{0} hak packs", _index.Haks.Count), Palette.TextSecondary);
        if (_index.Unreadable.Count > 0) Chip(F("{0} unreadable", _index.Unreadable.Count), Palette.Danger);

        FillBrowser();
        RefreshTextVerdict();
        _status.Text = F("Module text counted: UTF-8 {0}, GBK {1}, Big5 {2}, either Chinese code page {3}, Western {4}.", enc.Utf8, enc.Gbk, enc.Big5, enc.GbkOrBig5, enc.Western);

        var first = _index.Areas.FirstOrDefault(a => a.ResRef.Equals(_index.EntryArea, StringComparison.OrdinalIgnoreCase)) ?? _index.Areas.FirstOrDefault();
        if (first != null) ShowArea(first);
    }

    void Chip(string text, Color color)
    {
        var label = Data(Ui.Text(text, Ui.TextStyle.Small, color));
        var chip = new PanelContainer();
        chip.AddThemeStyleboxOverride("panel", Styles.Box(color with { A = 0.12f }, 10, color with { A = 0.35f }, 1, 8, 2));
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
            _pick[item.GetInstanceId()] = () => ShowArea(area);
        }
        More(_browser, areaHead, areas.Count);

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

    static TreeItem Heading(Tree tree, TreeItem parent, string text)
    {
        var item = tree.CreateItem(parent);
        item.SetText(0, text);
        item.SetSelectable(0, false);
        item.SetCustomColor(0, Palette.Accent);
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
        if (tree == _browser) _pick.Clear();
        foreach (var id in _lazy.Keys.Where(id => !IsInstanceIdValid(id)).ToList()) _lazy.Remove(id);
    }

    void Picked(Tree tree)
    {
        if (tree.GetSelected() is { } item && _pick.TryGetValue(item.GetInstanceId(), out var act)) act();
    }

    // ---- showing ----

    void ShowArea(AreaEntry area)
    {
        if (_module == null) return;
        _areaCaption.Text = area.Name;
        _status.Text = F("Building {0}…", area.Name);
        Stage.Show(Paths, ModulePath, area.ResRef);
        if (area.Are != null) ShowResource(area.Are, area.ResRef + ".are");
    }

    void OnAreaShown(string resref, string? error)
    {
        var area = _index?.Areas.FirstOrDefault(a => a.ResRef == resref);
        _status.Text = error != null
            ? F("The area could not be shown: {0}", error)
            : F("{0}: {1} × {2} tiles, tileset {3}. Placeables and doors are shown; creatures, items and markers come with editing.",
                area?.Name ?? resref, area?.Width ?? 0, area?.Height ?? 0, area?.Tileset ?? "");
    }

    void ShowResource(ErfItem item, string fileName)
    {
        if (_module == null) return;
        _properties.Clear();
        Forget(_properties);
        var root = _properties.CreateItem();
        _propertyTitle.Text = F("{0}  ·  {1} bytes", fileName, item.Length);
        byte[] data;
        try { data = _module.Archive.Read(item); }
        catch (IOException e) { Note(root, e.Message); return; }
        if (!ModuleFile.LooksLikeGff(data))
        {
            Note(root, T("This resource is not field data; its own editor comes in a later stage."));
            return;
        }
        try
        {
            var doc = _module.Gff(item);
            _propertyTitle.Text = F("{0}  ·  {1} bytes", fileName, item.Length) + "  ·  " + doc.FileType.Trim() + " " + doc.Version;
            AddFields(root, doc.Root);
        }
        catch (GffFormatException e) { Note(root, F("This resource could not be read: {0}", e.Message)); }
    }

    void Note(TreeItem root, string text)
    {
        var item = _properties.CreateItem(root);
        item.SetText(0, text);
        item.SetSelectable(0, false);
        item.SetCustomColor(0, Palette.TextSecondary);
    }

    void AddFields(TreeItem parent, GffStruct node)
    {
        var module = _module!;
        foreach (var field in node.Fields)
        {
            var item = _properties.CreateItem(parent);
            item.SetText(0, field.Label);
            item.SetText(1, GffDescribe.TypeName(field.Type));
            item.SetCustomColor(1, Palette.TextMuted);
            string value = GffDescribe.Value(field, module.Text);
            item.SetText(2, value.ReplaceLineEndings(" ⏎ "));
            item.SetTooltipText(2, value);
            switch (field.Value)
            {
                case GffStruct child when child.Fields.Count > 0:
                    Lazy(_properties, item, p => AddFields(p, child));
                    break;
                case List<GffStruct> { Count: > 0 } list:
                    Lazy(_properties, item, p =>
                    {
                        for (int i = 0; i < list.Count && i < RowLimit; i++)
                        {
                            var entry = _properties.CreateItem(p);
                            entry.SetText(0, $"[{i}]");
                            entry.SetText(1, "struct");
                            entry.SetCustomColor(1, Palette.TextMuted);
                            entry.SetText(2, Summary(list[i]));
                            var child = list[i];
                            if (child.Fields.Count > 0) Lazy(_properties, entry, q => AddFields(q, child));
                        }
                        More(_properties, p, list.Count);
                    });
                    break;
                case GffLocString { Texts.Count: > 1 } loc:
                    Lazy(_properties, item, p =>
                    {
                        foreach (var text in loc.Texts)
                        {
                            var entry = _properties.CreateItem(p);
                            entry.SetText(0, F("language {0}", text.Id));
                            entry.SetText(2, module.Text(text.Raw).ReplaceLineEndings(" ⏎ "));
                        }
                    });
                    break;
            }
        }
    }

    /// <summary>What tells one list entry from the next: its tag, resource name or name, when it has one.</summary>
    string Summary(GffStruct node)
    {
        foreach (var label in new[] { "Tag", "TemplateResRef", "ResRef", "Area_Name", "LocName", "Name", "Mod_Hak" })
            if (node.Find(label) is { } f && GffDescribe.Value(f, _module!.Text) is { Length: > 0 } v) return v;
        return $"{{{node.Fields.Count}}}";
    }

    void RefreshTextVerdict()
    {
        if (_module == null) { _textVerdict.Text = ""; return; }
        string text = _textProbe.Text;
        var kind = _module.TextEncoding;
        string name = EncodingName(kind);
        if (text.Length == 0) _textVerdict.Text = F("New text in this module is stored as {0}.", name);
        else if (TextCodec.CanEncode(text, kind)) _textVerdict.Text = F("{0} characters, {1} bytes as {2}.", text.Length, TextCodec.Encode(text, kind).Length, name);
        else _textVerdict.Text = F("{0} cannot hold this text; the editor would ask before changing the module's encoding.", name);
        _textVerdict.AddThemeColorOverride("font_color", text.Length > 0 && !TextCodec.CanEncode(text, kind) ? Palette.Warning : Palette.TextSecondary);
    }

    void RefreshHistory()
    {
        _undo.Disabled = !_history.CanUndo;
        _redo.Disabled = !_history.CanRedo;
        _undo.TooltipText = _history.UndoLabel is { } u ? T(u) : "";
        _redo.TooltipText = _history.RedoLabel is { } r ? T(r) : "";
    }

    // ---- camera ----

    void ViewInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } b: _orbiting = b.Pressed; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } b: _panning = b.Pressed; break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }: Stage.Zoom(0.88f); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }: Stage.Zoom(1.14f); break;
            case InputEventMouseMotion m when _orbiting: Stage.Orbit(m.Relative.X * 0.006f, m.Relative.Y * 0.005f); break;
            case InputEventMouseMotion m when _panning: Stage.Pan(-m.Relative.X, m.Relative.Y); break;
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
        float right = Input.GetAxis("ui_left", "ui_right") + (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0);
        float forward = Input.GetAxis("ui_down", "ui_up") + (Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0);
        // Arrow keys belong to a focused list.
        if (GetViewport().GuiGetFocusOwner() is Tree) { right -= Input.GetAxis("ui_left", "ui_right"); forward -= Input.GetAxis("ui_down", "ui_up"); }
        if (right != 0 || forward != 0) Stage.Pan(right * 600 * (float)delta, forward * 600 * (float)delta);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.F) { Stage.Frame(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.Z && key.CtrlPressed) { if (key.ShiftPressed) _history.Redo(); else _history.Undo(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.Y && key.CtrlPressed) { _history.Redo(); GetViewport().SetInputAsHandled(); }
    }

    void Close() => Closed?.Invoke();

    /// <summary>Development captures: fills the text check and opens the resource list.</summary>
    public void TypeForCapture(string text)
    {
        _textProbe.Text = text;
        RefreshTextVerdict();
        _filter.Text = text;
        FillBrowser();
    }
}
