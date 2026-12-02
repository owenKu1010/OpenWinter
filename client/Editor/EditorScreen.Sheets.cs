using System.Globalization;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A creature's or an item's sheet over the 3D view: boxes for the fields that are changed
/// most, and below them a creature's classes, feats and skill ranks or an item's properties.
/// It works on the creature or item whose fields the property panel shows: one placed in an
/// area, or a blueprint of the module.
/// </summary>
public partial class EditorScreen
{
    const ushort Uti = 2025, Utd = 2042, Utp = 2044, Ifo = 2014, Are = 2012;
    readonly Dictionary<string, List<(int Row, string Name)>> _tableRows = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<ulong, (char Kind, int Index)> _sheetRows = [];
    readonly List<(SheetField Field, Func<string> Typed, string Was, Action<string> Set)> _sheetBoxes = [];
    GffStruct? _sheet;
    GffStruct? _sheetSound; // an area's AreaProperties in its .git
    char _sheetKind = 'c'; // c a creature, i an item, d a door, p a placeable, m the module, a an area
    bool _sheetCreature => _sheetKind == 'c';
    bool _sheetIsItem => _sheetKind == 'i';
    bool _sheetPlaced, _fillingSheet;
    ErfItem? _sheetItem;
    string _sheetTitle = "";
    (char Kind, int Index) _sheetAt = (' ', -1);
    Control _sheetPanel = null!;
    GridContainer _sheetGrid = null!;
    HFlowContainer _sheetTicks = null!;
    Tree _sheetList = null!;
    Label _sheetKicker = null!, _sheetName = null!, _sheetState = null!;
    Button _openSheet = null!, _applySheet = null!, _addClass = null!, _classLevel = null!, _addFeat = null!, _skillRank = null!, _addProperty = null!, _removeSheetRow = null!, _wear = null!, _addHeld = null!, _dropped = null!, _addHak = null!, _raiseHak = null!, _setVariable = null!, _openHeld = null!, _editTlk = null!, _addSpell = null!, _addAbility = null!, _changeProperty = null!;
    /// <summary>The sheets above the shown one, when it shows an item held by one of them: the nearest last.</summary>
    readonly Stack<(GffStruct Node, char Kind, string Title, (char, int) At)> _sheetUp = new();

    // ---- layout ----

    Control SheetPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _sheetPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        _sheetKicker = Ui.Text("CREATURE", Ui.TextStyle.Caption, Palette.Accent);
        _sheetKicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(_sheetKicker);
        _sheetName = Data(Ui.Text("", Ui.TextStyle.Strong));
        head.AddChild(_sheetName);
        _sheetState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _sheetState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _sheetState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_sheetState);
        _applySheet = Ui.Primary("Apply", ApplySheet);
        _applySheet.TooltipText = "Puts what the boxes hold into the creature or item, as one change. Enter in a box does the same.";
        Small(_applySheet, head);
        var back = Ui.Button("Back", SheetBack);
        back.TooltipText = "Shows the sheet of what holds this item again, or the area.";
        Small(back, head);

        _sheetGrid = new GridContainer { Columns = 6 };
        _sheetGrid.AddThemeConstantOverride("h_separation", 8);
        _sheetGrid.AddThemeConstantOverride("v_separation", 4);
        _sheetGrid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // A creature's boxes run taller than a short window: they scroll, at most half the panel
        // high, so the list of fields and the figure below them stay in sight.
        var gridScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        gridScroll.AddChild(_sheetGrid);
        col.AddChild(gridScroll);
        void FitGrid() => gridScroll.CustomMinimumSize = new Vector2(0, Math.Min(_sheetGrid.GetCombinedMinimumSize().Y, Math.Max(160, panel.Size.Y * 0.5f)));
        _sheetGrid.MinimumSizeChanged += FitGrid;
        panel.Resized += FitGrid;
        _sheetTicks = new HFlowContainer();
        _sheetTicks.AddThemeConstantOverride("h_separation", 12);
        col.AddChild(_sheetTicks);

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _addClass = Ui.Ghost("Add class…", AddSheetClass);
        _addClass.TooltipText = "Gives the creature levels of a class it has none of.";
        _classLevel = Ui.Ghost("Level…", ChangeClassLevel);
        _classLevel.TooltipText = "Another number of levels in the chosen class.";
        _addFeat = Ui.Ghost("Add feat…", AddSheetFeat);
        _addFeat.TooltipText = "Gives the creature a feat of feat.2da.";
        _skillRank = Ui.Ghost("Skill ranks…", ChangeSkillRank);
        _skillRank.TooltipText = "The creature's ranks in a skill; 0 takes the skill off the list.";
        _addProperty = Ui.Ghost("Add property…", () => AddItemProperty());
        _addProperty.TooltipText = "Insert. Gives the item a property: what it is, what of, and how much.";
        _wear = Ui.Ghost("Wear…", WearItem);
        _wear.TooltipText = "Puts an item in one of the creature's slots, in place of what is there.";
        _addHeld = Ui.Ghost("Add item…", AddHeldItem);
        _addHeld.TooltipText = "Gives the creature an item to carry, or puts one in the placeable.";
        _dropped = Ui.Ghost("Left at death", ToggleDropped);
        _dropped.TooltipText = "Marks the chosen carried item as left behind when the creature dies, or not.";
        _openHeld = Ui.Ghost("Open item", OpenHeldItem);
        _openHeld.TooltipText = "Shows the sheet of the chosen worn, carried or held item: its numbers, properties and, for a bag, what is in it.";
        _removeSheetRow = Ui.Ghost("Remove", RemoveSheetRow);
        _removeSheetRow.TooltipText = "Delete. Takes the chosen class, feat, property or item away, or sets the chosen skill to no ranks.";
        _addHak = Ui.Ghost("Add hak…", AddHak);
        _addHak.TooltipText = "Puts a hak at the end of the module's hak list. The editor reads it when the module is opened again.";
        _raiseHak = Ui.Ghost("Move up", RaiseHak);
        _raiseHak.TooltipText = "Moves the chosen hak one place up: the game looks in the haks higher on the list first.";
        _setVariable = Ui.Ghost("Variable…", SetVariable);
        _setVariable.TooltipText = "Gives the object a local variable it starts with (int, float or string), or changes the chosen one. Scripts read it with GetLocalInt, GetLocalFloat and GetLocalString.";
        _editTlk = Ui.Ghost("Talk table…", EditTalkTable);
        _editTlk.TooltipText = "Writes texts into the module's own talk table (the custom talk table named above), which the module's fields name by string reference 16777216 and up.";
        _addSpell = Ui.Ghost("Add spell…", AddSheetSpell);
        _addSpell.TooltipText = "Gives one of the creature's classes a spell it knows, or one it has ready, at a spell level.";
        _addAbility = Ui.Ghost("Special ability…", AddSheetAbility);
        _addAbility.TooltipText = "Gives the creature a spell it casts as a special ability, at a caster level.";
        _changeProperty = Ui.Ghost("Change property…", () => AddItemProperty(true));
        _changeProperty.TooltipText = "Puts another property in place of the chosen one, where it stands.";
        foreach (var b in new[] { _addClass, _classLevel, _addFeat, _skillRank, _addSpell, _addAbility, _addProperty, _changeProperty, _wear, _addHeld, _dropped, _openHeld, _addHak, _raiseHak, _editTlk, _setVariable, _removeSheetRow }) Small(b, tools);

        _sheetList = MakeTree(2);
        _sheetList.SetColumnExpandRatio(0, 5);
        _sheetList.SetColumnExpandRatio(1, 3);
        for (int c = 0; c < 2; c++) _sheetList.SetColumnClipContent(c, true);
        _sheetList.ItemSelected += () => { if (!_fillingSheet) SheetRowChosen(); };
        _sheetList.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Delete) { RemoveSheetRow(); _sheetList.AcceptEvent(); }
            else if (key.Keycode == Key.Insert && _sheetIsItem) { AddItemProperty(); _sheetList.AcceptEvent(); }
        };
        var below = Ui.HBox(8);
        below.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(below);
        _sheetList.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        below.AddChild(_sheetList);
        _sheetPreview = new CreaturePreview { CustomMinimumSize = new Vector2(220, 0), SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false,
            TooltipText = "How the creature looks, or how the item looks worn by a plain human. Drag to turn it; the wheel brings it nearer." };
        below.AddChild(_sheetPreview);
        return panel;
    }

    /// <summary>The button under the list of areas that shows the sheet of the creature or item in the property panel.</summary>
    Button SheetTool(Container row) =>
        _openSheet = Tool(row, "Sheet…", () => OpenSheet(), "Shows the chosen creature's scores, classes, feats and skills, the chosen item's numbers and properties, or the chosen door's or placeable's lock, trap and saves. Choose one in the area, or a blueprint of one, first.");

    Button? _openModule, _openAreaSheet;

    void PlaceTools(Container row)
    {
        _openModule = Tool(row, "Module…", () => OpenPlaceSheet(true), "Shows the module's name, start, clock and event scripts to change.");
        _openAreaSheet = Tool(row, "Area…", () => OpenPlaceSheet(false), "Shows the shown area's name, light, weather, music and event scripts to change.");
    }

    /// <summary>Shows the sheet of module.ifo, or of the shown area's .are.</summary>
    bool OpenPlaceSheet(bool module)
    {
        if (_module == null) return false;
        var item = module ? _module.Archive.Find("module", Ifo) : _area?.Are;
        if (item == null) return false;
        HideSheet();
        ShowResource(item, item.Name + "." + ResType.Extension(item.Type));
        return OpenSheet();
    }

    /// <summary>The creature or item the property panel shows whole: one placed in the area, or a blueprint of the module.</summary>
    (GffStruct Node, bool Placed, ErfItem? Item)? SheetTarget()
    {
        if (_module == null || _shownNode is not { } node || SheetKindOf(node) == ' ') return null;
        if (_selectedObject != null && ReferenceEquals(_selectedObject.Node, node)) return (node, true, null);
        var item = _module.Archive.Items.FirstOrDefault(i => (i.Type == EncounterEdit.Utc || i.Type == Uti || i.Type == Utd || i.Type == Utp || i.Type == Ifo || i.Type == Are || i.Type == 2032 || i.Type == 2035 || i.Type == 2058) && _module.Opened(i) is { } doc && ReferenceEquals(doc.Root, node));
        return item == null ? null : (node, false, item);
    }

    static char SheetKindOf(GffStruct node) => CreatureEdit.IsCreature(node) ? 'c' : ItemEdit.IsItem(node) ? 'i' : FixtureEdit.IsDoor(node) ? 'd' : FixtureEdit.IsPlaceable(node) ? 'p'
        : PlaceEdit.IsModule(node) ? 'm' : PlaceEdit.IsArea(node) ? 'a'
        : MarkerEdit.IsTrigger(node) ? 't' : MarkerEdit.IsSound(node) ? 's' : MarkerEdit.IsWaypoint(node) ? 'w' : ' ';
    SheetField[] SheetFields => _sheetKind switch { 'c' => CreatureEdit.Fields, 'i' => _sheet is { } item ? ItemEdit.FieldsOf(item) : ItemEdit.Fields, 'd' => FixtureEdit.DoorFields, 'm' => PlaceEdit.ModuleFields,
        't' => MarkerEdit.TriggerFields, 's' => MarkerEdit.SoundFields, 'w' => MarkerEdit.WaypointFields,
        'a' => _sheetSound == null ? PlaceEdit.AreaFields : [.. PlaceEdit.AreaFields, .. PlaceEdit.SoundFields], _ => FixtureEdit.PlaceableFields };

    /// <summary>The struct a box changes: the area's .git for its music and sounds, else what the sheet shows.</summary>
    GffStruct SheetNode(SheetField f) => _sheetSound != null && PlaceEdit.IsSound(f) ? _sheetSound : _sheet!;

    bool SheetOpenToChange => _module != null && !_readOnly && !_saving && _sheetPanel.Visible && _sheet != null;

    void RefreshSheetTools()
    {
        if (_openSheet == null || _sheetPanel == null) return; // the screen is still being built
        _openSheet.Disabled = _sheetPanel.Visible || SheetTarget() == null;
        if (_openModule != null) _openModule.Disabled = _module == null || _module.Archive.Find("module", Ifo) == null;
        if (_openAreaSheet != null) _openAreaSheet.Disabled = _module == null || _area?.Are == null;
        bool open = SheetOpenToChange;
        var (kind, _) = ChosenSheetRow();
        _addClass.Visible = _classLevel.Visible = _addFeat.Visible = _skillRank.Visible = _sheetCreature;
        _addProperty.Visible = _changeProperty.Visible = _sheetIsItem;
        _addSpell.Visible = _addAbility.Visible = _sheetCreature;
        _addSpell.Disabled = _addAbility.Disabled = !open;
        _changeProperty.Disabled = !open || kind != 'p';
        _removeSheetRow.Visible = _sheetList.Visible = true;
        _addHak.Visible = _raiseHak.Visible = _editTlk.Visible = _sheetKind == 'm';
        _editTlk.Disabled = !open;
        _wear.Visible = _dropped.Visible = _sheetCreature;
        _addHeld.Visible = _sheetCreature || _sheetKind == 'p' || _sheetIsItem && _sheet != null && IsBag(_sheet);
        _openHeld.Visible = _sheetCreature || _sheetKind == 'p' || _sheetIsItem;
        _openHeld.Disabled = !open || kind is not ('e' or 'v');
        _applySheet.Disabled = _setVariable.Disabled = _addClass.Disabled = _addFeat.Disabled = _skillRank.Disabled = _addProperty.Disabled = _wear.Disabled = _addHeld.Disabled = _addHak.Disabled = !open;
        _raiseHak.Disabled = !open || kind != 'h';
        _dropped.Disabled = !open || kind != 'v';
        _classLevel.Disabled = !open || kind != 'c';
        _removeSheetRow.Disabled = !open || kind == ' ' || kind == 'c' && CreatureEdit.ClassesOf(_sheet!).Count < 2;
    }

    // ---- the game's tables ----

    /// <summary>The rows of one of the game's tables that have a name or a label, in the table's order.</summary>
    List<(int Row, string Name)> TableRows(string table, string nameColumn = "Name")
    {
        if (table.Length == 0) return [];
        string key = table + "|" + nameColumn;
        if (_tableRows.TryGetValue(key, out var had)) return had;
        return _tableRows[key] = Stage.Read(rm =>
        {
            var t = rm.TwoDA(table);
            var all = new List<(int Row, string Name)>();
            int named = t.ColumnIndex(nameColumn), label = t.ColumnIndex("Label");
            if (label < 0) label = t.ColumnIndex("Lable"); // as iprp_paramtable.2da spells it
            for (int row = 0; row < t.RowCount; row++)
            {
                string text = named >= 0 ? t.Get(row, named) : "";
                // A column of talk-table numbers, or of names as they are (portraits.2da BaseResRef).
                string name = uint.TryParse(text, out uint strRef) ? rm.TlkString(strRef) ?? "" : text == "****" ? "" : text;
                if (name.Length == 0 && label >= 0) name = t.Get(row, label);
                if (name.Length > 0) all.Add((row, name.ReplaceLineEndings(" ").Trim()));
            }
            return all;
        }) ?? [];
    }

    /// <summary>The name a row of a table shows; the row's number when the table does not name it.</summary>
    string TableName(string table, int row, string nameColumn = "Name")
    {
        foreach (var (r, name) in TableRows(table, nameColumn)) if (r == row) return name;
        return F("(row {0})", row);
    }

    string Cell(string table, int row, string column) => table.Length == 0 || row < 0 ? "" : Stage.Read(rm =>
    {
        var t = rm.TwoDA(table);
        return t.ColumnIndex(column) < 0 ? "" : t.Get(row, column);
    }) ?? "";

    /// <summary>A cell for the reckoning of hit points, challenge rating and price; "#3" is the fourth column.</summary>
    string ReckonCell(string table, int row, string column) => table.Length == 0 || row < 0 ? "" : Stage.Read(rm =>
    {
        var t = rm.TwoDA(table);
        if (row >= t.RowCount) return "";
        if (column.StartsWith('#')) return int.TryParse(column.AsSpan(1), out int n) && n >= 0 && n < t.Columns.Length ? t.Get(row, n) : "";
        return t.ColumnIndex(column) < 0 || t.IsEmpty(row, column) ? "" : t.Get(row, column);
    }) ?? "";

    /// <summary>The change, then the hit points, challenge rating or price that follow from it.</summary>
    IEditCommand Reckoned(IEditCommand change, GffStruct node, IReadOnlyCollection<string>? keep = null) => ReckonCommand.After(change, node, ReckonCell, keep);

    /// <summary>Fields of the sheet a change of which changes what is reckoned.</summary>
    static readonly HashSet<string> ReckonedFrom = ["Con", "Race", "BaseItem", "AddCost", "StackSize", "ArmorPart_Torso"];

    int CellRow(string table, int row, string column) => int.TryParse(Cell(table, row, column), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : -1;

    /// <summary>A list to choose a row of a table from, under a box that narrows it.</summary>
    sealed class Chooser
    {
        public int Row = -1;
        public Action<List<(int Row, string Name)>> Set = null!;
    }

    Chooser ChoiceList(EditorForm form, string label, List<(int Row, string Name)> all, Action chosen, int now = -1, int height = 168)
    {
        var chooser = new Chooser { Row = now };
        var filter = form.Row(label, new LineEdit { PlaceholderText = T("type part of the name"), AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        var list = form.Row("Choose", new ItemList { CustomMinimumSize = new Vector2(280, height), AutoTranslateMode = AutoTranslateModeEnum.Disabled, AllowReselect = true });
        list.AddThemeFontSizeOverride("font_size", 14);
        var shown = new List<int>();
        void Fill()
        {
            string typed = filter.Text.Trim();
            list.Clear();
            shown.Clear();
            foreach (var (row, name) in all)
            {
                if (typed.Length > 0 && !name.Contains(typed, StringComparison.OrdinalIgnoreCase)) continue;
                if (shown.Count == PickLimit) { list.AddItem(F("… more: type more of the name"), null, false); break; }
                shown.Add(row);
                int at = list.AddItem(name + "  ·  " + row.ToString(CultureInfo.InvariantCulture));
                if (row == chooser.Row) list.Select(at);
            }
        }
        filter.TextChanged += _ => Fill();
        list.ItemSelected += at =>
        {
            if (at < 0 || at >= shown.Count) return;
            chooser.Row = shown[(int)at];
            chosen();
        };
        chooser.Set = to => { all = to; chooser.Row = -1; filter.Text = ""; Fill(); };
        Fill();
        return chooser;
    }

    // ---- showing a sheet ----

    /// <summary>Shows the sheet of the creature or item whose fields the property panel shows. False when it shows neither.</summary>
    bool OpenSheet()
    {
        if (SheetTarget() is not { } target) return false;
        string title = _shownTitle;
        HideScript();
        HideDialog();
        _sheetUp.Clear();
        _sheet = target.Node;
        _sheetKind = SheetKindOf(target.Node);
        _sheetPlaced = target.Placed;
        _sheetItem = target.Item;
        _sheetSound = null;
        if (_sheetKind == 'a' && _index?.Areas.FirstOrDefault(a => ReferenceEquals(a.Are, target.Item)) is { Git: { } git })
            try { _sheetSound = PlaceEdit.SoundOf(_module!.Gff(git).Root); } catch (Exception) { }
        _sheetTitle = title;
        _sheetPanel.Visible = true;
        _sheetKicker.Text = _sheetKind switch { 'c' => "CREATURE", 'i' => "ITEM", 'd' => "DOOR", 'm' => "MODULE", 'a' => "AREA", 't' => "TRIGGER", 's' => "SOUND", 'w' => "WAYPOINT", _ => "PLACEABLE" };
        _sheetName.Text = title;
        _sheetAt = (' ', -1);
        FillSheet();
        _sheetList.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideSheet()
    {
        if (_sheetPanel == null || !_sheetPanel.Visible) return;
        _sheetPanel.Visible = false;
        _sheetUp.Clear();
        _sheet = null;
        _sheetSound = null;
        _sheetItem = null;
        _sheetRows.Clear();
        _sheetBoxes.Clear();
        RefreshSheetTools();
        _view.GrabFocus();
    }

    string SheetText(GffLocString loc) => _module!.Text(loc, id => Stage.Read(rm => rm.TlkString(id)));

    /// <summary>Builds the boxes and the rows anew from the creature or item.</summary>
    void FillSheet()
    {
        if (_module == null || _sheet is not { } node) return;
        _fillingSheet = true;
        bool open = SheetOpenToChange;
        foreach (var child in _sheetGrid.GetChildren()) { _sheetGrid.RemoveChild(child); child.QueueFree(); }
        foreach (var child in _sheetTicks.GetChildren()) { _sheetTicks.RemoveChild(child); child.QueueFree(); }
        _sheetBoxes.Clear();
        foreach (var f in SheetFields)
        {
            string was = SheetEdit.Shown(SheetNode(f), f, _module.Text, SheetText);
            if (f.Kind == SheetKind.Flag)
            {
                var tick = new CheckBox { Text = T(f.Label), TooltipText = T(f.Tip), FocusMode = FocusModeEnum.None, ButtonPressed = was != "0", Disabled = !open };
                tick.AddThemeFontSizeOverride("font_size", 14);
                _sheetTicks.AddChild(tick);
                _sheetBoxes.Add((f, () => tick.ButtonPressed ? "1" : "0", was == "0" ? "0" : "1", v => tick.ButtonPressed = v != "0"));
                continue;
            }
            var name = Ui.Text(f.Label, Ui.TextStyle.Small, Palette.TextSecondary);
            name.TooltipText = T(f.Tip);
            name.MouseFilter = MouseFilterEnum.Stop;
            _sheetGrid.AddChild(name);
            if (f.Kind == SheetKind.Choice)
            {
                int row = int.Parse(was, CultureInfo.InvariantCulture);
                var pick = new Button { AutoTranslateMode = AutoTranslateModeEnum.Disabled, TooltipText = T(f.Tip), SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Left,
                    ClipText = true, FocusMode = FocusModeEnum.None, Disabled = !open, CustomMinimumSize = new Vector2(96, 0) };
                pick.AddThemeFontSizeOverride("font_size", 14);
                void Say() => pick.Text = TableName(f.Table, row, f.NameColumn);
                pick.Pressed += () => ChooseSheetRow(f, row, to => { row = to; Say(); });
                Say();
                _sheetGrid.AddChild(pick);
                _sheetBoxes.Add((f, () => row.ToString(CultureInfo.InvariantCulture), was, v => { row = int.Parse(v, CultureInfo.InvariantCulture); Say(); }));
                continue;
            }
            if (f.Field.EndsWith("Description", StringComparison.Ordinal))
            {
                // A description runs over several lines, as the game shows it.
                var lines = new TextEdit { Text = was, Editable = open, TooltipText = T(f.Tip), SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                    CustomMinimumSize = new Vector2(96, 96), WrapMode = TextEdit.LineWrappingMode.Boundary };
                lines.AddThemeFontSizeOverride("font_size", 14);
                _sheetGrid.AddChild(lines);
                _sheetBoxes.Add((f, () => lines.Text, was, v => lines.Text = v));
                continue;
            }
            var box = new LineEdit { Text = was, Editable = open, TooltipText = T(f.Tip), SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                CustomMinimumSize = new Vector2(96, 0), MaxLength = f.Kind == SheetKind.ResRef ? 16 : 0 };
            box.AddThemeFontSizeOverride("font_size", 14);
            box.TextSubmitted += _ => ApplySheet();
            _sheetGrid.AddChild(box);
            _sheetBoxes.Add((f, () => box.Text, was, v => box.Text = v));
        }

        _sheetList.Clear();
        _sheetRows.Clear();
        var hidden = _sheetList.CreateItem();
        TreeItem? chosen = null;
        TreeItem Part(string title)
        {
            var part = _sheetList.CreateItem(hidden);
            part.SetText(0, T(title));
            part.SetCustomColor(0, Palette.TextSecondary);
            part.SetSelectable(0, false);
            part.SetSelectable(1, false);
            return part;
        }
        void Line(TreeItem under, char kind, int index, string text, string more)
        {
            var row = _sheetList.CreateItem(under);
            row.SetText(0, text);
            row.SetText(1, more);
            row.SetCustomColor(1, Palette.TextMuted);
            _sheetRows[row.GetInstanceId()] = (kind, index);
            if (_sheetAt == (kind, index)) chosen = row;
        }
        if (_sheetCreature)
        {
            var classes = CreatureEdit.ClassesOf(node);
            var part = Part("Classes");
            for (int i = 0; i < classes.Count; i++)
                Line(part, 'c', i, TableName("classes", CreatureEdit.ClassOf(classes[i])), F("level {0}", CreatureEdit.LevelOf(classes[i])));
            var feats = CreatureEdit.FeatsOf(node);
            part = Part("Feats");
            for (int i = 0; i < feats.Count; i++) Line(part, 'f', i, TableName("feat", CreatureEdit.FeatOf(feats[i]), "FEAT"), "");
            part = Part("Skills");
            int skilled = 0;
            foreach (var (row, name) in TableRows("skills"))
                if (CreatureEdit.Rank(node, row) is > 0 and var rank) { Line(part, 's', row, name, F("{0} ranks", rank)); skilled++; }
            part = Part("Spells");
            foreach (var k in SpellEdit.Spells(node))
                Line(part, 'k', SpellEdit.Code(k), TableName("spells", k.Spell),
                    TableName("classes", CreatureEdit.ClassOf(classes[k.Class])) + "  ·  " + F("level {0}", k.Level) + "  ·  " + T(k.Memorized ? "ready" : "known"));
            var abilities = SpellEdit.AbilitiesOf(node);
            part = Part("Special abilities");
            for (int i = 0; i < abilities.Count; i++)
                Line(part, 'a', i, TableName("spells", (int)abilities[i].GetUInt("Spell")), F("caster level {0}", (int)abilities[i].GetUInt("SpellCasterLevel")));
            part = Part("Worn");
            foreach (var e in HoldEdit.WornOf(node)) Line(part, 'e', (int)e.Id, HeldText(e), T(HoldEdit.SlotName(e.Id) is { Length: > 0 } slot ? slot : "(unknown slot)"));
            var carried = HoldEdit.CarriedOf(node);
            part = Part("Carried");
            for (int i = 0; i < carried.Count; i++) Line(part, 'v', i, HeldText(carried[i]), carried[i].GetUInt("Dropable") != 0 ? T("left at death") : "");
            var saves = Reckon.Saves(node, ReckonCell);
            _sheetState.Text = F("level {0}", classes.Sum(CreatureEdit.LevelOf)) + "  ·  " + F("saves {0}/{1}/{2}", saves.Fortitude, saves.Reflex, saves.Will) + "  ·  " + F("{0} feats", feats.Count) + "  ·  " + F("{0} skills with ranks", skilled) + "  ·  " + F("{0} items", HoldEdit.WornOf(node).Count + carried.Count);
        }
        else if (_sheetKind == 'p')
        {
            var held = HoldEdit.CarriedOf(node);
            var part = Part("Contents");
            for (int i = 0; i < held.Count; i++) Line(part, 'v', i, HeldText(held[i]), "");
            _sheetState.Text = F("{0} items", held.Count);
        }
        else if (_sheetKind == 'm')
        {
            var haks = ModuleTools.HaksOf(node);
            var part = Part("Haks");
            for (int i = 0; i < haks.Count; i++)
            {
                string hak = ModuleTools.HakName(haks[i]);
                Line(part, 'h', i, hak, File.Exists(Paths.Hak(hak)) ? "" : T("not found"));
            }
            _sheetState.Text = F("{0} haks", haks.Count);
        }
        else if (!_sheetIsItem) _sheetState.Text = "";
        else if (_sheetIsItem)
        {
            if (IsBag(node))
            {
                var inside = HoldEdit.CarriedOf(node);
                var bag = Part("Contents");
                for (int i = 0; i < inside.Count; i++) Line(bag, 'v', i, HeldText(inside[i]), "");
            }
            var list = ItemEdit.PropertiesOf(node);
            var part = Part("Item properties");
            for (int i = 0; i < list.Count; i++)
            {
                var (what, more) = PropertyText(ItemEdit.Read(list[i]));
                Line(part, 'p', i, what, more);
            }
            _sheetState.Text = F("{0} properties", list.Count);
        }
        var vars = VarEdit.Of(node);
        var varPart = Part("Variables");
        for (int i = 0; i < vars.Count; i++)
        {
            var v = VarEdit.Read(vars[i], _module!.Text);
            Line(varPart, 'l', i, v.Name, VarEdit.TypeName(v.Type) + "  ·  " + v.Value);
        }
        if (vars.Count > 0) _sheetState.Text += (_sheetState.Text.Length > 0 ? "  ·  " : "") + F("{0} variables", vars.Count);
        if (chosen != null)
        {
            chosen.Select(0);
            _sheetList.ScrollToItem(chosen);
        }
        _fillingSheet = false;
        RefreshSheetPreview();
        RefreshSheetTools();
    }

    CreaturePreview _sheetPreview = null!;

    /// <summary>Shows the creature, or the item worn, beside the sheet; built again only when the look changes.</summary>
    /// <summary>Development: the figure beside the sheet, to be turned with the mouse.</summary>
    public CreaturePreview DevSheetFigure => _sheetPreview;

    void RefreshSheetPreview()
    {
        var look = _sheet is { } node && (_sheetCreature || _sheetIsItem) ? Stage.SheetLook(node, _sheetIsItem) : null;
        _sheetPreview.Visible = look != null;
        if (look == null) return;
        _sheetPreview.Content ??= Stage.Content;
        if (_sheetPreview.Shown is { } was && EditorStage.Fingerprint(was) == EditorStage.Fingerprint(look)) return;
        _sheetPreview.Show(look);
    }

    /// <summary>For the capture: whether the sheet shows a figure, and of which look.</summary>
    public string DevSheetPreview => _sheetPreview.Visible && _sheetPreview.Shown is { } a ? $"type {a.Type}, worn {a.Equipment.Count}, torso {(a.Equipment.FirstOrDefault()?.ArmorParts is { Length: > 2 } p ? p[2] : -1)}" : "none";

    /// <summary>What a property is and how much, as the game's tables name it.</summary>
    (string What, string More) PropertyText(ItemEdit.Property p)
    {
        string what = TableName("itempropdef", p.Type);
        string sub = Cell("itempropdef", p.Type, "SubTypeResRef");
        if (sub.Length > 0) what += ": " + TableName(sub, p.Subtype);
        string cost = p.CostTable == 255 ? "" : Cell("iprp_costtable", p.CostTable, "Name");
        string more = cost.Length > 0 && !cost.Equals("iprp_base1", StringComparison.OrdinalIgnoreCase) ? TableName(cost, p.CostValue) : "";
        string param = p.Param == 255 ? "" : Cell("iprp_paramtable", p.Param, "TableResRef");
        if (param.Length > 0) more += (more.Length > 0 ? "  ·  " : "") + TableName(param, p.ParamValue);
        return (what, more);
    }

    (char Kind, int Index) ChosenSheetRow() =>
        _sheetPanel.Visible && _sheetList.GetSelected() is { } item && _sheetRows.TryGetValue(item.GetInstanceId(), out var at) ? at : (' ', -1);

    void SheetRowChosen()
    {
        _sheetAt = ChosenSheetRow();
        RefreshSheetTools();
    }

    // ---- changes ----

    /// <summary>A form to choose another row of a box's table.</summary>
    void ChooseSheetRow(SheetField f, int now, Action<int> take)
    {
        if (!SheetOpenToChange) return;
        var form = _form = EditorForm.Show(this, f.Label, "Choose");
        Chooser chooser = null!;
        chooser = ChoiceList(form, f.Label, TableRows(f.Table, f.NameColumn), () => form.Note(TableName(f.Table, chooser.Row, f.NameColumn)), now, 300);
        form.Note(F("Now: {0}. Apply on the sheet stores the choice.", TableName(f.Table, now, f.NameColumn)));
        form.Accept = () =>
        {
            if (chooser.Row < 0) return T("Choose one from the list.");
            take(chooser.Row);
            return null;
        };
    }

    /// <summary>Puts the boxes into the creature or item, as one change.</summary>
    void ApplySheet()
    {
        if (!SheetOpenToChange || _sheet is not { } node) return;
        var parts = new List<IEditCommand>();
        string label = _sheetKind switch { 'c' => "Change creature", 'i' => "Change item", 'd' => "Change door", 'm' => "Change module", 'a' => "Change area", 't' => "Change trigger", 's' => "Change sound", 'w' => "Change waypoint", _ => "Change placeable" };
        var typedFields = new List<string>();
        foreach (var (f, typed, was, _) in _sheetBoxes)
        {
            try
            {
                if (SheetEdit.Change(SheetNode(f), f, typed(), was, _module!.TextEncoding, _module.Text, BlueprintNew.Language(_module), label) is { } change) { parts.Add(change); typedFields.Add(f.Field); }
            }
            catch (FieldEditException e) { _status.Text = T(f.Label) + ": " + F(e.Format, e.Args); return; }
            catch (EncoderFallbackException) { _status.Text = T(f.Label) + ": " + F("{0} cannot hold this text.", EncodingName(_module!.TextEncoding)); return; }
        }
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the sheet already holds this."); return; }
        IEditCommand whole = new CompositeCommand(label, parts);
        if ((_sheetCreature || _sheetIsItem) && typedFields.Any(ReckonedFrom.Contains)) whole = Reckoned(whole, node, typedFields);
        _history.Do(whole);
        if (_sheetKind == 'a') RebuildIndex(); // the list of areas shows the new name
        _status.Text = F(_sheetKind switch { 'c' => "Creature changed: {0} fields. Not saved yet.", 'i' => "Item changed: {0} fields. Not saved yet.", 'd' => "Door changed: {0} fields. Not saved yet.",
            'm' => "Module changed: {0} fields. Not saved yet.", 'a' => "Area changed: {0} fields. Not saved yet.",
            't' => "Trigger changed: {0} fields. Not saved yet.", 's' => "Sound changed: {0} fields. Not saved yet.", 'w' => "Waypoint changed: {0} fields. Not saved yet.", _ => "Placeable changed: {0} fields. Not saved yet." }, parts.Count);
    }

    bool SheetStill(GffStruct node) => SheetOpenToChange && ReferenceEquals(_sheet, node);

    void AddSheetClass()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        var form = _form = EditorForm.Show(this, "Add class", "Add");
        var cls = ChoiceList(form, "Class", TableRows("classes"), () => { });
        var level = form.Number("Level", 1, 60, 1);
        form.Note(T("Choose a class the creature has no levels of."));
        form.Accept = () =>
        {
            if (!SheetStill(creature)) return T("The sheet is no longer shown.");
            if (cls.Row < 0) return T("Choose one from the list.");
            if (CreatureEdit.AddClass(creature, cls.Row, (int)level.Value, "Add class") is not { } command) return T("The creature has levels of this class already.");
            _sheetAt = ('c', CreatureEdit.ClassesOf(creature).Count);
            int given = DoWithFeats(command, creature);
            _status.Text = F("{0} added. Not saved yet.", TableName("classes", cls.Row)) + Given(given);
            return null;
        };
    }

    void ChangeClassLevel()
    {
        var (kind, at) = ChosenSheetRow();
        if (!SheetOpenToChange || kind != 'c' || _sheet is not { } creature) return;
        var entry = CreatureEdit.ClassesOf(creature)[at];
        var form = _form = EditorForm.Show(this, "Class level", "Apply");
        var level = form.Number("Level", 1, 60, Math.Clamp(CreatureEdit.LevelOf(entry), 1, 60));
        form.Note(TableName("classes", CreatureEdit.ClassOf(entry)));
        form.Accept = () =>
        {
            int now = CreatureEdit.ClassesOf(creature).IndexOf(entry);
            if (!SheetStill(creature) || now < 0) return T("The sheet is no longer shown.");
            if (CreatureEdit.SetLevel(creature, now, (int)level.Value, "Change class level") is not { } command) return null;
            _sheetAt = ('c', now);
            int given = DoWithFeats(command, creature);
            _status.Text = F("Level {0} now. Not saved yet.", (int)level.Value) + Given(given);
            return null;
        };
    }

    /// <summary>
    /// A change of classes as one step with what follows from it: the feats the new levels
    /// give by themselves, then hit points and challenge rating. The number of feats given.
    /// </summary>
    int DoWithFeats(IEditCommand command, GffStruct creature)
    {
        command.Do();
        var feats = Reckon.GrantedFeats(creature, ReckonCell);
        command.Undo();
        var parts = new List<IEditCommand> { command };
        // Each feat is added after the ones before it, so the list grows one entry at a time.
        var adding = new FeatsAdded(creature, feats, command.Label);
        if (feats.Count > 0) parts.Add(adding);
        _history.Do(Reckoned(new CompositeCommand(command.Label, parts), creature));
        return feats.Count;
    }

    string Given(int feats) => feats > 0 ? " " + F("{0} feats the class levels give were added.", feats) : "";

    /// <summary>Adds feats to a creature, and takes the same ones away on Undo.</summary>
    sealed class FeatsAdded(GffStruct creature, List<int> feats, string label) : IEditCommand
    {
        readonly List<IEditCommand> _done = [];
        public string Label => label;
        public void Do()
        {
            _done.Clear();
            foreach (int feat in feats)
                if (CreatureEdit.AddFeat(creature, feat, label) is { } add) { add.Do(); _done.Add(add); }
        }
        public void Undo()
        {
            for (int i = _done.Count - 1; i >= 0; i--) _done[i].Undo();
            _done.Clear();
        }
    }

    void AddSheetFeat()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        var form = _form = EditorForm.Show(this, "Add feat", "Add");
        var feat = ChoiceList(form, "Feat", TableRows("feat", "FEAT"), () => { }, -1, 300);
        form.Note(T("Type part of a feat's name, then choose it."));
        form.Accept = () =>
        {
            if (!SheetStill(creature)) return T("The sheet is no longer shown.");
            if (feat.Row < 0) return T("Choose one from the list.");
            if (CreatureEdit.AddFeat(creature, feat.Row, "Add feat") is not { } command) return T("The creature has this feat already.");
            _sheetAt = ('f', CreatureEdit.FeatsOf(creature).Count);
            _history.Do(command);
            _status.Text = F("{0} added. Not saved yet.", TableName("feat", feat.Row, "FEAT"));
            return null;
        };
    }

    void AddSheetSpell()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        var form = _form = EditorForm.Show(this, "Add spell", "Add");
        var cls = form.Row("Class", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        var classes = CreatureEdit.ClassesOf(creature);
        for (int i = 0; i < classes.Count; i++) cls.AddItem(TableName("classes", CreatureEdit.ClassOf(classes[i])), i);
        var level = form.Number("Spell level", 0, 9, 1);
        var ready = form.Row("List", new CheckBox { Text = T("Ready (memorized), not only known"), FocusMode = FocusModeEnum.None });
        var spell = ChoiceList(form, "Spell", TableRows("spells"), () => { }, -1, 260);
        form.Note(T("Type part of a spell's name, then choose it."));
        form.Accept = () =>
        {
            if (!SheetStill(creature)) return T("The sheet is no longer shown.");
            if (spell.Row < 0) return T("Choose one from the list.");
            if (SpellEdit.AddSpell(creature, Math.Max(cls.Selected, 0), (int)level.Value, spell.Row, ready.ButtonPressed, 0, "Add spell") is not { } command)
                return T("The class knows this spell at this level already.");
            _history.Do(command);
            _status.Text = F("{0} added. Not saved yet.", TableName("spells", spell.Row));
            return null;
        };
    }

    void AddSheetAbility()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        var form = _form = EditorForm.Show(this, "Special ability", "Add");
        var spell = ChoiceList(form, "Spell", TableRows("spells"), () => { }, -1, 260);
        var level = form.Number("Caster level", 1, 60, Math.Max(1, CreatureEdit.ClassesOf(creature).Sum(CreatureEdit.LevelOf)));
        form.Note(T("The creature casts it as if it were a caster of this level, once for each time it is in the list."));
        form.Accept = () =>
        {
            if (!SheetStill(creature)) return T("The sheet is no longer shown.");
            if (spell.Row < 0) return T("Choose one from the list.");
            if (SpellEdit.AddAbility(creature, spell.Row, (int)level.Value, "Add special ability") is not { } command) return null;
            _sheetAt = ('a', SpellEdit.AbilitiesOf(creature).Count);
            _history.Do(command);
            _status.Text = F("{0} added. Not saved yet.", TableName("spells", spell.Row));
            return null;
        };
    }

    void ChangeSkillRank()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        var (kind, at) = ChosenSheetRow();
        var form = _form = EditorForm.Show(this, "Skill ranks", "Apply");
        SpinBox ranks = null!;
        Chooser skill = null!;
        skill = ChoiceList(form, "Skill", TableRows("skills"), () => ranks.Value = CreatureEdit.Rank(creature, skill.Row), kind == 's' ? at : -1);
        ranks = form.Number("Ranks", 0, 255, kind == 's' ? CreatureEdit.Rank(creature, at) : 0);
        form.Note(T("Ranks, before what the ability and feats add. 0 takes the skill off the list."));
        form.Accept = () =>
        {
            if (!SheetStill(creature)) return T("The sheet is no longer shown.");
            if (skill.Row < 0) return T("Choose one from the list.");
            if (CreatureEdit.SetRank(creature, skill.Row, (int)ranks.Value, "Change skill ranks") is not { } command) return null;
            _sheetAt = ('s', skill.Row);
            _history.Do(command);
            _status.Text = F("{0}: {1} ranks now. Not saved yet.", TableName("skills", skill.Row), (int)ranks.Value);
            return null;
        };
    }

    void AddItemProperty(bool change = false)
    {
        if (!SheetOpenToChange || !_sheetIsItem || _sheet is not { } item) return;
        var (rowKind, rowAt) = ChosenSheetRow();
        if (change && (rowKind != 'p' || rowAt >= ItemEdit.PropertiesOf(item).Count)) return;
        var had = change ? ItemEdit.Read(ItemEdit.PropertiesOf(item)[rowAt]) : (ItemEdit.Property?)null;
        var form = _form = EditorForm.Show(this, change ? "Change property" : "Add property", change ? "Apply" : "Add");
        Chooser type = null!, sub = null!;
        OptionButton cost = null!, param = null!;
        string subTable = "", costTable = "", paramTable = "";
        int costIndex = 255, paramIndex = 255;
        void FillOptions(OptionButton into, string table)
        {
            into.Clear();
            foreach (var (row, name) in TableRows(table)) into.AddItem(name, row);
            into.Disabled = into.ItemCount == 0;
            if (into.ItemCount > 0) into.Selected = into.ItemCount > 1 && into.GetItemId(0) == 0 ? 1 : 0; // row 0 of the cost tables is "random"
        }
        void ParamOf(int index)
        {
            paramIndex = index < 0 ? 255 : index;
            paramTable = index < 0 ? "" : Cell("iprp_paramtable", index, "TableResRef");
            FillOptions(param, paramTable);
        }
        void Say()
        {
            if (type.Row < 0) { form.Note(T("Choose what the property is.")); return; }
            if (subTable.Length > 0 && sub.Row < 0) { form.Note(T("Choose what the property is of, in the second list.")); return; }
            var (what, more) = PropertyText(Chosen());
            form.Note(what + (more.Length > 0 ? "  ·  " + more : ""));
        }
        ItemEdit.Property Chosen() => new(type.Row, subTable.Length > 0 ? Math.Max(sub.Row, 0) : 0, costIndex,
            cost.ItemCount > 0 ? cost.GetItemId(cost.Selected) : 0, paramIndex, param.ItemCount > 0 ? param.GetItemId(param.Selected) : 0);
        int baseItem = (int)item.GetUInt("BaseItem");
        type = ChoiceList(form, "Property", TableRows("itempropdef").Where(r => Reckon.PropertyFits(baseItem, r.Row, ReckonCell)).ToList(), () =>
        {
            subTable = Cell("itempropdef", type.Row, "SubTypeResRef");
            sub.Set(TableRows(subTable));
            int c = CellRow("itempropdef", type.Row, "CostTableResRef");
            costIndex = c < 0 ? 255 : c;
            costTable = c < 0 ? "" : Cell("iprp_costtable", c, "Name");
            FillOptions(cost, costTable.Equals("iprp_base1", StringComparison.OrdinalIgnoreCase) ? "" : costTable);
            ParamOf(CellRow("itempropdef", type.Row, "Param1ResRef"));
            Say();
        }, had?.Type ?? -1, 130);
        sub = ChoiceList(form, "Of", [], () =>
        {
            if (CellRow(subTable, sub.Row, "Param1ResRef") is >= 0 and var own) ParamOf(own); // a subtype with a parameter table of its own
            Say();
        }, -1, 130);
        cost = form.Row("How much", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled, Disabled = true });
        param = form.Row("With", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled, Disabled = true });
        cost.ItemSelected += _ => Say();
        param.ItemSelected += _ => Say();
        if (had is { } was)
        {
            // The form opens on the property as it is: its kind, what of, how much and with what.
            subTable = Cell("itempropdef", was.Type, "SubTypeResRef");
            sub.Set(TableRows(subTable));
            sub.Row = subTable.Length > 0 ? was.Subtype : -1;
            costIndex = was.CostTable;
            costTable = was.CostTable == 255 ? "" : Cell("iprp_costtable", was.CostTable, "Name");
            FillOptions(cost, costTable.Equals("iprp_base1", StringComparison.OrdinalIgnoreCase) ? "" : costTable);
            if (cost.GetItemIndex(was.CostValue) is >= 0 and var c) cost.Selected = c;
            ParamOf(was.Param == 255 ? -1 : was.Param);
            if (param.GetItemIndex(was.ParamValue) is >= 0 and var pv) param.Selected = pv;
        }
        Say();
        form.Accept = () =>
        {
            if (!SheetStill(item)) return T("The sheet is no longer shown.");
            if (type.Row < 0) return T("Choose what the property is.");
            if (subTable.Length > 0 && sub.Row < 0) return T("Choose what the property is of, in the second list.");
            var p = Chosen();
            if (change)
            {
                if (SpellEdit.ChangeProperty(item, rowAt, p, "Change property") is not { } changed) return null;
                _sheetAt = ('p', rowAt);
                _history.Do(Reckoned(changed, item));
                _status.Text = F("{0} put in place. Not saved yet.", PropertyText(p).What);
                return null;
            }
            if (ItemEdit.Add(item, p, "Add property") is not { } command) return T("The item has this very property already.");
            _sheetAt = ('p', ItemEdit.PropertiesOf(item).Count);
            _history.Do(Reckoned(command, item));
            _status.Text = F("{0} added. Not saved yet.", PropertyText(p).What);
            return null;
        };
    }

    /// <summary>A local variable to add, or the chosen one to change.</summary>
    void SetVariable()
    {
        if (!SheetOpenToChange || _sheet is not { } node) return;
        var (kind, at) = ChosenSheetRow();
        var had = kind == 'l' && at < VarEdit.Of(node).Count ? VarEdit.Read(VarEdit.Of(node)[at], _module!.Text) : (VarEdit.Variable?)null;
        var form = _form = EditorForm.Show(this, had == null ? "Add variable" : "Change variable", "Apply");
        var name = form.Row("Name", new LineEdit { Text = had?.Name ?? "", AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        var type = form.Row("Type", new OptionButton());
        foreach (var t in new[] { VarEdit.Int, VarEdit.Float, VarEdit.String }) type.AddItem(VarEdit.TypeName(t), t);
        type.Selected = had is { Type: >= 1 and <= 3 } h ? h.Type - 1 : 0;
        var value = form.Row("Value", new LineEdit { Text = had is { Type: >= 1 and <= 3 } k ? k.Value : "", AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        form.Note(T("A variable of the same name is put in place of."));
        form.Accept = () =>
        {
            if (!SheetStill(node)) return T("The sheet is no longer shown.");
            IEditCommand command;
            try { command = VarEdit.Set(node, name.Text, type.GetItemId(type.Selected), value.Text, t => TextCodec.Encode(t, _module!.TextEncoding), _module!.Text, "Set variable"); }
            catch (FieldEditException e) { return F(e.Format, e.Args); }
            catch (EncoderFallbackException) { return F("{0} cannot hold this text.", EncodingName(_module!.TextEncoding)); }
            _history.Do(command);
            _sheetAt = ('l', VarEdit.IndexOf(node, name.Text.Trim(), _module.Text));
            SyncSheet();
            _status.Text = F("Variable {0} set. Not saved yet.", name.Text.Trim());
            return null;
        };
    }

    void RemoveSheetRow()
    {
        var (kind, at) = ChosenSheetRow();
        if (!SheetOpenToChange || _sheet is not { } node) return;
        var command = kind switch
        {
            'c' => CreatureEdit.RemoveClass(node, at, "Remove class"),
            'f' => CreatureEdit.RemoveFeat(node, at, "Remove feat"),
            's' => CreatureEdit.SetRank(node, at, 0, "Change skill ranks"),
            'p' => ItemEdit.Remove(node, at, "Remove property"),
            'e' => HoldEdit.TakeOff(node, (uint)at, "Take off item"),
            'v' => HoldEdit.Remove(node, at, "Remove item"),
            'h' => ModuleTools.RemoveHak(node, at, "Remove hak"),
            'l' => VarEdit.Remove(node, at, "Remove variable"),
            'k' => SpellEdit.RemoveSpell(node, at, "Remove spell"),
            'a' => SpellEdit.RemoveAbility(node, at, "Remove special ability"),
            _ => null,
        };
        if (command == null) return;
        _history.Do(kind is 'c' or 'p' ? Reckoned(command, node) : command);
        _status.Text = T(kind switch { 'c' => "Class taken away. Not saved yet.", 'f' => "Feat taken away. Not saved yet.", 's' => "Skill set to no ranks. Not saved yet.", 'e' or 'v' => "Item taken away. Not saved yet.", 'h' => "Hak taken off the list. Not saved yet.", 'l' => "Variable taken away. Not saved yet.", 'k' => "Spell taken away. Not saved yet.", 'a' => "Special ability taken away. Not saved yet.", _ => "Property taken away. Not saved yet." });
    }

    // ---- what is worn, carried and held ----

    /// <summary>What a row says of a worn, carried or held item: its name and the blueprint it is or came from.</summary>
    string HeldText(GffStruct entry)
    {
        string resRef = Encoding.Latin1.GetString(HoldEdit.ResRefOf(entry));
        string name;
        if (entry.Find(HoldEdit.WornRes) != null || entry.Find(HoldEdit.CarriedRes) != null)
        {
            if (!_itemsKnown.TryGetValue(resRef, out var known)) _itemsKnown[resRef] = known = ItemBlueprint(resRef, out _);
            name = known?.Name ?? T("(no such item blueprint)");
        }
        else name = ItemName(entry);
        if (name.Length == 0) name = T("(no name)");
        return resRef.Length > 0 ? name + "  ·  " + resRef : name;
    }

    /// <summary>A form that asks for an item blueprint; <paramref name="take"/> gets the entry to put in and the item's name.</summary>
    void AskHeldItem(string title, bool worn, Action<EditorForm> more, Func<GffStruct, string, string?> take)
    {
        if (!SheetOpenToChange || _sheet is not { } holder) return;
        var form = _form = EditorForm.Show(this, title, "Add");
        var name = form.Row("Item blueprint", new LineEdit { PlaceholderText = T("the blueprint's name, as in the list of items"), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16 });
        PickList(form, name, AreaObjectKind.Item, () => Say());
        more(form);
        void Say()
        {
            string typed = name.Text.Trim();
            if (typed.Length == 0) { form.Note(T("Type the name of an item blueprint of the module or of the game.")); return; }
            if (ItemBlueprint(typed, out _) is { } found) form.Note(found.Name.Length > 0 ? found.Name : typed);
            else form.Note(F("Neither the module nor the game has an item blueprint named {0}.", typed), true);
        }
        name.TextChanged += _ => Say();
        Say();
        form.Accept = () =>
        {
            if (!SheetStill(holder)) return T("The sheet is no longer shown.");
            string typed = name.Text.Trim().ToLowerInvariant();
            if (ItemBlueprint(typed, out var root) is not { } found || root == null) return F("Neither the module nor the game has an item blueprint named {0}.", typed);
            byte[] resRef = Encoding.Latin1.GetBytes(typed);
            var entry = HoldEdit.ByBlueprint(holder, _sheetPlaced) ? HoldEdit.Named(resRef, worn) : StoreEdit.Stocked(root, resRef);
            return take(entry, found.Name.Length > 0 ? found.Name : typed);
        };
        name.GrabFocus();
    }

    void WearItem()
    {
        if (!SheetOpenToChange || !_sheetCreature || _sheet is not { } creature) return;
        OptionButton slot = null!;
        AskHeldItem("Wear item", true, form =>
        {
            slot = form.Row("Slot", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
            foreach (var (_, n) in HoldEdit.Slots) slot.AddItem(T(n));
            var (kind, at) = ChosenSheetRow();
            slot.Selected = kind == 'e' ? Math.Max(Array.FindIndex(HoldEdit.Slots, x => x.Slot == (uint)at), 0) : 4; // the right hand
        }, (entry, name) =>
        {
            uint to = HoldEdit.Slots[Math.Max(slot.Selected, 0)].Slot;
            int baseItem = ItemBlueprint(Encoding.Latin1.GetString(HoldEdit.ResRefOf(entry)), out var root) != null && root != null ? (int)root.GetUInt("BaseItem") : -1;
            if (baseItem >= 0 && !SpellEdit.FitsSlot(baseItem, to, ReckonCell)) return F("{0} cannot go in the slot {1}.", name, T(HoldEdit.SlotName(to)));
            if (HoldEdit.Wear(creature, to, entry, "Wear item") is not { } command) return T("There is no such slot.");
            _sheetAt = ('e', (int)to);
            _history.Do(command);
            _status.Text = F("{0} put in the slot {1}. Not saved yet.", name, T(HoldEdit.SlotName(to)));
            if (baseItem >= 0 && SpellEdit.LackingFeats(creature, baseItem, ReckonCell) is { Count: > 0 } lack)
                _status.Text += " " + F("The creature lacks the feat to use it well: {0}.", string.Join(" / ", lack.Select(f => TableName("feat", f, "FEAT"))));
            return null;
        });
    }

    void AddHeldItem()
    {
        if (!SheetOpenToChange || !(_sheetCreature || _sheetKind == 'p' || _sheetIsItem && IsBag(_sheet!)) || _sheet is not { } holder) return;
        CheckBox? dropped = null;
        bool creature = _sheetCreature;
        AskHeldItem("Add item", false, form =>
        {
            if (creature) dropped = form.Row("At death", new CheckBox { Text = T("Left behind"), FocusMode = FocusModeEnum.None, ButtonPressed = true });
        }, (entry, name) =>
        {
            _sheetAt = ('v', HoldEdit.CarriedOf(holder).Count);
            bool closed = FixtureEdit.IsPlaceable(holder) && holder.GetUInt("HasInventory") == 0;
            _history.Do(HoldEdit.Add(holder, entry, dropped?.ButtonPressed, "Add item"));
            _status.Text = F("{0} added. Not saved yet.", name) + (closed ? " " + T("Holds items is ticked, so the placeable opens as a container.") : "");
            return null;
        });
    }

    void ToggleDropped()
    {
        var (kind, at) = ChosenSheetRow();
        if (!SheetOpenToChange || !_sheetCreature || kind != 'v' || _sheet is not { } creature) return;
        bool on = HoldEdit.CarriedOf(creature)[at].GetUInt("Dropable") == 0;
        if (HoldEdit.SetDropped(creature, at, on, "Left at death") is not { } command) return;
        _history.Do(command);
        _status.Text = T(on ? "The item is left behind at death. Not saved yet." : "The item is not left behind at death. Not saved yet.");
    }

    /// <summary>A bag: an item of a kind that holds others (baseitems.2da Container), or one that holds some.</summary>
    bool IsBag(GffStruct item) => HoldEdit.CarriedOf(item).Count > 0 || ReckonCell("baseitems", (int)item.GetUInt("BaseItem"), "Container") == "1";

    /// <summary>
    /// Shows the sheet of the chosen worn, carried or held item. An item kept whole (in a placed
    /// object) is shown where it is, and Back returns to its holder; one named by blueprint
    /// shows the module's blueprint.
    /// </summary>
    void OpenHeldItem()
    {
        var (kind, at) = ChosenSheetRow();
        if (_module == null || !SheetOpenToChange || _sheet is not { } holder || kind is not ('e' or 'v')) return;
        var entry = kind == 'e' ? HoldEdit.WornOf(holder).FirstOrDefault(e => e.Id == (uint)at) : at < HoldEdit.CarriedOf(holder).Count ? HoldEdit.CarriedOf(holder)[at] : null;
        if (entry == null) return;
        if (ItemEdit.IsItem(entry))
        {
            _sheetUp.Push((holder, _sheetKind, _sheetName.Text, (kind, at)));
            _sheet = entry;
            _sheetKind = 'i';
            _sheetKicker.Text = "ITEM";
            _sheetName.Text = HeldText(entry);
            _sheetAt = (' ', -1);
            FillSheet();
            _status.Text = T("The item's sheet: Back shows what holds it again.");
            return;
        }
        string resRef = Encoding.Latin1.GetString(HoldEdit.ResRefOf(entry));
        if (_module.Archive.Find(resRef, Uti) is not { } file) { _status.Text = F("{0} is an item blueprint of the game: open a copy of it in the module to change it.", resRef); return; }
        HideSheet();
        ShowResource(file, resRef + ".uti");
        OpenSheet();
    }

    /// <summary>Back: the holder's sheet when an item it holds is shown, else the area.</summary>
    void SheetBack()
    {
        if (_sheetUp.Count == 0 || !_sheetPanel.Visible) { HideSheet(); return; }
        var (node, kind, title, at) = _sheetUp.Pop();
        _sheet = node;
        _sheetKind = kind;
        _sheetKicker.Text = kind switch { 'c' => "CREATURE", 'i' => "ITEM", _ => "PLACEABLE" };
        _sheetName.Text = title;
        _sheetAt = at;
        FillSheet();
    }

    static bool Holds(GffStruct holder, GffStruct item) =>
        HoldEdit.WornOf(holder).Any(e => ReferenceEquals(e, item)) || HoldEdit.CarriedOf(holder).Any(e => ReferenceEquals(e, item));

    // ---- after a change of the history ----

    /// <summary>The creature or item may hold other things now, or be gone: the sheet is built anew.</summary>
    void SyncSheet()
    {
        if (_module == null || !_sheetPanel.Visible || _sheet == null) { RefreshSheetTools(); return; }
        var top = _sheetUp.Count > 0 ? _sheetUp.Last().Node : _sheet;
        bool there = _sheetPlaced ? _selectedObject != null && ReferenceEquals(_selectedObject.Node, top)
            : _sheetItem != null && _module.Archive.Items.Contains(_sheetItem) && _module.Opened(_sheetItem) is { } doc && ReferenceEquals(doc.Root, top);
        if (there && _sheetUp.Count > 0)
        {
            var chain = _sheetUp.Reverse().Select(u => u.Node).Append(_sheet).ToList();
            for (int i = 0; i + 1 < chain.Count && there; i++) there = Holds(chain[i], chain[i + 1]);
        }
        if (!there) { HideSheet(); return; }
        FillSheet();
    }

    // ---- development runs ----

    public bool DevOpenSheet() => OpenSheet();
    public bool DevOpenPlaceSheet(bool module) => OpenPlaceSheet(module);
    /// <summary>The file name of the module's first resource of a type; for items, the first that has properties.</summary>
    public string DevFirstFile(ushort type)
    {
        if (_module == null) return "";
        foreach (var item in _module.Archive.Items.Where(i => i.Type == type).OrderBy(i => i.Name, StringComparer.Ordinal))
        {
            if (type == Uti && ItemEdit.PropertiesOf(_module.Gff(item).Root).Count == 0) continue;
            return item.Name + "." + ResType.Extension(type);
        }
        return "";
    }
    public string DevPropertyFields => _sheet == null || ItemEdit.PropertiesOf(_sheet).LastOrDefault() is not { } last ? "none"
        : last.Id + ": " + string.Join(" ", last.Fields.Select(f => f.Label + ":" + f.Type + "=" + f.Value));
    public void DevHideSheet() => HideSheet();
    /// <summary>Development: a field of the shown sheet's struct as it stands, a float shown as one.</summary>
    public string DevFieldValue(string field) => _sheet?.Find(field) is not { } f ? "-"
        : f.Type == GffType.Float && f.Value is uint bits ? BitConverter.UInt32BitsToSingle(bits).ToString(CultureInfo.InvariantCulture) : f.Value.ToString() ?? "";
    public string DevSheet => !_sheetPanel.Visible || _sheet == null ? "hidden"
        : $"{_sheetKicker.Text} {_sheetName.Text}; {_sheetState.Text}; " + string.Join(" ", _sheetBoxes.Select(b => b.Field.Field + "=" + b.Typed()));
    public string DevSheetRows => string.Join(" | ", _sheetRows.Values.Select(r => r.Kind + r.Index.ToString(CultureInfo.InvariantCulture))) + " :: "
        + (_sheetList.GetRoot() is not { } root ? "" : string.Join(" | ", root.GetChildren().SelectMany(p => p.GetChildren()).Select(r => r.GetText(0) + (r.GetText(1).Length > 0 ? " [" + r.GetText(1) + "]" : ""))));
    public bool DevSheetSet(string field, string value)
    {
        foreach (var box in _sheetBoxes) if (box.Field.Field == field) { box.Set(value); return true; }
        return false;
    }
    public void DevApplySheet() => ApplySheet();
    public bool DevChooseSheetRow(char kind, int index)
    {
        foreach (var (id, at) in _sheetRows)
        {
            if (at != (kind, index) || InstanceFromId(id) is not TreeItem item) continue;
            item.Select(0);
            SheetRowChosen();
            return true;
        }
        return false;
    }
    public void DevSheetDo(string what)
    {
        switch (what)
        {
            case "class": AddSheetClass(); break;
            case "level": ChangeClassLevel(); break;
            case "feat": AddSheetFeat(); break;
            case "skill": ChangeSkillRank(); break;
            case "property": AddItemProperty(); break;
            case "change property": AddItemProperty(true); break;
            case "spell": AddSheetSpell(); break;
            case "ability": AddSheetAbility(); break;
            case "remove": RemoveSheetRow(); break;
            case "wear": WearItem(); break;
            case "hold": AddHeldItem(); break;
            case "dropped": ToggleDropped(); break;
            case "hak": AddHak(); break;
            case "raise": RaiseHak(); break;
            case "open": OpenHeldItem(); break;
            case "back": SheetBack(); break;
            case "variable": SetVariable(); break;
        }
    }
}
