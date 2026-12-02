using System.Text;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// The custom palette: each blueprint of the module sits in a category of its kind's custom
/// palette, and the browser groups the module's blueprints by it. A category can be added; the
/// module then keeps its own copy of that palette.
/// </summary>
public partial class EditorScreen
{
    Button _category = null!;

    void CategoryTool(Container row) =>
        _category = Tool(row, "Category…", ChooseCategory, "Puts the chosen blueprint of the module in a category of the custom palette, or a new one.");

    const ushort Itp = BlueprintPalette.Itp;

    /// <summary>The custom palette of a kind as the module has it, else as the game has it.</summary>
    byte[]? CustomPalette(BlueprintKind kind)
    {
        string name = kind.Palette + PaletteEdit.Custom;
        if (_module?.Archive.Find(name, Itp) is { } mine) return ModuleTools.Current(_module, mine);
        return Stage.Read(rm => rm.Read(name, Itp));
    }

    List<PaletteCategory> CategoriesOf(BlueprintKind kind)
    {
        if (CustomPalette(kind) is not { } bytes) return [];
        try { return Stage.Read(rm => PaletteEdit.Categories(GffDocument.Load(bytes), id => rm.Talk.Get(id), b => _module!.Text(b))) ?? []; }
        catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { return []; }
    }

    /// <summary>The category a blueprint of the module names, or -1 when it cannot be read.</summary>
    int CategoryOf(ErfItem item)
    {
        try { return _module!.Gff(item).Root is var r && PaletteEdit.Num(r, PaletteEdit.PaletteId) is uint v ? (int)v : -1; }
        catch (Exception e) when (e is GffFormatException or IOException) { return -1; }
    }

    void ChooseCategory()
    {
        if (_module == null || _readOnly || _saving || _blueprint is not { Stock: false } chosen) return;
        var kind = BlueprintPalette.Of(chosen.Kind);
        if (_module.Archive.Find(chosen.Name, kind.Type) is not { } item) return;
        GffStruct root;
        try { root = _module.Gff(item).Root; }
        catch (Exception e) when (e is GffFormatException or IOException) { _status.Text = F("This resource could not be read: {0}", e.Message); return; }
        var cats = CategoriesOf(kind);
        if (cats.Count == 0) { _status.Text = T("There is no custom palette of this kind to put it in."); return; }
        var form = _form = EditorForm.Show(this, "Category", "Apply");
        var pick = form.Row("Category", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        int now = CategoryOf(item);
        for (int i = 0; i < cats.Count; i++)
        {
            pick.AddItem(cats[i].Path);
            if (cats[i].Id == now) pick.Selected = i;
        }
        var what = form.Row("Do", new OptionButton());
        foreach (var w in new[] { "Put the blueprint in it", "Rename the category", "Delete the category" }) what.AddItem(w);
        var fresh = form.Row("New category", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 32, PlaceholderText = T("(none)") });
        form.Note(T("A new category goes beside the one chosen above, and the blueprint goes in it. To rename, type the new name above. Only a category with nothing under it and no blueprint of the module in it can be deleted. The module then keeps its own copy of the palette."));
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _blueprint != chosen) return T("The blueprint is no longer chosen.");
            var at = cats[Math.Max(pick.Selected, 0)];
            string typed = fresh.Text.Trim();
            string paletteName = kind.Palette + PaletteEdit.Custom;
            if (what.Selected == 2)
            {
                int using_ = _module.Archive.Items.Count(i => i.Type == kind.Type && CategoryOf(i) == at.Id);
                if (using_ > 0) return F("{0} blueprints of the module are in this category: put them in another first.", using_);
                if (CustomPalette(kind) is not { } bytes || PaletteEdit.RemoveCategory(bytes, at.Id) is not { } fewer) return T("Only a category with nothing under it can be deleted.");
                _history.Do(new SetResourceCommand(_module, paletteName, Itp, fewer, "Delete category"));
                _status.Text = F("Category {0} deleted. Not saved yet.", at.Path);
                _stock.Clear();
                return null;
            }
            if (what.Selected == 1)
            {
                if (typed.Length == 0) return T("Type the new name under New category.");
                byte[] named;
                try { named = TextCodec.Encode(typed, _module.TextEncoding); }
                catch (EncoderFallbackException) { return F("{0} cannot hold this text.", EncodingName(_module.TextEncoding)); }
                if (CustomPalette(kind) is not { } bytes || PaletteEdit.RenameCategory(bytes, at.Id, named) is not { } renamed) return T("The category could not be renamed.");
                _history.Do(new SetResourceCommand(_module, paletteName, Itp, renamed, "Rename category"));
                _status.Text = F("Category {0} is now {1}. Not saved yet.", at.Path, typed);
                _stock.Clear();
                return null;
            }
            if (typed.Length == 0)
            {
                if (PaletteEdit.SetCategory(root, at.Id, "Set category") is not { } set) return T("It is so already.");
                _history.Do(set);
                _status.Text = F("{0} is now in {1}. Not saved yet.", chosen.Name, at.Path);
            }
            else
            {
                byte[] raw;
                try { raw = TextCodec.Encode(typed, _module.TextEncoding); }
                catch (EncoderFallbackException) { return F("{0} cannot hold this text.", EncodingName(_module.TextEncoding)); }
                if (CustomPalette(kind) is not { } bytes || PaletteEdit.AddCategory(bytes, at.Id, raw) is not { } added) return T("The category could not be added.");
                var parts = new List<IEditCommand> { new SetResourceCommand(_module, kind.Palette + PaletteEdit.Custom, Itp, added.Data, "Add category") };
                if (PaletteEdit.SetCategory(root, added.Id, "Set category") is { } set) parts.Add(set);
                _history.Do(new CompositeCommand("Add category", parts));
                _status.Text = F("Category {0} added, and {1} put in it. Not saved yet.", typed, chosen.Name);
            }
            _stock.Clear();
            return null;
        };
    }

    /// <summary>The module's blueprints of a kind, under the category each names.</summary>
    void FillModuleByCategory(TreeItem parent, BlueprintKind kind, List<ErfItem> mine)
    {
        var names = CategoriesOf(kind).GroupBy(c => c.Id).ToDictionary(g => (int)g.Key, g => g.First().Path);
        var groups = mine.Take(RowLimit).GroupBy(i => CategoryOf(i)).OrderBy(g => names.TryGetValue(g.Key, out var n) ? n : "\uffff");
        foreach (var g in groups)
        {
            string title = names.TryGetValue(g.Key, out var n) ? n : T("(no category)");
            var head = Heading(_browser, parent, $"{title}  ({g.Count()})", Palette.TextSecondary);
            foreach (var item in g) ModuleRow(head, kind, item);
        }
        More(_browser, parent, mine.Count);
    }

    public void DevChooseCategory() => ChooseCategory();
}
