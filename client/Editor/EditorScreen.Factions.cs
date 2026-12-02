using System.Globalization;
using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The module's factions, shown in place of the area: a table of how each faction (a row)
/// feels about each other (a column), from 0 hostile to 100 friendly. A feeling is changed
/// one cell at a time; a faction is added after the others, renamed, or, the last one, taken
/// away. It works on the module's repute.fac.
/// </summary>
public partial class EditorScreen
{
    GffDocument? _factionDoc;
    (int Seer, int Seen) _factionAt = (-1, -1);
    bool _fillingFactions;
    Control _factionPanel = null!;
    Tree _factionTree = null!;
    Label _factionState = null!;
    Button _openFactions = null!, _setFeeling = null!, _addFaction = null!, _renameFaction = null!, _removeFaction = null!;

    // ---- layout ----

    Control FactionPanel()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg1 with { A = 1 }, 0, null, 0, 14, 10));
        _factionPanel = panel;
        var col = Ui.VBox(Palette.Space2);
        panel.AddChild(col);

        var head = Ui.HBox(8);
        col.AddChild(head);
        var kicker = Ui.Text("FACTIONS", Ui.TextStyle.Caption, Palette.Accent);
        kicker.AddThemeFontOverride("font", Fonts.UiBold);
        head.AddChild(kicker);
        _factionState = Data(Ui.Text("", Ui.TextStyle.Small, Palette.TextSecondary));
        _factionState.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _factionState.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_factionState);
        var back = Ui.Button("Back to the area", HideFactions);
        back.TooltipText = "Shows the area again.";
        Small(back, head);

        col.AddChild(Ui.Text("Each row is a faction; each column is who it looks at. 0 is hostile, 100 friendly; from 11 to 89 it keeps its peace.", Ui.TextStyle.Small, Palette.TextSecondary));

        var tools = Ui.HBox(6);
        col.AddChild(tools);
        _setFeeling = Ui.Primary("Set feeling…", ChangeFeeling);
        _setFeeling.TooltipText = "Enter. Another number for the chosen cell: how the row's faction feels about the column's.";
        _addFaction = Ui.Ghost("Add faction…", AddFaction);
        _addFaction.TooltipText = "Insert. A new faction after the others, feeling as the faction it is made from does.";
        _renameFaction = Ui.Ghost("Rename…", RenameFaction);
        _renameFaction.TooltipText = "F2. Another name for the chosen row's faction.";
        _removeFaction = Ui.Ghost("Remove", RemoveFaction);
        _removeFaction.TooltipText = "Delete. Takes the last faction away. Only the last can go, and none of the five every module starts with: creatures name their faction by its place in the list.";
        foreach (var b in new[] { _setFeeling, _addFaction, _renameFaction, _removeFaction }) Small(b, tools);

        _factionTree = MakeTree(1);
        _factionTree.SelectMode = Tree.SelectModeEnum.Single;
        _factionTree.ColumnTitlesVisible = true;
        _factionTree.ScrollHorizontalEnabled = true;
        _factionTree.ItemSelected += () =>
        {
            if (_fillingFactions) return;
            _factionAt = ChosenFactionCell();
            RefreshFactionTools();
        };
        _factionTree.ItemActivated += ChangeFeeling;
        _factionTree.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
            if (key.Keycode == Key.Delete) { RemoveFaction(); _factionTree.AcceptEvent(); }
            else if (key.Keycode == Key.Insert) { AddFaction(); _factionTree.AcceptEvent(); }
            else if (key.Keycode == Key.F2) { RenameFaction(); _factionTree.AcceptEvent(); }
        };
        col.AddChild(_factionTree);
        return panel;
    }

    /// <summary>The button under the list of areas that shows the module's factions.</summary>
    Button FactionTool(Container row) =>
        _openFactions = Tool(row, "Factions…", () => OpenFactions(), "Shows the module's factions and how each feels about each other.");

    bool FactionsOpenToChange => _module != null && !_readOnly && !_saving && _factionPanel.Visible && _factionDoc != null;

    (int Seer, int Seen) ChosenFactionCell()
    {
        if (_factionTree.GetSelected() is not { } row) return (-1, -1);
        return (row.GetMetadata(0).AsInt32(), _factionTree.GetSelectedColumn() - 1);
    }

    void RefreshFactionTools()
    {
        if (_openFactions == null || _factionPanel == null) return; // the screen is still being built
        _openFactions.Disabled = _factionPanel.Visible || _module == null || (_readOnly && _module.Archive.Find(FactionEdit.File, FactionEdit.Fac) == null);
        bool open = FactionsOpenToChange;
        var (seer, seen) = _factionAt;
        _addFaction.Disabled = !open;
        _setFeeling.Disabled = !open || seer < 0 || seen < 0;
        _renameFaction.Disabled = !open || seer < 0;
        _removeFaction.Disabled = !open || !FactionEdit.CanRemove(_factionDoc!.Root, seer);
    }

    // ---- showing the factions ----

    /// <summary>Shows the module's factions. False when the module has no list of them or it cannot be read.</summary>
    bool OpenFactions()
    {
        if (_module == null) return false;
        if (_module.Archive.Find(FactionEdit.File, FactionEdit.Fac) == null && !_readOnly && !_saving)
        {
            // A module without its list of factions gets the five every module starts with.
            _history.Do(new AddResourceCommand(_module, FactionEdit.File, FactionEdit.Fac, ModuleNew.Factions().Serialize(), "Add factions"));
            _status.Text = T("The module had no list of factions: the five every module starts with were added. Not saved yet.");
        }
        if (_module.Archive.Find(FactionEdit.File, FactionEdit.Fac) is not { } item) return false;
        GffDocument doc;
        try { doc = _module.Gff(item); }
        catch (Exception e) when (e is IOException or GffFormatException) { _status.Text = F("This resource could not be read: {0}", e.Message); return false; }
        if (!FactionEdit.IsFactions(doc.Root)) return false;
        HideScript();
        HideDialog();
        _factionDoc = doc;
        _factionPanel.Visible = true;
        _factionAt = (-1, -1);
        FillFactions();
        _factionTree.GrabFocus();
        return true;
    }

    /// <summary>Shows the area again.</summary>
    void HideFactions()
    {
        if (_factionPanel == null || !_factionPanel.Visible) return;
        _factionPanel.Visible = false;
        _factionDoc = null;
        RefreshFactionTools();
        _view.GrabFocus();
    }

    string FactionName(int at)
    {
        var list = FactionEdit.FactionsOf(_factionDoc!.Root);
        string name = at >= 0 && at < list.Count ? _module!.Text(list[at].GetRaw(FactionEdit.Name) ?? []) : "";
        return name.Length > 0 ? name : F("(faction {0})", at);
    }

    static Color FeelingColor(int value) => value <= 10 ? Palette.Danger : value >= 90 ? Palette.Success : Palette.Text;

    /// <summary>Builds the table anew from the file.</summary>
    void FillFactions()
    {
        if (_module == null || _factionDoc is not { } doc) return;
        _fillingFactions = true;
        var root = doc.Root;
        int count = FactionEdit.FactionsOf(root).Count;
        _factionTree.Clear();
        _factionTree.Columns = count + 1;
        _factionTree.SetColumnTitle(0, T("Faction"));
        _factionTree.SetColumnCustomMinimumWidth(0, 200);
        _factionTree.SetColumnExpand(0, true);
        for (int c = 0; c < count; c++)
        {
            _factionTree.SetColumnTitle(c + 1, FactionName(c));
            _factionTree.SetColumnCustomMinimumWidth(c + 1, 96);
            _factionTree.SetColumnExpand(c + 1, true);
            _factionTree.SetColumnClipContent(c + 1, true);
        }
        var hidden = _factionTree.CreateItem();
        TreeItem? chosen = null;
        for (int seer = 0; seer < count; seer++)
        {
            var row = _factionTree.CreateItem(hidden);
            var f = FactionEdit.FactionsOf(root)[seer];
            uint parent = f.GetUInt(FactionEdit.Parent, FactionEdit.NoParent);
            row.SetText(0, FactionName(seer) + "  ·  " + seer.ToString(CultureInfo.InvariantCulture));
            row.SetTooltipText(0, parent == FactionEdit.NoParent || parent >= count ? T("Made from no other faction.") : F("Made from {0}.", FactionName((int)parent)));
            row.SetMetadata(0, seer);
            for (int seen = 0; seen < count; seen++)
            {
                int? v = FactionEdit.Feeling(root, seen, seer);
                row.SetText(seen + 1, v?.ToString(CultureInfo.InvariantCulture) ?? "—");
                row.SetTextAlignment(seen + 1, HorizontalAlignment.Center);
                row.SetCustomColor(seen + 1, v is { } n ? FeelingColor(n) : Palette.TextMuted);
                row.SetTooltipText(seen + 1, v == null ? F("The file does not say how {0} feels about {1}.", FactionName(seer), FactionName(seen)) : F("How {0} feels about {1}.", FactionName(seer), FactionName(seen)));
            }
            if (seer == _factionAt.Seer) chosen = row;
        }
        if (chosen != null && _factionAt.Seen < count)
        {
            chosen.Select(_factionAt.Seen + 1);
            _factionTree.ScrollToItem(chosen);
        }
        else _factionAt = (-1, -1);
        _factionState.Text = F("{0} factions", count);
        _fillingFactions = false;
        RefreshFactionTools();
    }

    bool FactionsStill(GffDocument doc) => FactionsOpenToChange && ReferenceEquals(_factionDoc, doc);

    // ---- changing ----

    void ChangeFeeling()
    {
        var (seer, seen) = _factionAt;
        if (!FactionsOpenToChange || seer < 0 || seen < 0 || _factionDoc is not { } doc) return;
        var form = _form = EditorForm.Show(this, "Set feeling", "Apply");
        var value = form.Number("Feeling (0 to 100)", 0, 100, FactionEdit.Feeling(doc.Root, seen, seer) ?? 50);
        form.Note(F("How {0} feels about {1}.", FactionName(seer), FactionName(seen)));
        form.Accept = () =>
        {
            if (!FactionsStill(doc)) return T("The factions are no longer shown.");
            if (FactionEdit.SetFeeling(doc.Root, seen, seer, (int)value.Value, "Set feeling") is not { } command) return T("It is so already.");
            _history.Do(command);
            _status.Text = F("{0} now feels {1} about {2}. Not saved yet.", FactionName(seer), (int)value.Value, FactionName(seen));
            return null;
        };
    }

    void AddFaction()
    {
        if (!FactionsOpenToChange || _factionDoc is not { } doc) return;
        var form = _form = EditorForm.Show(this, "Add faction", "Add");
        var name = form.Row("Name", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 32 });
        var from = form.Row("Made from", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        from.AddItem(T("(none: 50 about everyone)"));
        int count = FactionEdit.FactionsOf(doc.Root).Count;
        for (int i = 0; i < count; i++) from.AddItem(FactionName(i));
        from.Selected = Math.Max(_factionAt.Seer, 0) + 1;
        form.Note(T("The new faction feels about everyone, and everyone about it, as the one it is made from does."));
        form.Accept = () =>
        {
            if (!FactionsStill(doc)) return T("The factions are no longer shown.");
            string typed = name.Text.Trim();
            if (typed.Length == 0) return T("Type a name.");
            byte[] raw;
            try { raw = TextCodec.Encode(typed, _module!.TextEncoding); }
            catch (EncoderFallbackException) { return F("{0} cannot hold this text.", EncodingName(_module!.TextEncoding)); }
            if (FactionEdit.FactionsOf(doc.Root).Any(f => (f.GetRaw(FactionEdit.Name) ?? []).AsSpan().SequenceEqual(raw))) return T("Another faction has this name already.");
            if (FactionEdit.Add(doc, raw, from.Selected - 1, "Add faction") is not { } added) return T("The faction could not be added.");
            _factionAt = (added.Faction, added.Faction);
            _history.Do(added.Command);
            _status.Text = F("Faction {0} added as number {1}. Not saved yet.", typed, added.Faction);
            return null;
        };
        name.GrabFocus();
    }

    void RenameFaction()
    {
        int at = _factionAt.Seer;
        if (!FactionsOpenToChange || at < 0 || _factionDoc is not { } doc) return;
        var form = _form = EditorForm.Show(this, "Rename faction", "Rename");
        var name = form.Row("Name", new LineEdit { Text = FactionName(at), AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 32 });
        if (at < FactionEdit.Standard) form.Note(T("One of the five factions every module starts with; scripts know it by its number, not its name."));
        form.Accept = () =>
        {
            if (!FactionsStill(doc)) return T("The factions are no longer shown.");
            string typed = name.Text.Trim();
            if (typed.Length == 0) return T("Type a name.");
            byte[] raw;
            try { raw = TextCodec.Encode(typed, _module!.TextEncoding); }
            catch (EncoderFallbackException) { return F("{0} cannot hold this text.", EncodingName(_module!.TextEncoding)); }
            var list = FactionEdit.FactionsOf(doc.Root);
            for (int i = 0; i < list.Count; i++)
                if (i != at && (list[i].GetRaw(FactionEdit.Name) ?? []).AsSpan().SequenceEqual(raw)) return T("Another faction has this name already.");
            if (FactionEdit.Rename(doc.Root, at, raw, "Rename faction") is not { } command) return T("It is so already.");
            _history.Do(command);
            _status.Text = F("Faction {0} is now called {1}. Not saved yet.", at, typed);
            return null;
        };
        name.GrabFocus();
        name.SelectAll();
    }

    void RemoveFaction()
    {
        int at = _factionAt.Seer;
        if (!FactionsOpenToChange || _factionDoc is not { } doc || !FactionEdit.CanRemove(doc.Root, at)) return;
        string name = FactionName(at);
        int members = FactionEdit.Members(_module!, at);
        if (members > 0) { _status.Text = F("{0} is the faction of {1} creatures, doors or placeables; give them another first.", name, members); return; }
        if (FactionEdit.Remove(doc, at, "Remove faction") is not { } command) return;
        _factionAt = (at - 1, -1);
        _history.Do(command);
        _status.Text = F("Faction {0} removed. Not saved yet.", name);
    }

    /// <summary>After any change: the table follows the file, and goes when the file has gone.</summary>
    void SyncFactions()
    {
        if (_module == null || !_factionPanel.Visible || _factionDoc == null) { RefreshFactionTools(); return; }
        bool there = _module.Archive.Find(FactionEdit.File, FactionEdit.Fac) is { } item && ReferenceEquals(_module.Opened(item), _factionDoc);
        if (!there) { HideFactions(); return; }
        FillFactions();
    }

    // ---- development runs ----

    public bool DevOpenFactions() => OpenFactions();
    public void DevHideFactions() => HideFactions();
    public bool DevChooseFaction(int seer, int seen)
    {
        if (_factionDoc == null) return false;
        _factionAt = (seer, seen);
        FillFactions();
        return _factionAt == (seer, seen);
    }
    public void DevFactionDo(string what)
    {
        switch (what)
        {
            case "feeling": ChangeFeeling(); break;
            case "add": AddFaction(); break;
            case "rename": RenameFaction(); break;
            case "remove": RemoveFaction(); break;
        }
    }
    /// <summary>The table as text: each faction's name, then how it feels about each in turn.</summary>
    public string DevFactions
    {
        get
        {
            if (_factionDoc is not { } doc) return "(closed)";
            int count = FactionEdit.FactionsOf(doc.Root).Count;
            return string.Join("; ", Enumerable.Range(0, count).Select(seer => FactionName(seer) + " " +
                string.Join(",", Enumerable.Range(0, count).Select(seen => FactionEdit.Feeling(doc.Root, seen, seer)?.ToString(CultureInfo.InvariantCulture) ?? "-"))));
        }
    }
    public string DevFactionTools => $"feeling {!_setFeeling.Disabled}, add {!_addFaction.Disabled}, rename {!_renameFaction.Disabled}, remove {!_removeFaction.Disabled}, open {!_openFactions.Disabled}";
}
