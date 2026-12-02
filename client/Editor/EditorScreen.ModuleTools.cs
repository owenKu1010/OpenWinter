using System.Globalization;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Work on the module as a whole: its hak list (on the module's sheet), deleting a blueprint
/// of the module, and moving resources out to an ERF file and in from one.
/// </summary>
public partial class EditorScreen
{
    Button _deleteBlueprint = null!, _exportErf = null!, _importErf = null!;

    static readonly ushort[] BlueprintTypes = [2027, 2025, 2044, 2042, 2040, 2051, 2035, 2032, 2058];
    static readonly ushort[] ScriptTypes = [2009, 2010, 2029];

    void ErfTools(Container row)
    {
        _exportErf = Tool(row, "Export ERF…", ExportErf, "Writes resources of the module (the shown area, a blueprint, all blueprints, all scripts and conversations, or everything) to an .erf file, to bring into another module.");
        _importErf = Tool(row, "Import ERF…", ImportErf, "Brings every resource of an .erf (or .hak, or .mod) file into this module, as one change.");
    }

    void DeleteBlueprintTool(Container row) =>
        _deleteBlueprint = Tool(row, "Delete blueprint", () => DeleteBlueprint(true), "Takes the chosen blueprint of the module out of it. Objects already placed from it stay as they are.");

    void RefreshModuleTools()
    {
        if (_deleteBlueprint == null) return; // the screen is still being built
        bool can = _module != null && !_readOnly && !_saving;
        _deleteBlueprint.Disabled = _category.Disabled = !can || _blueprint is not { Stock: false };
        _exportErf.Disabled = _module == null || _saving;
        _importErf.Disabled = !can;
    }

    string ErfFolder => System.IO.Path.Combine(Paths.UserRoot.Length > 0 ? Paths.UserRoot : System.IO.Path.GetTempPath(), "erf");

    // ---- the hak list ----

    void AddHak()
    {
        if (!SheetOpenToChange || _sheetKind != 'm' || _sheet is not { } ifo) return;
        var form = _form = EditorForm.Show(this, "Add hak", "Add");
        var name = form.Row("Hak", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 16, PlaceholderText = "cep2_top_v28" });
        void Say()
        {
            string typed = name.Text.Trim();
            string at = typed.Length > 0 && ModuleTools.IsHakName(typed) ? Paths.Hak(typed) : "";
            form.Note(at.Length == 0 ? T("The name of a .hak file, without its extension.") : File.Exists(at) ? F("Found: {0}", at) : T("No such hak in the hak folders yet: it is listed all the same."));
        }
        name.TextChanged += _ => Say();
        Say();
        form.Accept = () =>
        {
            if (!SheetStill(ifo)) return T("The module's sheet is no longer shown.");
            string typed = name.Text.Trim();
            if (!ModuleTools.IsHakName(typed)) return T("A hak name is 1 to 16 letters, digits, '_' or '-'.");
            if (ModuleTools.AddHak(ifo, typed, "Add hak") is not { } command) return T("The list holds this hak already.");
            _history.Do(command);
            _status.Text = F("Hak {0} added to the list. The editor reads it when the module is opened again. Not saved yet.", typed);
            return null;
        };
        name.GrabFocus();
    }

    void RaiseHak()
    {
        var (kind, at) = ChosenSheetRow();
        if (!SheetOpenToChange || _sheetKind != 'm' || kind != 'h' || _sheet is not { } ifo) return;
        if (ModuleTools.RaiseHak(ifo, at, "Move hak up") is not { } command) { _status.Text = T("This hak is first on the list already."); return; }
        _history.Do(command);
        _sheetAt = ('h', at - 1);
        _status.Text = T("Hak moved up. Not saved yet.");
    }

    // ---- deleting a blueprint ----

    void DeleteBlueprint(bool ask)
    {
        if (_module == null || _readOnly || _saving || _blueprint is not { Stock: false } blueprint) return;
        var kind = BlueprintPalette.Of(blueprint.Kind);
        if (_module.Archive.Find(blueprint.Name, kind.Type) == null) return;
        string file = blueprint.Name + "." + kind.Extension;
        var users = ModuleTools.Users(_module, blueprint.Name, kind.Type, ResType.Extension);
        void Go()
        {
            if (_module == null || _module.Archive.Find(blueprint.Name, kind.Type) == null) return;
            _history.Do(new RemoveResourceCommand(_module, blueprint.Name, kind.Type, "Delete blueprint\t" + file));
            _status.Text = F("Blueprint {0} deleted. Not saved yet.", file);
        }
        if (!ask) { Go(); return; }
        string text = users.Count == 0 ? F("Delete the blueprint {0}? Objects already placed from it stay as they are. Undo brings it back.", file)
            : F("{0} other resources name {1}: {2}. They will name a blueprint the module no longer has, unless the game has one of that name. Delete it all the same? Undo brings it back.",
                users.Count, file, string.Join(", ", users.Take(6)) + (users.Count > 6 ? " …" : ""));
        _leaving = EditorModal.Show(this, "Delete blueprint", text, ("Delete", Go), ("Cancel", null));
    }

    // ---- ERF files ----

    List<ErfItem> ErfChoice(int what)
    {
        var items = _module!.Archive.Items;
        return what switch
        {
            0 => _area == null ? [] : items.Where(i => i.Name.Equals(_area.ResRef, StringComparison.OrdinalIgnoreCase) && i.Type is AreaEdit.Are or AreaEdit.Git or AreaEdit.Gic).ToList(),
            1 => _blueprint is { Stock: false } b ? items.Where(i => i.Type == BlueprintPalette.Of(b.Kind).Type && i.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase)).ToList() : [],
            2 => items.Where(i => BlueprintTypes.Contains(i.Type)).ToList(),
            3 => items.Where(i => ScriptTypes.Contains(i.Type)).ToList(),
            _ => items.Where(i => i.Type != AreaEdit.Ifo).ToList(),
        };
    }

    void ExportErf()
    {
        if (_module == null || _saving) return;
        var form = _form = EditorForm.Show(this, "Export ERF", "Export");
        var what = form.Row("What", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        foreach (var label in new[] { "The shown area", "The chosen blueprint", "All blueprints", "All scripts and conversations", "Everything but module.ifo" }) what.AddItem(T(label));
        what.Selected = _blueprint is { Stock: false } ? 1 : 0;
        string stem = System.IO.Path.GetFileNameWithoutExtension(ModulePath);
        var file = form.Row("File", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, Text = System.IO.Path.Combine(ErfFolder, stem + "_export.erf") });
        void Say()
        {
            var chosen = ErfChoice(what.Selected);
            form.Note(chosen.Count == 0 ? T("Nothing of this kind to export.")
                : F("{0} resources: {1}", chosen.Count, string.Join(", ", chosen.Take(5).Select(i => i.Name + "." + ResType.Extension(i.Type))) + (chosen.Count > 5 ? " …" : "")));
        }
        what.ItemSelected += _ => Say();
        Say();
        form.Accept = () =>
        {
            if (_module == null) return T("No module is open.");
            var chosen = ErfChoice(what.Selected);
            if (chosen.Count == 0) return T("Nothing of this kind to export.");
            string path = file.Text.Trim();
            if (path.Length == 0 || !path.EndsWith(".erf", StringComparison.OrdinalIgnoreCase)) return T("Give a file name that ends in .erf.");
            try { ModuleTools.Export(_module, chosen, path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or GffFormatException) { return F("Could not write the file: {0}", e.Message); }
            _status.Text = F("{0} resources written to {1}.", chosen.Count, path);
            return null;
        };
    }

    void ImportErf()
    {
        if (_module == null || _readOnly || _saving) return;
        var form = _form = EditorForm.Show(this, "Import ERF", "Import");
        var found = form.Row("Found", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        var files = Directory.Exists(ErfFolder) ? Directory.GetFiles(ErfFolder, "*.erf").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList() : [];
        found.AddItem(files.Count == 0 ? T("(no .erf files in the erf folder)") : T("(type a file below)"));
        foreach (var f in files) found.AddItem(System.IO.Path.GetFileName(f));
        var file = form.Row("File", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, PlaceholderText = ErfFolder });
        found.ItemSelected += i => { if (i > 0) file.Text = files[(int)i - 1]; };
        var replace = form.Row("", new CheckBox { Text = T("Replace what the module has of the same name"), FocusMode = FocusModeEnum.None });
        form.Note(T("Every resource of the file comes in, as one change that Undo takes back."));
        form.Accept = () =>
        {
            if (_module == null || _readOnly) return T("No module is open to change.");
            string path = file.Text.Trim();
            if (!File.Exists(path)) return T("There is no such file.");
            ModuleTools.ImportPlan plan;
            try { plan = ModuleTools.Import(_module, path, replace.ButtonPressed, ResType.Extension, "Import ERF\t" + System.IO.Path.GetFileName(path)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ErfFormatException or ArgumentException or InvalidOperationException) { return F("Could not read the file: {0}", e.Message); }
            if (plan.Command == null) return plan.Kept.Count > 0 ? F("The module has all {0} resources of the file already: tick Replace to take the file's.", plan.Kept.Count) : T("The file holds nothing.");
            _history.Do(plan.Command);
            _status.Text = F("Imported: {0} new, {1} replaced, {2} left as the module has them. Not saved yet.", plan.Added.Count, plan.Replaced.Count, plan.Kept.Count);
            return null;
        };
    }

    // ---- development runs ----

    public void DevDeleteBlueprint() => DeleteBlueprint(false);
    public void DevExportErf() => ExportErf();
    public void DevImportErf() => ImportErf();
    public string DevModuleTools => $"delete {!_deleteBlueprint.Disabled}, export {!_exportErf.Disabled}, import {!_importErf.Disabled}";
}
