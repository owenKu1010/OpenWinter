using Godot;
using OpenWinter.Client.Editor;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>--editor-more: stage 19 — a 2DA table, the trigger, sound and waypoint sheets,
    /// palette categories, new creature and item from a template, factions, hak and ERF export.</summary>
    async Task CaptureEditorMore(string dir, EditorScreen editor)
    {
        // 2DA: copy a small table of the game into the module, change a cell, add a row, take back.
        GD.Print($"[editor] table opens: {editor.DevOpenTable("gender") ?? "ok"}; {editor.DevTable}");
        await Wait(0.5);
        GD.Print($"[editor] table cell 1,1: {editor.DevChooseCell(1, 1)}; {editor.DevTable}");
        editor.DevTableDo("cell");
        await Wait(0.3);
        if (editor.DevForm is { } cell)
        {
            GD.Print($"[editor] table set: {cell.DevSet(0, "9999")}; taken {cell.DevTake()}");
            await Wait(0.3);
        }
        else GD.Print("[editor] table: no form");
        GD.Print($"[editor] table after cell: {editor.DevTable}; {editor.DevStatus}");
        editor.DevTableDo("row");
        await Wait(0.3);
        GD.Print($"[editor] table after row: {editor.DevTable}; {editor.DevStatus}");
        await Shot(dir, "more_1_table");
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] table row taken back: {editor.DevTable}");

        // Trigger, sound and waypoint sheets: change the tag, take back, do again.
        foreach (var (type, label, shot) in new (ushort, string, string)[] { (2032, "trigger", "more_2_trigger"), (2035, "sound", "more_3_sound"), (2058, "waypoint", "more_4_waypoint") })
        {
            string file = editor.DevFirstFile(type);
            GD.Print($"[editor] {label} {file}: chosen {editor.DevChooseBlueprint(file)}, sheet {editor.DevOpenSheet()}");
            await Wait(0.5);
            string before = editor.DevSheet;
            GD.Print($"[editor] {label}: {before}");
            GD.Print($"[editor] {label} set Tag: {editor.DevSheetSet("Tag", "N_TEST_" + label.ToUpperInvariant())}");
            editor.DevApplySheet();
            await Wait(0.3);
            GD.Print($"[editor] {label} applied: {editor.DevStatus}");
            await Shot(dir, shot);
            string kept = editor.DevSheet;
            editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] {label} taken back: same as before {editor.DevSheet == before}");
            editor.DevRedo();
            await Wait(0.3);
            GD.Print($"[editor] {label} done again: same as kept {editor.DevSheet == kept}");
            editor.DevHideSheet();
        }

        // Palette category: put a module blueprint into a new category.
        string placeable = editor.DevFirstFile(2044);
        GD.Print($"[editor] category {placeable}: chosen {editor.DevChooseBlueprint(placeable)}");
        editor.DevChooseCategory();
        await Wait(0.3);
        if (editor.DevForm is { } category)
        {
            GD.Print($"[editor] category new: {category.DevSet(1, "N 测试分类")}");
            await Shot(dir, "more_5_category_form");
            GD.Print($"[editor] category taken {category.DevTake()}; {editor.DevStatus}");
            await Wait(0.5);
            await Shot(dir, "more_6_category");
        }
        else GD.Print($"[editor] category: no form; {editor.DevStatus}");

        // New creature and item, each from a template of the game.
        foreach (var (creature, file, name, shot) in new[] { (true, "n_test_creature", "N 测试生物", "more_7_new_creature"), (false, "n_test_item", "N 测试物品", "more_8_new_item") })
        {
            editor.DevNewFromTemplate(creature);
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] new {file}: no form; {editor.DevStatus}"); continue; }
            GD.Print($"[editor] new {file}: {form.DevSet(0, file)} {form.DevSet(1, name)}");
            await Shot(dir, shot + "_form");
            GD.Print($"[editor] new {file} taken {form.DevTake()}; {editor.DevStatus}");
            await Wait(0.5);
            await Shot(dir, shot);
            GD.Print($"[editor] new {file} sheet: {editor.DevSheet}");
            editor.DevHideSheet();
        }

        // Factions: the window, as a module without repute.fac would get it made.
        GD.Print($"[editor] factions open: {editor.DevOpenFactions()}; {editor.DevFactions}");
        await Wait(0.5);
        await Shot(dir, "more_9_factions");
        editor.DevHideFactions();

        // Module tools: which are on, and the ERF export form.
        GD.Print($"[editor] module tools: {editor.DevModuleTools}");
        editor.DevExportErf();
        await Wait(0.3);
        if (editor.DevForm is { } export)
        {
            await Shot(dir, "more_10_export");
            GD.Print($"[editor] export taken {export.DevTake()}; {editor.DevStatus}");
            await Wait(0.3);
        }
        else GD.Print($"[editor] export: no form; {editor.DevStatus}");
        GD.Print($"[editor] unsaved {editor.Dirty}");
    }
}
