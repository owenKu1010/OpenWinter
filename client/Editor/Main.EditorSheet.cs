using OpenWinter.Client.Editor;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-sheet): opens the sheet of a creature blueprint of the module,
    /// changes boxes, adds a class, a feat and skill ranks, and takes all of it back; then
    /// the sheet of an item blueprint, with two properties added and one removed.
    /// </summary>
    async Task CaptureEditorSheet(string dir, EditorScreen editor)
    {
        string utc = editor.DevFirstFile(2027), uti = editor.DevFirstFile(2025);
        GD.Print($"[editor] sheet files: '{utc}', '{uti}'");
        int done;
        async Task<bool> Form(string what, string shot, params (int Row, string Value)[] set)
        {
            editor.DevSheetDo(what);
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] {what}: no form"); return false; }
            foreach (var (row, value) in set) GD.Print($"[editor] {what} row {row} '{value.Trim()}': {form.DevSet(row, value)}");
            await Wait(0.2);
            if (shot.Length > 0) await Shot(dir, shot);
            string note = form.DevNote;
            bool taken = form.DevTake();
            GD.Print($"[editor] {what}: taken {taken}; note '{(taken ? note : form.DevNote)}'; {editor.DevStatus}");
            if (!taken) form.QueueFree();
            await Wait(0.2);
            return taken;
        }
        async Task Back(string before)
        {
            for (int i = 0; i < done; i++) editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] {done} changes taken back: same as before {editor.DevSheet + editor.DevSheetRows == before}");
            for (int i = 0; i < done; i++) editor.DevRedo();
            await Wait(0.3);
            GD.Print($"[editor] done again: {editor.DevSheet}");
            GD.Print($"[editor] rows: {editor.DevSheetRows}; unsaved {editor.Dirty}");
        }

        if (utc.Length > 0 && editor.DevShowResource(utc))
        {
            await Wait(0.5);
            GD.Print($"[editor] creature sheet opens: {editor.DevOpenSheet()}; {editor.DevSheet}");
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            string before = editor.DevSheet + editor.DevSheetRows;
            await Wait(0.3);
            await Shot(dir, "sheet_1_creature");
            done = 0;
            editor.DevSheetSet("Str", "300");
            editor.DevApplySheet();
            GD.Print($"[editor] strength 300: {editor.DevStatus}; unsaved {editor.Dirty}");
            editor.DevSheetSet("Str", "18");
            editor.DevSheetSet("FirstName", "测试狼");
            editor.DevSheetSet("Plot", "1");
            editor.DevSheetSet("Race", "6");
            editor.DevSheetSet("willbonus", "-2");
            editor.DevApplySheet();
            done++;
            GD.Print($"[editor] five boxes: {editor.DevStatus}; {editor.DevSheet}");
            if (await Form("class", "sheet_2_add_class", (1, "  ·  4"), (2, "3")) || await Form("class", "", (1, "  ·  0"), (2, "3"))) done++;
            if (editor.DevChooseSheetRow('c', 0) && await Form("level", "", (0, "9"))) done++;
            if (await Form("feat", "", (1, "  ·  0")) || await Form("feat", "", (1, "  ·  1"))) done++;
            if (await Form("skill", "", (1, "  ·  3"), (2, "7"))) done++;
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            await Shot(dir, "sheet_3_creature_changed");
            editor.DevSheetDo("remove"); // the skill just set is the chosen row
            done++;
            GD.Print($"[editor] remove: {editor.DevStatus}");
            await Back(before);
            editor.DevHideSheet();
        }

        if (uti.Length > 0 && editor.DevShowResource(uti))
        {
            await Wait(0.5);
            GD.Print($"[editor] item sheet opens: {editor.DevOpenSheet()}; {editor.DevSheet}");
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            GD.Print($"[editor] a property as the file has it: {editor.DevPropertyFields}");
            string before = editor.DevSheet + editor.DevSheetRows;
            await Shot(dir, "sheet_4_item");
            done = 0;
            editor.DevSheetSet("AddCost", "250");
            editor.DevSheetSet("LocalizedName", "测试之刃");
            editor.DevSheetSet("Identified", "0");
            editor.DevApplySheet();
            done++;
            GD.Print($"[editor] three boxes: {editor.DevStatus}");
            if (await Form("property", "", (1, "  ·  6"))) done++;
            if (await Form("property", "sheet_5_add_property", (1, "  ·  0"), (3, "  ·  1"))) done++;
            await Form("property", "", (1, "  ·  0")); // refused: nothing chosen in the second list
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            GD.Print($"[editor] a property as it is added: {editor.DevPropertyFields}");
            await Shot(dir, "sheet_6_item_changed");
            editor.DevSheetDo("remove");
            done++;
            GD.Print($"[editor] remove: {editor.DevStatus}");
            await Back(before);
            editor.DevHideSheet();
        }
    }
}
