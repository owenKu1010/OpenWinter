using OpenWinter.Client.Editor;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-journal): shows the module's journal, adds a quest with two
    /// entries, tries a number that is no number and one that is taken, moves and deletes
    /// rows and takes that back.
    /// </summary>
    async Task CaptureEditorJournal(string dir, EditorScreen editor, EditorStage stage)
    {
        string State() => $"{editor.DevJournal}; {editor.DevStatus}";
        GD.Print($"[editor] journal in the module: {editor.DevHas(JournalEdit.File, JournalEdit.Jrl)}; opens {editor.DevOpenJournal()}; {State()}");
        GD.Print($"[editor] journal rows: {editor.DevJournalRows(12)}");
        await Wait(0.8);
        await Shot(dir, "journal_1_open");

        editor.DevAddQuest();
        editor.DevJournalType("寻找失落的帽子", "ow_quest_test", 1, "250");
        GD.Print($"[editor] quest added: {State()}");
        editor.DevAddJournalEntry();
        editor.DevJournalType("村长请你找回他的帽子。", id: "10");
        editor.DevAddJournalEntry();
        editor.DevJournalType("你把帽子还给了村长。", id: "20", end: true);
        GD.Print($"[editor] two entries: {State()}");
        editor.DevJournalType(null, id: "ten");
        GD.Print($"[editor] a number that is none: {editor.DevStatus}");
        editor.DevJournalType(null, id: "10");
        GD.Print($"[editor] a number that is taken: {editor.DevStatus}");
        GD.Print($"[editor] journal rows: {editor.DevJournalRows(400)[^Math.Min(400, editor.DevJournalRows(400).Length)..]}");
        await Wait(0.5);
        await Shot(dir, "journal_2_quest");

        editor.DevMoveJournalRow(-1);
        GD.Print($"[editor] last entry moved up: {State()}");
        editor.DevUndo();
        string at = editor.DevJournal;
        int quest = int.Parse(at[(at.IndexOf("at (", StringComparison.Ordinal) + 4)..].Split(',')[0]);
        editor.DevChooseJournal(quest);
        editor.DevJournalType(null, "ow_quest_test", 0, "x");
        GD.Print($"[editor] XP that is no number: {editor.DevStatus}");
        editor.DevDeleteJournalRow();
        GD.Print($"[editor] quest deleted: {State()}");
        editor.DevUndo();
        GD.Print($"[editor] delete undone: {State()}");
        editor.DevChooseJournal(quest, 0);
        await Wait(0.5);
        await Shot(dir, "journal_3_entry");

        // ---- a conversation line that moves the quest on, chosen from the journal ----
        if (editor.DevOpenDialog("ow_dlg_test"))
        {
            editor.DevChooseLine("0");
            GD.Print($"[editor] line's quest from the lists: {editor.DevLineQuest("ow_quest_test", 20)}; {editor.DevStatus}");
            GD.Print($"[editor] rows: {editor.DevLines(2)}");
            await Wait(0.4);
            await Shot(dir, "journal_4_line_quest");
            GD.Print($"[editor] the whole conversation chosen: {editor.DevChooseLine("")}; {editor.DevWhole}");
            editor.DevWholeType("Not A Script");
            GD.Print($"[editor] a bad end script: {editor.DevStatus}");
            editor.DevWholeType("ow_dlg_bye", "", true);
            GD.Print($"[editor] end script and no zoom: {editor.DevWhole}; {editor.DevStatus}");
            await Wait(0.4);
            await Shot(dir, "journal_5_whole");
            editor.DevUndo();
            GD.Print($"[editor] undone: {editor.DevWhole}");
            editor.DevRedo();

            // The quest gets another tag: the line follows.
            editor.DevOpenJournal();
            editor.DevChooseJournal(quest);
            editor.DevJournalType(null, "ow_quest_new");
            GD.Print($"[editor] tag changed: {editor.DevStatus}");
            editor.DevOpenDialog("ow_dlg_test");
            GD.Print($"[editor] rows after: {editor.DevLines(2)}");
            editor.DevUndo();
            GD.Print($"[editor] rows with the tag change undone: {editor.DevLines(2)}");
            editor.DevRedo();
        }

        // A quest of the module itself: how many lines call it, and back.
        editor.DevOpenJournal();
        if (editor.DevChooseJournal(0))
        {
            editor.DevJournalType(null, "ow_tag_test");
            GD.Print($"[editor] the module's first quest with another tag: {editor.DevStatus}");
            editor.DevUndo();
            GD.Print($"[editor] undone; unsaved {editor.Dirty}; {editor.DevJournalRows(1)[..Math.Min(80, editor.DevJournalRows(1).Length)]}");
        }
        editor.DevHideJournal();
    }

    /// <summary>
    /// Development (--editor-rename): looks for a word in every script, then gives a script
    /// (--editor-script names it, else the first) another name, and takes that back and
    /// does it again.
    /// </summary>
    async Task CaptureEditorRename(string dir, EditorScreen editor, EditorStage stage)
    {
        string script = _args.GetValueOrDefault("editor-script", "");
        if (script.Length == 0) script = editor.DevFirstScript;
        if (script.Length == 0) { GD.Print("[editor] the module has no script"); return; }
        GD.Print($"[editor] open {script}: {editor.DevOpenScript(script)}; {editor.DevScript}");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        GD.Print($"[editor] '{_args.GetValueOrDefault("editor-find", "GetFirstPC")}' in all scripts: {editor.DevFindEverywhere(_args.GetValueOrDefault("editor-find", "GetFirstPC"))}; {editor.DevStatus}; {watch.ElapsedMilliseconds} ms");
        await Wait(0.5);
        await Shot(dir, "rename_1_everywhere");
        GD.Print($"[editor] second finding: {editor.DevFinding(1)}; {editor.DevScript}");
        GD.Print($"[editor] '{script}' in all scripts: {editor.DevFindEverywhere(script)}");

        editor.DevOpenScript(script);
        editor.DevRenameScript();
        await Wait(0.3);
        if (editor.DevForm is not { } form) { GD.Print("[editor] no form to rename with"); return; }
        await Shot(dir, "rename_2_form");
        form.DevSet(0, "Not A Name");
        GD.Print($"[editor] bad name taken: {form.DevTake()}; {form.DevNote}");
        form.DevSet(0, "ow_renamed");
        GD.Print($"[editor] renamed: {form.DevTake()}; {editor.DevScript}; {editor.DevStatus}");
        GD.Print($"[editor] old source {editor.DevHas(script, ScriptEdit.Nss)} compiled {editor.DevHas(script, ScriptEdit.Ncs)}; new source {editor.DevHas("ow_renamed", ScriptEdit.Nss)} compiled {editor.DevHas("ow_renamed", ScriptEdit.Ncs)}");
        GD.Print($"[editor] '{script}' in all scripts now: {editor.DevFindEverywhere(script)}");
        await Wait(0.5);
        await Shot(dir, "rename_3_done");
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] rename undone: old source {editor.DevHas(script, ScriptEdit.Nss)}, new source {editor.DevHas("ow_renamed", ScriptEdit.Nss)}; unsaved {editor.Dirty}");
        editor.DevRedo();
        await Wait(0.3);
        GD.Print($"[editor] done again: old source {editor.DevHas(script, ScriptEdit.Nss)}, new source {editor.DevHas("ow_renamed", ScriptEdit.Nss)}");
        editor.DevHideScript();
    }
}
