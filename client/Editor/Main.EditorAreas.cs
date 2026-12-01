using OpenWinter.Client.Editor;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-areas): resizes the shown area at its east, north and west sides
    /// through the screen's own form, undoes and redoes, then adds a new area of the same
    /// tileset, puts a waypoint in it, makes it larger, and takes all of that back and does it
    /// again. --editor-area picks another area than the first; --editor-tileset another
    /// tileset for the new area.
    /// </summary>
    async Task CaptureEditorAreas(string dir, EditorScreen editor, EditorStage stage)
    {
        async Task<string> Shown(Func<bool> act)
        {
            var shown = new TaskCompletionSource<string?>();
            void OnShown(string _, string? error) => shown.TrySetResult(error);
            stage.Shown += OnShown;
            bool did = act();
            if (did) await Task.WhenAny(shown.Task, Task.Delay(120_000));
            stage.Shown -= OnShown;
            await Wait(1.0);
            return !did ? "not done" : shown.Task.IsCompleted ? shown.Task.Result ?? "shown" : "not shown in two minutes";
        }
        string State() => $"{editor.DevArea}, view {stage.ShownSize?.Width}x{stage.ShownSize?.Height}, objects {editor.DevObjects.Count}, unsaved {editor.Dirty}; {editor.DevStatus}";
        string First() => editor.DevObjects.FirstOrDefault() is { } o ? $"{o.Kind} '{o.Tag}' at {o.X:0.00}, {o.Y:0.00}" : "no object";

        if (_args.TryGetValue("editor-area", out var resref))
            GD.Print($"[editor] area {resref}: {await Shown(() => editor.DevShowArea(resref))}");
        GD.Print($"[editor] areas start: {State()}; {First()}");
        await Shot(dir, "areas_1_before");

        async Task Resize(string shot, int west, int east, int south, int north)
        {
            editor.DevResizeArea();
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] resize: no form; {editor.DevStatus}"); return; }
            form.DevSet(0, west.ToString());
            form.DevSet(1, east.ToString());
            form.DevSet(2, south.ToString());
            form.DevSet(3, north.ToString());
            await Wait(0.3);
            await Shot(dir, shot + "_form");
            string note = form.DevNote;
            string result = await Shown(form.DevTake);
            if (editor.DevForm is { } refused)
            {
                GD.Print($"[editor] resize w{west} e{east} s{south} n{north} refused: {refused.DevNote}");
                await Shot(dir, shot + "_refused");
                EditorKey(Key.Escape);
                await Wait(0.3);
                return;
            }
            GD.Print($"[editor] resize w{west} e{east} s{south} n{north} ({note}): {result}; {State()}; {First()}");
            stage.Frame();
            await Wait(1.0);
            await Shot(dir, shot);
        }

        await Resize("areas_2_east_north", 0, 2, 0, 1);
        await Resize("areas_3_west_south", 1, 0, 1, 0);
        GD.Print($"[editor] undo: {await Shown(() => { editor.DevUndo(); return true; })}; {State()}; {First()}");
        await Shot(dir, "areas_4_undone");
        GD.Print($"[editor] redo: {await Shown(() => { editor.DevRedo(); return true; })}; {State()}; {First()}");
        await Resize("areas_5_too_large", 0, 31, 0, 0);
        await Resize("areas_6_smaller", 0, -1, 0, 0);

        // ---- a new area ----
        string tileset = _args.GetValueOrDefault("editor-tileset", editor.DevArea.Split(' ')[^1]);
        foreach (string name in new[] { "新磨坊 Old Mill", "Old Mill" })
        {
            editor.DevNewArea();
            await Wait(0.3);
            if (editor.DevForm is not { } form) { GD.Print($"[editor] new area: no form; {editor.DevStatus}"); break; }
            form.DevSet(0, name);
            form.DevSet(1, "Old Mill");
            bool listed = form.DevSet(2, tileset);
            form.DevSet(3, "6");
            form.DevSet(4, "5");
            await Wait(0.3);
            await Shot(dir, "areas_7_new_form");
            string result = await Shown(form.DevTake);
            if (editor.DevForm is { } refused)
            {
                GD.Print($"[editor] new area '{name}' ({tileset}, listed {listed}) refused: {refused.DevNote}");
                EditorKey(Key.Escape);
                await Wait(0.3);
                continue;
            }
            GD.Print($"[editor] new area '{name}' ({tileset}, listed {listed}): {result}; {State()}");
            break;
        }
        stage.Frame();
        await Wait(1.0);
        await Shot(dir, "areas_8_new");
        GD.Print($"[editor] waypoint in the new area: {editor.DevObjectTool("waypoint")}; {First()}");
        await Wait(0.5);
        await Resize("areas_9_new_larger", 1, 1, 0, 2);
        string made = editor.DevArea.Split(' ')[0];
        editor.DevUndo();
        await Wait(1.5);
        editor.DevUndo();
        await Wait(0.5);
        GD.Print($"[editor] new area undone: {await Shown(() => { editor.DevUndo(); return true; })}; {State()}");
        await Shot(dir, "areas_10_new_undone");
        editor.DevRedo();
        editor.DevRedo();
        editor.DevRedo();
        await Wait(0.5);
        GD.Print($"[editor] redone, {made} shown again: {await Shown(() => editor.DevShowArea(made))}; {State()}; {First()}");
        stage.Frame();
        await Wait(1.0);
        await Shot(dir, "areas_11_new_redone");
    }
}
