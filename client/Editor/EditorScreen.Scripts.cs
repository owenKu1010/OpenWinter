using System.Diagnostics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Scripts: the source in a text editor over the 3D view, with the language's words coloured,
/// the engine's functions and constants offered while typing, and the compiler one key away.
/// What is typed is a draft; Store puts the source into the module together with the compiled
/// file, as one change of the edit history.
/// </summary>
public partial class EditorScreen
{
    /// <summary>A script's text as typed here, beside what the module holds.</summary>
    sealed class Draft
    {
        public required string Name;
        public required string Stored, Text;
        public bool CrLf;
        public TextKind Kind;
        public bool Dirty => Text != Stored;
    }

    /// <summary>Scripts including a changed one are compiled again up to this many; more would hold the screen too long.</summary>
    const int DependantLimit = 200;

    readonly Dictionary<string, Draft> _drafts = new(StringComparer.OrdinalIgnoreCase);
    readonly List<ScriptFinding> _found = [];
    Draft? _script;
    Control _scriptPanel = null!;
    CodeEdit _code = null!;
    Label _scriptName = null!, _scriptState = null!, _scriptHint = null!;
    ItemList _findings = null!;
    Button _check = null!, _store = null!, _newScript = null!, _deleteScript = null!, _renameScript = null!, _replaceOne = null!, _replaceAll = null!;
    /// <summary>What the list under the text holds: places a search found, not what the compiler said.</summary>
    bool _foundBySearch;
    /// <summary>A search across scripts stops listing at this many lines.</summary>
    const int FindLimit = 500;
    Control _findBar = null!;
    LineEdit _findText = null!, _replaceText = null!;
    Label _findCount = null!;
    NssDefinitions? _defs;
    bool _defsTried, _loadingScript, _wasPending;
    OptionButton? _newScriptKind;

    bool DraftsPending => _drafts.Values.Any(d => d.Dirty);

    static readonly string[] Keywords =
        ["if", "else", "for", "while", "do", "switch", "case", "default", "break", "continue", "return", "const", "struct"];
    static readonly string[] TypeWords =
        ["void", "int", "float", "string", "object", "vector", "action", "effect", "event", "location", "talent", "itemproperty", "sqlquery", "cassowary", "json"];
    static readonly string[] BuiltIns = ["OBJECT_SELF", "OBJECT_INVALID", "TRUE", "FALSE"];

    // ---- layout ----

    Control ScriptPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _scriptPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("SCRIPT", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _scriptName = Data(Ui.Text("", Ui.TextStyle.Strong));
        head.AddChild(_scriptName);
        _scriptState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _scriptState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scriptState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_scriptState);
        _check = Ui.Ghost("Check", () => CheckScript());
        _check.TooltipText = "F7. Compiles the text as it is typed and says what the compiler found. Nothing is stored.";
        _store = Ui.Primary("Store in module", () => { if (_script != null) StoreScript(_script); });
        _store.TooltipText = "Ctrl+Enter. Puts the text into the module and compiles it; scripts that include this one are compiled again. The module file is written by Save.";
        _deleteScript = Ui.Ghost("Delete script", DeleteScript);
        _deleteScript.TooltipText = "Takes this script out of the module, source and compiled file. Undo brings it back.";
        _renameScript = Ui.Ghost("Rename…", RenameScript);
        _renameScript.TooltipText = "Gives the script another name. The events and conversations of the module that name it, and the #include lines of its other scripts, follow.";
        var find = Ui.Ghost("Find", () => ShowFind(false));
        find.TooltipText = "Ctrl+F to find, Ctrl+H to replace, F3 for the next one.";
        var back = Ui.Button("Back to the area", HideScript);
        back.TooltipText = "Shows the area again. What is typed here is kept until it is stored or the editor is left.";
        foreach (var b in new[] { find, _renameScript, _deleteScript, _check, _store, back })
        {
            b.FocusMode = FocusModeEnum.None;
            b.AddThemeFontSizeOverride("font_size", 13);
            head.AddChild(b);
        }

        var bar = Ui.HBox(6);
        bar.Visible = false;
        _findBar = bar;
        _findText = new LineEdit { PlaceholderText = T("Find"), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
        _replaceText = new LineEdit { PlaceholderText = T("Replace with"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _findText.TextChanged += _ => RefreshFind();
        _findText.TextSubmitted += _ => FindNext();
        _replaceText.TextSubmitted += _ => ReplaceOne();
        _findText.GuiInput += FindKey;
        _replaceText.GuiInput += FindKey;
        bar.AddChild(_findText);
        _findCount = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _findCount.CustomMinimumSize = new Vector2(64, 0);
        bar.AddChild(_findCount);
        var next = Ui.Ghost("Find next", () => FindNext());
        bar.AddChild(_replaceText);
        _replaceOne = Ui.Ghost("Replace", ReplaceOne);
        _replaceAll = Ui.Ghost("Replace all", ReplaceAll);
        var close = Ui.Ghost("Close", HideFind);
        var everywhere = Ui.Ghost("In all scripts", FindEverywhere);
        everywhere.TooltipText = "Lists every line of the module's scripts that has this text; a click on a line of the list goes there.";
        var replaceEverywhere = Ui.Ghost("Replace in all scripts", ReplaceEverywhere);
        replaceEverywhere.TooltipText = "Puts the replacement in place of this text in every script of the module. The scripts changed are open to look over, and are stored and compiled as any script typed in.";
        foreach (var b in new[] { next, everywhere, _replaceOne, _replaceAll, replaceEverywhere, close })
        {
            b.FocusMode = FocusModeEnum.None;
            b.AddThemeFontSizeOverride("font_size", 13);
        }
        bar.MoveChild(_replaceText, -1);
        bar.AddChild(next);
        bar.MoveChild(next, 2);
        bar.AddChild(everywhere);
        bar.MoveChild(everywhere, 3);
        bar.AddChild(_replaceOne);
        bar.AddChild(_replaceAll);
        bar.AddChild(replaceEverywhere);
        bar.AddChild(close);
        col.AddChild(bar);

        _code = new CodeEdit
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            GuttersDrawLineNumbers = true, HighlightCurrentLine = true, DrawTabs = false, CaretBlink = true,
            IndentUseSpaces = true, IndentSize = 4, IndentAutomatic = true, AutoBraceCompletionEnabled = true, AutoBraceCompletionHighlightMatching = true,
            CodeCompletionEnabled = true, ScrollPastEndOfFile = true, ContextMenuEnabled = false, HighlightAllOccurrences = true,
            SyntaxHighlighter = Highlighter(null),
        };
        var letters = new Godot.Collections.Array<string>();
        foreach (char c in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ_") letters.Add(c.ToString());
        _code.CodeCompletionPrefixes = letters;
        _code.AddThemeFontOverride("font", new SystemFont { FontNames = ["Cascadia Mono", "Consolas", "Courier New", "monospace"], AllowSystemFallback = true });
        _code.AddThemeFontSizeOverride("font_size", 15);
        _code.AddThemeStyleboxOverride("normal", Styles.Inset(6));
        _code.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _code.AddThemeColorOverride("font_color", Palette.Text);
        _code.AddThemeColorOverride("background_color", new Color(0, 0, 0, 0));
        _code.AddThemeColorOverride("current_line_color", Palette.Line);
        _code.AddThemeColorOverride("line_number_color", Palette.TextMuted);
        _code.AddThemeColorOverride("word_highlighted_color", Palette.AccentGlow);
        _code.AddThemeColorOverride("caret_color", Palette.AccentBright);
        _code.AddThemeColorOverride("selection_color", Palette.Accent with { A = 0.3f });
        _code.GuttersDrawBreakpointsGutter = true;
        _code.TextChanged += ScriptTyped;
        _code.CaretChanged += RefreshScriptHint;
        _code.CodeCompletionRequested += OfferWords;
        _code.GuiInput += ScriptKey;
        col.AddChild(_code);

        _scriptHint = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _scriptHint.AddThemeFontOverride("font", _code.GetThemeFont("font"));
        _scriptHint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        col.AddChild(_scriptHint);

        _findings = new ItemList { Visible = false, CustomMinimumSize = new Vector2(0, 92), AutoTranslateMode = AutoTranslateModeEnum.Disabled, FocusMode = FocusModeEnum.None };
        _findings.AddThemeStyleboxOverride("panel", Styles.Inset(4));
        _findings.AddThemeColorOverride("font_color", Palette.Danger);
        _findings.AddThemeFontSizeOverride("font_size", 14);
        _findings.ItemSelected += at => GoToFinding((int)at);
        col.AddChild(_findings);
        return panel;
    }

    /// <summary>The button under the list of areas that adds a script.</summary>
    Button ScriptTool(Container row) =>
        _newScript = Tool(row, "New script…", NewScript, "Adds a script to the module: one an event runs, one a conversation asks, or a file of functions for other scripts.");
    Button _scriptWizard = null!;

    void RefreshScriptTools()
    {
        bool can = _module != null && !_readOnly && !_saving;
        _newScript.Disabled = !can;
        _scriptWizard.Disabled = !can;
        _plotWizard.Disabled = !can;
        _store.Disabled = !can || _script == null;
        _check.Disabled = _module == null || _script == null;
        _deleteScript.Disabled = !can || _script == null;
        _renameScript.Disabled = !can || _script == null;
        _replaceOne.Disabled = _replaceAll.Disabled = !can;
        _replaceText.Editable = can;
        _code.Editable = can;
    }

    /// <summary>The words of the language, and the engine's constants once they are read, in their colours.</summary>
    static CodeHighlighter Highlighter(NssDefinitions? defs)
    {
        var h = new CodeHighlighter
        {
            NumberColor = Palette.AccentBright, SymbolColor = Palette.TextSecondary, FunctionColor = Palette.Info, MemberVariableColor = Palette.Text,
        };
        foreach (string w in Keywords) h.AddKeywordColor(w, Palette.Accent);
        foreach (string w in TypeWords) h.AddKeywordColor(w, Palette.Xp);
        foreach (string w in BuiltIns) h.AddKeywordColor(w, Palette.Warning);
        if (defs != null)
            foreach (string name in defs.Constants.Keys) h.AddKeywordColor(name, Palette.Warning);
        h.AddColorRegion("//", "", Palette.TextMuted, true);
        h.AddColorRegion("/*", "*/", Palette.TextMuted);
        h.AddColorRegion("\"", "\"", Palette.Success);
        h.AddColorRegion("#", "", Palette.Plot, true);
        return h;
    }

    /// <summary>The engine's functions and constants, read once from the game's <c>nwscript.nss</c>; null when it cannot be read.</summary>
    NssDefinitions? Definitions()
    {
        if (_defsTried) return _defs;
        try { _defs = Stage.Read(ScriptHost.LoadDefinitions); }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException) { GD.PrintErr("[editor] nwscript.nss: " + e.Message); }
        // Tried once per open view; with the resources closed (during a save) it is tried again later.
        _defsTried = _defs != null || Stage.Read(_ => true);
        if (_defs != null) _code.SyntaxHighlighter = Highlighter(_defs);
        return _defs;
    }

    // ---- the list ----

    void FillScripts(TreeItem root, string filter)
    {
        if (_index == null || !_index.ByType.TryGetValue(ScriptEdit.Nss, out var all)) return;
        var items = filter.Length == 0 ? all : all.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var head = Heading(_browser, root, F("Scripts ({0})", items.Count));
        if (items.Count == 0) return;
        void Rows(TreeItem parent)
        {
            foreach (var res in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Take(RowLimit))
            {
                var item = _browser.CreateItem(parent);
                item.SetText(0, res.Name);
                string name = res.Name;
                _pick[item.GetInstanceId()] = () => OpenScript(name);
            }
            More(_browser, parent, items.Count);
        }
        if (filter.Length == 0) Lazy(_browser, head, Rows);
        else Rows(head);
    }

    // ---- showing a script ----

    /// <summary>Shows a script's source in the editor, at a line when one is given. False when the module has no such source.</summary>
    bool OpenScript(string name, int line = 0)
    {
        if (_module == null) return false;
        if (_module.Archive.Find(name, ScriptEdit.Nss) is not { } item)
        {
            _status.Text = F("The module has no source for the script {0}.", name);
            return false;
        }
        if (!_drafts.TryGetValue(name, out var draft))
        {
            ScriptSource source;
            try { source = ScriptEdit.Read(_module, _module.Archive.Read(item)); }
            catch (IOException e) { _status.Text = F("This resource could not be read: {0}", e.Message); return false; }
            _drafts[name] = draft = new Draft { Name = item.Name, Stored = source.Text, Text = source.Text, CrLf = source.CrLf, Kind = source.Kind };
        }
        bool other = _script != draft;
        if (other) SyncBreakpoints();
        _script = draft;
        Definitions();
        if (other)
        {
            LoadScriptText(draft.Text);
            ShowBreakpoints();
            _code.ClearUndoHistory();
            ShowFindings([]);
        }
        HideDialog();
        _scriptPanel.Visible = true;
        _scriptName.Text = draft.Name + ".nss";
        _blueprint = null;
        ShowNote(F("{0}  ·  {1} bytes", draft.Name + ".nss", item.Length),
            _module.Archive.Find(name, ScriptEdit.Ncs) != null ? T("Script source; the module has its compiled file.") : T("Script source; the module has no compiled file for it."));
        RefreshScriptState();
        RefreshScriptTools();
        if (line > 0 && line <= _code.GetLineCount())
        {
            _code.SetCaretLine(line - 1);
            _code.SetCaretColumn(0);
            _code.CenterViewportToCaret();
        }
        _code.GrabFocus();
        RefreshScriptHint();
        return true;
    }

    void LoadScriptText(string text)
    {
        _loadingScript = true;
        int line = _code.GetCaretLine(), column = _code.GetCaretColumn();
        _code.Text = text;
        if (line < _code.GetLineCount()) { _code.SetCaretLine(line); _code.SetCaretColumn(column); }
        _loadingScript = false;
    }

    /// <summary>Shows the area again. The drafts stay.</summary>
    void HideScript()
    {
        if (!_scriptPanel.Visible) return;
        _scriptPanel.Visible = false;
        SyncBreakpoints();
        _script = null;
        RefreshScriptTools();
        _view.GrabFocus();
    }

    void ScriptTyped()
    {
        if (_loadingScript || _script == null) return;
        _script.Text = _code.Text;
        RefreshScriptState();
    }

    void RefreshScriptState()
    {
        if (_script != null)
        {
            _scriptState.Text = _readOnly ? T("Read only") : _script.Dirty ? T("Changed here, not stored in the module yet") : T("As stored in the module");
            _scriptState.AddThemeColorOverride("font_color", _script.Dirty ? Palette.Warning : Palette.TextSecondary);
        }
        bool pending = DraftsPending;
        if (pending == _wasPending) return;
        _wasPending = pending;
        RefreshChips(); // the save button and the mark of unsaved changes count drafts too
    }

    void ScriptKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.F7) { CheckScript(); _code.AcceptEvent(); }
        else if (key.Keycode == Key.F && key.CtrlPressed) { ShowFind(false); _code.AcceptEvent(); }
        else if (key.Keycode == Key.H && key.CtrlPressed) { ShowFind(true); _code.AcceptEvent(); }
        else if (key.Keycode == Key.F3) { FindNext(); _code.AcceptEvent(); }
        else if (key.Keycode == Key.Escape && _findBar.Visible) { HideFind(); _code.AcceptEvent(); }
        else if (key.Keycode is Key.Enter or Key.KpEnter && key.CtrlPressed)
        {
            if (_script != null && !_store.Disabled) StoreScript(_script);
            _code.AcceptEvent();
        }
    }

    // ---- finding and replacing ----

    /// <summary>Shows the find bar with the selected word in it, the caret in the find box or the replace box.</summary>
    void ShowFind(bool replace)
    {
        if (_script == null) return;
        _findBar.Visible = true;
        string picked = _code.GetSelectedText();
        if (picked.Length > 0 && !picked.Contains('\n')) _findText.Text = picked;
        RefreshFind();
        var box = replace && _replaceText.Editable ? _replaceText : _findText;
        box.GrabFocus();
        box.SelectAll();
    }

    void HideFind()
    {
        _findBar.Visible = false;
        _code.SetSearchText("");
        _code.QueueRedraw();
        _code.GrabFocus();
    }

    void FindKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Escape) { HideFind(); AcceptEvent(); GetViewport().SetInputAsHandled(); }
        else if (key.Keycode == Key.F3) { FindNext(); GetViewport().SetInputAsHandled(); }
    }

    /// <summary>How often the text has what is looked for, capitals and small letters told apart.</summary>
    int Occurrences()
    {
        string find = _findText.Text, text = _code.Text;
        if (find.Length == 0) return 0;
        int n = 0;
        for (int at = text.IndexOf(find, StringComparison.Ordinal); at >= 0; at = text.IndexOf(find, at + find.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    void RefreshFind()
    {
        _code.SetSearchText(_findText.Text);
        _code.SetSearchFlags((uint)TextEdit.SearchFlags.MatchCase);
        _code.QueueRedraw();
        _findCount.Text = _findText.Text.Length == 0 ? "" : F("{0} found", Occurrences());
    }

    /// <summary>Selects the next place after the caret that has what is looked for, from the top again after the last. False when there is none.</summary>
    bool FindNext()
    {
        string find = _findText.Text;
        if (_script == null || find.Length == 0) return false;
        RefreshFind();
        var at = _code.Search(find, (uint)TextEdit.SearchFlags.MatchCase, _code.GetCaretLine(), _code.GetCaretColumn());
        if (at.X < 0) { _status.Text = F("\"{0}\" is not in this script.", find); return false; }
        _code.Select(at.Y, at.X, at.Y, at.X + find.Length);
        _code.CenterViewportToCaret();
        return true;
    }

    /// <summary>Replaces the selected find, or goes to the first one, and selects the next.</summary>
    void ReplaceOne()
    {
        if (_script == null || !_code.Editable || _findText.Text.Length == 0) return;
        if (_code.HasSelection() && _code.GetSelectedText() == _findText.Text) _code.InsertTextAtCaret(_replaceText.Text);
        FindNext();
    }

    void ReplaceAll()
    {
        if (_script == null || !_code.Editable || _findText.Text.Length == 0) return;
        int n = Occurrences();
        if (n == 0) { _status.Text = F("\"{0}\" is not in this script.", _findText.Text); return; }
        int line = _code.GetCaretLine();
        // Put in as typing would be, so that the text box's own Ctrl+Z takes it back.
        string text = _code.Text.Replace(_findText.Text, _replaceText.Text, StringComparison.Ordinal);
        _code.SelectAll();
        _code.InsertTextAtCaret(text);
        _code.SetCaretLine(Math.Min(line, _code.GetLineCount() - 1));
        RefreshFind();
        _status.Text = F("{0} places replaced in {1}. Not stored in the module yet.", n, _script.Name);
    }

    /// <summary>Every line of the module's scripts that has what the find box holds, listed under the text. Scripts typed in here and not stored are looked through as typed.</summary>
    void FindEverywhere()
    {
        string find = _findText.Text;
        if (_module == null || find.Length == 0) return;
        var found = new List<ScriptFinding>();
        int lines = 0, scripts = 0;
        foreach (var item in _module.Archive.Items.Where(i => i.Type == ScriptEdit.Nss).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            string text;
            if (_drafts.TryGetValue(item.Name, out var draft)) text = draft.Text;
            else
            {
                try { text = ScriptEdit.Read(_module, _module.Archive.Read(item)).Text; }
                catch (IOException) { continue; }
            }
            var here = ScriptEdit.Find(text, find, true);
            if (here.Count == 0) continue;
            scripts++;
            lines += here.Count;
            foreach (var (line, shown) in here)
                if (found.Count < FindLimit) found.Add(new ScriptFinding(item.Name, line, shown));
        }
        ShowFindings(found, true);
        _status.Text = lines == 0 ? F("\"{0}\" is in none of the module's scripts.", find)
            : F("\"{0}\" is on {1} lines of {2} scripts.", find, lines, scripts) + (lines > FindLimit ? " " + F("The first {0} are listed.", FindLimit) : "");
    }

    /// <summary>
    /// The replacement put in place of the found text in every script of the module, as the
    /// scripts' typed text: each changed one is then like a script typed in, to look over, and
    /// Store or Save compiles and keeps it. Asks first, with how many scripts it changes.
    /// </summary>
    void ReplaceEverywhere()
    {
        string find = _findText.Text, with = _replaceText.Text;
        if (_module == null || _readOnly || _saving || find.Length == 0) return;
        var texts = new List<(ErfItem Item, string Text)>();
        foreach (var item in _module.Archive.Items.Where(i => i.Type == ScriptEdit.Nss).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            string text;
            if (_drafts.TryGetValue(item.Name, out var draft)) text = draft.Text;
            else
            {
                try { text = ScriptEdit.Read(_module, _module.Archive.Read(item)).Text; }
                catch (IOException) { continue; }
            }
            if (text.Contains(find, StringComparison.Ordinal)) texts.Add((item, text));
        }
        if (texts.Count == 0) { _status.Text = F("\"{0}\" is in none of the module's scripts.", find); return; }
        int places = texts.Sum(t => CountOf(t.Text, find));
        _leaving = EditorModal.Show(this, "Replace in all scripts", F("\"{0}\" becomes \"{1}\" in {2} places of {3} scripts: {4}.", find, with, places, texts.Count, string.Join(", ", texts.Take(12).Select(t => t.Item.Name)) + (texts.Count > 12 ? "…" : "")),
            ("Replace", () =>
            {
                foreach (var (item, text) in texts)
                {
                    if (!_drafts.TryGetValue(item.Name, out var draft))
                    {
                        var source = ScriptEdit.Read(_module, _module.Archive.Read(item));
                        _drafts[item.Name] = draft = new Draft { Name = item.Name, Stored = source.Text, Text = source.Text, CrLf = source.CrLf, Kind = source.Kind };
                    }
                    draft.Text = text.Replace(find, with, StringComparison.Ordinal);
                    if (draft == _script) LoadScriptText(draft.Text);
                }
                RefreshScriptState();
                RefreshScriptTools();
                FindEverywhere();
                _status.Text = F("Replaced in {0} places of {1} scripts. They are typed in, not stored: Store or Save compiles and keeps them.", places, texts.Count);
                GD.Print($"[editor] replaced everywhere: {places} in {texts.Count}");
            }), ("Cancel", null));
        static int CountOf(string text, string find)
        {
            int n = 0;
            for (int at = text.IndexOf(find, StringComparison.Ordinal); at >= 0; at = text.IndexOf(find, at + find.Length, StringComparison.Ordinal)) n++;
            return n;
        }
    }

    // ---- a script renamed ----

    void RenameScript()
    {
        if (_module == null || _readOnly || _saving || _script is not { } d) return;
        string from = d.Name;
        var form = _form = EditorForm.Show(this, "Rename script", "Rename");
        var file = form.Row("New file name", new LineEdit { Text = from, PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        form.Note(T("Events and conversations of the module that name the script follow, and so do the #include lines of its other scripts. A name a script builds as text, as for ExecuteScript, is not found: look for it with \"In all scripts\"."));
        file.GrabFocus();
        file.SelectAll();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string to = file.Text.Trim().ToLowerInvariant();
            if (to == from.ToLowerInvariant()) return T("That is the name it has.");
            if (ScriptEdit.NameRefusal(_module.Archive, to) is { } refused) return T(refused);
            // What is typed and not stored would be lost with the old name, or would undo the changed #include lines.
            if (!StoreDrafts()) return EncodingRefusal();
            var watch = Stopwatch.StartNew();
            if (ScriptEdit.Rename(_module, from, to, "Rename script\t" + from) is not { } renamed) return T("The module cannot be changed now.");
            _history.Do(renamed.Command); // the history's change closes the script under its old name
            OpenScript(to);
            _status.Text = F("Script {0} is {1} now.", from, to) + " "
                + F("{0} fields in {1} resources and {2} #include lines follow.", renamed.Count.Fields, renamed.Count.Resources, renamed.Count.Includes) + " " + T("Not saved yet.");
            GD.Print($"[editor] script {from} renamed to {to} in {watch.ElapsedMilliseconds} ms");
            return null;
        };
    }

    // ---- a script taken out ----

    void DeleteScript()
    {
        if (_module == null || _readOnly || _saving || _script is not { } d) return;
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var item in _module.Archive.Items)
                if (item.Type == ScriptEdit.Nss) sources[item.Name] = System.Text.Encoding.Latin1.GetString(_module.Archive.Read(item));
        }
        catch (IOException e) { GD.PrintErr("[editor] scripts: " + e.Message); }
        int users = ScriptEdit.Dependants(d.Name, sources).Count;
        if (ScriptEdit.Delete(_module, d.Name, "Delete script\t" + d.Name) is not { } command) return;
        string name = d.Name;
        _history.Do(command); // the history's change closes the script
        _status.Text = F("Script {0} deleted; Undo brings it back. Not saved yet.", name)
            + (users > 0 ? " " + F("{0} scripts include it and will not compile without it.", users) : "");
    }

    // ---- words offered while typing, and what a function takes ----

    void OfferWords()
    {
        string line = _code.GetLine(_code.GetCaretLine());
        int end = Math.Min(_code.GetCaretColumn(), line.Length), start = end;
        while (start > 0 && (char.IsLetterOrDigit(line[start - 1]) || line[start - 1] == '_')) start--;
        string typed = line[start..end];
        if (typed.Length < 2) { _code.CancelCodeCompletion(); return; }
        int left = 60;
        bool Fits(string word) => left > 0 && word.Length > typed.Length && word.StartsWith(typed, StringComparison.OrdinalIgnoreCase);
        void Offer(CodeEdit.CodeCompletionKind kind, string shown, string insert, Color color)
        {
            _code.AddCodeCompletionOption(kind, shown, insert, color);
            left--;
        }
        foreach (string w in Keywords.Concat(TypeWords))
            if (Fits(w)) Offer(CodeEdit.CodeCompletionKind.PlainText, w, w, Palette.Accent);
        if (Definitions() is { } defs)
        {
            foreach (var f in defs.Functions)
                if (Fits(f.Name)) Offer(CodeEdit.CodeCompletionKind.Function, f.Name, f.Name + "(", Palette.Info);
            foreach (string c in BuiltIns.Concat(defs.Constants.Keys))
                if (Fits(c)) Offer(CodeEdit.CodeCompletionKind.Constant, c, c, Palette.Warning);
        }
        // Names the script itself uses: its own functions and variables.
        var own = new HashSet<string>(StringComparer.Ordinal);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(_code.Text, @"[A-Za-z_][A-Za-z0-9_]{2,}"))
            if (m.Index != start && Fits(m.Value) && own.Add(m.Value) && (_defs == null || (!_defs.ByName.ContainsKey(m.Value) && !_defs.Constants.ContainsKey(m.Value))))
                Offer(CodeEdit.CodeCompletionKind.Variable, m.Value, m.Value, Palette.Text);
        _code.UpdateCodeCompletionOptions(true);
    }

    static string TypeName(NssType type) => type.ToString().ToLowerInvariant();

    static string Signature(NssFunction f) =>
        $"{TypeName(f.Returns)} {f.Name}({string.Join(", ", f.Params.Select(p => $"{TypeName(p.Type)} {p.Name}" + (p.Default != null ? " = " + p.Default : "")))})";

    /// <summary>Under the text: what the engine function the caret is in (or on) takes, or the value of the constant it is on.</summary>
    void RefreshScriptHint()
    {
        if (_script == null || _defs == null) { _scriptHint.Text = ""; return; }
        string line = _code.GetLine(_code.GetCaretLine());
        int at = Math.Min(_code.GetCaretColumn(), line.Length);
        static bool Word(char c) => char.IsLetterOrDigit(c) || c == '_';
        string WordEndingAt(int end)
        {
            int start = end;
            while (start > 0 && Word(line[start - 1])) start--;
            return line[start..end];
        }
        int right = at;
        while (right < line.Length && Word(line[right])) right++;
        string on = WordEndingAt(right);
        if (_defs.ByName.TryGetValue(on, out var f)) { _scriptHint.Text = Signature(f); return; }
        if (_defs.Constants.TryGetValue(on, out var c)) { _scriptHint.Text = $"{TypeName(c.Type)} {on} = {c.Value}"; return; }
        // The call the caret is inside: back to the bracket that is still open.
        int depth = 0;
        for (int i = at - 1; i >= 0; i--)
        {
            if (line[i] == ')') depth++;
            else if (line[i] == '(' && depth-- == 0)
            {
                int end = i;
                while (end > 0 && line[end - 1] == ' ') end--;
                if (_defs.ByName.TryGetValue(WordEndingAt(end), out f)) { _scriptHint.Text = Signature(f); return; }
                depth = 0; // an outer call may still be an engine function
            }
        }
        _scriptHint.Text = "";
    }

    // ---- compiling and storing ----

    /// <summary>Where an include comes from: the changed one, then the module as it is now, then the game.</summary>
    Func<string, string?> IncludeResolver(string? changedName = null, byte[]? changed = null, ModuleFile? from = null)
    {
        var module = from ?? _module!;
        return inc =>
        {
            byte[]? bytes = changedName != null && inc.Equals(changedName, StringComparison.OrdinalIgnoreCase) ? changed
                : module.Archive.Find(inc, ScriptEdit.Nss) is { } item ? module.Archive.Read(item)
                : Stage.Read(rm => rm.Read(inc, ResType.Nss));
            return bytes == null ? null : Aurora.Text.Windows1252.GetString(bytes);
        };
    }

    /// <summary>Compiles source bytes as the game would read them. Includes come from the module as it is now, then from the game.</summary>
    (byte[]? Ncs, ScriptFinding? Finding) Compile(string name, byte[] source, string? changedName = null, byte[]? changed = null)
    {
        if (_module == null) return (null, new ScriptFinding(name, 0, "no module"));
        if (Definitions() is not { } defs) return (null, new ScriptFinding(name, 0, T("The game's nwscript.nss could not be read, so nothing can be compiled.")));
        var Include = IncludeResolver(changedName, changed);
        try
        {
            byte[]? ncs = NssCompiler.Compile(Aurora.Text.Windows1252.GetString(source), name, defs, Include, out string error);
            return ncs != null ? (ncs, null) : (null, ScriptFinding.Parse(error, name));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or IndexOutOfRangeException or KeyNotFoundException or NullReferenceException or InvalidCastException or OverflowException)
        {
            // The compiler met something it has no error for.
            return (null, new ScriptFinding(name, 0, e.Message));
        }
    }

    void CheckScript()
    {
        if (_module == null || _script is not { } d) return;
        if (ScriptEdit.Write(_module, d.Text, d.CrLf, d.Kind) is not { } bytes) { _status.Text = EncodingRefusal(); return; }
        var (ncs, finding) = Compile(d.Name, bytes);
        if (ncs != null) { ShowFindings([]); _status.Text = F("{0} compiles: {1} bytes of compiled script. Nothing was stored.", d.Name, ncs.Length); }
        else if (finding!.IsNoEntry) { ShowFindings([]); _status.Text = F("{0} has no main() or StartingConditional(): a file of functions for other scripts, checked when they are compiled.", d.Name); }
        else { ShowFindings([finding]); _status.Text = F("{0} does not compile: {1}", d.Name, FindingText(finding)); }
    }

    static string EncodingRefusal() => T("This text has characters the module's text encoding cannot hold; choose another encoding at the top, or take them out.");

    static string FindingText(ScriptFinding f) => f.Line > 0 ? $"{f.File}({f.Line}): {f.Message}" : $"{f.File}: {f.Message}";

    /// <summary>
    /// Puts the draft into the module: the source, its compiled file when it compiles, and the
    /// compiled files of the module's scripts that include it. One change of the history.
    /// False when the text could not be written.
    /// </summary>
    bool StoreScript(Draft d, string label = "Store script")
    {
        if (_module == null || _readOnly || _saving) return false;
        if (ScriptEdit.Write(_module, d.Text, d.CrLf, d.Kind) is not { } bytes) { _status.Text = EncodingRefusal(); return false; }
        var watch = Stopwatch.StartNew();
        var compiled = new List<(string, byte[])>();
        var findings = new List<ScriptFinding>();
        var (ncs, finding) = Compile(d.Name, bytes);
        bool include = ncs == null && finding!.IsNoEntry;
        if (ncs != null) compiled.Add((d.Name, ncs));
        else if (!include) findings.Add(finding!);

        // The module's other scripts that include this one are stale now.
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var item in _module.Archive.Items)
                if (item.Type == ScriptEdit.Nss) sources[item.Name] = System.Text.Encoding.Latin1.GetString(_module.Archive.Read(item));
        }
        catch (IOException e) { GD.PrintErr("[editor] scripts: " + e.Message); }
        sources[d.Name] = System.Text.Encoding.Latin1.GetString(bytes);
        var users = ncs == null && !include ? [] : ScriptEdit.Dependants(d.Name, sources);
        int again = 0, broken = 0;
        if (users.Count <= DependantLimit)
            foreach (string user in users)
            {
                if (_module.Archive.Find(user, ScriptEdit.Nss) is not { } item) continue;
                var (userNcs, userFinding) = Compile(user, _module.Archive.Read(item), d.Name, bytes);
                if (userNcs != null) { compiled.Add((user, userNcs)); again++; }
                else if (!userFinding!.IsNoEntry) { findings.Add(userFinding); broken++; }
            }

        d.Stored = d.Text;
        var command = ScriptEdit.Store(_module, d.Name, bytes, compiled, label + "\t" + d.Name);
        if (command != null) _history.Do(command);
        if (_script == d) ShowFindings(findings);
        RefreshScriptState();

        string said = ncs != null ? F("Stored {0} and compiled it: {1} bytes.", d.Name, ncs.Length)
            : include ? F("Stored {0}. It has no main() or StartingConditional(), so it is not compiled by itself.", d.Name)
            : F("Stored {0}, but it does not compile: {1}. Its compiled file is as it was.", d.Name, FindingText(finding!));
        if (users.Count > DependantLimit) said += " " + F("{0} scripts include it: too many to compile again here.", users.Count);
        else if (users.Count > 0) said += " " + F("{0} scripts that include it were compiled again.", again) + (broken > 0 ? " " + F("{0} of them do not compile; they are listed under the text.", broken) : "");
        _status.Text = said + " " + T(command != null ? "Not saved yet." : "Nothing in the module changed.");
        GD.Print($"[editor] script {d.Name}: stored in {watch.ElapsedMilliseconds} ms, {users.Count} users, {compiled.Count} compiled");
        return true;
    }

    /// <summary>Stores every draft that differs from the module, as a save does first. False when one could not be written.</summary>
    bool StoreDrafts()
    {
        foreach (var d in _drafts.Values.Where(d => d.Dirty && d != _script).ToList())
            if (!StoreScript(d)) return false;
        return _script is not { Dirty: true } shown || StoreScript(shown); // the shown one last: its findings stay on screen
    }

    void ShowFindings(IReadOnlyList<ScriptFinding> findings, bool bySearch = false)
    {
        _foundBySearch = bySearch;
        _findings.AddThemeColorOverride("font_color", bySearch ? Palette.Text : Palette.Danger);
        _found.Clear();
        _found.AddRange(findings);
        _findings.Clear();
        foreach (var f in findings) _findings.AddItem(FindingText(f));
        _findings.Visible = findings.Count > 0;
        // The first one in the shown script is where the caret goes.
        if (!bySearch && _script != null && findings.FirstOrDefault(f => f.Line > 0 && f.File.Equals(_script.Name, StringComparison.OrdinalIgnoreCase)) is { } here) GoToLine(here.Line);
    }

    void GoToLine(int line)
    {
        if (line < 1 || line > _code.GetLineCount()) return;
        _code.SetCaretLine(line - 1);
        string text = _code.GetLine(line - 1);
        _code.SetCaretColumn(text.Length - text.TrimStart().Length);
        _code.CenterViewportToCaret();
    }

    void GoToFinding(int at)
    {
        if (at < 0 || at >= _found.Count) return;
        var f = _found[at];
        if (_script != null && f.File.Equals(_script.Name, StringComparison.OrdinalIgnoreCase)) { GoToLine(f.Line); _code.GrabFocus(); return; }
        var kept = _found.ToList();
        bool bySearch = _foundBySearch;
        if (!OpenScript(f.File, f.Line)) { _status.Text = F("{0} is not a script of this module; it comes from the game or a hak file.", f.File); return; }
        ShowFindings(kept, bySearch); // the list stays while its scripts are gone through
        GoToLine(f.Line);
    }

    // ---- a new script ----

    void NewScript()
    {
        if (_module == null || _readOnly || _saving) return;
        var form = _form = EditorForm.Show(this, "New script", "Create");
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        var kind = _newScriptKind = form.Row("Starts as", new OptionButton());
        kind.AddItem("Run by an event: void main()");
        kind.AddItem("Asked by a conversation: int StartingConditional()");
        kind.AddItem("Functions for other scripts to include");
        form.Note(T("The name is what events, conversations and #include lines call the script by."));
        file.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string name = file.Text.Trim().ToLowerInvariant();
            if (ScriptEdit.NameRefusal(_module.Archive, name) is { } refused) return T(refused);
            var made = (ScriptKind)kind.Selected;
            // New files end their lines as the original toolset's do.
            if (ScriptEdit.Write(_module, ScriptEdit.Template(made), true, TextKind.Ascii) is not { } bytes) return EncodingRefusal();
            var compiled = new List<(string, byte[])>();
            if (made != ScriptKind.Include && Compile(name, bytes).Ncs is { } ncs) compiled.Add((name, ncs));
            if (ScriptEdit.Store(_module, name, bytes, compiled, "New script\t" + name) is not { } command) return T("The module cannot be changed now.");
            _history.Do(command);
            OpenScript(name);
            _status.Text = F("Script {0} added. Not saved yet.", name);
            return null;
        };
    }

    // ---- after a change of the history ----

    /// <summary>
    /// An undo or redo may have changed a script's stored text or taken the script out. A
    /// draft with nothing typed beyond what was stored follows the module; one with more keeps it.
    /// </summary>
    void SyncScripts()
    {
        if (_module == null) return;
        foreach (var d in _drafts.Values.ToList())
        {
            if (_module.Archive.Find(d.Name, ScriptEdit.Nss) is not { } item)
            {
                _drafts.Remove(d.Name);
                if (_script == d) { HideScript(); ShowNote(d.Name + ".nss", T("This script is no longer in the module.")); }
                continue;
            }
            ScriptSource now;
            try { now = ScriptEdit.Read(_module, _module.Archive.Read(item)); }
            catch (IOException) { continue; }
            if (now.Text == d.Stored) continue;
            bool follows = !d.Dirty;
            d.Stored = now.Text;
            if (!follows) continue;
            d.Text = now.Text;
            d.CrLf = now.CrLf;
            d.Kind = now.Kind;
            if (_script == d) LoadScriptText(d.Text);
        }
        RefreshScriptState();
        RefreshScriptTools();
    }

    // ---- development runs ----

    public bool DevOpenScript(string name, int line = 0) => OpenScript(name, line);
    public void DevNewScript() => NewScript();
    public void DevScriptWizard(bool asks) => ScriptWizardForm(asks);
    public void DevNewScriptKind(int kind) { if (_newScriptKind != null && IsInstanceValid(_newScriptKind)) _newScriptKind.Selected = kind; }
    public string DevScript => _script == null ? "none" : $"{_script.Name} lines {_code.GetLineCount()} dirty {_script.Dirty} caret {_code.GetCaretLine() + 1}";
    public string DevScriptText => _code.Text;
    public void DevScriptType(string text) { _code.Text = text; ScriptTyped(); }
    /// <summary>Development: types at the caret as keys would, so that words are offered.</summary>
    public void DevScriptInsert(string text) { _code.InsertTextAtCaret(text); _code.RequestCodeCompletion(true); }
    public void DevScriptCaret(int line, int column) { _code.SetCaretLine(line - 1); _code.SetCaretColumn(column); }
    public void DevCheckScript() => CheckScript();
    public bool DevStoreScript() => _script != null && StoreScript(_script);
    public void DevHideScript() => HideScript();
    public void DevDeleteScript() => DeleteScript();
    public void DevRenameScript() => RenameScript();
    public string DevFindEverywhere(string find)
    {
        ShowFind(false);
        _findText.Text = find;
        FindEverywhere();
        return $"{_found.Count} listed; first '{(_found.Count > 0 ? FindingText(_found[0]) : "")}'";
    }
    public string DevFind(string find, string? replace = null, bool all = false)
    {
        ShowFind(replace != null);
        _findText.Text = find;
        RefreshFind();
        if (replace == null) return $"{_findCount.Text}; next {FindNext()} at line {_code.GetCaretLine() + 1} selected '{_code.GetSelectedText()}'";
        _replaceText.Text = replace;
        if (all) ReplaceAll(); else { FindNext(); ReplaceOne(); }
        return $"{_findCount.Text}; selected '{_code.GetSelectedText()}'";
    }
    /// <summary>Development: chooses a top-level field of what is shown and opens the script it names.</summary>
    public bool DevFieldScript(string label)
    {
        foreach (var (id, row) in _rows)
        {
            if (row.Label != label || row.Node == null || InstanceFromId(id) is not TreeItem item || item.GetParent() != _properties.GetRoot()) continue;
            item.Select(0);
            BeginEdit(row, null);
            if (!_openScript.Visible) return false;
            OpenFieldScript();
            return _script != null;
        }
        return false;
    }
    public string DevScriptHint => _scriptHint.Text;
    public string DevFindings => string.Join(" | ", _found.Select(FindingText));
    public bool DevFinding(int at) { if (at >= _found.Count) return false; GoToFinding(at); return true; }
    public string DevFirstScript => _module?.Archive.Items.FirstOrDefault(i => i.Type == ScriptEdit.Nss)?.Name ?? "";
    /// <summary>Development: compiles a script as the module holds it, and compares with the module's compiled file.</summary>
    public (bool Compiles, bool Same, bool HasNcs, string Finding) DevCompileStored(string name)
    {
        if (_module?.Archive.Find(name, ScriptEdit.Nss) is not { } item) return (false, false, false, "no source");
        var (ncs, finding) = Compile(name, _module.Archive.Read(item));
        var held = _module.Archive.Find(name, ScriptEdit.Ncs);
        return (ncs != null, ncs != null && held != null && _module.Archive.Read(held).AsSpan().SequenceEqual(ncs), held != null, finding?.Message ?? "");
    }

    public bool DevHas(string name, ushort type) => _module?.Archive.Find(name, type) != null;
    public List<string> DevScriptNames => _module?.Archive.Items.Where(i => i.Type == ScriptEdit.Nss).Select(i => i.Name).ToList() ?? [];
    public string DevScriptSourceOf(string name) =>
        _module?.Archive.Find(name, ScriptEdit.Nss) is { } item ? System.Text.Encoding.Latin1.GetString(_module.Archive.Read(item)) : "";
}
