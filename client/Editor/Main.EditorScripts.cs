using OpenWinter.Client.Editor;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-scripts): opens a script of the module (--editor-script names it,
    /// else the first with a main), checks it, breaks it and checks again, has words offered,
    /// stores a change and undoes it, then adds an event script and a file of functions, has
    /// the one include the other, breaks and mends the included file, and takes it all back.
    /// It also compiles the module's scripts as they are and counts those whose compiled file
    /// comes out the same as the one the module holds.
    /// </summary>
    async Task CaptureEditorScripts(string dir, EditorScreen editor, EditorStage stage)
    {
        var names = editor.DevScriptNames;
        string State() => $"{editor.DevScript}; {editor.DevStatus}";

        // ---- the compiler against the module's own compiled files ----
        int compiles = 0, same = 0, noEntry = 0, noNcs = 0;
        var fails = new List<string>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (string n in names)
        {
            var (ok, equal, hasNcs, finding) = editor.DevCompileStored(n);
            if (ok) { compiles++; if (equal) same++; if (!hasNcs) noNcs++; }
            else if (finding == ScriptFinding.NoEntry) noEntry++;
            else if (fails.Count < 12) fails.Add($"{n}: {finding}");
            else fails.Add("");
        }
        GD.Print($"[editor] scripts: {names.Count} sources; {compiles} compile ({same} to the same bytes as the module's compiled file, {noNcs} have none there), {noEntry} have no entry point, {fails.Count} do not compile; {watch.ElapsedMilliseconds} ms");
        foreach (string f in fails.Where(f => f.Length > 0)) GD.Print($"[editor] scripts: does not compile: {f}");

        // ---- an existing script ----
        string script = _args.GetValueOrDefault("editor-script", "");
        if (script.Length == 0) script = names.FirstOrDefault(n => editor.DevScriptSourceOf(n).Contains("void main") && editor.DevCompileStored(n).Compiles) ?? editor.DevFirstScript;
        GD.Print($"[editor] open script {script}: {editor.DevOpenScript(script)}; {State()}");
        await Wait(0.8);
        await Shot(dir, "scripts_1_open");
        string original = editor.DevScriptText;

        editor.DevCheckScript();
        GD.Print($"[editor] check: {editor.DevStatus}");

        // A line the compiler refuses.
        int brace = original.IndexOf('{', Math.Max(original.IndexOf("void main"), 0));
        string broken = original.Insert(brace + 1, "\n    int nBroken = ;");
        editor.DevScriptType(broken);
        editor.DevCheckScript();
        await Wait(0.5);
        GD.Print($"[editor] check of a broken line: {State()}; findings: {editor.DevFindings}");
        await Shot(dir, "scripts_2_error");

        // Words offered, and what a function takes.
        int line = broken[..brace].Count(c => c == '\n') + 2;
        editor.DevScriptType(original.Insert(brace + 1, "\n    int nDice = GetHitDice(OBJECT_SELF);\n    "));
        editor.DevScriptCaret(line, 28);
        await Wait(0.3);
        GD.Print($"[editor] hint inside GetHitDice(: {editor.DevScriptHint}");
        editor.DevScriptCaret(line + 1, 4);
        editor.DevScriptInsert("SetLocalI");
        await Wait(0.8);
        await Shot(dir, "scripts_3_words");
        EditorKey(Key.Escape);
        await Wait(0.2);

        // A change that compiles, stored; then taken back and done again.
        string changed = original.Insert(brace + 1, "\n    // 开门时记一笔 a note in Chinese\n    int nDice = GetHitDice(OBJECT_SELF);");
        editor.DevScriptType(changed);
        GD.Print($"[editor] store: {editor.DevStoreScript()}; {State()}; unsaved {editor.Dirty}");
        await Wait(0.5);
        await Shot(dir, "scripts_4_stored");
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[editor] undo: text as at first {editor.DevScriptText == original}; {State()}");
        editor.DevRedo();
        await Wait(0.3);
        GD.Print($"[editor] redo: text as changed {editor.DevScriptText == changed}; {State()}");

        // ---- new scripts ----
        async Task<bool> New(string name, int kind, string shot)
        {
            editor.DevNewScript();
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] new script: no form; {editor.DevStatus}"); return false; }
            form.DevSet(0, name);
            editor.DevNewScriptKind(kind);
            await Wait(0.3);
            if (shot.Length > 0) await Shot(dir, shot);
            bool taken = form.DevTake();
            await Wait(0.5);
            if (!taken)
            {
                GD.Print($"[editor] new script '{name}' refused: {form.DevNote}");
                EditorKey(Key.Escape);
                await Wait(0.3);
                return false;
            }
            GD.Print($"[editor] new script '{name}' kind {kind}: {State()}; source {editor.DevHas(name, ScriptEdit.Nss)}, compiled {editor.DevHas(name, ScriptEdit.Ncs)}");
            return true;
        }
        await New("Bad Name!", 0, "");
        await New(script, 0, "");
        await New("ow_inc_test", 2, "scripts_5_new_form");
        editor.DevScriptType("// 测试用的函数\nint OwTwice(int n)\n{\n    return n * 2;\n}\n");
        GD.Print($"[editor] store the file of functions: {editor.DevStoreScript()}; {State()}; compiled {editor.DevHas("ow_inc_test", ScriptEdit.Ncs)}");
        await New("ow_evt_test", 0, "");
        editor.DevScriptType("#include \"ow_inc_test\"\n\nvoid main()\n{\n    object oSelf = OBJECT_SELF;\n    SetLocalInt(oSelf, \"OW_TWICE\", OwTwice(GetHitDice(oSelf)));\n    SpeakString(\"两倍：\" + IntToString(GetLocalInt(oSelf, \"OW_TWICE\")));\n}\n");
        GD.Print($"[editor] store the event script: {editor.DevStoreScript()}; {State()}");
        await Wait(0.5);
        await Shot(dir, "scripts_6_new_stored");

        // The included file broken: the script that includes it is listed, and the list leads to the line.
        editor.DevOpenScript("ow_inc_test");
        editor.DevScriptType("// 测试用的函数\nint OwTwice(int n)\n{\n    return n * ;\n}\n");
        GD.Print($"[editor] store the broken file of functions: {editor.DevStoreScript()}; {State()}; findings: {editor.DevFindings}");
        await Wait(0.5);
        await Shot(dir, "scripts_7_include_broken");
        editor.DevOpenScript("ow_evt_test");
        editor.DevCheckScript();
        GD.Print($"[editor] check of the event script: {editor.DevStatus}; findings: {editor.DevFindings}");
        GD.Print($"[editor] finding followed: {editor.DevFinding(0)}; {State()}");
        await Wait(0.5);
        await Shot(dir, "scripts_8_followed");
        editor.DevScriptType("// 测试用的函数\nint OwTwice(int n)\n{\n    return n * 3;\n}\n");
        GD.Print($"[editor] store the mended file of functions: {editor.DevStoreScript()}; {State()}; findings: {editor.DevFindings}");

        // Typed and not stored: a save stores it first.
        editor.DevOpenScript("ow_evt_test");
        editor.DevScriptType(editor.DevScriptText + "// typed last, stored by the save\n");
        GD.Print($"[editor] typed, not stored: {State()}; unsaved {editor.Dirty}");

        // Everything since the first store taken back and done again.
        int steps = 0;
        while (editor.DevHas("ow_inc_test", ScriptEdit.Nss) && steps < 12) { editor.DevUndo(); steps++; }
        await Wait(0.5);
        GD.Print($"[editor] {steps} undos: ow_inc_test {editor.DevHas("ow_inc_test", ScriptEdit.Nss)}, ow_evt_test {editor.DevHas("ow_evt_test", ScriptEdit.Nss)}/{editor.DevHas("ow_evt_test", ScriptEdit.Ncs)}; {State()}");
        await Shot(dir, "scripts_9_undone");
        for (int i = 0; i < steps; i++) editor.DevRedo();
        await Wait(0.5);
        GD.Print($"[editor] {steps} redos: ow_inc_test {editor.DevHas("ow_inc_test", ScriptEdit.Nss)}, ow_evt_test {editor.DevHas("ow_evt_test", ScriptEdit.Nss)}/{editor.DevHas("ow_evt_test", ScriptEdit.Ncs)}; {State()}");
        editor.DevOpenScript("ow_evt_test");
        editor.DevScriptType(editor.DevScriptText + "// typed last, stored by the save\n");
        await Wait(0.5);
        await Shot(dir, "scripts_10_before_save");

        // Find and replace in the event script; then a script made, deleted and brought back.
        GD.Print($"[editor] find 'OwTwice': {editor.DevFind("OwTwice")}");
        await Wait(0.3);
        await Shot(dir, "scripts_11_find");
        GD.Print($"[editor] replace one 'typed last' with 'typed at the end': {editor.DevFind("typed last", "typed at the end")}; {State()}");
        GD.Print($"[editor] replace all 'the' with 'THE': {editor.DevFind("the", "THE", true)}; {editor.DevStatus}");
        GD.Print($"[editor] replace all back: {editor.DevFind("THE", "the", true)}; has 'typed at the end': {editor.DevScriptText.Contains("typed at the end")}");
        await Shot(dir, "scripts_12_replaced");

        editor.DevNewScript();
        await Wait(0.3);
        if (editor.DevForm is { } gone)
        {
            gone.DevSet(0, "ow_gone_test");
            gone.DevTake();
            await Wait(0.3);
            editor.DevDeleteScript();
            await Wait(0.3);
            GD.Print($"[editor] new script deleted: source {editor.DevHas("ow_gone_test", ScriptEdit.Nss)}, compiled {editor.DevHas("ow_gone_test", ScriptEdit.Ncs)}; {editor.DevScript}; {editor.DevStatus}");
            editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] delete undone: source {editor.DevHas("ow_gone_test", ScriptEdit.Nss)}, compiled {editor.DevHas("ow_gone_test", ScriptEdit.Ncs)}");
            editor.DevRedo();
        }
        editor.DevOpenScript("ow_inc_test");
        editor.DevDeleteScript();
        await Wait(0.3);
        GD.Print($"[editor] the include deleted: {editor.DevStatus}");
        editor.DevUndo();
        await Wait(0.3);

        // A field that names a script opens it.
        editor.DevHideScript();
        string shownArea = editor.DevArea.Split(' ')[0];
        var reshown = new TaskCompletionSource<bool>();
        void OnShown(string _, string? __) => reshown.TrySetResult(true);
        stage.Shown += OnShown;
        if (editor.DevShowArea(shownArea)) await Task.WhenAny(reshown.Task, Task.Delay(120_000));
        stage.Shown -= OnShown;
        await Wait(0.5);
        GD.Print($"[editor] OnEnter set to ow_evt_test: {editor.DevEdit("OnEnter", "ow_evt_test")}");
        await Wait(0.3);
        await Shot(dir, "scripts_13_field");
        GD.Print($"[editor] opened from the field: {editor.DevFieldScript("OnEnter")}; {State()}");
        await Shot(dir, "scripts_14_from_field");
        editor.DevOpenScript("ow_evt_test");
        editor.DevScriptType(editor.DevScriptText + "// typed last, stored by the save\n");
    }
}
