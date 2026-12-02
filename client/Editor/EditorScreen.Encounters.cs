using System.Globalization;
using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// An encounter's creatures: the list of creature blueprints it makes its spawns from, over
/// the 3D view, and its numbers in a strip below. It works on the encounter whose fields the
/// property panel shows: one placed in an area, or an encounter blueprint of the module.
/// </summary>
public partial class EditorScreen
{
    readonly Dictionary<ulong, int> _spawnRows = [];
    readonly Dictionary<string, (string Name, float Cr, int Appearance)?> _creaturesKnown = new(StringComparer.OrdinalIgnoreCase);
    GffStruct? _encounter;
    string _encounterTitle = "";
    bool _encounterPlaced;
    ErfItem? _encounterItem;
    Control _encounterPanel = null!;
    Tree _spawns = null!;
    Label _encounterName = null!, _encounterState = null!;
    OptionButton _encDifficulty = null!;
    LineEdit _encLeast = null!, _encMost = null!, _encRespawns = null!, _encResetTime = null!;
    CheckBox _encActive = null!, _encReset = null!, _encPlayerOnly = null!, _encContinuous = null!;
    Button _openEncounter = null!, _addFoe = null!, _removeFoe = null!, _singleFoe = null!, _applyEncounter = null!, _foeUp = null!, _foeDown = null!, _foeCr = null!;
    int _spawnAt = -1;
    bool _fillingFoes;

    // ---- layout ----

    Control EncounterPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _encounterPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("ENCOUNTER", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _encounterName = Data(Ui.Text("", Ui.TextStyle.Strong));
        head.AddChild(_encounterName);
        _encounterState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _encounterState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _encounterState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_encounterState);
        var back = Ui.Button("Back to the area", HideEncounter);
        back.TooltipText = "Shows the area again.";
        Small(back, head);

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _addFoe = Ui.Ghost("Add creature…", AddFoe);
        _addFoe.TooltipText = "Insert. Adds a creature blueprint, of the module or of the game, to those the encounter makes its creatures from.";
        _removeFoe = Ui.Ghost("Remove", RemoveFoe);
        _removeFoe.TooltipText = "Delete. Takes the chosen creature out of the encounter.";
        _singleFoe = Ui.Ghost("One only", ToggleSingle);
        _singleFoe.TooltipText = "The encounter makes at most one of the chosen creature each time; pressed again, as many as it needs.";
        _foeUp = Ui.Ghost("Move up", () => MoveFoe(-1));
        _foeUp.TooltipText = "Puts the chosen creature one place earlier in the list.";
        _foeDown = Ui.Ghost("Move down", () => MoveFoe(1));
        _foeDown.TooltipText = "Puts the chosen creature one place later in the list.";
        _foeCr = Ui.Ghost("Challenge…", ChangeFoeCr);
        _foeCr.TooltipText = "Gives the chosen creature another challenge rating in this encounter: the number the encounter reckons with when it chooses what to make.";
        foreach (var b in new[] { _addFoe, _removeFoe, _singleFoe, _foeUp, _foeDown, _foeCr }) Small(b, tools);

        _spawns = MakeTree(3);
        _spawns.SetColumnExpandRatio(0, 5);
        _spawns.SetColumnExpandRatio(1, 2);
        _spawns.SetColumnExpandRatio(2, 2);
        for (int c = 0; c < 3; c++) _spawns.SetColumnClipContent(c, true);
        _spawns.SelectMode = Tree.SelectModeEnum.Multi;
        _spawns.MultiSelected += (_, _, _) => { if (!_fillingFoes) FoeChosen(); };
        _spawns.SetDragForwarding(Callable.From<Vector2, Variant>(FoeDragData), Callable.From<Vector2, Variant, bool>((at, data) => FoeDropOnto(at, data) >= 0),
            Callable.From<Vector2, Variant>(DropFoes));
        _spawns.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Delete) { RemoveFoe(); _spawns.AcceptEvent(); }
            else if (key.Keycode == Key.Insert) { AddFoe(); _spawns.AcceptEvent(); }
        };
        col.AddChild(_spawns);

        LineEdit Box(Container row, string label, string tooltip)
        {
            row.AddChild(Ui.Text(label, Ui.TextStyle.Small, Palette.TextSecondary));
            var box = new LineEdit { CustomMinimumSize = new Vector2(56, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = T(tooltip), AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            box.AddThemeFontSizeOverride("font_size", 14);
            box.TextSubmitted += _ => ApplyEncounter();
            row.AddChild(box);
            return box;
        }
        CheckBox Tick(Container row, string label, string tooltip)
        {
            var tick = new CheckBox { Text = T(label), TooltipText = T(tooltip), FocusMode = FocusModeEnum.None };
            tick.AddThemeFontSizeOverride("font_size", 14);
            row.AddChild(tick);
            return tick;
        }

        var first = Ui.HBox(8);
        col.AddChild(first);
        first.AddChild(Ui.Text("Difficulty", Ui.TextStyle.Small, Palette.TextSecondary));
        _encDifficulty = new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled, TooltipText = T("How hard the encounter is for the party that sets it off: it makes stronger or more creatures for a higher difficulty.") };
        _encDifficulty.AddThemeFontSizeOverride("font_size", 14);
        foreach (string d in EncounterEdit.Difficulties) _encDifficulty.AddItem(T(d));
        first.AddChild(_encDifficulty);
        _encLeast = Box(first, "Fewest", "The fewest creatures the encounter makes at a time.");
        _encMost = Box(first, "Most", "The most creatures the encounter makes at a time.");
        _encRespawns = Box(first, "Respawns", "How often the encounter makes its creatures again; -1: always.");

        var second = Ui.HBox(8);
        col.AddChild(second);
        _encResetTime = Box(second, "Resets after (s)", "Seconds until the encounter can be set off again.");
        _encActive = Tick(second, "Active", "The encounter makes creatures. An inactive one waits for a script to set it going.");
        _encReset = Tick(second, "Resets", "After its time the encounter can be set off again.");
        _encPlayerOnly = Tick(second, "Players only", "Only player characters set the encounter off.");
        _encContinuous = Tick(second, "Keeps filled", "The encounter makes a new creature for each one killed; unticked, it makes its creatures once each time it is set off.");
        _applyEncounter = Ui.Primary("Apply", ApplyEncounter);
        _applyEncounter.TooltipText = "Enter in the boxes.";
        Small(_applyEncounter, second);
        return panel;
    }

    /// <summary>The button under the list of areas that shows the creatures of the encounter in the property panel.</summary>
    Button EncounterTool(Container row) =>
        _openEncounter = Tool(row, "Encounter…", () => OpenEncounter(), "Shows the creatures the chosen encounter makes, and its numbers. Choose an encounter in the area or an encounter blueprint first.");

    void RefreshEncounterTools()
    {
        if (_openEncounter == null || _encounterPanel == null) return; // the screen is still being built
        _openEncounter.Disabled = _module == null || _encounterPanel.Visible || _shownNode is not { } shown || !EncounterEdit.IsEncounter(shown);
        bool open = EncounterOpenToChange;
        _addFoe.Disabled = _applyEncounter.Disabled = !open;
        int foe = ChosenFoe();
        _removeFoe.Disabled = _singleFoe.Disabled = _foeCr.Disabled = !open || foe < 0;
        _foeUp.Disabled = !open || foe <= 0;
        _foeDown.Disabled = !open || foe < 0 || foe >= EncounterEdit.CreaturesOf(_encounter!).Count - 1;
        foreach (var box in new[] { _encLeast, _encMost, _encRespawns, _encResetTime }) box.Editable = open;
        foreach (var tick in new[] { _encActive, _encReset, _encPlayerOnly, _encContinuous }) tick.Disabled = !open;
        _encDifficulty.Disabled = !open;
    }

    // ---- showing an encounter ----

    /// <summary>Shows the creatures of the encounter whose fields the property panel shows. False when it shows no encounter.</summary>
    bool OpenEncounter()
    {
        if (_module == null || _shownNode is not { } node || !EncounterEdit.IsEncounter(node)) return false;
        string title = _shownTitle;
        bool placed = _selectedObject != null && ReferenceEquals(_selectedObject.Node, node);
        var item = placed ? null : _module.Archive.Items.FirstOrDefault(i => i.Type == EncounterEdit.Ute && _module.Opened(i) is { } doc && ReferenceEquals(doc.Root, node));
        HideScript();
        HideDialog();
        _encounter = node;
        _encounterTitle = title;
        _encounterPlaced = placed;
        _encounterItem = item;
        _encounterPanel.Visible = true;
        _encounterName.Text = title;
        _spawnAt = -1;
        FillFoes();
        _spawns.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideEncounter()
    {
        if (!_encounterPanel.Visible) return;
        _encounterPanel.Visible = false;
        _encounter = null;
        _encounterItem = null;
        _spawnRows.Clear();
        RefreshEncounterTools();
        _view.GrabFocus();
    }

    /// <summary>A creature blueprint's name, challenge rating and appearance, from the module or else the game; null when there is none.</summary>
    (string Name, float Cr, int Appearance)? CreatureBlueprint(string resRef)
    {
        if (_module == null || resRef.Length == 0) return null;
        GffStruct? root = null;
        try
        {
            if (_module.Archive.Find(resRef, EncounterEdit.Utc) is { } item) root = _module.Gff(item).Root;
            else if (Stage.Read(rm => rm.Read(resRef, EncounterEdit.Utc)) is { } bytes) root = GffDocument.Load(bytes).Root;
        }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { root = null; }
        if (root == null) return null;
        float cr = root.Find("ChallengeRating") is { Type: GffType.Float, Value: uint bits } ? BitConverter.UInt32BitsToSingle(bits) : 0;
        return (BlueprintName(AreaObjectKind.Creature, root), cr, unchecked((int)root.GetUInt("Appearance_Type")));
    }

    static string CrText(float cr) => cr.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Builds the rows anew from the encounter and chooses the row at <see cref="_spawnAt"/>, or the nearest there is.</summary>
    void FillFoes()
    {
        if (_module == null || _encounter is not { } encounter) return;
        _fillingFoes = true;
        _spawns.Clear();
        _spawnRows.Clear();
        var hidden = _spawns.CreateItem();
        var list = EncounterEdit.CreaturesOf(encounter);
        TreeItem? chosen = null;
        int missing = 0;
        for (int i = 0; i < list.Count; i++)
        {
            string resRef = Encoding.Latin1.GetString(list[i].GetRaw("ResRef") ?? []);
            if (!_creaturesKnown.TryGetValue(resRef, out var known)) _creaturesKnown[resRef] = known = CreatureBlueprint(resRef);
            if (known == null) missing++;
            var row = _spawns.CreateItem(hidden);
            string name = known == null ? T("(no such creature blueprint)") : known.Value.Name.Length > 0 ? known.Value.Name : T("(no name)");
            row.SetText(0, name + "  ·  " + resRef);
            if (known == null) row.SetCustomColor(0, Palette.Warning);
            row.SetText(1, F("challenge {0}", CrText(EncounterEdit.Cr(list[i]))));
            row.SetCustomColor(1, Palette.TextMuted);
            if (list[i].GetUInt(EncounterEdit.Single) != 0) { row.SetText(2, T("one only")); row.SetCustomColor(2, Palette.TextMuted); }
            _spawnRows[row.GetInstanceId()] = i;
            if (i == _spawnAt || i == list.Count - 1 && _spawnAt >= list.Count) chosen = row;
        }
        _encounterState.Text = F("{0} creatures", list.Count) + (missing > 0 ? "  ·  " + F("{0} without a blueprint", missing) : "")
            + (list.Count == 0 ? "  ·  " + T("an encounter without creatures makes nothing") : "");
        var s = EncounterEdit.Read(encounter);
        _encDifficulty.Selected = Math.Clamp(s.Difficulty, 0, EncounterEdit.Difficulties.Length - 1);
        _encLeast.Text = s.Least.ToString(CultureInfo.InvariantCulture);
        _encMost.Text = s.Most.ToString(CultureInfo.InvariantCulture);
        _encRespawns.Text = s.Respawns.ToString(CultureInfo.InvariantCulture);
        _encResetTime.Text = s.ResetTime.ToString(CultureInfo.InvariantCulture);
        _encActive.ButtonPressed = s.Active;
        _encReset.ButtonPressed = s.Reset;
        _encPlayerOnly.ButtonPressed = s.PlayerOnly;
        _encContinuous.ButtonPressed = s.Continuous;
        if (chosen != null)
        {
            chosen.Select(0);
            _spawns.ScrollToItem(chosen);
        }
        _fillingFoes = false;
        int wanted = _spawnAt;
        FoeChosen();
        if (chosen == null) _spawnAt = wanted;
    }

    int ChosenFoe() =>
        _encounterPanel.Visible && _spawns.GetSelected() is { } item && _spawnRows.TryGetValue(item.GetInstanceId(), out int at) ? at : -1;

    /// <summary>A row was chosen: the property panel shows the entry's fields, or the encounter's.</summary>
    void FoeChosen()
    {
        if (_module == null || _encounter is not { } encounter) return;
        int at = ChosenFoe();
        _spawnAt = at;
        var list = EncounterEdit.CreaturesOf(encounter);
        if (at >= 0 && at < list.Count) ShowStruct(_encounterTitle + "  ·  " + F("creature {0}", at + 1), list[at]);
        else ShowStruct(_encounterTitle, encounter);
        RefreshEncounterTools();
    }

    // ---- changes ----

    bool EncounterOpenToChange => _module != null && !_readOnly && !_saving && _encounterPanel.Visible && _encounter != null;

    void AddFoe()
    {
        if (!EncounterOpenToChange) return;
        var form = _form = EditorForm.Show(this, "Add creature", "Add");
        var name = form.Row("Creature blueprint", new LineEdit { PlaceholderText = T("type a name, or choose below"), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16 });
        void Say()
        {
            string typed = name.Text.Trim();
            if (typed.Length == 0) { form.Note(T("Type the name of a creature blueprint of the module or of the game, or choose one from the list.")); return; }
            if (CreatureBlueprint(typed) is { } found) form.Note(F("{0}, challenge {1}.", found.Name.Length > 0 ? found.Name : typed, CrText(found.Cr)));
            else form.Note(F("Neither the module nor the game has a creature blueprint named {0}.", typed), true);
        }
        PickList(form, name, AreaObjectKind.Creature, Say);
        var single = form.Row("Limit", new CheckBox { Text = T("One only"), FocusMode = FocusModeEnum.None });
        name.TextChanged += _ => Say();
        Say();
        form.Accept = () =>
        {
            if (!EncounterOpenToChange || _encounter is not { } encounter) return T("The encounter is no longer shown.");
            string typed = name.Text.Trim().ToLowerInvariant();
            if (CreatureBlueprint(typed) is not { } found) return F("Neither the module nor the game has a creature blueprint named {0}.", typed);
            _spawnAt = EncounterEdit.CreaturesOf(encounter).Count;
            _history.Do(EncounterEdit.Add(encounter, EncounterEdit.Entry(Encoding.Latin1.GetBytes(typed), found.Cr, found.Appearance, single.ButtonPressed), "Add creature\t" + typed));
            _status.Text = F("{0} added to the encounter. Not saved yet.", found.Name.Length > 0 ? found.Name : typed);
            return null;
        };
        name.GrabFocus();
    }

    void RemoveFoe()
    {
        if (ChosenFoes() is { Count: > 1 } many && EncounterOpenToChange)
        {
            var parts = many.OrderDescending().Select(i => EncounterEdit.Remove(_encounter!, i, "Remove creature")).OfType<IEditCommand>().ToList();
            _history.Do(new CompositeCommand("Remove creature", parts));
            _status.Text = F("{0} creatures taken out of the encounter. Not saved yet.", parts.Count);
            return;
        }
        if (!EncounterOpenToChange || EncounterEdit.Remove(_encounter!, ChosenFoe(), "Remove creature") is not { } command) return;
        _history.Do(command);
        _status.Text = T("Creature taken out of the encounter. Not saved yet.");
    }

    void ToggleSingle()
    {
        int at = ChosenFoe();
        if (!EncounterOpenToChange || at < 0) return;
        bool on = EncounterEdit.CreaturesOf(_encounter!)[at].GetUInt(EncounterEdit.Single) == 0;
        if (EncounterEdit.SetSingle(_encounter!, at, on, "Change creature") is not { } command) return;
        _history.Do(command);
        _status.Text = T(on ? "The encounter makes at most one of this creature. Not saved yet." : "The encounter makes as many of this creature as it needs. Not saved yet.");
    }

    /// <summary>Puts the strip into the encounter, as one change.</summary>
    void ApplyEncounter()
    {
        if (!EncounterOpenToChange) return;
        var boxes = new[] { (_encLeast, "Fewest"), (_encMost, "Most"), (_encRespawns, "Respawns"), (_encResetTime, "Resets after (s)") };
        var n = new int[boxes.Length];
        for (int i = 0; i < boxes.Length; i++)
            if (!int.TryParse(boxes[i].Item1.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[i]))
            {
                _status.Text = F("{0}: type a whole number.", T(boxes[i].Item2));
                return;
            }
        var to = new EncounterEdit.Settings(_encDifficulty.Selected, n[0], n[1], n[2], n[3], _encActive.ButtonPressed, _encReset.ButtonPressed, _encPlayerOnly.ButtonPressed, _encContinuous.ButtonPressed);
        if (EncounterEdit.Refused(to) is { } refused) { _status.Text = T(refused); return; }
        var parts = EncounterEdit.Set(_encounter!, to, "Change encounter");
        if (parts.Count == 0) { _status.Text = T("Nothing to apply: the encounter already holds this."); return; }
        _history.Do(new CompositeCommand("Change encounter", parts));
        _status.Text = T("Encounter changed. Not saved yet.");
    }

    /// <summary>Every creature row chosen, by its place in the list.</summary>
    List<int> ChosenFoes()
    {
        var all = new List<int>();
        if (ChosenFoe() is var focus && focus < 0) return all;
        for (var item = _spawns.GetNextSelected(null); item != null; item = _spawns.GetNextSelected(item))
            if (_spawnRows.TryGetValue(item.GetInstanceId(), out int at) && at >= 0) all.Add(at);
        if (all.Count == 0) all.Add(focus);
        return all;
    }

    Variant FoeDragData(Vector2 at)
    {
        if (!EncounterOpenToChange || ChosenFoes() is not { Count: > 0 } all) return default;
        _spawns.SetDropModeFlags((int)Tree.DropModeFlagsEnum.OnItem);
        _spawns.SetDragPreview(Ui.Text(F("{0} creatures", all.Count), Ui.TextStyle.Small, Palette.TextSecondary));
        return true;
    }

    int FoeDropOnto(Vector2 at, Variant data) =>
        data.VariantType == Variant.Type.Bool && EncounterOpenToChange && _spawns.GetItemAtPosition(at) is { } item && _spawnRows.TryGetValue(item.GetInstanceId(), out int onto)
            && onto >= 0 && !ChosenFoes().Contains(onto) ? onto : -1;

    void DropFoes(Vector2 at, Variant data)
    {
        _spawns.SetDropModeFlags((int)Tree.DropModeFlagsEnum.Disabled);
        int onto = FoeDropOnto(at, data);
        if (onto < 0 || _encounter is not { } encounter) return;
        var list = EncounterEdit.CreaturesOf(encounter);
        if (ListOrder.Drop(list, ChosenFoes(), onto, "Move creature") is not { } command) return;
        _history.Do(command);
        _status.Text = T("Creatures moved. Not saved yet.");
    }

    void MoveFoe(int by)
    {
        if (ChosenFoes() is { Count: > 1 } many && EncounterOpenToChange)
        {
            if (ListOrder.Step(EncounterEdit.CreaturesOf(_encounter!), many, by, "Move creature") is not { } step) return;
            _spawnAt = ChosenFoe() + by;
            _history.Do(step);
            _status.Text = F("{0} creatures moved. Not saved yet.", many.Count);
            return;
        }
        int at = ChosenFoe();
        if (!EncounterOpenToChange || EncounterEdit.Move(_encounter!, at, by, "Move creature") is not { } command) return;
        _spawnAt = at + by;
        _history.Do(command);
        _status.Text = T("Creature moved. Not saved yet.");
    }

    void ChangeFoeCr()
    {
        int at = ChosenFoe();
        if (!EncounterOpenToChange || at < 0 || _encounter is not { } encounter) return;
        var entry = EncounterEdit.CreaturesOf(encounter)[at];
        var form = _form = EditorForm.Show(this, "Challenge rating", "Apply");
        var box = form.Row("Challenge rating", new LineEdit { Text = CrText(EncounterEdit.Cr(entry)), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 8 });
        string resRef = Encoding.Latin1.GetString(entry.GetRaw("ResRef") ?? []);
        if (CreatureBlueprint(resRef) is { } found) form.Note(F("The blueprint has {0}.", CrText(found.Cr)));
        form.Accept = () =>
        {
            if (!EncounterOpenToChange || !ReferenceEquals(_encounter, encounter) || !EncounterEdit.CreaturesOf(encounter).Contains(entry)) return T("The encounter is no longer shown.");
            if (!float.TryParse(box.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float cr) || !float.IsFinite(cr))
                return T("Type a number that is not negative, such as 0.5 or 3.");
            int now = EncounterEdit.CreaturesOf(encounter).IndexOf(entry);
            if (EncounterEdit.SetCr(encounter, now, cr, "Change creature") is not { } command) return null;
            _spawnAt = now;
            _history.Do(command);
            _status.Text = F("Challenge rating {0} now. Not saved yet.", CrText(cr));
            return null;
        };
        box.GrabFocus();
        box.SelectAll();
    }

    // ---- after a change of the history ----

    /// <summary>The encounter's creatures may be others now, or the encounter gone: the rows are built anew.</summary>
    void SyncEncounter()
    {
        if (_module == null || !_encounterPanel.Visible || _encounter == null) { RefreshEncounterTools(); return; }
        bool there = _encounterPlaced ? _selectedObject != null && ReferenceEquals(_selectedObject.Node, _encounter)
            : _encounterItem != null && _module.Archive.Items.Contains(_encounterItem) && _module.Opened(_encounterItem) is { } doc && ReferenceEquals(doc.Root, _encounter);
        if (!there) { HideEncounter(); return; }
        FillFoes();
    }

    // ---- development runs ----

    public bool DevOpenEncounter() => OpenEncounter();
    public void DevHideEncounter() => HideEncounter();
    public string DevEncounter => !_encounterPanel.Visible || _encounter == null ? "hidden"
        : $"{_encounterName.Text}; {_encounterState.Text}; at {_spawnAt}; difficulty {_encDifficulty.Selected} fewest {_encLeast.Text} most {_encMost.Text} respawns {_encRespawns.Text} reset {_encResetTime.Text}"
          + $" active {_encActive.ButtonPressed} resets {_encReset.ButtonPressed} players {_encPlayerOnly.ButtonPressed} filled {_encContinuous.ButtonPressed}";
    public string DevFoes => _spawns.GetRoot() is not { } root ? "" : string.Join(" | ", root.GetChildren().Select(r => $"{r.GetText(0)} [{r.GetText(1)}{(r.GetText(2).Length > 0 ? ", " + r.GetText(2) : "")}]"));
    public bool DevChooseFoe(int index)
    {
        foreach (var (id, at) in _spawnRows)
        {
            if (at != index || InstanceFromId(id) is not TreeItem item) continue;
            item.Select(0);
            FoeChosen();
            return true;
        }
        return false;
    }
    public void DevAddFoe() => AddFoe();
    public void DevRemoveFoe() => RemoveFoe();
    public void DevToggleSingle() => ToggleSingle();
    public void DevMoveFoe(int by) => MoveFoe(by);
    public void DevChangeFoeCr() => ChangeFoeCr();
    public void DevEncounterType(string? least = null, string? most = null, int? difficulty = null, bool? continuous = null)
    {
        if (least != null) _encLeast.Text = least;
        if (most != null) _encMost.Text = most;
        if (difficulty is { } d) _encDifficulty.Selected = d;
        if (continuous is { } c) _encContinuous.ButtonPressed = c;
        ApplyEncounter();
    }
}
