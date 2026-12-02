using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

// The blueprint palette: every blueprint that can be placed in the area, by kind. The
// module's own, the game's as its standard palette groups them, and the game's that the
// palette leaves out. Picking one makes it the blueprint to place; a double click, Enter,
// or dragging it into the view places it.
public partial class EditorScreen
{
    /// <summary>The blueprint chosen to be placed: its resource name, and whether it is the game's (not in the module file).</summary>
    sealed record Blueprint(string Name, AreaObjectKind Kind, bool Stock);

    /// <summary>The game's blueprints of one kind: the standard palette's tree, and those it does not list.</summary>
    sealed class StockBlueprints
    {
        public List<PaletteEntry> Tree = [];
        public List<string> Unlisted = [];
        public int Listed;
    }

    Blueprint? _blueprint;
    readonly Dictionary<AreaObjectKind, StockBlueprints> _stock = new();
    /// <summary>Rows of the browser that stand for a blueprint: these can be dragged into the view.</summary>
    readonly HashSet<ulong> _blueprintRows = new();

    const string DragToken = "editor-blueprint";

    // ---- what there is ----

    List<ErfItem> ModuleBlueprints(BlueprintKind kind) =>
        _index != null && _index.ByType.TryGetValue(kind.Type, out var items) ? items : [];

    StockBlueprints Stock(BlueprintKind kind)
    {
        if (_stock.TryGetValue(kind.Kind, out var had)) return had;
        var stock = new StockBlueprints();
        var mine = ModuleBlueprints(kind).Select(i => i.Name.ToLowerInvariant()).ToHashSet();
        Stage.Read(rm =>
        {
            try
            {
                if (rm.Read(kind.Palette + "std", BlueprintPalette.Itp) is { } bytes)
                    stock.Tree = BlueprintPalette.Read(GffDocument.Load(bytes), id => rm.Talk.Get(id), Encoding.UTF8.GetString, name => rm.Contains(name, kind.Type));
            }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException)
            {
                GD.PrintErr($"[editor] {kind.Palette}std.itp: {e.Message}"); // the blueprints still show, ungrouped
            }
            var listed = BlueprintPalette.Blueprints(stock.Tree).Select(b => b.ResRef).ToHashSet();
            stock.Listed = listed.Count;
            stock.Unlisted = rm.All(kind.Type).Select(k => k.ResRef.ToLowerInvariant()).Distinct()
                .Where(name => !mine.Contains(name) && !listed.Contains(name)).Order(StringComparer.Ordinal).ToList();
            return true;
        });
        return _stock[kind.Kind] = stock;
    }

    // ---- the rows ----

    void FillBlueprints(TreeItem root, string filter)
    {
        var head = Heading(_browser, root, T("Blueprints"));
        if (filter.Length == 0)
        {
            Lazy(_browser, head, parent =>
            {
                foreach (var kind in BlueprintPalette.Kinds) Lazy(_browser, KindHeading(parent, kind, null), p => FillKind(p, kind));
            });
            return;
        }

        bool Match(string a, string b) => a.Contains(filter, StringComparison.OrdinalIgnoreCase) || b.Contains(filter, StringComparison.OrdinalIgnoreCase);
        foreach (var kind in BlueprintPalette.Kinds)
        {
            var mine = ModuleBlueprints(kind).Where(i => Match(i.Name, "")).ToList();
            var stock = Stock(kind);
            var game = BlueprintPalette.Blueprints(stock.Tree).Where(b => Match(b.Name, b.ResRef)).DistinctBy(b => b.ResRef)
                .Concat(stock.Unlisted.Where(n => Match(n, "")).Select(n => new PaletteEntry { Name = n, ResRef = n })).ToList();
            if (mine.Count + game.Count == 0) continue;
            Lazy(_browser, KindHeading(head, kind, mine.Count + game.Count), parent =>
            {
                int room = RowLimit;
                foreach (var item in mine.Take(room)) ModuleRow(parent, kind, item);
                room -= Math.Min(room, mine.Count);
                foreach (var entry in game.Take(room)) StockRow(parent, kind, entry);
                More(_browser, parent, mine.Count + game.Count);
            });
        }
    }

    TreeItem KindHeading(TreeItem parent, BlueprintKind kind, int? count)
    {
        string text = "● " + T(KindName(kind.Kind)) + (count is { } n ? $"  ({n})" : "");
        return Heading(_browser, parent, text, EditorStage.KindColor(kind.Kind));
    }

    void FillKind(TreeItem parent, BlueprintKind kind)
    {
        var mine = ModuleBlueprints(kind);
        var stock = Stock(kind);
        if (mine.Count > 0)
            Lazy(_browser, Heading(_browser, parent, F("In this module ({0})", mine.Count), Palette.TextSecondary), p =>
                FillModuleByCategory(p, kind, mine));
        if (stock.Tree.Count > 0)
            Lazy(_browser, Heading(_browser, parent, F("Game ({0})", stock.Listed), Palette.TextSecondary), p => FillPalette(p, kind, stock.Tree));
        if (stock.Unlisted.Count > 0)
            Lazy(_browser, Heading(_browser, parent, F("Game, not in its palette ({0})", stock.Unlisted.Count), Palette.TextSecondary), p =>
            {
                foreach (string name in stock.Unlisted.Take(RowLimit)) StockRow(p, kind, new PaletteEntry { Name = name, ResRef = name });
                More(_browser, p, stock.Unlisted.Count);
            });
        if (mine.Count == 0 && stock.Tree.Count == 0 && stock.Unlisted.Count == 0)
        {
            var none = _browser.CreateItem(parent);
            none.SetText(0, T("No blueprints of this kind."));
            none.SetSelectable(0, false);
            none.SetCustomColor(0, Palette.TextMuted);
        }
    }

    void FillPalette(TreeItem parent, BlueprintKind kind, List<PaletteEntry> rows)
    {
        foreach (var row in rows.Take(RowLimit))
        {
            if (row.IsBlueprint) { StockRow(parent, kind, row); continue; }
            var children = row.Children;
            Lazy(_browser, Heading(_browser, parent, $"{row.Name}  ({row.Count()})", Palette.TextSecondary), p => FillPalette(p, kind, children));
        }
        More(_browser, parent, rows.Count);
    }

    void ModuleRow(TreeItem parent, BlueprintKind kind, ErfItem res)
    {
        var item = _browser.CreateItem(parent);
        item.SetText(0, res.Name);
        item.SetTooltipText(0, T("A blueprint of this module. Double-click, or drag it into the view, to place it."));
        _blueprintRows.Add(item.GetInstanceId());
        _pick[item.GetInstanceId()] = () => ShowResource(res, $"{res.Name}.{kind.Extension}");
    }

    void StockRow(TreeItem parent, BlueprintKind kind, PaletteEntry entry)
    {
        var item = _browser.CreateItem(parent);
        item.SetText(0, entry.Name == entry.ResRef ? entry.ResRef : $"{entry.Name}  ·  {entry.ResRef}");
        item.SetTooltipText(0, T("A blueprint of the game. Double-click, or drag it into the view, to place it."));
        _blueprintRows.Add(item.GetInstanceId());
        string name = entry.Name, resref = entry.ResRef;
        _pick[item.GetInstanceId()] = () => ChooseStock(kind, resref, name);
    }

    /// <summary>One of the game's blueprints becomes the one to place. It is not in the module file, so it has no fields to change here.</summary>
    void ChooseStock(BlueprintKind kind, string resref, string name)
    {
        HideScript();
        ShowNote($"{resref}.{kind.Extension}  ·  " + T(KindOne(kind.Kind)) + (name != resref ? "  ·  " + name : ""),
            T("A blueprint of the game: it is not in the module file. Placed in the area, it becomes an object of the module, and its fields can then be changed."));
        _blueprint = new Blueprint(resref, kind.Kind, true);
        RefreshObjectTools();
        _status.Text = F("Chosen: {0}. Double-click it, drag it into the view, or press Place blueprint.", name);
    }

    // ---- copying one of the game's into the module ----

    /// <summary>
    /// The chosen blueprint of the game becomes a blueprint of the module under a new name,
    /// where its fields can be changed. The copy is then the one shown and the one to place.
    /// </summary>
    void CopyBlueprintToModule()
    {
        if (_readOnly || _saving || _module == null || _blueprint is not { } blueprint) return;
        if (blueprint.Stock) { CopyBlueprint(blueprint, blueprint.Name); return; }
        // One of the module's own: copied under a name typed for it, as a store or an
        // encounter is made again with other goods or creatures.
        var form = _form = EditorForm.Show(this, "Copy blueprint", "Copy");
        var name = form.Row("New name", new LineEdit { Text = blueprint.Name, AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16 });
        form.Note(T("Letters, digits and _, at most 16. A name the module has already gets a number added."));
        form.Accept = () =>
        {
            string typed = name.Text.Trim().ToLowerInvariant();
            if (typed.Length == 0 || typed.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_'))) return T("Letters, digits and _, at most 16. A name the module has already gets a number added.");
            CopyBlueprint(blueprint, typed);
            return null;
        };
        name.GrabFocus();
        name.SelectAll();
    }

    void CopyBlueprint(Blueprint blueprint, string newName)
    {
        if (_module == null) return;
        var kind = BlueprintPalette.Of(blueprint.Kind);
        string name;
        try
        {
            byte[]? bytes = blueprint.Stock ? Stage.Read(rm => rm.Read(blueprint.Name, kind.Type))
                : _module.Archive.Find(blueprint.Name, kind.Type) is { } own ? _module.Gff(own).Serialize() : null;
            if (bytes == null) { _status.Text = F("This resource could not be read: {0}", blueprint.Name); return; }
            (var command, name) = ResourceEdit.CopyBlueprint(_module, newName, kind.Type, bytes, (blueprint.Stock ? "Copy blueprint to module	" : "Copy blueprint	") + blueprint.Name);
            _history.Do(command);
        }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException or ArgumentException)
        {
            _status.Text = F("This resource could not be read: {0}", blueprint.Name + ": " + e.Message);
            return;
        }
        if (_module.Archive.Find(name, kind.Type) is { } item) ShowResource(item, $"{name}.{kind.Extension}");
        _status.Text = F("Copied {0} into the module as {1}. It is under Blueprints, In this module; change its fields here. Not saved yet.", blueprint.Name, name);
        GD.Print($"[editor] copied blueprint {blueprint.Name} as {name}");
    }

    /// <summary>
    /// Resources came into the module or went out of it (a blueprint copied in, or that
    /// undone): the lists are read again, and a blueprint that is gone is no longer the one to place.
    /// </summary>
    void RefreshIndexIfStale()
    {
        if (_module == null || _index == null || _index.ByType.Values.Sum(l => l.Count) == _module.Archive.Items.Count) return;
        RebuildIndex();
    }

    /// <summary>Reads the module's lists again from the editor's data and fills the browser.</summary>
    void RebuildIndex()
    {
        if (_module == null) return;
        var module = _module;
        try { _index = Stage.Read(rm => ModuleIndex.Build(module, Talk(rm))) ?? ModuleIndex.Build(module); }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { GD.PrintErr($"[editor] index: {e.Message}"); return; }
        _stock.Clear();
        FillBrowser();
        if (_blueprint is { Stock: false } had && module.Archive.Find(had.Name, BlueprintPalette.Of(had.Kind).Type) == null)
        {
            _blueprint = null;
            ShowNote(had.Name, T("This blueprint is no longer in the module."));
            RefreshObjectTools();
        }
    }

    // ---- placing ----

    /// <summary>The blueprint's fields, from the module or from the game; null when it cannot be read.</summary>
    GffStruct? ReadBlueprint(Blueprint blueprint)
    {
        var kind = BlueprintPalette.Of(blueprint.Kind);
        try
        {
            if (!blueprint.Stock)
                return ModuleBlueprints(kind).FirstOrDefault(i => i.Name.Equals(blueprint.Name, StringComparison.OrdinalIgnoreCase)) is { } item ? _module!.Gff(item).Root : null;
            return Stage.Read(rm => rm.Read(blueprint.Name, kind.Type)) is { } bytes ? GffDocument.Load(bytes).Root : null;
        }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException)
        {
            GD.PrintErr($"[editor] {blueprint.Name}.{kind.Extension}: {e.Message}");
            return null;
        }
    }

    void PlaceBlueprint() => PlaceBlueprintAt(null);

    /// <summary>Puts the chosen blueprint into the area: at the given place, or in the middle of the view.</summary>
    void PlaceBlueprintAt(Vector3? where)
    {
        if (_readOnly || _saving || _module == null || _blueprint is not { } blueprint || AreaGit() is not { } git) return;
        if (ReadBlueprint(blueprint) is not { } root) { _status.Text = F("This resource could not be read: {0}", blueprint.Name); return; }
        var at = where ?? NewSpot();
        var (command, node) = ObjectEdit.Place(git, blueprint.Kind, root, blueprint.Name, at.X, at.Y, at.Z, "Place blueprint\t" + blueprint.Name);
        _history.Do(command);
        _blueprint = blueprint; // showing the new object's fields does not forget what is being placed
        SelectNode(node);
        RefreshObjectTools();
        _status.Text = OutlineEdit.Has(blueprint.Kind)
            ? F("Placed {0} with a square outline. Drag its corners, or press Draw outline to draw it anew. Not saved yet.", blueprint.Name)
            : F("Placed {0}. Drag its marker to where it belongs. Not saved yet.", blueprint.Name);
    }

    /// <summary>A double click or Enter on a blueprint row places it.</summary>
    void BrowserActivated()
    {
        if (_browser.GetSelected() is not { } item || !_blueprintRows.Contains(item.GetInstanceId())) return;
        if (_pick.TryGetValue(item.GetInstanceId(), out var choose)) choose();
        PlaceBlueprint();
    }

    // ---- dragging a blueprint into the view ----

    Variant BrowserDrag(Vector2 at)
    {
        if (_readOnly || _saving || _browser.GetItemAtPosition(at) is not { } item || !_blueprintRows.Contains(item.GetInstanceId())) return default;
        item.Select(0); // choosing it, as a click does
        if (_blueprint == null) return default;
        var preview = Data(Ui.Overlay(_blueprint.Name, 14));
        _browser.SetDragPreview(preview);
        return DragToken;
    }

    bool ViewCanDrop(Vector2 at, Variant data) =>
        data.VariantType == Variant.Type.String && data.AsString() == DragToken && _blueprint != null && !_readOnly && !_saving && AreaGit() != null;

    void ViewDrop(Vector2 at, Variant data)
    {
        if (!ViewCanDrop(at, data)) return;
        PlaceBlueprintAt(Stage.Ground(_view.GlobalPosition + at, 0));
    }

    void WireBlueprintDrag()
    {
        _browser.ItemActivated += BrowserActivated;
        _browser.SetDragForwarding(Callable.From<Vector2, Variant>(BrowserDrag), default, default);
        _view.SetDragForwarding(default, Callable.From<Vector2, Variant, bool>(ViewCanDrop), Callable.From<Vector2, Variant>(ViewDrop));
    }

    // ---- development runs ----

    /// <summary>Development: chooses a blueprint as picking its row does. "name.utc" from the module, else from the game.</summary>
    public bool DevChooseBlueprint(string fileName)
    {
        int dot = fileName.LastIndexOf('.');
        if (dot <= 0 || BlueprintPalette.Kinds.FirstOrDefault(k => k.Extension.Equals(fileName[(dot + 1)..], StringComparison.OrdinalIgnoreCase)) is not { } kind) return false;
        string name = fileName[..dot].ToLowerInvariant();
        if (DevShowResource(fileName)) return _blueprint != null;
        var stock = Stock(kind);
        var entry = BlueprintPalette.Blueprints(stock.Tree).FirstOrDefault(b => b.ResRef == name);
        if (entry == null && !stock.Unlisted.Contains(name)) return false;
        ChooseStock(kind, name, entry?.Name ?? name);
        return true;
    }

    /// <summary>Development: what the palette holds of each kind: module, game palette, game unlisted.</summary>
    public string DevPaletteCounts() => string.Join(" ", BlueprintPalette.Kinds.Select(k =>
    {
        var stock = Stock(k);
        return $"{k.Extension}:{ModuleBlueprints(k).Count}/{stock.Listed}/{stock.Unlisted.Count}";
    }));

    /// <summary>Development: the first blueprint of the game's palette of a kind, as "name.ext"; null when it has none.</summary>
    public string? DevFirstStock(AreaObjectKind kind)
    {
        var k = BlueprintPalette.Of(kind);
        var stock = Stock(k);
        string? name = BlueprintPalette.Blueprints(stock.Tree).FirstOrDefault()?.ResRef ?? stock.Unlisted.FirstOrDefault();
        return name == null ? null : $"{name}.{k.Extension}";
    }

    /// <summary>Development: opens the Blueprints heading and the kinds under it, down to the groups of one kind.</summary>
    public void DevOpenBlueprints(AreaObjectKind kind)
    {
        string wanted = "● " + T(KindName(kind));
        void Open(TreeItem item, int depth)
        {
            item.Collapsed = false;
            Expanded(item);
            if (depth == 0) return;
            foreach (var child in item.GetChildren())
                if (depth > 1 || child.GetText(0).StartsWith(wanted)) Open(child, depth - 1);
        }
        foreach (var top in _browser.GetRoot()?.GetChildren() ?? [])
            if (top.GetText(0) == T("Blueprints"))
            {
                top.Collapsed = false;
                Expanded(top);
                foreach (var child in top.GetChildren())
                    if (child.GetText(0).StartsWith(wanted)) { Open(child, 2); _browser.ScrollToItem(child, true); }
            }
    }

    /// <summary>Development: drops the chosen blueprint on a point of the view, as letting go of a drag there does.</summary>
    public void DevDropBlueprint(Vector2 screen) => ViewDrop(screen - _view.GlobalPosition, DragToken);
}
