using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module's journal: its quests as a tree over the 3D view, each with the entries the
/// player's journal shows as the quest goes on, and the chosen one's name or text, tag and
/// numbers in a strip below. A module that has no journal yet gets one with its first quest.
/// </summary>
public partial class EditorScreen
{
    /// <summary>What the journal's five priorities are called, highest first, as the format numbers them from 0.</summary>
    static readonly string[] Priorities = ["Highest", "High", "Medium", "Low", "Lowest"];

    /// <summary>One row of the journal's tree: a quest, or an entry of it (<c>Entry</c> negative for the quest itself).</summary>
    readonly record struct JournalRow(int Quest, int Entry, GffStruct Node);

    readonly Dictionary<ulong, JournalRow> _journalRows = [];
    GffDocument? _journalDoc;
    Control _journalPanel = null!;
    Tree _journal = null!;
    Label _journalState = null!, _journalTagLabel = null!, _journalPriorityLabel = null!, _journalXpLabel = null!, _journalIdLabel = null!;
    TextEdit _journalText = null!;
    OptionButton _journalLanguage = null!;
    LineEdit _journalTag = null!, _journalXp = null!, _journalId = null!;
    OptionButton _journalPriority = null!;
    CheckBox _journalEnd = null!;
    Button _openJournal = null!, _addQuest = null!, _addEntry = null!, _deleteJournalRow = null!, _journalUp = null!, _journalDown = null!, _applyJournal = null!;
    /// <summary>The row to choose when the tree is built anew: a quest's place, and an entry's under it or -1.</summary>
    (int Quest, int Entry) _journalAt = (-1, -1);
    bool _fillingJournal;
    Button _whereUsed = null!;
    ItemList _journalUses = null!;
    /// <summary>The places last listed that call a quest, and the quest's place in the journal.</summary>
    readonly List<JournalEdit.QuestUse> _questUses = [];
    int _usesOfQuest = -1;
    /// <summary>More places than this are not listed.</summary>
    const int UseLimit = 500;

    // ---- layout ----

    Control JournalPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _journalPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("JOURNAL", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        head.AddChild(Data(Ui.Text("module.jrl", Ui.TextStyle.Strong)));
        _journalState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _journalState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _journalState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_journalState);
        var back = Ui.Button("Back to the area", HideJournal);
        back.TooltipText = "Shows the area again.";
        Small(back, head);

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _addQuest = Ui.Ghost("Add quest", AddQuest);
        _addQuest.TooltipText = "Adds a quest: a heading in the player's journal, with a tag that scripts and conversations call it by.";
        _addEntry = Ui.Ghost("Add entry", AddJournalEntry);
        _addEntry.TooltipText = "Insert. Adds an entry to the chosen quest: the text the journal shows when the quest stands at the entry's number.";
        _deleteJournalRow = Ui.Ghost("Delete", DeleteJournalRow);
        _deleteJournalRow.TooltipText = "Delete. Takes out the chosen entry, or the chosen quest with its entries.";
        _journalUp = Ui.Ghost("Move up", () => MoveJournalRow(-1));
        _journalUp.TooltipText = "Alt+Up.";
        _journalDown = Ui.Ghost("Move down", () => MoveJournalRow(1));
        _journalDown.TooltipText = "Alt+Down.";
        _whereUsed = Ui.Ghost("Where used", ListQuestUses);
        _whereUsed.TooltipText = "Lists the conversation lines that move the chosen quest on and the script lines that name its tag. A click on one shows it.";
        _journalPlotWizard = Ui.Ghost("Plot wizard…", PlotWizardForm);
        _journalPlotWizard.TooltipText = "Makes a quest in one go: its journal quest, a conversation for whoever gives it, and the scripts that run it.";
        foreach (var b in new[] { _addQuest, _addEntry, _deleteJournalRow, _journalUp, _journalDown, _whereUsed, _journalPlotWizard }) Small(b, tools);

        _journal = MakeTree(2);
        _journal.SetColumnExpandRatio(0, 5);
        _journal.SetColumnExpandRatio(1, 2);
        _journal.SetColumnClipContent(0, true);
        _journal.SetColumnClipContent(1, true);
        _journal.ItemSelected += () => { if (!_fillingJournal) JournalChosen(); };
        _journal.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Delete) { DeleteJournalRow(); _journal.AcceptEvent(); }
            else if (key.Keycode == Key.Up && key.AltPressed) { MoveJournalRow(-1); _journal.AcceptEvent(); }
            else if (key.Keycode == Key.Down && key.AltPressed) { MoveJournalRow(1); _journal.AcceptEvent(); }
            else if (key.Keycode == Key.Insert) { AddJournalEntry(); _journal.AcceptEvent(); }
        };
        col.AddChild(_journal);

        _journalUses = new ItemList { Visible = false, CustomMinimumSize = new Vector2(0, 112), AutoTranslateMode = AutoTranslateModeEnum.Disabled, FocusMode = FocusModeEnum.None };
        _journalUses.AddThemeStyleboxOverride("panel", Styles.Inset(4));
        _journalUses.AddThemeFontSizeOverride("font_size", 14);
        _journalUses.ItemSelected += at => GoToQuestUse((int)at);
        col.AddChild(_journalUses);

        var strip = Ui.VBox(6);
        col.AddChild(strip);
        var languages = Ui.HBox(8);
        strip.AddChild(languages);
        languages.AddChild(Ui.Text("Language", Ui.TextStyle.Small, Palette.TextSecondary));
        _journalLanguage = new OptionButton { FocusMode = FocusModeEnum.None, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            TooltipText = T("The language the text below is shown and written in. A quest or entry holds a text for each language; the others stay as they are.") };
        _journalLanguage.AddThemeFontSizeOverride("font_size", 14);
        _journalLanguage.AddItem(T("As stored first"), -1);
        foreach (var (id, name) in Languages) _journalLanguage.AddItem(T(name), (int)id);
        _journalLanguage.ItemSelected += _ => JournalChosen();
        languages.AddChild(_journalLanguage);
        _journalText = new TextEdit
        {
            CustomMinimumSize = new Vector2(0, 96), WrapMode = TextEdit.LineWrappingMode.Boundary, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ContextMenuEnabled = false, CaretBlink = true,
        };
        _journalText.AddThemeStyleboxOverride("normal", Styles.Inset(6));
        _journalText.AddThemeStyleboxOverride("focus", Styles.Inset(6));
        _journalText.AddThemeFontSizeOverride("font_size", 15);
        _journalText.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, Keycode: Key.Enter or Key.KpEnter }) { _journalText.AcceptEvent(); ApplyJournal(); }
        };
        strip.AddChild(_journalText);

        var row = Ui.HBox(8);
        strip.AddChild(row);
        LineEdit Box(string label, string tooltip, int width, bool grow, out Label caption)
        {
            caption = Ui.Text(label, Ui.TextStyle.Small, Palette.TextSecondary);
            row.AddChild(caption);
            var box = new LineEdit { CustomMinimumSize = new Vector2(width, 0), TooltipText = T(tooltip), AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            if (grow) box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            box.AddThemeFontSizeOverride("font_size", 14);
            box.TextSubmitted += _ => ApplyJournal();
            row.AddChild(box);
            return box;
        }
        _journalTag = Box("Tag", "What scripts and conversations call the quest by, as in AddJournalQuestEntry and a conversation line's Quest.", 150, true, out _journalTagLabel);
        _journalPriorityLabel = Ui.Text("Priority", Ui.TextStyle.Small, Palette.TextSecondary);
        row.AddChild(_journalPriorityLabel);
        _journalPriority = new OptionButton { TooltipText = T("Where the quest stands among the others in the player's journal."), FocusMode = FocusModeEnum.None };
        foreach (string p in Priorities) _journalPriority.AddItem(T(p));
        _journalPriority.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(_journalPriority);
        _journalXp = Box("XP", "Experience the quest is worth; scripts read it with GetJournalQuestExperience.", 70, false, out _journalXpLabel);
        _journalId = Box("Number", "The number scripts and conversations set the quest to, to show this entry. Each entry of a quest has its own.", 70, false, out _journalIdLabel);
        _journalEnd = new CheckBox { Text = T("Ends the quest"), TooltipText = T("At this entry the quest moves to the finished quests of the player's journal."), FocusMode = FocusModeEnum.None };
        _journalEnd.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(_journalEnd);
        var gap = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(gap);
        _applyJournal = Ui.Primary("Apply", ApplyJournal);
        _applyJournal.TooltipText = "Ctrl+Enter in the text, Enter in the boxes.";
        Small(_applyJournal, row);
        return panel;
    }

    /// <summary>The button under the list of areas that shows the journal.</summary>
    Button JournalTool(Container row) =>
        _openJournal = Tool(row, "Journal…", () => OpenJournal(), "Shows the module's quests and the entries the player's journal has for each.");

    void RefreshJournalTools()
    {
        bool can = _module != null && !_readOnly && !_saving;
        _openJournal.Disabled = _module == null;
        bool open = can && _journalPanel.Visible;
        var row = ChosenJournalRow();
        bool quest = row is { Entry: < 0 }, entry = row is { Entry: >= 0 };
        _addQuest.Disabled = !open;
        _journalPlotWizard.Disabled = !open;
        _addEntry.Disabled = !open || row == null;
        _deleteJournalRow.Disabled = !open || row == null;
        _whereUsed.Disabled = _module == null || !_journalPanel.Visible || row == null;
        int siblings = row is not { } r || _journalDoc == null ? 0
            : r.Entry < 0 ? _journalDoc.Root.GetList(JournalEdit.Quests).Count : _journalDoc.Root.GetList(JournalEdit.Quests)[r.Quest].GetList(JournalEdit.Entries).Count;
        int at = row is { } rr ? (rr.Entry < 0 ? rr.Quest : rr.Entry) : 0;
        _journalUp.Disabled = !open || row == null || at == 0;
        _journalDown.Disabled = !open || row == null || at >= siblings - 1;
        _journalText.Editable = open && row != null;
        _applyJournal.Disabled = !open || row == null;
        foreach (var c in new Control[] { _journalTagLabel, _journalTag, _journalPriorityLabel, _journalPriority, _journalXpLabel, _journalXp }) c.Visible = !entry;
        foreach (var c in new Control[] { _journalIdLabel, _journalId, _journalEnd }) c.Visible = entry;
        _journalTag.Editable = _journalXp.Editable = open && quest;
        _journalPriority.Disabled = !(open && quest);
        _journalId.Editable = open && entry;
        _journalEnd.Disabled = !(open && entry);
    }

    // ---- showing the journal ----

    /// <summary>Shows the module's journal; an empty tree when the module has none yet.</summary>
    bool OpenJournal()
    {
        if (_module == null) return false;
        GffDocument? doc = null;
        if (_module.Archive.Find(JournalEdit.File, JournalEdit.Jrl) is { } item)
        {
            try { doc = _module.Gff(item); }
            catch (Exception e) when (e is IOException or GffFormatException) { _status.Text = F("This resource could not be read: {0}", e.Message); return false; }
        }
        HideScript();
        HideDialog();
        _journalDoc = doc;
        _journalPanel.Visible = true;
        _blueprint = null;
        FillJournal();
        _journal.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideJournal()
    {
        if (!_journalPanel.Visible) return;
        _journalPanel.Visible = false;
        _journalDoc = null;
        _journalRows.Clear();
        RefreshJournalTools();
        _view.GrabFocus();
    }

    string JournalText(GffStruct node, string field) => _module!.Text(node.Find(field)?.Value as GffLocString, id => Stage.Read(rm => rm.TlkString(id)));

    /// <summary>Builds the tree anew from the file and chooses the row at <see cref="_journalAt"/>, or the nearest one there is.</summary>
    void FillJournal()
    {
        if (_module == null) return;
        _fillingJournal = true;
        _journal.Clear();
        _journalRows.Clear();
        var hidden = _journal.CreateItem();
        var quests = _journalDoc?.Root.GetList(JournalEdit.Quests) ?? [];
        int entriesInAll = 0;
        TreeItem? chosen = null;
        for (int q = 0; q < quests.Count; q++)
        {
            var quest = quests[q];
            var item = _journal.CreateItem(hidden);
            string name = JournalText(quest, "Name").ReplaceLineEndings(" ");
            item.SetText(0, name.Length > 0 ? name : T("(no name)"));
            item.SetCustomColor(0, Palette.Accent);
            uint priority = quest.GetUInt("Priority", 2);
            item.SetText(1, _module.Text(quest.GetRaw("Tag") ?? []) + "  ·  " + T(Priorities[Math.Min(priority, 4)]));
            item.SetCustomColor(1, Palette.TextMuted);
            _journalRows[item.GetInstanceId()] = new JournalRow(q, -1, quest);
            if (q == _journalAt.Quest || chosen == null && q == quests.Count - 1 && _journalAt.Quest >= quests.Count) chosen = item;
            var entries = quest.GetList(JournalEdit.Entries);
            entriesInAll += entries.Count;
            for (int e = 0; e < entries.Count; e++)
            {
                var entry = entries[e];
                var row = _journal.CreateItem(item);
                string text = JournalText(entry, "Text").ReplaceLineEndings(" ⏎ ");
                row.SetText(0, entry.GetUInt("ID") + ":  " + (text.Length > 0 ? text : T("(no text)")));
                row.SetTooltipText(0, JournalText(entry, "Text"));
                if (entry.GetUInt("End") != 0) { row.SetText(1, T("ends the quest")); row.SetCustomColor(1, Palette.TextMuted); }
                _journalRows[row.GetInstanceId()] = new JournalRow(q, e, entry);
                if (q == _journalAt.Quest && (e == _journalAt.Entry || e == entries.Count - 1 && _journalAt.Entry >= entries.Count)) chosen = row;
            }
        }
        _journalState.Text = _journalDoc == null ? T("The module has no journal yet; the first quest makes one.") : F("{0} quests, {1} entries", quests.Count, entriesInAll);
        if (chosen != null)
        {
            chosen.Select(0);
            _journal.ScrollToItem(chosen);
        }
        _fillingJournal = false;
        // The place wanted stays as it was: a quest that Undo brings back is chosen again.
        var wanted = _journalAt;
        JournalChosen();
        _journalAt = wanted;
    }

    JournalRow? ChosenJournalRow() =>
        _journalPanel.Visible && _journal.GetSelected() is { } item && _journalRows.TryGetValue(item.GetInstanceId(), out var row) ? row : null;

    /// <summary>A row was chosen: the strip shows it, the property panel every field of it.</summary>
    uint? JournalLanguage() => _journalLanguage.Selected > 0 ? (uint)_journalLanguage.GetItemId(_journalLanguage.Selected) : null;

    void JournalChosen()
    {
        if (_module == null) return;
        var row = ChosenJournalRow();
        if (row?.Quest != _usesOfQuest) ShowQuestUses([], -1); // the list is of another quest
        if (row is { } r)
        {
            _journalAt = (r.Quest, r.Entry);
            bool quest = r.Entry < 0;
            _journalText.Text = JournalLanguage() is { } language
                ? r.Node.Find(quest ? "Name" : "Text")?.Value is GffLocString held && held.Texts.FirstOrDefault(t => t.Id == language) is { } one ? _module.Text(one.Raw) : ""
                : JournalText(r.Node, quest ? "Name" : "Text");
            _journalText.PlaceholderText = "";
            if (quest)
            {
                _journalTag.Text = _module.Text(r.Node.GetRaw("Tag") ?? []);
                _journalPriority.Selected = (int)Math.Min(r.Node.GetUInt("Priority", 2), 4);
                _journalXp.Text = r.Node.GetUInt("XP").ToString();
                ShowStruct("module.jrl  ·  " + F("quest {0}", r.Quest), r.Node);
            }
            else
            {
                _journalId.Text = r.Node.GetUInt("ID").ToString();
                _journalEnd.ButtonPressed = r.Node.GetUInt("End") != 0;
                ShowStruct("module.jrl  ·  " + F("quest {0}, entry {1}", r.Quest, r.Node.GetUInt("ID")), r.Node);
            }
        }
        else
        {
            _journalText.Text = "";
            _journalText.PlaceholderText = T("Choose a quest or an entry above to change it, or add a quest.");
            if (_journalDoc != null) ShowStruct("module.jrl", _journalDoc.Root);
            else ShowNote("module.jrl", T("The module has no journal yet; the first quest makes one."));
        }
        RefreshJournalTools();
    }

    // ---- changes ----

    bool JournalOpenToChange => _module != null && !_readOnly && !_saving && _journalPanel.Visible;

    void AddQuest()
    {
        if (!JournalOpenToChange) return;
        if (_journalDoc == null)
        {
            // The first quest comes with the file.
            var made = JournalEdit.New();
            JournalEdit.AddQuest(made, new GffLocString(), "quest", "Add quest").Command.Do();
            _journalAt = (0, -1);
            _history.Do(new AddResourceCommand(_module!, JournalEdit.File, JournalEdit.Jrl, made.ToBytes(), "Add quest\tmodule.jrl"));
        }
        else
        {
            var (command, at) = JournalEdit.AddQuest(_journalDoc, new GffLocString(), JournalEdit.FreeTag(_journalDoc.Root, "quest"), "Add quest\tmodule.jrl");
            _journalAt = (at, -1);
            _history.Do(command);
        }
        _status.Text = T("Quest added. Type its name below and give it a tag. Not saved yet.");
        _journalText.GrabFocus();
    }

    void AddJournalEntry()
    {
        if (!JournalOpenToChange || _journalDoc == null || ChosenJournalRow() is not { } row) return;
        if (JournalEdit.AddEntry(_journalDoc, row.Quest, new GffLocString(), "Add journal entry\tmodule.jrl") is not { } made) return;
        _journalAt = (row.Quest, made.Entry);
        _history.Do(made.Command);
        _status.Text = T("Entry added. Type its text below. Not saved yet.");
        _journalText.GrabFocus();
    }

    void DeleteJournalRow()
    {
        if (!JournalOpenToChange || _journalDoc == null || ChosenJournalRow() is not { } row) return;
        if (JournalEdit.Remove(_journalDoc, row.Quest, row.Entry, (row.Entry < 0 ? "Delete quest" : "Delete journal entry") + "\tmodule.jrl") is not { } command) return;
        int entries = row.Entry < 0 ? row.Node.GetList(JournalEdit.Entries).Count : 0;
        _journalAt = row.Entry < 0 ? (row.Quest, -1) : (row.Quest, row.Entry == 0 ? -1 : row.Entry - 1);
        _history.Do(command);
        _status.Text = row.Entry < 0 ? F("Quest deleted with its {0} entries; Undo brings it back. Not saved yet.", entries) : T("Entry deleted; Undo brings it back. Not saved yet.");
    }

    void MoveJournalRow(int by)
    {
        if (!JournalOpenToChange || _journalDoc == null || ChosenJournalRow() is not { } row) return;
        if (JournalEdit.Move(_journalDoc, row.Quest, row.Entry, by, "Move in journal\tmodule.jrl") is not { } moved) return;
        _journalAt = row.Entry < 0 ? (moved.To, -1) : (row.Quest, moved.To);
        _history.Do(moved.Command);
    }

    /// <summary>A whole number as typed; null (and the status line says so) when it is not one.</summary>
    uint? JournalNumber(string typed, string what)
    {
        if (uint.TryParse(typed.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint n)) return n;
        _status.Text = F("{0} takes a whole number from 0 up; \"{1}\" is not one.", T(what), typed.Trim());
        return null;
    }

    /// <summary>Puts what the strip holds into the chosen quest or entry, as one change.</summary>
    void ApplyJournal()
    {
        if (!JournalOpenToChange || _journalDoc == null || ChosenJournalRow() is not { } row) return;
        bool quest = row.Entry < 0;
        string text = _journalText.Text, tag = _journalTag.Text.Trim();
        if ((text + (quest ? tag : "")).Any(c => c > 0x7E) && !_module!.Encoding.Certain && !_encodingChosen)
        {
            AskEncoding(EncodingQuestion(), ApplyJournal);
            return;
        }
        var parts = new List<IEditCommand>();
        const string label = "Change journal";
        (int Lines, int Dialogs, List<string> Scripts, List<string> Skipped)? retagged = null;
        (int Lines, int Dialogs, List<string> Scripts, List<string> Skipped)? renumbered = null;
        try
        {
            string field = quest ? "Name" : "Text";
            var loc = row.Node.Find(field)?.Value as GffLocString ?? new GffLocString();
            if (FieldEdit.WithText(loc, JournalLanguage() ?? FieldEdit.FirstLanguage(loc), text, _module!.TextEncoding, _module.Text) is { } changed)
                parts.Add(new SetFieldCommand(row.Node, field, GffType.LocString, changed, label));
            if (quest)
            {
                if (tag.Length == 0) { _status.Text = T("Give the quest a tag: scripts and conversations call it by that."); return; }
                var others = _journalDoc.Root.GetList(JournalEdit.Quests).Where(q => !ReferenceEquals(q, row.Node));
                if (others.Any(q => string.Equals(_module.Text(q.GetRaw("Tag") ?? []), tag, StringComparison.OrdinalIgnoreCase)))
                {
                    _status.Text = F("Another quest already has the tag {0}.", tag);
                    return;
                }
                if (tag != _module.Text(row.Node.GetRaw("Tag") ?? []))
                {
                    byte[] now = TextCodec.Encode(tag, _module.TextEncoding);
                    parts.Add(new SetFieldCommand(row.Node, "Tag", GffType.String, now, label));
                    // The conversation lines that call the quest by its old tag follow.
                    var follow = JournalEdit.Retag(_module, row.Node.GetRaw("Tag") ?? [], now, label, script => _drafts.ContainsKey(script));
                    parts.AddRange(follow.Commands);
                    retagged = (follow.Lines, follow.Dialogs, follow.Scripts, follow.Skipped);
                }
                uint priority = (uint)Math.Max(_journalPriority.Selected, 0);
                if (priority != row.Node.GetUInt("Priority", uint.MaxValue)) parts.Add(new SetFieldCommand(row.Node, "Priority", GffType.Dword, priority, label));
                if (JournalNumber(_journalXp.Text, "XP") is not { } xp) return;
                if (xp != row.Node.GetUInt("XP", uint.MaxValue)) parts.Add(new SetFieldCommand(row.Node, "XP", GffType.Dword, xp, label));
            }
            else
            {
                if (JournalNumber(_journalId.Text, "Number") is not { } id) return;
                var siblings = _journalDoc.Root.GetList(JournalEdit.Quests)[row.Quest].GetList(JournalEdit.Entries);
                if (siblings.Any(e => !ReferenceEquals(e, row.Node) && e.GetUInt("ID") == id))
                {
                    _status.Text = F("Another entry of this quest already has the number {0}.", id);
                    return;
                }
                uint was = row.Node.GetUInt("ID", uint.MaxValue);
                if (id != was)
                {
                    parts.Add(new SetFieldCommand(row.Node, "ID", GffType.Dword, id, label));
                    // Conversation lines and scripts that set the quest to the old number follow.
                    byte[] questTag = _journalDoc.Root.GetList(JournalEdit.Quests)[row.Quest].GetRaw("Tag") ?? [];
                    if (was != uint.MaxValue)
                    {
                        var follow = JournalEdit.Renumber(_module, questTag, was, id, script => _drafts.ContainsKey(script), label);
                        parts.AddRange(follow.Commands);
                        renumbered = (follow.Lines, follow.Dialogs, follow.Scripts, follow.Skipped);
                    }
                }
                uint end = _journalEnd.ButtonPressed ? 1u : 0u;
                if (end != row.Node.GetUInt("End", uint.MaxValue)) parts.Add(new SetFieldCommand(row.Node, "End", GffType.Word, end, label));
            }
        }
        catch (EncoderFallbackException)
        {
            AskEncoding(F("{0} cannot hold this text. Choose the encoding to write new text in, or cancel and change the text. Text already in the module is never converted; a module that mixes encodings may show some of its text wrongly in the original game.", EncodingName(_module!.TextEncoding)), ApplyJournal);
            return;
        }
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the journal already holds this."); return; }
        _history.Do(new CompositeCommand(label + "\tmodule.jrl", parts));
        if (retagged is { } r)
        {
            string said = F("Quest changed; {0} conversation lines in {1} conversations and {2} scripts follow the new tag.", r.Lines, r.Dialogs, r.Scripts.Count);
            if (r.Scripts.Count > 0) said += " " + T("Build the module to compile the scripts again.");
            if (r.Skipped.Count > 0) said += " " + F("Not changed, being typed or not writable: {0}.", string.Join(", ", r.Skipped));
            _status.Text = said + " " + T("Not saved yet.");
            GD.Print($"[editor] retag: {r.Lines} lines, {r.Dialogs} dialogs, scripts {string.Join(",", r.Scripts)}");
            return;
        }
        if (renumbered is { } n)
        {
            string said = F("Entry changed; {0} conversation lines in {1} conversations and {2} scripts follow the new number.", n.Lines, n.Dialogs, n.Scripts.Count);
            if (n.Scripts.Count > 0) said += " " + T("Build the module to compile the scripts again.");
            if (n.Skipped.Count > 0) said += " " + F("Not changed, being typed or not writable: {0}.", string.Join(", ", n.Skipped));
            _status.Text = said + " " + T("Not saved yet.");
            GD.Print($"[editor] renumber: {n.Lines} lines, {n.Dialogs} dialogs, scripts {string.Join(",", n.Scripts)}");
            return;
        }
        _status.Text = T(quest ? "Quest changed. Not saved yet." : "Entry changed. Not saved yet.");
    }

    // ---- where a quest is called ----

    void ShowQuestUses(IReadOnlyList<JournalEdit.QuestUse> uses, int quest)
    {
        _questUses.Clear();
        _questUses.AddRange(uses.Take(UseLimit));
        _usesOfQuest = quest;
        _journalUses.Clear();
        foreach (var u in _questUses)
        {
            string text = u.Text.ReplaceLineEndings(" ");
            _journalUses.AddItem(u.Script ? $"{u.File}.nss({u.Place}):  {text}"
                : $"{u.File}.dlg  ·  " + F("entry {0}", u.Entry) + "  ·  " + T(u.Reply ? "Player" : "NPC") + ":  " + (text.Length > 0 ? text : T("(no text)")));
        }
        _journalUses.Visible = _questUses.Count > 0;
    }

    /// <summary>Lists, under the tree, every conversation line and script line of the module that calls the chosen quest.</summary>
    void ListQuestUses()
    {
        if (_module == null || _journalDoc == null || ChosenJournalRow() is not { } row) return;
        byte[] tag = _journalDoc.Root.GetList(JournalEdit.Quests)[row.Quest].GetRaw("Tag") ?? [];
        string name = _module.Text(tag);
        if (tag.Length == 0) { ShowQuestUses([], -1); _status.Text = T("This quest has no tag, so nothing can call it."); return; }
        var uses = JournalEdit.Uses(_module, tag, script => _drafts.TryGetValue(script, out var draft) ? draft.Text : null, id => Stage.Read(rm => rm.TlkString(id)));
        ShowQuestUses(uses, row.Quest);
        int lines = uses.Count(u => !u.Script), scripts = uses.Count - lines;
        _status.Text = uses.Count == 0 ? F("Nothing in the module calls the quest {0}: no conversation line, and no script has \"{0}\".", name)
            : F("The quest {0} is called by {1} conversation lines and on {2} script lines.", name, lines, scripts) + (uses.Count > UseLimit ? " " + F("The first {0} are listed.", UseLimit) : "");
    }

    /// <summary>Shows a listed place: the line in its conversation, or the script at its line.</summary>
    void GoToQuestUse(int at)
    {
        if (at < 0 || at >= _questUses.Count) return;
        var use = _questUses[at];
        if (use.Script)
        {
            if (!OpenScript(use.File, use.Place)) return;
            GoToLine(use.Place);
            return;
        }
        HideJournal();
        if (!OpenDialog(use.File)) return;
        if (use.Node == null || !ChooseLineNode(use.Node)) _status.Text = F("The line is no longer in {0}.", use.File + ".dlg");
    }

    // ---- after a change of the history ----

    /// <summary>The file's tree may be another one now, or the journal gone: the rows are built anew.</summary>
    void SyncJournal()
    {
        if (_module == null || !_journalPanel.Visible) { RefreshJournalTools(); return; }
        _journalDoc = null;
        if (_module.Archive.Find(JournalEdit.File, JournalEdit.Jrl) is { } item)
        {
            try { _journalDoc = _module.Gff(item); }
            catch (Exception e) when (e is IOException or GffFormatException) { HideJournal(); return; }
        }
        FillJournal();
    }

    // ---- development runs ----

    public bool DevOpenJournal() => OpenJournal();
    public void DevHideJournal() => HideJournal();
    public string DevJournal
    {
        get
        {
            if (!_journalPanel.Visible) return "hidden";
            if (_journalDoc == null) return "no journal";
            var quests = _journalDoc.Root.GetList(JournalEdit.Quests);
            return $"quests {quests.Count} entries {quests.Sum(q => q.GetList(JournalEdit.Entries).Count)} at {_journalAt}";
        }
    }
    public bool DevChooseJournal(int quest, int entry = -1)
    {
        foreach (var (id, row) in _journalRows)
        {
            if (row.Quest != quest || row.Entry != entry || InstanceFromId(id) is not TreeItem item) continue;
            item.Select(0);
            JournalChosen();
            return true;
        }
        return false;
    }
    public string DevQuestUses()
    {
        ListQuestUses();
        return $"{_questUses.Count} listed: " + string.Join(" | ", Enumerable.Range(0, Math.Min(_journalUses.ItemCount, 6)).Select(i => _journalUses.GetItemText(i)));
    }
    public bool DevGoToQuestUse(int at) { if (at >= _questUses.Count) return false; GoToQuestUse(at); return true; }
    public void DevJournalLanguage(int at) { _journalLanguage.Selected = at; JournalChosen(); }
    public string DevJournalText => _journalText.Text;
    public void DevAddQuest() => AddQuest();
    public void DevAddJournalEntry() => AddJournalEntry();
    public void DevDeleteJournalRow() => DeleteJournalRow();
    public void DevMoveJournalRow(int by) => MoveJournalRow(by);
    public void DevJournalType(string? text, string? tag = null, int? priority = null, string? xp = null, string? id = null, bool? end = null)
    {
        if (text != null) _journalText.Text = text;
        if (tag != null) _journalTag.Text = tag;
        if (priority is { } p) _journalPriority.Selected = p;
        if (xp != null) _journalXp.Text = xp;
        if (id != null) _journalId.Text = id;
        if (end is { } e) _journalEnd.ButtonPressed = e;
        ApplyJournal();
    }
    /// <summary>Development: the tree as text.</summary>
    public string DevJournalRows(int limit = 40)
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
        if (_journal.GetRoot() is { } root) Walk(root, 0);
        return sb.ToString();
    }
}
