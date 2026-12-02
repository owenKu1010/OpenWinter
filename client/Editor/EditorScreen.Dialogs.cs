using System.Globalization;
using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Conversations: the lines as a tree over the 3D view, what a creature says and what the
/// player answers under each other, with the chosen line's text, speaker and scripts in a
/// strip below. Every change goes into the edit history at once; the fields a line has
/// beyond those of the strip show in the property panel.
/// </summary>
public partial class EditorScreen
{
    /// <summary>One row of the tree: a pointer, the line it leads to, and where the pointer sits.</summary>
    sealed record Line(DialogSpot Spot, GffStruct Pointer, GffStruct Node, int Index, bool Entry, bool Link);

    /// <summary>More rows than this are not built; such a conversation shows its first part.</summary>
    const int LineLimit = 20000;

    readonly Dictionary<ulong, Line> _lineRows = [];
    readonly Dictionary<string, TreeItem> _linePaths = [];
    readonly HashSet<string> _foldedLines = [];
    string? _dialog;
    GffDocument? _dialogDoc;
    GffStruct? _markedLine;
    bool _markedEntry;
    Control _dialogPanel = null!;
    Tree _lines = null!;
    Label _dialogName = null!, _dialogState = null!, _speakerLabel = null!;
    TextEdit _lineText = null!;
    LineEdit _lineSpeaker = null!, _lineCondition = null!, _lineAction = null!;
    Button _addLine = null!, _deleteLine = null!, _lineUp = null!, _lineDown = null!, _markLine = null!, _linkLine = null!, _goLine = null!,
        _applyLine = null!, _newDialog = null!, _deleteDialog = null!, _openCondition = null!, _openAction = null!,
        _wizardCondition = null!, _wizardAction = null!;
    string _linePath = "";
    bool _fillingLines;
    /// <summary>The rows that show a line, in the order shown.</summary>
    readonly List<TreeItem> _lineOrder = [];
    LineEdit _lineFind = null!;
    Label _lineFindCount = null!;
    Button _copyLine = null!, _pasteLine = null!;
    /// <summary>The branch last copied; it stays while other conversations are opened.</summary>
    DialogBranch? _branch;
    /// <summary>The rows of the strip: a line's boxes and its quest, or the boxes of the conversation as a whole.</summary>
    Control _lineRow = null!, _questRow = null!, _wholeRow = null!;
    OptionButton _lineQuest = null!, _lineQuestEntry = null!;
    /// <summary>What the items of the two lists stand for: a quest's tag ("" for none) and an entry's number.</summary>
    readonly List<string> _questTags = [];
    readonly List<uint> _questEntryIds = [];
    LineEdit _dialogEnd = null!, _dialogAbort = null!, _delayEntry = null!, _delayReply = null!, _lineSound = null!;
    CheckBox _dialogNoZoom = null!;
    /// <summary>The language a line's text is shown and written in, and the line's text in another language beside it.</summary>
    OptionButton _lineLanguage = null!;
    Label _otherLanguage = null!;
    AudioStreamPlayer? _soundPlayer;

    /// <summary>Development: the conversation's lines, to be dragged with the mouse.</summary>
    public Tree DevLineTree => _lines;

    /// <summary>Development: plays a sound as the line's Play button does; true when it is playing, with its length in seconds.</summary>
    public (bool Playing, double Length) DevPlaySound(string name)
    {
        PlaySound(name);
        return _soundPlayer is { } p && IsInstanceValid(p) && p.Stream != null ? (p.Playing, p.Stream.GetLength()) : (false, 0);
    }
    /// <summary>The languages a text can be written in: the game's language number times two (the masculine form).</summary>
    static readonly (uint Id, string Name)[] Languages = [(0, "English"), (2, "French"), (4, "German"), (6, "Italian"), (8, "Spanish"), (10, "Polish"), (260, "Chinese (simplified)"), (258, "Chinese (traditional)"), (256, "Korean"), (262, "Japanese")];
    Button _openEnd = null!, _openAbort = null!, _applyWhole = null!;

    // ---- layout ----

    Control DialogPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _dialogPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("CONVERSATION", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _dialogName = Data(Ui.Text("", Ui.TextStyle.Strong));
        head.AddChild(_dialogName);
        _dialogState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _dialogState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dialogState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_dialogState);
        _deleteDialog = Ui.Ghost("Delete conversation", DeleteDialog);
        _deleteDialog.TooltipText = "Takes this conversation out of the module. Undo brings it back.";
        var back = Ui.Button("Back to the area", HideDialog);
        back.TooltipText = "Shows the area again.";
        foreach (var b in new[] { _deleteDialog, back }) Small(b, head);

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _addLine = Ui.Ghost("Add line", AddLine);
        _addLine.TooltipText = "Adds a line under the chosen one: an answer of the player under a creature's line, a creature's line under an answer or at the start.";
        _deleteLine = Ui.Ghost("Delete line", DeleteLine);
        _deleteLine.TooltipText = "Delete. Takes the chosen line away with the lines under it. A line that a link elsewhere still shows moves to that link.";
        _lineUp = Ui.Ghost("Move up", () => MoveLine(-1));
        _lineUp.TooltipText = "Alt+Up. The game offers lines in the order shown; of a creature's lines it says the first whose condition holds.";
        _lineDown = Ui.Ghost("Move down", () => MoveLine(1));
        _lineDown.TooltipText = "Alt+Down.";
        _markLine = Ui.Ghost("Mark for a link", MarkLine);
        _markLine.TooltipText = "Remembers the chosen line, to link to it from another place.";
        _linkLine = Ui.Ghost("Link marked here", LinkLine);
        _linkLine.TooltipText = "Under the chosen line, adds a link to the marked one: the conversation goes on there. A creature's line links to an answer, an answer to a creature's line.";
        _goLine = Ui.Ghost("Go to its place", GoToPlace);
        _goLine.TooltipText = "A link shows a line that has its place elsewhere; this chooses it there.";
        _copyLine = Ui.Ghost("Copy branch", CopyBranch);
        _copyLine.TooltipText = "Ctrl+C. Remembers the chosen line with the lines under it, to paste here or in another conversation.";
        _pasteLine = Ui.Ghost("Paste branch", PasteBranch);
        _pasteLine.TooltipText = "Ctrl+V. Puts the copied lines under the chosen line as new lines: a creature's line under an answer or at the start, an answer under a creature's line.";
        foreach (var b in new[] { _addLine, _deleteLine, _lineUp, _lineDown, _copyLine, _pasteLine, _markLine, _linkLine, _goLine }) Small(b, tools);

        var find = Ui.HBox(6);
        col.AddChild(find);
        _lineFind = new LineEdit { PlaceholderText = T("Find in the lines: text, speaker or script"), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        _lineFind.AddThemeFontSizeOverride("font_size", 14);
        _lineFind.TextChanged += _ => CountLineFinds();
        _lineFind.TextSubmitted += _ => FindLine(1);
        _lineFind.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Escape) { _lines.GrabFocus(); GetViewport().SetInputAsHandled(); }
            else if (key.Keycode == Key.F3) { FindLine(key.ShiftPressed ? -1 : 1); GetViewport().SetInputAsHandled(); }
        };
        find.AddChild(_lineFind);
        _lineFindCount = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _lineFindCount.CustomMinimumSize = new Vector2(64, 0);
        find.AddChild(_lineFindCount);
        var findNext = Ui.Ghost("Find next", () => FindLine(1));
        findNext.TooltipText = "F3, or Enter in the box. Ctrl+F puts the caret in the box.";
        var findBefore = Ui.Ghost("Find previous", () => FindLine(-1));
        findBefore.TooltipText = "Shift+F3.";
        Small(findNext, find);
        Small(findBefore, find);

        _lines = MakeTree(2);
        _lines.SetColumnExpandRatio(0, 5);
        _lines.SetColumnExpandRatio(1, 2);
        _lines.SetColumnClipContent(0, true);
        _lines.SetColumnClipContent(1, true);
        _lines.ItemSelected += () => { if (!_fillingLines) LineChosen(); };
        _lines.ItemCollapsed += item =>
        {
            if (_fillingLines || item.GetMetadata(0).VariantType != Variant.Type.String) return;
            string path = item.GetMetadata(0).AsString();
            if (item.Collapsed) _foldedLines.Add(path); else _foldedLines.Remove(path);
        };
        _lines.GuiInput += LinesKey;
        // A line dragged onto another under the same line takes its place there.
        _lines.SetDragForwarding(Callable.From<Vector2, Variant>(LineDragData), Callable.From<Vector2, Variant, bool>(LineCanDrop), Callable.From<Vector2, Variant>(LineDrop));
        col.AddChild(_lines);

        var strip = Ui.VBox(6);
        col.AddChild(strip);
        _lineText = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 96), WrapMode = TextEdit.LineWrappingMode.Boundary, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ContextMenuEnabled = false, CaretBlink = true,
        };
        _lineText.AddThemeStyleboxOverride("normal", Styles.Inset(6));
        _lineText.AddThemeStyleboxOverride("focus", Styles.Inset(6));
        _lineText.AddThemeFontSizeOverride("font_size", 15);
        _lineText.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, Keycode: Key.Enter or Key.KpEnter }) { _lineText.AcceptEvent(); ApplyLine(); }
        };
        var languages = Ui.HBox(8);
        strip.AddChild(languages);
        languages.AddChild(Ui.Text("Language", Ui.TextStyle.Small, Palette.TextSecondary));
        _lineLanguage = new OptionButton { FocusMode = FocusModeEnum.None, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            TooltipText = T("The language the text above is shown and written in. A line holds a text for each language; the others stay as they are.") };
        _lineLanguage.AddThemeFontSizeOverride("font_size", 14);
        _lineLanguage.AddItem(T("As stored first"), -1);
        foreach (var (id, name) in Languages) _lineLanguage.AddItem(T(name), (int)id);
        _lineLanguage.ItemSelected += _ => LineChosen();
        languages.AddChild(_lineLanguage);
        _otherLanguage = Ui.Text("", Ui.TextStyle.Small, Palette.TextMuted);
        _otherLanguage.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _otherLanguage.ClipText = true;
        _otherLanguage.TooltipText = T("The line in another language it has, to write beside.");
        _otherLanguage.MouseFilter = MouseFilterEnum.Stop;
        languages.AddChild(_otherLanguage);
        strip.AddChild(_lineText);
        strip.AddChild(LinePreviewRow());
        _lineText.TextChanged += RefreshLinePreview;

        var row = Ui.HBox(8);
        _lineRow = row;
        strip.AddChild(row);
        var into = row;
        Action apply = ApplyLine;
        LineEdit Box(string label, string tooltip, int width, out Label caption)
        {
            caption = Ui.Text(label, Ui.TextStyle.Small, Palette.TextSecondary);
            into.AddChild(caption);
            var box = new LineEdit { CustomMinimumSize = new Vector2(width, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = T(tooltip), AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            box.AddThemeFontSizeOverride("font_size", 14);
            var act = apply;
            box.TextSubmitted += _ => act();
            into.AddChild(box);
            return box;
        }
        _lineSpeaker = Box("Speaker", "The tag of the creature that says the line; empty for the one the conversation belongs to.", 110, out _speakerLabel);
        _lineCondition = Box("Shown when", "A script that answers whether this line shows here; empty: always. It belongs to this place, so a link has its own.", 130, out _);
        _openCondition = Ui.Ghost("Open", () => OpenLineScript(_lineCondition.Text));
        Small(_openCondition, row);
        _wizardCondition = Ui.Ghost("Wizard…", () => LineWizard(true));
        _wizardCondition.TooltipText = T("Writes a condition script from tests chosen in a form and puts it in the box.");
        Small(_wizardCondition, row);
        _lineAction = Box("Runs", "A script run when the line is said or chosen; empty: none.", 130, out _);
        _openAction = Ui.Ghost("Open", () => OpenLineScript(_lineAction.Text));
        Small(_openAction, row);
        _wizardAction = Ui.Ghost("Wizard…", () => LineWizard(false));
        _wizardAction.TooltipText = T("Writes a script of steps chosen in a form, run when the line is said, and puts it in the box.");
        Small(_wizardAction, row);
        _applyLine = Ui.Primary("Apply", ApplyLine);
        _applyLine.TooltipText = "Ctrl+Enter in the text, Enter in the boxes.";
        Small(_applyLine, row);

        // The quest the line moves on: chosen from the module's journal, not typed.
        var quest = Ui.HBox(8);
        _questRow = quest;
        strip.AddChild(quest);
        OptionButton List(string label, string tooltip, int ratio)
        {
            quest.AddChild(Ui.Text(label, Ui.TextStyle.Small, Palette.TextSecondary));
            var list = new OptionButton
            {
                TooltipText = T(tooltip), FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = ratio,
                ClipText = true, FitToLongestItem = false, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            };
            list.AddThemeFontSizeOverride("font_size", 14);
            quest.AddChild(list);
            return list;
        }
        _lineQuest = List("Journal", "When the line is said or chosen, the player's journal gets this quest at the entry beside it. The quests are those of the module's journal.", 2);
        _lineQuest.ItemSelected += at => FillQuestEntries(at >= 0 && at < _questTags.Count ? _questTags[(int)at] : "", null);
        _lineQuestEntry = List("Entry", "The entry of the quest the journal shows from this line on.", 3);
        into = quest;
        _lineSound = Box("Sound", "A sound (.wav) played as the line is said; empty: none.", 110, out _);
        _lineSound.MaxLength = 16;
        var play = Ui.Ghost("Play", () => PlaySound(_lineSound.Text));
        play.TooltipText = "Plays the sound named beside, from the module or the game.";
        Small(play, quest);

        // The conversation as a whole, shown while no line is chosen.
        var whole = Ui.HBox(8);
        _wholeRow = whole;
        strip.AddChild(whole);
        into = whole;
        apply = ApplyWhole;
        _dialogEnd = Box("When it ends", "A script run when the conversation comes to its end; empty: none.", 130, out _);
        _openEnd = Ui.Ghost("Open", () => OpenLineScript(_dialogEnd.Text));
        Small(_openEnd, whole);
        _dialogAbort = Box("When it is broken off", "A script run when the player leaves the conversation before its end; empty: none.", 130, out _);
        _openAbort = Ui.Ghost("Open", () => OpenLineScript(_dialogAbort.Text));
        Small(_openAbort, whole);
        _delayEntry = Box("Wait (creature)", "Milliseconds the creature's lines stay before the next; 0: as the game reckons.", 60, out _);
        _delayReply = Box("Wait (answers)", "Milliseconds the player's answers stay before the next; 0: as the game reckons.", 60, out _);
        _dialogNoZoom = new CheckBox { Text = T("No zoom"), TooltipText = T("The camera stays where it is when the conversation starts."), FocusMode = FocusModeEnum.None };
        _dialogNoZoom.AddThemeFontSizeOverride("font_size", 14);
        whole.AddChild(_dialogNoZoom);
        _applyWhole = Ui.Primary("Apply", ApplyWhole);
        _applyWhole.TooltipText = "Enter in the boxes.";
        Small(_applyWhole, whole);
        return panel;
    }

    static void Small(Button b, Container into)
    {
        b.FocusMode = FocusModeEnum.None;
        b.AddThemeFontSizeOverride("font_size", 13);
        into.AddChild(b);
    }

    /// <summary>The button under the list of areas that adds a conversation.</summary>
    Button DialogTool(Container row) =>
        _newDialog = Tool(row, "New conversation…", NewDialog, "Adds an empty conversation to the module, to give to a creature, a door or a placeable.");

    void RefreshDialogTools()
    {
        bool can = _module != null && !_readOnly && !_saving;
        _newDialog.Disabled = !can;
        bool open = can && _dialogDoc != null && _dialogPanel.Visible;
        var line = ChosenLine();
        bool start = open && line == null && _linePath.Length == 0;
        bool own = open && line is { Link: false };
        _deleteDialog.Disabled = !open;
        _addLine.Disabled = !(start || own);
        _deleteLine.Disabled = !open || line == null;
        int siblings = line == null || _dialogDoc == null ? 0 : DialogEdit.Pointers(_dialogDoc.Root, line.Spot.Owner, line.Spot.Index).Count;
        _lineUp.Disabled = !open || line == null || line.Spot.Position == 0;
        _lineDown.Disabled = !open || line == null || line.Spot.Position >= siblings - 1;
        _markLine.Disabled = line is not { Link: false };
        _copyLine.Disabled = !(_dialogDoc != null && _dialogPanel.Visible) || line == null;
        _pasteLine.Disabled = _branch == null || !(start && _branch.Entry || own && line!.Entry != _branch.Entry);
        _linkLine.Disabled = !own || _markedLine == null || _markedEntry == line!.Entry;
        _goLine.Visible = line is { Link: true };
        _lineText.Editable = own;
        _lineSpeaker.Editable = own && line!.Entry;
        _lineAction.Editable = own;
        _lineCondition.Editable = open && line != null;
        _applyLine.Disabled = !open || line == null;
        _speakerLabel.Modulate = line is { Entry: false } ? new Color(1, 1, 1, 0.4f) : Colors.White;
        _openCondition.Disabled = !IsModuleScript(_lineCondition.Text);
        _openAction.Disabled = !IsModuleScript(_lineAction.Text);
        _wizardCondition.Disabled = !(open && line != null) || _readOnly;
        _wizardAction.Disabled = !own || _readOnly;
        _lineRow.Visible = _questRow.Visible = line != null;
        _lineText.Visible = line != null;
        _wholeRow.Visible = line == null;
        _lineQuest.Disabled = !own;
        _lineQuestEntry.Disabled = !own || _questEntryIds.Count == 0;
        _dialogEnd.Editable = _dialogAbort.Editable = open;
        _dialogNoZoom.Disabled = _applyWhole.Disabled = !open;
        _openEnd.Disabled = !IsModuleScript(_dialogEnd.Text);
        _openAbort.Disabled = !IsModuleScript(_dialogAbort.Text);
    }

    bool IsModuleScript(string name) => _module != null && name.Trim().Length > 0 && _module.Archive.Find(name.Trim().ToLowerInvariant(), ScriptEdit.Nss) != null;

    // ---- the list ----

    void FillDialogs(TreeItem root, string filter)
    {
        if (_index == null || !_index.ByType.TryGetValue(DialogEdit.Dlg, out var all)) return;
        var items = filter.Length == 0 ? all : all.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var head = Heading(_browser, root, F("Conversations ({0})", items.Count));
        if (items.Count == 0) return;
        void Rows(TreeItem parent)
        {
            foreach (var res in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Take(RowLimit))
            {
                var item = _browser.CreateItem(parent);
                item.SetText(0, res.Name);
                string name = res.Name;
                _pick[item.GetInstanceId()] = () => OpenDialog(name);
            }
            More(_browser, parent, items.Count);
        }
        if (filter.Length == 0) Lazy(_browser, head, Rows);
        else Rows(head);
    }

    // ---- showing a conversation ----

    /// <summary>Shows a conversation of the module as a tree. False when the module has none of this name or it cannot be read.</summary>
    bool OpenDialog(string name)
    {
        if (_module == null) return false;
        if (_module.Archive.Find(name, DialogEdit.Dlg) is not { } item)
        {
            _status.Text = F("The module has no conversation named {0}.", name);
            return false;
        }
        GffDocument doc;
        try { doc = _module.Gff(item); }
        catch (Exception e) when (e is IOException or GffFormatException) { _status.Text = F("This resource could not be read: {0}", e.Message); return false; }
        HideScript();
        if (!string.Equals(_dialog, item.Name, StringComparison.OrdinalIgnoreCase))
        {
            _foldedLines.Clear();
            _markedLine = null;
            _linePath = "";
        }
        _dialog = item.Name;
        _dialogDoc = doc;
        _dialogPanel.Visible = true;
        _dialogName.Text = item.Name + ".dlg";
        _blueprint = null;
        FillLines(_linePath);
        _lines.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideDialog()
    {
        HideJournal(); // whatever puts a conversation away puts the journal away too
        HideStore();
        HideEncounter();
        HideSheet();
        HideFactions();
        HideTable();
        if (!_dialogPanel.Visible) return;
        _dialogPanel.Visible = false;
        _dialog = null;
        _dialogDoc = null;
        _markedLine = null;
        _lineRows.Clear();
        _linePaths.Clear();
        _lineOrder.Clear();
        RefreshDialogTools();
        _view.GrabFocus();
    }

    /// <summary>A line's text for a row: its own first text, else what the talk table gives.</summary>
    string LineText(GffStruct node)
    {
        var loc = node.Find("Text")?.Value as GffLocString;
        return _module!.Text(loc, id => Stage.Read(rm => rm.TlkString(id)));
    }

    /// <summary>The language chosen to write in; null for the one the line holds first.</summary>
    uint? LineLanguage(GffStruct node) => _lineLanguage.Selected > 0 ? (uint)_lineLanguage.GetItemId(_lineLanguage.Selected) : null;

    /// <summary>A line's text in one language (masculine or feminine form); "" when it has none in it.</summary>
    string TextIn(GffStruct node, uint language) =>
        node.Find("Text")?.Value is GffLocString loc && loc.Texts.FirstOrDefault(t => t.Id == language) is { } text ? _module!.Text(text.Raw) : "";

    /// <summary>Beside the text: the line in the first other language it holds.</summary>
    void ShowOtherLanguage(Line? line)
    {
        _otherLanguage.Text = "";
        if (line?.Node.Find("Text")?.Value is not GffLocString loc || loc.Texts.Count == 0) return;
        uint shown = LineLanguage(line.Node) ?? FieldEdit.FirstLanguage(loc);
        if (loc.Texts.FirstOrDefault(t => t.Id != shown) is not { } other) return;
        string name = Languages.FirstOrDefault(l => l.Id == (other.Id & ~1u)).Name ?? F("language {0}", other.Id / 2);
        _otherLanguage.Text = T(name) + ": " + _module!.Text(other.Raw).ReplaceLineEndings(" ");
    }

    /// <summary>Plays a sound of the module or the game, as the line would.</summary>
    void PlaySound(string typed)
    {
        string name = typed.Trim().ToLowerInvariant();
        if (name.Length == 0 || _module == null) return;
        byte[]? data = _module.Archive.Find(name, 4) is { } own ? _module.Archive.Read(own) : Stage.Read(rm => rm.Read(name, 4));
        if (OpenWinter.Client.Audio.AudioLoader.Decode(data) is not { } stream) { _status.Text = F("No sound named {0} could be played.", name); return; }
        if (_soundPlayer == null || !IsInstanceValid(_soundPlayer)) AddChild(_soundPlayer = new AudioStreamPlayer());
        _soundPlayer.Stream = stream;
        _soundPlayer.Play();
        _status.Text = F("Playing {0}.", name);
        GD.Print($"[editor] played sound {name}");
    }

    // ---- dragging lines ----

    Variant LineDragData(Vector2 at)
    {
        if (!DialogOpenToChange || _lines.GetItemAtPosition(at) is not { } item || !_lineRows.ContainsKey(item.GetInstanceId())) return default;
        _lines.SetDropModeFlags((int)Tree.DropModeFlagsEnum.OnItem);
        _lines.SetDragPreview(Ui.Text(item.GetText(0), Ui.TextStyle.Small, Palette.TextSecondary));
        return (long)item.GetInstanceId();
    }

    /// <summary>The two rows of a drag, when they are lines under the same line.</summary>
    (TreeItem From, Line Dragged, Line Onto)? LineDropPair(Vector2 at, Variant data)
    {
        if (data.VariantType != Variant.Type.Int || _lines.GetItemAtPosition(at) is not { } onto) return null;
        var from = _lineOrder.FirstOrDefault(i => (long)i.GetInstanceId() == data.AsInt64());
        if (from == null || from == onto || !_lineRows.TryGetValue(from.GetInstanceId(), out var a) || !_lineRows.TryGetValue(onto.GetInstanceId(), out var b)) return null;
        return a.Spot.Owner == b.Spot.Owner && a.Spot.Index == b.Spot.Index ? (from, a, b) : null;
    }

    bool LineCanDrop(Vector2 at, Variant data) => DialogOpenToChange && LineDropPair(at, data) != null;

    void LineDrop(Vector2 at, Variant data)
    {
        _lines.SetDropModeFlags((int)Tree.DropModeFlagsEnum.Disabled);
        if (LineDropPair(at, data) is not var (from, dragged, onto)) return;
        from.Select(0);
        _linePath = from.GetMetadata(0).AsString();
        MoveLine(onto.Spot.Position - dragged.Spot.Position);
    }

    static string Name(GffStruct node, string field) => node.GetRaw(field) is { Length: > 0 } raw ? Encoding.Latin1.GetString(raw) : "";

    /// <summary>Builds the tree anew from the file and chooses the row at <paramref name="choose"/>, or the nearest above it.</summary>
    void FillLines(string choose)
    {
        if (_module == null || _dialogDoc is not { } doc) return;
        _fillingLines = true;
        _lines.Clear();
        _lineRows.Clear();
        _linePaths.Clear();
        _lineOrder.Clear();
        var root = doc.Root;
        var hidden = _lines.CreateItem();
        var start = _lines.CreateItem(hidden);
        int entries = root.GetList(DialogEdit.Entries).Count, replies = root.GetList(DialogEdit.Replies).Count;
        start.SetText(0, T("Start of the conversation"));
        start.SetCustomColor(0, Palette.Accent);
        start.SetMetadata(0, "");
        _linePaths[""] = start;
        _dialogState.Text = F("{0} lines of creatures, {1} answers of the player", entries, replies);

        int made = 0;
        var above = new HashSet<GffStruct>(ReferenceEqualityComparer.Instance);
        void Under(TreeItem parent, DialogOwner owner, int index, string path)
        {
            var pointers = DialogEdit.Pointers(root, owner, index);
            for (int i = 0; i < pointers.Count; i++)
            {
                if (made++ >= LineLimit) return;
                var pointer = pointers[i];
                var item = _lines.CreateItem(parent);
                string here = path.Length == 0 ? i.ToString() : path + "/" + i;
                item.SetMetadata(0, here);
                _linePaths[here] = item;
                if (DialogEdit.Target(root, owner, pointer) is not { } target)
                {
                    item.SetText(0, T("(points at a line the file does not have)"));
                    item.SetCustomColor(0, Palette.Danger);
                    continue;
                }
                bool entry = DialogEdit.LeadsToEntries(owner), link = DialogEdit.IsLink(pointer);
                var line = new Line(new DialogSpot(owner, index, i), pointer, target.Node, target.Index, entry, link);
                _lineRows[item.GetInstanceId()] = line;
                _lineOrder.Add(item);
                PaintLine(item, line);
                if (link || !above.Add(target.Node)) continue;
                Under(item, entry ? DialogOwner.Entry : DialogOwner.Reply, target.Index, here);
                above.Remove(target.Node);
                if (item.GetChildCount() > 0) item.Collapsed = _foldedLines.Contains(here);
            }
        }
        Under(start, DialogOwner.Start, 0, "");
        if (made >= LineLimit) _dialogState.Text += "  ·  " + F("only the first {0} rows are shown", LineLimit);

        // The row asked for, or the nearest one above it that is still there.
        string at = choose;
        while (!_linePaths.ContainsKey(at)) at = at.Contains('/') ? at[..at.LastIndexOf('/')] : "";
        var chosen = _linePaths[at];
        for (var up = chosen.GetParent(); up != null && up != hidden; up = up.GetParent()) up.Collapsed = false;
        chosen.Select(0);
        _lines.ScrollToItem(chosen);
        _fillingLines = false;
        CountLineFinds();
        LineChosen();
    }

    void PaintLine(TreeItem item, Line line)
    {
        string text = LineText(line.Node).ReplaceLineEndings(" ⏎ ");
        if (text.Length == 0) text = T(line.Entry ? "(no text: the conversation ends or goes on without words)" : "(no text: goes on without a choice)");
        string who = line.Entry ? (Name(line.Node, "Speaker") is { Length: > 0 } tag ? tag : T("NPC")) : T("Player");
        item.SetText(0, (line.Link ? "↪ " : "") + who + ":  " + text);
        item.SetTooltipText(0, LineText(line.Node));
        item.SetCustomColor(0, line.Link ? Palette.TextMuted : line.Entry ? Palette.Text : Palette.Info);
        if (ReferenceEquals(line.Node, _markedLine) && !line.Link) item.SetCustomBgColor(0, Palette.Accent with { A = 0.18f });
        string condition = Name(line.Pointer, "Active"), action = Name(line.Node, "Script");
        var notes = new List<string>();
        if (condition.Length > 0) notes.Add(F("when {0}", condition));
        if (action.Length > 0) notes.Add(F("runs {0}", action));
        if (!line.Link && _module!.Text(line.Node.GetRaw(JournalEdit.LineQuest) ?? []) is { Length: > 0 } quest) notes.Add(F("journal {0} {1}", quest, line.Node.GetUInt(JournalEdit.LineEntry)));
        item.SetText(1, string.Join("  ·  ", notes));
        item.SetCustomColor(1, Palette.TextMuted);
    }

    Line? ChosenLine() =>
        _dialogPanel.Visible && _lines.GetSelected() is { } item && _lineRows.TryGetValue(item.GetInstanceId(), out var line) ? line : null;

    /// <summary>A row was chosen: the strip shows its line, the property panel every field of it.</summary>
    void LineChosen()
    {
        if (_module == null || _dialogDoc == null || _lines.GetSelected() is not { } item) return;
        _linePath = item.GetMetadata(0).VariantType == Variant.Type.String ? item.GetMetadata(0).AsString() : "";
        var line = ChosenLine();
        _lineText.Text = line == null ? "" : LineLanguage(line.Node) is uint chosen ? TextIn(line.Node, chosen) : LineText(line.Node);
        _lineText.PlaceholderText = line == null ? T("Choose a line above to change it, or add one.")
            : line.Link ? T("A link: the text is changed at the line's own place.") : "";
        _lineSpeaker.Text = line is { Entry: true } ? _module.Text(line.Node.GetRaw("Speaker") ?? []) : "";
        _lineCondition.Text = line == null ? "" : Name(line.Pointer, "Active");
        _lineAction.Text = line == null ? "" : Name(line.Node, "Script");
        FillQuests(line);
        _dialogEnd.Text = Name(_dialogDoc.Root, "EndConversation");
        _dialogAbort.Text = Name(_dialogDoc.Root, "EndConverAbort");
        _dialogNoZoom.ButtonPressed = _dialogDoc.Root.GetUInt("PreventZoomIn") != 0;
        _delayEntry.Text = _dialogDoc.Root.GetUInt("DelayEntry").ToString(CultureInfo.InvariantCulture);
        _delayReply.Text = _dialogDoc.Root.GetUInt("DelayReply").ToString(CultureInfo.InvariantCulture);
        _lineSound.Text = line is { Link: false } ? Name(line.Node, "Sound") : "";
        ShowOtherLanguage(line);
        string title = _dialog + ".dlg";
        if (line == null) ShowStruct(title + "  ·  " + T("the whole conversation"), _dialogDoc.Root);
        else ShowStruct(title + "  ·  " + (line.Entry ? F("creature's line {0}", line.Index) : F("answer {0}", line.Index)), line.Node);
        RefreshLinePreview();
        RefreshDialogTools();
    }

    /// <summary>Chooses the row where a line has its own place (not a link to it). False when the tree shows no such row.</summary>
    bool ChooseLineNode(GffStruct node)
    {
        foreach (var item in _lineOrder)
        {
            if (!_lineRows.TryGetValue(item.GetInstanceId(), out var line) || line.Link || !ReferenceEquals(line.Node, node)) continue;
            for (var up = item.GetParent(); up != null; up = up.GetParent()) up.Collapsed = false;
            item.Select(0);
            _lines.ScrollToItem(item);
            LineChosen();
            return true;
        }
        return false;
    }

    void LinesKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Delete) { DeleteLine(); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.Up && key.AltPressed) { MoveLine(-1); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.Down && key.AltPressed) { MoveLine(1); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.Insert) { AddLine(); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.F && key.CtrlPressed) { _lineFind.GrabFocus(); _lineFind.SelectAll(); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.F3) { FindLine(key.ShiftPressed ? -1 : 1); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.C && key.CtrlPressed) { CopyBranch(); _lines.AcceptEvent(); }
        else if (key.Keycode == Key.V && key.CtrlPressed) { PasteBranch(); _lines.AcceptEvent(); }
    }

    // ---- finding ----

    /// <summary>
    /// True when a row has what is looked for, capitals and small letters alike: in the line's
    /// text, its speaker or its script, or in the condition of this place. A link is found by
    /// its condition only; the rest is found at the line's own place.
    /// </summary>
    bool LineHas(Line line, string find)
    {
        const StringComparison how = StringComparison.OrdinalIgnoreCase;
        if (Name(line.Pointer, "Active").Contains(find, how)) return true;
        if (line.Link) return false;
        return LineText(line.Node).Contains(find, how) || Name(line.Node, "Script").Contains(find, how)
            || line.Entry && _module!.Text(line.Node.GetRaw("Speaker") ?? []).Contains(find, how);
    }

    void CountLineFinds()
    {
        string find = _lineFind.Text;
        if (find.Length == 0 || _module == null) { _lineFindCount.Text = ""; return; }
        int n = 0;
        foreach (var item in _lineOrder)
            if (_lineRows.TryGetValue(item.GetInstanceId(), out var line) && LineHas(line, find)) n++;
        _lineFindCount.Text = F("{0} found", n);
    }

    /// <summary>Chooses the next row after the chosen one (or the one before it) that has what is looked for, around the end. False when there is none.</summary>
    bool FindLine(int direction)
    {
        string find = _lineFind.Text;
        if (find.Length == 0 || _module == null || _lineOrder.Count == 0) return false;
        int from = _lines.GetSelected() is { } chosen ? _lineOrder.IndexOf(chosen) : -1;
        if (from < 0) from = direction > 0 ? -1 : 0;
        for (int step = 1; step <= _lineOrder.Count; step++)
        {
            int at = ((from + direction * step) % _lineOrder.Count + _lineOrder.Count) % _lineOrder.Count;
            var item = _lineOrder[at];
            if (!_lineRows.TryGetValue(item.GetInstanceId(), out var line) || !LineHas(line, find)) continue;
            for (var up = item.GetParent(); up != null; up = up.GetParent()) up.Collapsed = false;
            item.Select(0);
            _lines.ScrollToItem(item);
            LineChosen();
            return true;
        }
        _status.Text = F("\"{0}\" is not in this conversation.", find);
        return false;
    }

    // ---- a branch copied and pasted ----

    void CopyBranch()
    {
        if (_dialogDoc == null || ChosenLine() is not { } line) return;
        if (DialogEdit.Copy(_dialogDoc.Root, line.Entry, line.Index) is not { } branch) return;
        _branch = branch;
        _status.Text = F("{0} lines copied. Choose where they go and press \"Paste branch\".", branch.Lines)
            + (branch.Dropped > 0 ? " " + F("{0} links to lines outside the branch are not part of the copy.", branch.Dropped) : "");
        RefreshDialogTools();
    }

    void PasteBranch()
    {
        if (!DialogOpenToChange || _branch is not { } branch) return;
        var line = ChosenLine();
        if (line == null && _linePath.Length > 0 || line is { Link: true }) return;
        var owner = line == null ? DialogOwner.Start : line.Entry ? DialogOwner.Entry : DialogOwner.Reply;
        if (DialogEdit.Paste(_dialogDoc!, owner, line?.Index ?? 0, branch, "Paste branch\t" + _dialog) is not { } made)
        {
            _status.Text = T(branch.Entry ? "The copied branch starts with a creature's line: it goes under an answer of the player or at the start."
                : "The copied branch starts with an answer of the player: it goes under a creature's line.");
            return;
        }
        _foldedLines.Remove(_linePath);
        _linePath = PathOf(_linePath, made.Spot.Position);
        _history.Do(made.Command);
        _status.Text = F("{0} lines pasted. Not saved yet.", branch.Lines);
    }

    // ---- changes ----

    bool DialogOpenToChange => _module != null && !_readOnly && !_saving && _dialogDoc != null && _dialog != null;

    static string PathOf(string parent, int position) => parent.Length == 0 ? position.ToString() : parent + "/" + position;

    static string ParentPath(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : "";

    void AddLine()
    {
        if (!DialogOpenToChange) return;
        var line = ChosenLine();
        if (line == null && _linePath.Length > 0 || line is { Link: true }) return;
        var owner = line == null ? DialogOwner.Start : line.Entry ? DialogOwner.Entry : DialogOwner.Reply;
        if (DialogEdit.Add(_dialogDoc!, owner, line?.Index ?? 0, new GffLocString(), "Add line\t" + _dialog) is not { } made) return;
        string path = PathOf(_linePath, made.Spot.Position);
        _foldedLines.Remove(_linePath);
        _linePath = path;
        _history.Do(made.Command);
        _status.Text = DialogEdit.LeadsToEntries(owner) ? T("A creature's line added. Type its text below. Not saved yet.") : T("An answer of the player added. Type its text below. Not saved yet.");
        _lineText.GrabFocus();
    }

    void DeleteLine()
    {
        if (!DialogOpenToChange || ChosenLine() is not { } line) return;
        int entries = _dialogDoc!.Root.GetList(DialogEdit.Entries).Count, replies = _dialogDoc.Root.GetList(DialogEdit.Replies).Count;
        if (DialogEdit.Remove(_dialogDoc, line.Spot, (line.Link ? "Delete link\t" : "Delete line\t") + _dialog) is not { } command) return;
        _linePath = ParentPath(_linePath);
        _history.Do(command);
        int gone = entries + replies - _dialogDoc.Root.GetList(DialogEdit.Entries).Count - _dialogDoc.Root.GetList(DialogEdit.Replies).Count;
        _status.Text = line.Link ? T("Link deleted; the line stays at its own place. Not saved yet.")
            : gone == 0 ? T("The line left this place; a link elsewhere still shows it and is its place now. Not saved yet.")
            : F("{0} lines deleted; Undo brings them back. Not saved yet.", gone);
    }

    void MoveLine(int by)
    {
        if (!DialogOpenToChange || ChosenLine() is not { } line) return;
        if (DialogEdit.Move(_dialogDoc!, line.Spot, by, "Move line\t" + _dialog) is not { } moved) return;
        // The folded state goes with the two rows that change places.
        string from = _linePath, to = PathOf(ParentPath(_linePath), moved.Spot.Position);
        var swapped = _foldedLines.Select(p => Under(p, from) ? to + p[from.Length..] : Under(p, to) ? from + p[to.Length..] : p).ToHashSet();
        _foldedLines.Clear();
        _foldedLines.UnionWith(swapped);
        _linePath = to;
        _history.Do(moved.Command);
        static bool Under(string path, string of) => path == of || path.StartsWith(of + "/", StringComparison.Ordinal);
    }

    void MarkLine()
    {
        if (ChosenLine() is not { Link: false } line) return;
        _markedLine = line.Node;
        _markedEntry = line.Entry;
        FillLines(_linePath);
        _status.Text = T(line.Entry ? "Marked. Choose an answer of the player and press \"Link marked here\"." : "Marked. Choose a creature's line and press \"Link marked here\".");
    }

    void LinkLine()
    {
        if (!DialogOpenToChange || ChosenLine() is not { Link: false } line || _markedLine == null || _markedEntry == line.Entry) return;
        int target = _dialogDoc!.Root.GetList(_markedEntry ? DialogEdit.Entries : DialogEdit.Replies).FindIndex(n => ReferenceEquals(n, _markedLine));
        if (target < 0) { _markedLine = null; RefreshDialogTools(); return; }
        if (DialogEdit.Link(_dialogDoc, line.Entry ? DialogOwner.Entry : DialogOwner.Reply, line.Index, target, "Link line\t" + _dialog) is not { } made) return;
        _foldedLines.Remove(_linePath);
        _linePath = PathOf(_linePath, made.Spot.Position);
        _history.Do(made.Command);
        _status.Text = T("Link added: the conversation goes on at the marked line. Not saved yet.");
    }

    /// <summary>From a link to the row where the line it shows has its place.</summary>
    void GoToPlace()
    {
        if (ChosenLine() is not { Link: true } line) return;
        foreach (var (id, other) in _lineRows)
        {
            if (other.Link || !ReferenceEquals(other.Node, line.Node) || InstanceFromId(id) is not TreeItem item) continue;
            for (var up = item.GetParent(); up != null; up = up.GetParent()) up.Collapsed = false;
            item.Select(0);
            _lines.ScrollToItem(item);
            LineChosen();
            return;
        }
    }

    // ---- the quest of a line, from the journal ----

    /// <summary>The module's quests, or none when it has no journal or the journal cannot be read.</summary>
    List<GffStruct> JournalQuests()
    {
        if (_module?.Archive.Find(JournalEdit.File, JournalEdit.Jrl) is not { } item) return [];
        try { return _module.Gff(item).Root.GetList(JournalEdit.Quests); }
        catch (Exception e) when (e is IOException or GffFormatException) { return []; }
    }

    static string Short(string text, int most) => (text = text.ReplaceLineEndings(" ")).Length > most ? text[..most] + "…" : text;

    /// <summary>Fills the list of quests and chooses the line's; a tag the journal does not have stays in the list, and says so.</summary>
    void FillQuests(Line? line)
    {
        _lineQuest.Clear();
        _questTags.Clear();
        _lineQuest.AddItem(T("(none)"));
        _questTags.Add("");
        string held = line == null ? "" : _module!.Text(line.Node.GetRaw(JournalEdit.LineQuest) ?? []);
        int chosen = 0;
        foreach (var quest in JournalQuests())
        {
            string tag = _module!.Text(quest.GetRaw("Tag") ?? []);
            if (tag.Length == 0) continue;
            if (chosen == 0 && held.Length > 0 && tag.Equals(held, StringComparison.OrdinalIgnoreCase)) chosen = _questTags.Count;
            _lineQuest.AddItem(Short(JournalText(quest, "Name"), 40) + "  ·  " + tag);
            _questTags.Add(tag);
        }
        if (held.Length > 0 && chosen == 0)
        {
            chosen = _questTags.Count;
            _lineQuest.AddItem(F("{0} (not in the journal)", held));
            _questTags.Add(held);
        }
        _lineQuest.Selected = chosen;
        FillQuestEntries(held, line?.Node.GetUInt(JournalEdit.LineEntry));
    }

    /// <summary>Fills the list of a quest's entries and chooses the one with the number, or the first.</summary>
    void FillQuestEntries(string tag, uint? number)
    {
        _lineQuestEntry.Clear();
        _questEntryIds.Clear();
        if (tag.Length > 0)
        {
            var quest = JournalQuests().FirstOrDefault(q => _module!.Text(q.GetRaw("Tag") ?? []).Equals(tag, StringComparison.OrdinalIgnoreCase));
            foreach (var entry in quest?.GetList(JournalEdit.Entries) ?? [])
            {
                uint id = entry.GetUInt("ID");
                _lineQuestEntry.AddItem(id + ":  " + Short(JournalText(entry, "Text"), 60) + (entry.GetUInt("End") != 0 ? "  ·  " + T("ends the quest") : ""));
                _questEntryIds.Add(id);
            }
            if (number is { } n && !_questEntryIds.Contains(n))
            {
                _lineQuestEntry.AddItem(F("{0} (not in the journal)", n));
                _questEntryIds.Add(n);
            }
            if (_questEntryIds.Count > 0) _lineQuestEntry.Selected = Math.Max(0, number is { } wanted ? _questEntryIds.IndexOf(wanted) : 0);
        }
        _lineQuestEntry.Disabled = _lineQuest.Disabled || _questEntryIds.Count == 0;
    }

    /// <summary>Puts the boxes of the conversation as a whole into it, as one change.</summary>
    void ApplyWhole()
    {
        if (!DialogOpenToChange || _dialogDoc == null) return;
        var root = _dialogDoc.Root;
        var parts = new List<IEditCommand>();
        const string label = "Change conversation";
        if (ScriptName(_dialogEnd.Text) is not { } end || ScriptName(_dialogAbort.Text) is not { } abort) return;
        if (end != Name(root, "EndConversation")) parts.Add(new SetFieldCommand(root, "EndConversation", GffType.ResRef, Encoding.Latin1.GetBytes(end), label));
        if (abort != Name(root, "EndConverAbort")) parts.Add(new SetFieldCommand(root, "EndConverAbort", GffType.ResRef, Encoding.Latin1.GetBytes(abort), label));
        uint zoom = _dialogNoZoom.ButtonPressed ? 1u : 0u;
        if (zoom != root.GetUInt("PreventZoomIn")) parts.Add(new SetFieldCommand(root, "PreventZoomIn", GffType.Byte, zoom, label));
        foreach (var (box, field) in new[] { (_delayEntry, "DelayEntry"), (_delayReply, "DelayReply") })
        {
            if (!uint.TryParse(box.Text.Trim().Length == 0 ? "0" : box.Text.Trim(), out uint wait)) { _status.Text = F("\"{0}\" is not a whole number of milliseconds.", box.Text.Trim()); return; }
            if (wait != root.GetUInt(field)) parts.Add(new SetFieldCommand(root, field, GffType.Dword, wait, label));
        }
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the conversation already holds this."); return; }
        _history.Do(new CompositeCommand(label + "\t" + _dialog, parts));
        _status.Text = T("Conversation changed. Not saved yet.");
    }

    void OpenLineScript(string name)
    {
        name = name.Trim().ToLowerInvariant();
        if (name.Length > 0) OpenScript(name);
    }

    /// <summary>A script name as typed, checked; null (and the status line says why) when it cannot be one.</summary>
    string? ScriptName(string typed)
    {
        string name = typed.Trim().ToLowerInvariant();
        if (name.Length <= ResourceEdit.NameSize && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')) return name;
        _status.Text = F("\"{0}\" is not a script name: letters without accents, digits and the underscore, 16 at most.", typed.Trim());
        return null;
    }

    /// <summary>Puts what the strip holds into the chosen line, as one change.</summary>
    /// <summary>The wizard opened from a line's box: the script it writes goes in the box and the line is applied.</summary>
    void LineWizard(bool condition)
    {
        if (!DialogOpenToChange || ChosenLine() == null) return;
        string stem = (_dialogName.Text.Replace(".dlg", "") + (condition ? "_if" : "_do")).ToLowerInvariant();
        if (stem.Length > ResourceEdit.NameSize - 2) stem = stem[..(ResourceEdit.NameSize - 2)];
        string suggested = stem;
        for (int n = 1; _module!.Archive.Find(suggested, ScriptEdit.Nss) != null && n < 100; n++) suggested = stem + n.ToString("00");
        ScriptWizardForm(condition, suggested, name =>
        {
            (condition ? _lineCondition : _lineAction).Text = name;
            ApplyLine();
        });
    }

    void ApplyLine()
    {
        if (!DialogOpenToChange || ChosenLine() is not { } line) return;
        string text = _lineText.Text, speaker = _lineSpeaker.Text.Trim();
        if (!line.Link && (text + speaker).Any(c => c > 0x7E) && !_module!.Encoding.Certain && !_encodingChosen)
        {
            AskEncoding(EncodingQuestion(), ApplyLine);
            return;
        }
        var parts = new List<IEditCommand>();
        try
        {
            if (ScriptName(_lineCondition.Text) is not { } condition) return;
            if (condition != Name(line.Pointer, "Active")) parts.Add(new SetFieldCommand(line.Pointer, "Active", GffType.ResRef, Encoding.Latin1.GetBytes(condition), "Change line"));
            if (!line.Link)
            {
                if (ScriptName(_lineAction.Text) is not { } action) return;
                if (action != Name(line.Node, "Script")) parts.Add(new SetFieldCommand(line.Node, "Script", GffType.ResRef, Encoding.Latin1.GetBytes(action), "Change line"));
                var loc = line.Node.Find("Text")?.Value as GffLocString ?? new GffLocString();
                if (ScriptName(_lineSound.Text) is not { } sound) return;
                if (sound != Name(line.Node, "Sound")) parts.Add(new SetFieldCommand(line.Node, "Sound", GffType.ResRef, Encoding.Latin1.GetBytes(sound), "Change line"));
                if (FieldEdit.WithText(loc, LineLanguage(line.Node) ?? FieldEdit.FirstLanguage(loc), text, _module!.TextEncoding, _module.Text) is { } changed)
                    parts.Add(new SetFieldCommand(line.Node, "Text", GffType.LocString, changed, "Change line"));
                if (line.Entry && speaker != _module.Text(line.Node.GetRaw("Speaker") ?? []))
                    parts.Add(new SetFieldCommand(line.Node, "Speaker", GffType.String, TextCodec.Encode(speaker, _module.TextEncoding), "Change line"));
                string quest = _lineQuest.Selected >= 0 && _lineQuest.Selected < _questTags.Count ? _questTags[_lineQuest.Selected] : "";
                if (!quest.Equals(_module.Text(line.Node.GetRaw(JournalEdit.LineQuest) ?? []), StringComparison.OrdinalIgnoreCase))
                    parts.Add(new SetFieldCommand(line.Node, JournalEdit.LineQuest, GffType.String, TextCodec.Encode(quest, _module.TextEncoding), "Change line"));
                if (quest.Length > 0 && _lineQuestEntry.Selected >= 0 && _lineQuestEntry.Selected < _questEntryIds.Count)
                {
                    uint number = _questEntryIds[_lineQuestEntry.Selected];
                    if (line.Node.Find(JournalEdit.LineEntry) == null || number != line.Node.GetUInt(JournalEdit.LineEntry))
                        parts.Add(new SetFieldCommand(line.Node, JournalEdit.LineEntry, GffType.Dword, number, "Change line"));
                }
            }
        }
        catch (EncoderFallbackException)
        {
            AskEncoding(F("{0} cannot hold this text. Choose the encoding to write new text in, or cancel and change the text. Text already in the module is never converted; a module that mixes encodings may show some of its text wrongly in the original game.", EncodingName(_module!.TextEncoding)), ApplyLine);
            return;
        }
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the line already holds this."); return; }
        _history.Do(new CompositeCommand("Change line\t" + _dialog, parts));
        _status.Text = T("Line changed. Not saved yet.");
    }

    void NewDialog()
    {
        if (_module == null || _readOnly || _saving) return;
        var form = _form = EditorForm.Show(this, "New conversation", "Create");
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        form.Note(T("The name is what a creature's, a door's or a placeable's Conversation field calls it by."));
        file.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string name = file.Text.Trim().ToLowerInvariant();
            if (DialogEdit.NameRefusal(_module.Archive, name) is { } refused) return T(refused);
            _history.Do(new AddResourceCommand(_module, name, DialogEdit.Dlg, DialogEdit.New().ToBytes(), "New conversation\t" + name));
            OpenDialog(name);
            _status.Text = F("Conversation {0} added. Not saved yet.", name);
            return null;
        };
    }

    void DeleteDialog()
    {
        if (!DialogOpenToChange) return;
        string name = _dialog!;
        _history.Do(new RemoveResourceCommand(_module!, name, DialogEdit.Dlg, "Delete conversation\t" + name)); // the history's change closes it
        _status.Text = F("Conversation {0} deleted; Undo brings it back. Not saved yet.", name);
    }

    // ---- after a change of the history ----

    /// <summary>The file's tree may be another one now, or the conversation gone: the rows are built anew.</summary>
    void SyncDialogs()
    {
        if (_module == null || !_dialogPanel.Visible || _dialog == null) { RefreshDialogTools(); return; }
        if (_module.Archive.Find(_dialog, DialogEdit.Dlg) is not { } item)
        {
            string name = _dialog;
            HideDialog();
            ShowNote(name + ".dlg", T("This conversation is no longer in the module."));
            return;
        }
        try { _dialogDoc = _module.Gff(item); }
        catch (Exception e) when (e is IOException or GffFormatException) { HideDialog(); return; }
        if (_markedLine != null && !_dialogDoc.Root.GetList(_markedEntry ? DialogEdit.Entries : DialogEdit.Replies).Any(n => ReferenceEquals(n, _markedLine))) _markedLine = null;
        FillLines(_linePath);
    }

    // ---- development runs ----

    public IReadOnlyList<string> DevDialogNames =>
        _index != null && _index.ByType.TryGetValue(DialogEdit.Dlg, out var all) ? all.Select(i => i.Name).ToList() : [];
    public bool DevOpenDialog(string name) => OpenDialog(name);
    public void DevHideDialog() => HideDialog();
    public void DevNewDialog() => NewDialog();
    public void DevDeleteDialog() => DeleteDialog();
    public string DevDialog => _dialog == null || _dialogDoc == null ? "none"
        : $"{_dialog} entries {_dialogDoc.Root.GetList(DialogEdit.Entries).Count} replies {_dialogDoc.Root.GetList(DialogEdit.Replies).Count} rows {_lineRows.Count} at '{_linePath}'";
    public string DevLine => ChosenLine() is { } l ? $"{(l.Link ? "link to " : "")}{(l.Entry ? "entry" : "reply")} {l.Index} '{LineText(l.Node)}' when '{Name(l.Pointer, "Active")}' runs '{Name(l.Node, "Script")}'" : "start";
    public bool DevChooseLine(string path)
    {
        if (!_linePaths.TryGetValue(path, out var item)) return false;
        for (var up = item.GetParent(); up != null; up = up.GetParent()) up.Collapsed = false;
        item.Select(0);
        _lines.ScrollToItem(item);
        LineChosen();
        return true;
    }
    public void DevAddLine() => AddLine();
    public void DevDeleteLine() => DeleteLine();
    public void DevMoveLine(int by) => MoveLine(by);
    public void DevMarkLine() => MarkLine();
    public void DevLinkLine() => LinkLine();
    public void DevGoToPlace() => GoToPlace();
    public string DevFindLine(string find, int direction = 1)
    {
        _lineFind.Text = find;
        CountLineFinds();
        return $"{_lineFindCount.Text}; found {FindLine(direction)} at '{_linePath}'";
    }
    /// <summary>Development: chooses a quest by its tag and an entry by its number in the strip's lists, and applies.</summary>
    public string DevLineQuest(string tag, uint number)
    {
        int quest = _questTags.FindIndex(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase));
        if (quest < 0) return $"no quest {tag} among {_questTags.Count}";
        _lineQuest.Selected = quest;
        FillQuestEntries(_questTags[quest], null);
        int entry = _questEntryIds.IndexOf(number);
        if (tag.Length > 0 && entry < 0) return $"no entry {number} among {_questEntryIds.Count}";
        if (entry >= 0) _lineQuestEntry.Selected = entry;
        ApplyLine();
        return $"quests listed {_questTags.Count - 1}, entries listed {_questEntryIds.Count}; chosen '{_lineQuest.GetItemText(_lineQuest.Selected)}' / '{(_lineQuestEntry.Selected >= 0 ? _lineQuestEntry.GetItemText(_lineQuestEntry.Selected) : "")}'";
    }
    public void DevWholeType(string? end, string? abort = null, bool? noZoom = null)
    {
        if (end != null) _dialogEnd.Text = end;
        if (abort != null) _dialogAbort.Text = abort;
        if (noZoom is { } z) _dialogNoZoom.ButtonPressed = z;
        ApplyWhole();
    }
    public string DevWhole => _dialogDoc == null ? "none" : $"ends '{Name(_dialogDoc.Root, "EndConversation")}' broken off '{Name(_dialogDoc.Root, "EndConverAbort")}' no zoom {_dialogDoc.Root.GetUInt("PreventZoomIn")}";
    public void DevCopyBranch() => CopyBranch();
    public void DevPasteBranch() => PasteBranch();
    public void DevLineType(string? text, string? speaker = null, string? condition = null, string? action = null)
    {
        if (text != null) _lineText.Text = text;
        if (speaker != null) _lineSpeaker.Text = speaker;
        if (condition != null) _lineCondition.Text = condition;
        if (action != null) _lineAction.Text = action;
        ApplyLine();
    }
    /// <summary>Development: the conversation as the game's own reader takes it from the bytes a save would write.</summary>
    public string DevDialogInGame(string name)
    {
        if (_module?.Archive.Find(name, DialogEdit.Dlg) is not { } item) return "not in the module";
        try
        {
            var game = OpenWinter.Game.Conversations.Dialog.Load(OpenWinter.Aurora.Formats.Gff.Read(_module.Gff(item).ToBytes()));
            int links = game.Entries.Concat(game.Replies).Sum(n => n.Links.Count(l => l.IsChild));
            bool whole = game.Starts.All(l => l.Index < game.Entries.Count) && game.Entries.All(n => n.Links.All(l => l.Index < game.Replies.Count)) && game.Replies.All(n => n.Links.All(l => l.Index < game.Entries.Count));
            return $"starts {game.Starts.Count} entries {game.Entries.Count} replies {game.Replies.Count} links {links} every pointer in range {whole}";
        }
        catch (Exception e) { return "the game's reader refuses it: " + e.Message; }
    }
    /// <summary>Development: the tree as text, one row a line, indented by depth.</summary>
    public string DevLines(int limit = 40)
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
        if (_lines.GetRoot() is { } root) Walk(root, 0);
        return sb.ToString();
    }
}
