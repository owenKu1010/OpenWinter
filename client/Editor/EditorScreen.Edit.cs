using System.Globalization;
using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// The property panel: the fields of the shown resource or object, and the box that changes one.
public partial class EditorScreen
{
    /// <summary>What a row of the property tree shows: a field of a struct, or one entry of a list.</summary>
    /// <summary>For an entry, <c>Owner</c> is the struct holding its list and <c>ListField</c> the list's name.</summary>
    sealed record Row(GffStruct? Node, string Label, GffStruct? Entry, GffStruct? Owner = null, string ListField = "");

    readonly Dictionary<ulong, Row> _rows = new();
    Row? _editing;
    bool _readOnly, _dirty, _encodingChosen, _filling;

    Label _editName = null!, _editVerdict = null!;
    TextEdit _editText = null!;
    LineEdit _editLanguage = null!, _editStrRef = null!;
    Control _locRow = null!;
    Button _apply = null!, _revert = null!, _openScript = null!;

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
        _properties.ItemSelected += () =>
        {
            _rows.TryGetValue(_properties.GetSelected()?.GetInstanceId() ?? 0, out var row);
            _entryRow = row is { Entry: not null, Owner: not null } ? row : null;
            if (row?.Node != null) BeginEdit(row, null);
            else ClearEdit();
            RefreshObjectTools();
        };
        col.AddChild(_properties);
        col.AddChild(EntryTools());

        col.AddChild(Ui.Section("Edit field"));
        _editName = Data(Ui.Text("", Ui.TextStyle.Strong));
        _editName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        col.AddChild(_editName);

        var loc = Ui.HBox(6);
        loc.AddChild(Ui.Text("Language", Ui.TextStyle.Small, Palette.TextSecondary));
        _editLanguage = new LineEdit { CustomMinimumSize = new Vector2(56, 0), TooltipText = "The language number of the text below: 0 English, 1 French, 2 German, 3 Italian, 4 Spanish, 5 Polish, 128 Korean, 129 Traditional Chinese, 130 Simplified Chinese, 131 Japanese. Odd numbers are the feminine form." };
        _editLanguage.TextChanged += _ => { if (!_filling) LoadLanguageText(); };
        loc.AddChild(_editLanguage);
        loc.AddChild(Ui.Text("Talk-table entry", Ui.TextStyle.Small, Palette.TextSecondary));
        _editStrRef = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "none", TooltipText = "The talk-table entry shown when the field has no text of its own. Empty for none." };
        _editStrRef.TextChanged += _ => RefreshEditVerdict();
        _editStrRef.TextSubmitted += _ => Apply();
        loc.AddChild(_editStrRef);
        _locRow = loc;
        col.AddChild(loc);

        _editText = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 104), WrapMode = TextEdit.LineWrappingMode.Boundary, AutowrapMode = TextServer.AutowrapMode.Arbitrary,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        };
        _editText.AddThemeFontOverride("font", Fonts.Ui);
        _editText.AddThemeFontSizeOverride("font_size", 15);
        _editText.TextChanged += RefreshEditVerdict;
        _editText.GuiInput += EditKey;
        col.AddChild(_editText);

        _editVerdict = Data(Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary));
        _editVerdict.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _editVerdict.CustomMinimumSize = new Vector2(0, 44);
        col.AddChild(_editVerdict);

        var buttons = Ui.HBox(Palette.Space2);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        _revert = Ui.Ghost("Revert", () => { if (_editing != null) BeginEdit(_editing, CurrentLanguage()); });
        _revert.TooltipText = "Puts back what the field holds now.";
        _apply = Ui.Primary("Apply", Apply);
        _apply.TooltipText = "Ctrl+Enter";
        _openScript = Ui.Ghost("Open script", OpenFieldScript);
        _openScript.TooltipText = "Shows the script or the conversation this field names, to read and change it.";
        _openScript.Visible = false;
        foreach (var b in new[] { _openScript, _revert, _apply }) { b.FocusMode = FocusModeEnum.None; buttons.AddChild(b); }
        col.AddChild(buttons);
        return panel;
    }

    // ---- showing fields ----

    void ShowResource(ErfItem item, string fileName)
    {
        if (_module == null) return;
        if (item.Type == ScriptEdit.Nss) { OpenScript(item.Name); return; }
        if (item.Type == DialogEdit.Dlg && OpenDialog(item.Name)) return;
        if (item.Type == TableEdit.TwoDa && OpenTable(item.Name) == null) return;
        if (item.Type == JournalEdit.Jrl && item.Name.Equals(JournalEdit.File, StringComparison.OrdinalIgnoreCase) && OpenJournal()) return;
        HideScript();
        HideDialog();
        string title = F("{0}  ·  {1} bytes", fileName, item.Length);
        _blueprint = null;
        byte[] data;
        try { data = _module.Archive.Read(item); }
        catch (IOException e) { ShowNote(title, e.Message); return; }
        if (!ModuleFile.LooksLikeGff(data))
        {
            ShowNote(title, T("This resource is not field data; its own editor comes in a later stage."));
            return;
        }
        try
        {
            var doc = _module.Gff(item);
            ShowStruct(title + "  ·  " + doc.FileType.Trim() + " " + doc.Version, doc.Root);
            if (ObjectEdit.PlacedKind(Aurora.Resources.ResType.Extension(item.Type)) is { } kind) _blueprint = new Blueprint(item.Name, kind, false);
            RefreshObjectTools();
        }
        catch (GffFormatException e) { ShowNote(title, F("This resource could not be read: {0}", e.Message)); }
    }

    TreeItem ResetProperties(string title)
    {
        _properties.Clear();
        Forget(_properties);
        _rows.Clear();
        _stale.Clear();
        _shownNode = null;
        _entryRow = null;
        ClearEdit();
        RefreshObjectTools();
        RefreshStoreTools();
        RefreshEncounterTools();
        RefreshSheetTools();
        RefreshNewBlueprintTools();
        _propertyTitle.Text = title;
        _propertyTitle.TooltipText = title;
        return _properties.CreateItem();
    }

    void ShowNote(string title, string text)
    {
        var item = _properties.CreateItem(ResetProperties(title));
        item.SetText(0, text);
        item.SetSelectable(0, false);
        item.SetCustomColor(0, Palette.TextSecondary);
    }

    void ShowStruct(string title, GffStruct node)
    {
        var root = ResetProperties(title);
        _shownTitle = title;
        _shownNode = node;
        AddFields(root, node);
        RefreshStoreTools();
        RefreshEncounterTools();
        RefreshSheetTools();
        RefreshNewBlueprintTools();
    }

    void AddFields(TreeItem parent, GffStruct node)
    {
        int fields = node.Fields.Count;
        _stale.Add(() => node.Fields.Count != fields);
        foreach (var field in node.Fields)
        {
            if (field.Value is List<GffStruct> entries)
            {
                int count = entries.Count;
                _stale.Add(() => entries.Count != count);
            }
            var item = _properties.CreateItem(parent);
            item.SetText(0, field.Label);
            item.SetText(1, GffDescribe.TypeName(field.Type));
            item.SetCustomColor(1, Palette.TextMuted);
            SetValue(item, field);
            _rows[item.GetInstanceId()] = new Row(node, field.Label, null);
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
                            _rows[entry.GetInstanceId()] = new Row(null, "", child, node, field.Label);
                            if (child.Fields.Count > 0) Lazy(_properties, entry, q => AddFields(q, child));
                        }
                        More(_properties, p, list.Count);
                    });
                    break;
                case GffLocString loc:
                    AddLanguages(item, loc);
                    break;
            }
        }
    }

    void SetValue(TreeItem item, GffField field)
    {
        string value = GffDescribe.Value(field, _module!.Text);
        item.SetText(2, value.ReplaceLineEndings(" ⏎ "));
        item.SetTooltipText(2, value);
        if (FieldEdit.Editable(field)) item.SetCustomColor(2, Palette.Text);
    }

    /// <summary>Under a localized string with several languages, one row for each.</summary>
    void AddLanguages(TreeItem item, GffLocString loc)
    {
        bool wasOpen = item.GetChildCount() > 0 && !item.Collapsed;
        foreach (var old in item.GetChildren()) old.Free();
        if (loc.Texts.Count < 2) return;
        foreach (var text in loc.Texts)
        {
            var entry = _properties.CreateItem(item);
            entry.SetText(0, F("language {0}", text.Id));
            entry.SetText(2, _module!.Text(text.Raw).ReplaceLineEndings(" ⏎ "));
            entry.SetSelectable(0, false);
            entry.SetSelectable(1, false);
            entry.SetSelectable(2, false);
        }
        item.Collapsed = !wasOpen;
    }

    /// <summary>What tells one list entry from the next: its tag, resource name or name, when it has one.</summary>
    string Summary(GffStruct node)
    {
        foreach (var label in new[] { "Tag", "TemplateResRef", "ResRef", "Area_Name", "LocName", "Name", "Mod_Hak" })
            if (node.Find(label) is { } f && GffDescribe.Value(f, _module!.Text) is { Length: > 0 } v) return v;
        return $"{{{node.Fields.Count}}}";
    }

    /// <summary>Brings every shown value up to date with the data, after an edit, an undo or a redo.</summary>
    void RefreshRows()
    {
        foreach (var (id, row) in _rows.ToList())
        {
            if (!IsInstanceIdValid(id) || InstanceFromId(id) is not TreeItem item) { _rows.Remove(id); continue; }
            if (row.Entry != null) { item.SetText(2, Summary(row.Entry)); continue; }
            if (row.Node!.Find(row.Label) is not { } field) continue;
            SetValue(item, field);
            if (field.Value is GffLocString loc) AddLanguages(item, loc);
        }
    }

    // ---- the edit box ----

    void ClearEdit()
    {
        _editing = null;
        _filling = true;
        _editName.Text = "";
        _editText.Text = "";
        _editText.Editable = false;
        _editText.PlaceholderText = T(_readOnly ? "This file is opened to look at only." : "Choose a field above to change it.");
        _locRow.Visible = false;
        _apply.Disabled = _revert.Disabled = true;
        _openScript.Visible = false;
        _editVerdict.Text = "";
        _filling = false;
    }

    /// <summary>Puts a field into the edit box. <paramref name="language"/> picks the language of a localized string; null for its first.</summary>
    void BeginEdit(Row row, uint? language)
    {
        if (_module == null || row.Node?.Find(row.Label) is not { } field || !FieldEdit.Editable(field)) { ClearEdit(); return; }
        _editing = row;
        _filling = true;
        _editName.Text = $"{field.Label}  ·  {GffDescribe.TypeName(field.Type)}";
        _editText.PlaceholderText = "";
        _editText.Editable = !_readOnly;
        _apply.Disabled = _revert.Disabled = _readOnly;
        if (field.Value is GffLocString loc)
        {
            uint lang = language ?? FieldEdit.FirstLanguage(loc);
            _locRow.Visible = true;
            _editLanguage.Text = lang.ToString(CultureInfo.InvariantCulture);
            _editStrRef.Text = loc.StrRef == 0xFFFFFFFF ? "" : loc.StrRef.ToString(CultureInfo.InvariantCulture);
            _editLanguage.Editable = _editStrRef.Editable = !_readOnly;
            _editText.Text = FieldEdit.TextOf(loc, lang) is { } raw ? _module.Text(raw) : "";
        }
        else
        {
            _locRow.Visible = false;
            _editText.Text = Plain(field);
        }
        _filling = false;
        _openScript.Visible = FieldScript() != null || FieldDialog() != null;
        _openScript.Text = T(FieldDialog() != null ? "Open conversation" : "Open script");
        RefreshEditVerdict();
    }

    /// <summary>The module's script the field being edited names, as the field holds it now; null when it names none.</summary>
    string? FieldScript() =>
        _module != null && _editing?.Node?.Find(_editing.Label) is { Type: GffType.ResRef, Value: byte[] { Length: > 0 } raw }
            && Encoding.Latin1.GetString(raw) is var name && _module.Archive.Find(name, ScriptEdit.Nss) != null ? name : null;

    /// <summary>The module's conversation a Conversation field names; null when it names none.</summary>
    string? FieldDialog() =>
        _module != null && _editing is { Label: "Conversation" } && _editing.Node?.Find(_editing.Label) is { Type: GffType.ResRef, Value: byte[] { Length: > 0 } raw }
            && Encoding.Latin1.GetString(raw) is var name && _module.Archive.Find(name, DialogEdit.Dlg) != null ? name : null;

    void OpenFieldScript()
    {
        if (FieldDialog() is { } dialog) OpenDialog(dialog);
        else if (FieldScript() is { } name) OpenScript(name);
    }

    /// <summary>A field's value as the text that typing it back gives the same value.</summary>
    string Plain(GffField field) => field.Value switch
    {
        uint v => field.Type switch
        {
            GffType.Char => ((sbyte)v).ToString(CultureInfo.InvariantCulture),
            GffType.Short => ((short)v).ToString(CultureInfo.InvariantCulture),
            GffType.Int => ((int)v).ToString(CultureInfo.InvariantCulture),
            GffType.Float => BitConverter.UInt32BitsToSingle(v).ToString("R", CultureInfo.InvariantCulture),
            _ => v.ToString(CultureInfo.InvariantCulture),
        },
        ulong v => field.Type switch
        {
            GffType.Int64 => ((long)v).ToString(CultureInfo.InvariantCulture),
            GffType.Double => BitConverter.UInt64BitsToDouble(v).ToString("R", CultureInfo.InvariantCulture),
            _ => v.ToString(CultureInfo.InvariantCulture),
        },
        byte[] raw => field.Type == GffType.ResRef ? Encoding.Latin1.GetString(raw) : _module!.Text(raw),
        _ => "",
    };

    uint? CurrentLanguage() => uint.TryParse(_editLanguage.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint lang) ? lang : null;

    /// <summary>The language number changed: the box shows that language's text.</summary>
    void LoadLanguageText()
    {
        if (_module == null || _editing?.Node?.Find(_editing.Label)?.Value is not GffLocString loc || CurrentLanguage() is not { } lang) { RefreshEditVerdict(); return; }
        _filling = true;
        _editText.Text = FieldEdit.TextOf(loc, lang) is { } raw ? _module.Text(raw) : "";
        _filling = false;
        RefreshEditVerdict();
    }

    void EditKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key || _editing?.Node?.Find(_editing.Label) is not { } field) return;
        bool enter = key.Keycode is Key.Enter or Key.KpEnter;
        // Enter is a line break in a text; in a number or a resource name it applies.
        if (enter && (key.CtrlPressed || !FieldEdit.IsText(field))) { _editText.AcceptEvent(); if (!key.Echo) Apply(); }
        else if (key.Keycode == Key.S && key.CtrlPressed) { _editText.AcceptEvent(); if (!key.Echo) Save(); }
    }

    void Verdict(string text, Color color)
    {
        _editVerdict.Text = text;
        _editVerdict.AddThemeColorOverride("font_color", color);
    }

    /// <summary>Says, as the user types, what applying would store, or why it cannot.</summary>
    void RefreshEditVerdict()
    {
        if (_filling || _module == null || _editing?.Node?.Find(_editing.Label) is not { } field) return;
        if (_readOnly) { Verdict(T("This file is opened to look at only."), Palette.TextSecondary); return; }
        string typed = _editText.Text;
        var kind = _module.TextEncoding;
        try
        {
            if (field.Value is GffLocString loc)
            {
                if (CurrentLanguage() == null) { Verdict(T("Not a language number."), Palette.Danger); return; }
                FieldEdit.WithStrRef(loc, _editStrRef.Text);
            }
            else if (!FieldEdit.IsText(field))
            {
                FieldEdit.Parse(field, typed, kind, _module.Text);
                Verdict(T("Enter applies."), Palette.TextSecondary);
                return;
            }
        }
        catch (FieldEditException e) { Verdict(F(e.Format, e.Args), Palette.Danger); return; }

        string name = EncodingName(kind);
        if (TextCodec.CanEncode(typed, kind))
            Verdict(F("{0} characters, {1} bytes as {2}.", typed.Length, TextCodec.Encode(typed, kind).Length, name) + " " + T("Ctrl+Enter applies."), Palette.TextSecondary);
        else
            Verdict(F("{0} cannot hold this text; applying asks which encoding to write it in.", name), Palette.Warning);
    }

    // ---- applying ----

    void Apply()
    {
        if (_saving || _readOnly || _module == null || _editing is not { Node: { } node } row || node.Find(row.Label) is not { } field) return;
        string typed = _editText.Text;
        bool text = FieldEdit.IsText(field);
        // The first text beyond plain Latin written into a module whose encoding is not clear: ask once.
        if (text && typed.Any(c => c > 0x7E) && !_module.Encoding.Certain && !_encodingChosen)
        {
            AskEncoding(EncodingQuestion(), Apply);
            return;
        }
        object? value;
        try
        {
            if (field.Value is GffLocString loc)
            {
                if (CurrentLanguage() is not { } lang) { Verdict(T("Not a language number."), Palette.Danger); return; }
                var pointed = FieldEdit.WithStrRef(loc, _editStrRef.Text);
                value = FieldEdit.WithText(pointed ?? loc, lang, typed, _module.TextEncoding, _module.Text) ?? pointed;
            }
            else value = FieldEdit.Parse(field, typed, _module.TextEncoding, _module.Text);
        }
        catch (FieldEditException e) { Verdict(F(e.Format, e.Args), Palette.Danger); return; }
        catch (EncoderFallbackException)
        {
            AskEncoding(F("{0} cannot hold this text. Choose the encoding to write new text in, or cancel and change the text. Text already in the module is never converted; a module that mixes encodings may show some of its text wrongly in the original game.", EncodingName(_module.TextEncoding)), Apply);
            return;
        }
        if (value == null) { Verdict(T("Nothing to apply: the field already holds this."), Palette.TextSecondary); return; }
        _history.Do(new SetFieldCommand(node, row.Label, field.Type, value, "Change field value\t" + row.Label));
        _status.Text = F("Changed {0}. Not saved yet.", row.Label);
    }

    string EncodingQuestion()
    {
        var enc = _module!.Encoding;
        return F("New and changed text is written in one encoding. This module's existing text counts UTF-8 {0}, GBK {1}, Big5 {2}, either Chinese code page {3}, Western {4}. Now writing: {5}. Text already in the module is never converted.",
            enc.Utf8, enc.Gbk, enc.Big5, enc.GbkOrBig5, enc.Western, EncodingName(_module.TextEncoding));
    }

    /// <summary>Asks which encoding new text is written in; <paramref name="then"/> runs after a choice, not after Cancel.</summary>
    void AskEncoding(string question, Action? then)
    {
        void Choose(TextKind kind)
        {
            if (_module == null) return;
            _module.TextEncoding = kind;
            _encodingChosen = true;
            RefreshChips();
            RefreshEditVerdict();
            then?.Invoke();
        }
        // The encoding in use comes first: it is the emphasized answer and the one Enter gives.
        (string Text, TextKind Kind)[] kinds = [("UTF-8", TextKind.Utf8), ("GBK", TextKind.Gbk), ("Big5", TextKind.Big5)];
        var current = _module?.TextEncoding;
        var answers = kinds.OrderBy(k => k.Kind == current ? 0 : 1).Select(k => (k.Text, (Action?)(() => Choose(k.Kind)))).Append(("Cancel", null));
        EditorModal.Show(this, "Text encoding", question, answers.ToArray());
    }

    // ---- history ----

    void OnHistoryChanged()
    {
        RefreshHistory();
        if (_module == null) return;
        _dirty = _module.Changed;
        RefreshIndexIfStale(); // resources came or went
        SyncArea(); // the shown area changed size, or is gone
        SyncScripts(); // a script's stored text changed, or the script is gone
        SyncDialogs(); // a conversation's lines changed, or the conversation is gone
        SyncStore();
        SyncEncounter();
        SyncSheet();
        SyncFactions();
        SyncTable();
        SyncJournal(); // quests or entries came or went, or the journal itself
        ReshowIfStale(); // entries or fields came or went
        RefreshRows();
        ReloadObjects();
        RefreshGround();
        FillObjects(); // tags and names may have changed
        RefreshChips();
        if (_editing != null) BeginEdit(_editing, CurrentLanguage());
    }

    void RefreshHistory()
    {
        _undo.Disabled = !_history.CanUndo;
        _redo.Disabled = !_history.CanRedo;
        _undo.TooltipText = HistoryLabel(_history.UndoLabel);
        _redo.TooltipText = HistoryLabel(_history.RedoLabel);
    }

    /// <summary>A history label is English, then a tab and a name from the module where it has one.</summary>
    static string HistoryLabel(string? label)
    {
        if (label == null) return "";
        int tab = label.IndexOf('\t');
        return tab < 0 ? T(label) : T(label[..tab]) + " · " + label[(tab + 1)..];
    }
}
