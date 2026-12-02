using System.Globalization;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Aurora.Resources;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A 2DA kept in the module, shown in place of the area as a table: a cell is changed one at a
/// time, a row added after the others (blank or as the chosen one), the last row taken away, or
/// a column added. A table the module lacks is first copied in from the game's.
/// </summary>
public partial class EditorScreen
{
    string? _tableName;
    TableText? _table;
    (int Row, int Column) _tableAt = (-1, -1);
    bool _fillingTable;
    Control _tablePanel = null!;
    Tree _tableTree = null!;
    Label _tableState = null!;
    Button _openTable = null!, _setCell = null!, _addRow = null!, _removeRow = null!, _addColumn = null!, _removeColumn = null!, _renameColumn = null!;

    Control TablePanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _tablePanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);
        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("TABLE", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _tableState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _tableState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _tableState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_tableState);
        var back = Ui.Button("Back to the area", HideTable);
        back.TooltipText = "Shows the area again.";
        Small(back, head);
        col.AddChild(Ui.Text("The module's copy of the table is used in place of the game's. Rows are known by their number, so only the last can go.", Ui.TextStyle.Small, Palette.TextSecondary));
        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _setCell = Ui.Primary("Set cell…", SetCell);
        _setCell.TooltipText = "Enter. Another text for the chosen cell; empty leaves it blank.";
        _addRow = Ui.Ghost("Add row", AddTableRow);
        _addRow.TooltipText = "Insert. A row after the others, as the chosen row is, or blank when none is chosen.";
        _removeRow = Ui.Ghost("Remove last row", RemoveTableRow);
        _removeRow.TooltipText = "Takes the last row away.";
        _addColumn = Ui.Ghost("Add column…", AddTableColumn);
        _addColumn.TooltipText = "A column after the others, blank in every row.";
        _renameColumn = Ui.Ghost("Rename column…", RenameTableColumn);
        _renameColumn.TooltipText = "Another name for the chosen cell's column.";
        _removeColumn = Ui.Ghost("Remove column", RemoveTableColumn);
        _removeColumn.TooltipText = "Takes the chosen cell's column away from every row.";
        foreach (var b in new[] { _setCell, _addRow, _removeRow, _addColumn, _renameColumn, _removeColumn }) Small(b, tools);
        _tableTree = MakeTree(1);
        _tableTree.SelectMode = Tree.SelectModeEnum.Single;
        _tableTree.ColumnTitlesVisible = true;
        _tableTree.ScrollHorizontalEnabled = true;
        _tableTree.ItemSelected += () =>
        {
            if (_fillingTable) return;
            _tableAt = _tableTree.GetSelected() is { } row ? (row.GetMetadata(0).AsInt32(), _tableTree.GetSelectedColumn() - 1) : (-1, -1);
            RefreshTableTools();
        };
        _tableTree.ItemActivated += SetCell;
        _tableTree.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Insert) { AddTableRow(); _tableTree.AcceptEvent(); }
        };
        col.AddChild(_tableTree);
        return panel;
    }

    Button TableTool(Container row) =>
        _openTable = Tool(row, "2DA…", () => AskTable(), "Shows a 2DA table of the module to change it; a table the module lacks is copied in from the game's.");

    bool TableOpenToChange => _module != null && !_readOnly && !_saving && _tablePanel.Visible && _table != null;

    void RefreshTableTools()
    {
        if (_openTable == null || _tablePanel == null) return;
        _openTable.Disabled = _module == null;
        bool open = TableOpenToChange;
        _setCell.Disabled = !open || _tableAt.Row < 0 || _tableAt.Column < 0;
        _addRow.Disabled = !open;
        _removeRow.Disabled = !open || _table!.Rows.Count == 0;
        _addColumn.Disabled = !open;
        _renameColumn.Disabled = !open || _tableAt.Column < 0;
        _removeColumn.Disabled = !open || _tableAt.Column < 0 || _table!.Columns.Count < 2;
    }

    void AskTable()
    {
        if (_module == null) return;
        var form = _form = EditorForm.Show(this, "Open 2DA", "Open");
        var name = form.Row("Table", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16, PlaceholderText = "appearance" });
        var mine = _module.Archive.Items.Where(i => i.Type == TableEdit.TwoDa).Select(i => i.Name).OrderBy(n => n).ToList();
        form.Note(mine.Count > 0 ? F("In the module: {0}", string.Join(", ", mine)) : T("The module has no tables of its own yet."));
        var haks = HakTables();
        if (haks.Count > 0) form.Note(F("From the haks: {0}", string.Join(", ", haks)));
        form.Accept = () => OpenTable(name.Text.Trim().ToLowerInvariant());
        name.GrabFocus();
    }

    /// <summary>Shows the table; copies the game's in first when the module lacks it. Null when shown, else why not.</summary>
    string? OpenTable(string name)
    {
        if (_module == null) return T("No module is open.");
        if (!ModuleTools.IsHakName(name)) return T("A table name is 1 to 16 letters, digits, '_' or '-'.");
        if (_module.Archive.Find(name, TableEdit.TwoDa) == null)
        {
            if (_readOnly) return T("The module has no such table, and it is open only to read.");
            if (Stage.Read(rm => rm.Read(name, TableEdit.TwoDa)) is not { } game) return T("Neither the module nor the game has such a table.");
            _history.Do(new SetResourceCommand(_module, name, TableEdit.TwoDa, game, "Copy table to module"));
            _status.Text = F("Table {0} copied in from the game. Not saved yet.", name);
        }
        HideScript();
        HideDialog();
        _tableName = name;
        _tableAt = (-1, -1);
        if (!ReadTable()) { _tableName = null; return T("The table could not be read."); }
        _tablePanel.Visible = true;
        FillTable();
        _tableTree.GrabFocus();
        return null;
    }

    bool ReadTable()
    {
        if (_module == null || _tableName == null || _module.Archive.Find(_tableName, TableEdit.TwoDa) is not { } item) return false;
        try { _table = TableText.Parse(_module.Archive.Read(item)); }
        catch (IOException) { return false; }
        return true;
    }

    void HideTable()
    {
        if (_tablePanel == null || !_tablePanel.Visible) return;
        _tablePanel.Visible = false;
        _table = null;
        _tableName = null;
        RefreshTableTools();
        _view.GrabFocus();
    }

    void FillTable()
    {
        if (_table is not { } t) return;
        _fillingTable = true;
        _tableTree.Clear();
        _tableTree.Columns = t.Columns.Count + 1;
        _tableTree.SetColumnTitle(0, "#");
        _tableTree.SetColumnCustomMinimumWidth(0, 56);
        _tableTree.SetColumnExpand(0, false);
        for (int c = 0; c < t.Columns.Count; c++)
        {
            _tableTree.SetColumnTitle(c + 1, t.Columns[c]);
            _tableTree.SetColumnCustomMinimumWidth(c + 1, 110);
            _tableTree.SetColumnClipContent(c + 1, true);
        }
        var hidden = _tableTree.CreateItem();
        TreeItem? chosen = null;
        for (int r = 0; r < t.Rows.Count; r++)
        {
            var row = _tableTree.CreateItem(hidden);
            row.SetText(0, r.ToString(CultureInfo.InvariantCulture));
            row.SetCustomColor(0, Palette.TextMuted);
            row.SetMetadata(0, r);
            for (int c = 0; c < t.Columns.Count; c++)
            {
                string v = t.Rows[r][c];
                row.SetText(c + 1, v.Length == 0 ? TableText.Blank : v);
                if (v.Length == 0) row.SetCustomColor(c + 1, Palette.TextMuted);
                row.SetTooltipText(c + 1, t.Columns[c] + " · " + r.ToString(CultureInfo.InvariantCulture));
            }
            if (r == _tableAt.Row) chosen = row;
        }
        if (chosen != null && _tableAt.Column >= 0 && _tableAt.Column < t.Columns.Count) { chosen.Select(_tableAt.Column + 1); _tableTree.ScrollToItem(chosen); }
        else if (chosen == null) _tableAt = (-1, -1);
        _tableState.Text = F("{0}.2da  ·  {1} rows, {2} columns", _tableName!, t.Rows.Count, t.Columns.Count);
        _fillingTable = false;
        RefreshTableTools();
    }

    void SetCell()
    {
        var (r, c) = _tableAt;
        if (!TableOpenToChange || r < 0 || c < 0 || _table is not { } t || _tableName is not { } name) return;
        var form = _form = EditorForm.Show(this, "Set cell", "Apply");
        var text = form.Row(t.Columns[c], new LineEdit { Text = t.Rows[r][c], AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        form.Note(F("Row {0}. Empty leaves the cell blank ({1}).", r, TableText.Blank));
        form.Accept = () =>
        {
            if (!TableOpenToChange || _tableName != name) return T("The table is no longer shown.");
            IEditCommand? command;
            try { command = TableEdit.SetCell(_module!, name, _table!, r, c, text.Text, "Set cell"); }
            catch (ArgumentException) { return T("A cell cannot hold a quote, a line break, or letters beyond Latin-1."); }
            if (command == null) return T("It is so already.");
            _history.Do(command);
            _status.Text = F("Row {0}, {1} set. Not saved yet.", r, t.Columns[c]);
            return null;
        };
        text.GrabFocus();
        text.SelectAll();
    }

    void AddTableRow()
    {
        if (!TableOpenToChange || _tableName is not { } name) return;
        int like = _tableAt.Row;
        _history.Do(TableEdit.AddRow(_module!, name, _table!, like, "Add row"));
        _tableAt = (_table!.Rows.Count - 1, Math.Max(_tableAt.Column, 0));
        FillTable();
        _status.Text = F("Row {0} added. Not saved yet.", _table!.Rows.Count - 1);
    }

    void RemoveTableRow()
    {
        if (!TableOpenToChange || _tableName is not { } name) return;
        if (TableEdit.RemoveLastRow(_module!, name, _table!, "Remove row") is not { } command) return;
        int last = _table!.Rows.Count - 1;
        _history.Do(command);
        _status.Text = F("Row {0} removed. Not saved yet.", last);
    }

    void AddTableColumn()
    {
        if (!TableOpenToChange || _tableName is not { } name) return;
        var form = _form = EditorForm.Show(this, "Add column", "Add");
        var column = form.Row("Name", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 32 });
        form.Accept = () =>
        {
            if (!TableOpenToChange || _tableName != name) return T("The table is no longer shown.");
            if (TableEdit.AddColumn(_module!, name, _table!, column.Text.Trim(), "Add column") is not { } command) return T("A column name is one word the table does not have yet.");
            _history.Do(command);
            _status.Text = F("Column {0} added. Not saved yet.", column.Text.Trim());
            return null;
        };
        column.GrabFocus();
    }

    /// <summary>The tables the module's haks bring, by name.</summary>
    List<string> HakTables() => Stage.Read(rm => rm.Sources.OfType<ErfSource>()
        .Where(s => s.Description.EndsWith(".hak", StringComparison.OrdinalIgnoreCase))
        .SelectMany(s => s.Keys).Where(k => k.Type == TableEdit.TwoDa).Select(k => k.ResRef.ToLowerInvariant())
        .Distinct().OrderBy(n => n).ToList()) ?? [];

    void RenameTableColumn()
    {
        int c = _tableAt.Column;
        if (!TableOpenToChange || c < 0 || _tableName is not { } name) return;
        var form = _form = EditorForm.Show(this, "Rename column", "Rename");
        var column = form.Row("Name", new LineEdit { Text = _table!.Columns[c], AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 32 });
        form.Note(T("Scripts and the game find a column by its name: one renamed is no longer found by the old one."));
        form.Accept = () =>
        {
            if (!TableOpenToChange || _tableName != name || c >= _table!.Columns.Count) return T("The table is no longer shown.");
            string old = _table.Columns[c];
            if (TableEdit.RenameColumn(_module!, name, _table, c, column.Text.Trim(), "Rename column") is not { } command) return T("A column name is one word the table does not have yet.");
            _history.Do(command);
            _status.Text = F("Column {0} is now {1}. Not saved yet.", old, column.Text.Trim());
            return null;
        };
        column.GrabFocus();
        column.SelectAll();
    }

    void RemoveTableColumn()
    {
        int c = _tableAt.Column;
        if (!TableOpenToChange || c < 0 || _tableName is not { } name) return;
        string old = _table!.Columns[c];
        if (TableEdit.RemoveColumn(_module!, name, _table, c, "Remove column") is not { } command) return;
        _tableAt = (_tableAt.Row, Math.Min(c, _table.Columns.Count - 2));
        _history.Do(command);
        _status.Text = F("Column {0} removed. Not saved yet.", old);
    }

    /// <summary>After any change: the table follows the file, and goes when the file has gone.</summary>
    void SyncTable()
    {
        if (_tablePanel == null || !_tablePanel.Visible) { RefreshTableTools(); return; }
        if (!ReadTable()) { HideTable(); return; }
        FillTable();
    }

    // ---- development runs ----

    public string? DevOpenTable(string name) => OpenTable(name);
    public bool DevChooseCell(int row, int column)
    {
        if (_table == null) return false;
        _tableAt = (row, column);
        FillTable();
        return _tableAt == (row, column);
    }
    public void DevTableDo(string what)
    {
        switch (what)
        {
            case "cell": SetCell(); break;
            case "row": AddTableRow(); break;
            case "remove": RemoveTableRow(); break;
            case "column": AddTableColumn(); break;
            case "rename": RenameTableColumn(); break;
            case "uncolumn": RemoveTableColumn(); break;
        }
    }
    public string DevTable => _table is not { } t ? "(closed)" : $"{t.Rows.Count} rows, {t.Columns.Count} cols; " + (_tableAt.Row >= 0 && _tableAt.Column >= 0 ? t.Rows[_tableAt.Row][_tableAt.Column] : "");
}
