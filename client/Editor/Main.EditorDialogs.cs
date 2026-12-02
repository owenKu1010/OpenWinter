using OpenWinter.Client.Editor;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-dialogs): opens every conversation of the module and counts its
    /// rows, changes a line of one (--editor-dialog names it, else the one with most rows)
    /// and takes that back, then builds a conversation of its own with answers, a condition,
    /// a script, a link and a moved line, deletes and restores parts of it, and has the
    /// game's own reader take the result.
    /// </summary>
    async Task CaptureEditorDialogs(string dir, EditorScreen editor, EditorStage stage)
    {
        string State() => $"{editor.DevDialog}; {editor.DevLine}; {editor.DevStatus}";

        // ---- every conversation of the module ----
        var names = editor.DevDialogNames;
        int opened = 0, rows = 0, most = 0, refused = 0;
        string largest = "";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (string n in names)
        {
            if (!editor.DevOpenDialog(n)) { GD.Print($"[editor] dialogs: {n} does not open: {editor.DevStatus}"); continue; }
            opened++;
            string state = editor.DevDialog;
            int at = state.IndexOf(" rows ", StringComparison.Ordinal);
            int count = int.Parse(state[(at + 6)..].Split(' ')[0]);
            rows += count;
            if (count > most) { most = count; largest = n; }
            if (!editor.DevDialogInGame(n).EndsWith("True", StringComparison.Ordinal)) refused++;
        }
        GD.Print($"[editor] dialogs: {names.Count} in the module, {opened} open, {rows} rows in all, most in {largest} ({most}); the game's reader finds a pointer out of range in {refused}; {watch.ElapsedMilliseconds} ms");

        // ---- an existing conversation ----
        string dialog = _args.GetValueOrDefault("editor-dialog", "");
        if (dialog.Length == 0) dialog = largest;
        if (dialog.Length > 0)
        {
            GD.Print($"[editor] open {dialog}: {editor.DevOpenDialog(dialog)}; {State()}");
            GD.Print($"[editor] rows: {editor.DevLines(8)}");
            await Wait(0.8);
            await Shot(dir, "dialogs_1_open");
            GD.Print($"[editor] first line chosen: {editor.DevChooseLine("0")}; {State()}");
            await Wait(0.3);
            await Shot(dir, "dialogs_2_line");
            editor.DevLineType("编辑器改过的一句话。");
            GD.Print($"[editor] line changed: {State()}; unsaved {editor.Dirty}");
            editor.DevUndo();
            GD.Print($"[editor] undone: {State()}; unsaved {editor.Dirty}");
        }

        // ---- a conversation of its own ----
        editor.DevNewDialog();
        await Wait(0.3);
        if (editor.DevForm is not { } form) { GD.Print("[editor] no form for a new conversation"); return; }
        form.DevSet(0, "Not A Name");
        GD.Print($"[editor] bad name taken: {form.DevTake()}; {form.DevNote}");
        form.DevSet(0, "ow_dlg_test");
        GD.Print($"[editor] new conversation: {form.DevTake()}; {State()}");
        await Wait(0.3);

        editor.DevAddLine();                                   // 0: what the creature says first
        editor.DevLineType("你好，旅人。", "", "", "");
        editor.DevAddLine();                                   // 0/0
        editor.DevLineType("你是谁？");
        editor.DevChooseLine("0");
        editor.DevAddLine();                                   // 0/1
        editor.DevLineType("再见。", null, null, "ow_dlg_bye");
        editor.DevChooseLine("0/0");
        editor.DevAddLine();                                   // 0/0/0
        editor.DevLineType("我是这里的守卫。", "GUARD_2", "ow_dlg_cond", "");
        editor.DevAddLine();                                   // 0/0/0/0
        editor.DevLineType("我还有别的要问。");
        editor.DevChooseLine("0");
        editor.DevMarkLine();
        editor.DevChooseLine("0/0/0/0");
        editor.DevLinkLine();                                  // 0/0/0/0/0: back to the first line
        GD.Print($"[editor] built: {State()}");
        GD.Print($"[editor] rows: {editor.DevLines()}");
        GD.Print($"[editor] in the game's reader: {editor.DevDialogInGame("ow_dlg_test")}");
        await Wait(0.5);
        await Shot(dir, "dialogs_3_built");

        editor.DevGoToPlace();
        GD.Print($"[editor] from the link to its place: {State()}");
        editor.DevLineType("Not A Script", null, "bad name!", null);
        GD.Print($"[editor] a bad script name: {editor.DevStatus}");

        editor.DevChooseLine("0/1");
        editor.DevMoveLine(-1);
        GD.Print($"[editor] 'goodbye' moved up: {State()}; rows: {editor.DevLines()}");
        editor.DevUndo();

        // The first line loses its place: the link under the last answer becomes its place.
        editor.DevChooseLine("0/0");
        editor.DevDeleteLine();
        GD.Print($"[editor] the answer with lines under it deleted: {State()}; rows: {editor.DevLines()}");
        await Shot(dir, "dialogs_4_deleted");
        editor.DevUndo();
        GD.Print($"[editor] undone: {State()}; in the game's reader: {editor.DevDialogInGame("ow_dlg_test")}");

        // ---- looking for a line, and a branch copied ----
        GD.Print($"[editor] find: {editor.DevFindLine("守卫")}; again: {editor.DevFindLine("守卫")}; back: {editor.DevFindLine("ow_dlg_bye", -1)}; none: {editor.DevFindLine("没有这句")}");
        await Shot(dir, "dialogs_4b_find");
        editor.DevChooseLine("0/0");
        editor.DevCopyBranch();
        GD.Print($"[editor] branch copied: {editor.DevStatus}");
        editor.DevPasteBranch();
        GD.Print($"[editor] pasted under an answer: {editor.DevStatus}");
        editor.DevChooseLine("0");
        editor.DevPasteBranch();
        GD.Print($"[editor] pasted under the first line: {State()}; rows: {editor.DevLines()}");
        GD.Print($"[editor] in the game's reader: {editor.DevDialogInGame("ow_dlg_test")}");
        await Wait(0.4);
        await Shot(dir, "dialogs_4c_pasted");
        editor.DevUndo();
        GD.Print($"[editor] paste undone: {State()}");
        editor.DevRedo();

        editor.DevDeleteDialog();
        await Wait(0.3);
        GD.Print($"[editor] conversation deleted: in the module {editor.DevHas("ow_dlg_test", DialogEdit.Dlg)}; {editor.DevDialog}; {editor.DevStatus}");
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] delete undone: in the module {editor.DevHas("ow_dlg_test", DialogEdit.Dlg)}; opens {editor.DevOpenDialog("ow_dlg_test")}; {State()}");
        await Wait(0.5);
        await Shot(dir, "dialogs_5_before_save");
    }
}
