using OpenWinter.Client.Editor;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-factions): opens the sheet of a door blueprint and of a
    /// placeable blueprint, changes boxes and takes them back; then the module's factions:
    /// a feeling changed, a faction added, renamed and removed, and all of it taken back.
    /// </summary>
    async Task CaptureEditorFactions(string dir, EditorScreen editor)
    {
        async Task Fixture(string file, string shot, string name, params (string Field, string Value)[] set)
        {
            if (file.Length == 0 || !editor.DevShowResource(file)) { GD.Print($"[editor] no {shot} to show ('{file}')"); return; }
            await Wait(0.5);
            GD.Print($"[editor] {shot} sheet opens ({file}): {editor.DevOpenSheet()}; {editor.DevSheet}");
            string before = editor.DevSheet;
            await Wait(0.3);
            await Shot(dir, "fixture_" + shot);
            editor.DevSheetSet("OpenLockDC", "300");
            editor.DevApplySheet();
            GD.Print($"[editor] {shot} unlock DC 300: {editor.DevStatus}");
            editor.DevSheetSet("OpenLockDC", "27");
            editor.DevSheetSet("LocName", name);
            foreach (var (field, value) in set) editor.DevSheetSet(field, value);
            editor.DevApplySheet();
            await Wait(0.3);
            GD.Print($"[editor] {shot} boxes: {editor.DevStatus}; {editor.DevSheet}");
            await Shot(dir, "fixture_" + shot + "_changed");
            editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] {shot} taken back: same as before {editor.DevSheet == before}");
            editor.DevRedo();
            await Wait(0.3);
            editor.DevHideSheet();
        }
        string utd = editor.DevFirstFile(2042), utp = editor.DevFirstFile(2044);
        await Fixture(utd, "door", "测试之门", ("Locked", "1"), ("TrapFlag", "1"), ("TrapType", "3"), ("Hardness", "9"));
        await Fixture(utp, "placeable", "测试之箱", ("HasInventory", "1"), ("Useable", "1"), ("HP", "44"), ("Will", "5"));

        GD.Print($"[editor] factions open: {editor.DevOpenFactions()}; {editor.DevFactionTools}");
        await Wait(0.4);
        string was = editor.DevFactions;
        GD.Print($"[editor] factions: {was}");
        await Shot(dir, "factions_1");
        int done = 0;
        async Task<bool> Form(string what, string shot, params (int Row, string Value)[] set)
        {
            editor.DevFactionDo(what);
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] faction {what}: no form; {editor.DevStatus}"); return false; }
            foreach (var (row, value) in set) GD.Print($"[editor] faction {what} row {row} '{value}': {form.DevSet(row, value)}");
            await Wait(0.2);
            if (shot.Length > 0) await Shot(dir, shot);
            string note = form.DevNote;
            bool taken = form.DevTake();
            GD.Print($"[editor] faction {what}: taken {taken}; note '{(taken ? note : form.DevNote)}'; {editor.DevStatus}");
            if (!taken) form.QueueFree();
            await Wait(0.2);
            return taken;
        }
        GD.Print($"[editor] cell chosen: {editor.DevChooseFaction(2, 3)}; {editor.DevFactionTools}");
        if (await Form("feeling", "factions_2_feeling", (0, "5"))) done++;
        await Form("feeling", "", (0, "5")); // refused: it is so already
        if (await Form("add", "factions_3_add", (0, "狼群"), (1, "Hostile"))) done++;
        await Form("add", "", (0, "狼群")); // refused: the name is taken
        GD.Print($"[editor] after adding: {editor.DevFactions}; {editor.DevFactionTools}");
        if (await Form("rename", "", (0, "灰狼群"))) done++;
        await Shot(dir, "factions_4_added");
        editor.DevFactionDo("remove");
        done++;
        await Wait(0.3);
        GD.Print($"[editor] remove: {editor.DevStatus}; {editor.DevFactionTools}");
        if (await Form("add", "", (0, "守夜人"), (1, "Defender"))) done++;
        GD.Print($"[editor] kept: {editor.DevFactions}");
        string kept = editor.DevFactions;
        for (int i = 0; i < done; i++) editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] {done} faction changes taken back: same as before {editor.DevFactions == was}");
        for (int i = 0; i < done; i++) editor.DevRedo();
        await Wait(0.3);
        GD.Print($"[editor] done again: same as kept {editor.DevFactions == kept}; unsaved {editor.Dirty}");
        await Shot(dir, "factions_5_kept");
        editor.DevHideFactions();
    }

    /// <summary>
    /// Development (--editor-hold): a creature blueprint is given a weapon to wear and an
    /// item to carry, and a placeable blueprint an item to hold; all of it taken back.
    /// </summary>
    async Task CaptureEditorHold(string dir, EditorScreen editor)
    {
        int done = 0;
        async Task<bool> Form(string what, string shot, params (int Row, string Value)[] set)
        {
            editor.DevSheetDo(what);
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] {what}: no form"); return false; }
            foreach (var (row, value) in set) GD.Print($"[editor] {what} row {row} '{value}': {form.DevSet(row, value)}");
            await Wait(0.2);
            if (shot.Length > 0) await Shot(dir, shot);
            string note = form.DevNote;
            bool taken = form.DevTake();
            GD.Print($"[editor] {what}: taken {taken}; note '{(taken ? note : form.DevNote)}'; {editor.DevStatus}");
            if (!taken) form.QueueFree();
            await Wait(0.2);
            if (taken) done++;
            return taken;
        }
        async Task Back(string before)
        {
            string kept = editor.DevSheetRows;
            for (int i = 0; i < done; i++) editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] {done} changes taken back: same as before {editor.DevSheetRows == before}");
            for (int i = 0; i < done; i++) editor.DevRedo();
            await Wait(0.3);
            GD.Print($"[editor] done again: same as kept {editor.DevSheetRows == kept}; unsaved {editor.Dirty}");
        }
        string utc = editor.DevFirstFile(2027), utp = editor.DevFirstFile(2044);
        if (utc.Length > 0 && editor.DevShowResource(utc))
        {
            await Wait(0.5);
            GD.Print($"[editor] creature sheet opens ({utc}): {editor.DevOpenSheet()}");
            string before = editor.DevSheetRows;
            GD.Print($"[editor] rows: {before}");
            await Form("wear", "", (0, "no_such_item_x")); // refused
            await Form("wear", "hold_1_wear", (0, "nw_wswls001"), (2, "右手"));
            await Form("wear", "", (0, "nw_wswdg001"), (2, "右手")); // takes the sword's place
            await Form("wear", "", (0, "nw_cloth001"), (2, "身体"));
            await Form("hold", "", (0, "nw_it_mpotion001"));
            await Form("hold", "", (0, "nw_it_gem001"));
            editor.DevSheetDo("dropped"); done++;
            GD.Print($"[editor] dropped: {editor.DevStatus}");
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            await Shot(dir, "hold_2_creature");
            editor.DevSheetDo("remove"); done++; // the gem, the chosen row
            GD.Print($"[editor] remove: {editor.DevStatus}");
            GD.Print($"[editor] wear row chosen: {editor.DevChooseSheetRow('e', 0x2)}");
            editor.DevSheetDo("remove"); done++;
            GD.Print($"[editor] take off: {editor.DevStatus}; rows: {editor.DevSheetRows}");
            await Back(before);
            editor.DevHideSheet();
        }
        if (utp.Length > 0 && editor.DevShowResource(utp))
        {
            await Wait(0.5);
            GD.Print($"[editor] placeable sheet opens ({utp}): {editor.DevOpenSheet()}");
            string before = editor.DevSheetRows;
            done = 0;
            await Form("hold", "", (0, "nw_it_gem001"));
            await Form("hold", "", (0, "nw_wswls001"));
            await Form("wear", "", (0, "nw_wswls001")); // no form: not a creature
            GD.Print($"[editor] rows: {editor.DevSheetRows}");
            await Shot(dir, "hold_3_placeable");
            await Back(before);
            editor.DevHideSheet();
        }
    }
}
