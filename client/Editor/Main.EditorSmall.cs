using OpenWinter.Client.Editor;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-small): creature and item models, an encounter's spawn points
    /// through the screen's own buttons and the window's own mouse input, and a blueprint of
    /// the game copied into the module. --editor-area picks another area than the first.
    /// </summary>
    async Task CaptureEditorSmall(string dir, EditorScreen editor, EditorStage stage)
    {
        if (_args.TryGetValue("editor-area", out var resref))
        {
            var shown = new TaskCompletionSource<string?>();
            void OnShown(string _, string? error) => shown.TrySetResult(error);
            stage.Shown += OnShown;
            bool found = editor.DevShowArea(resref);
            if (found) await Task.WhenAny(shown.Task, Task.Delay(120_000));
            stage.Shown -= OnShown;
            GD.Print($"[editor] area {resref}: {(found ? shown.Task.IsCompleted ? shown.Task.Result ?? "shown" : "not shown in two minutes" : "not in the module")}");
            await Wait(1.5);
        }

        // ---- models ----
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (stage.ModelsPending && clock.Elapsed.TotalSeconds < 120) await Wait(0.1);
        string Models() => string.Join(", ", new[] { AreaObjectKind.Creature, AreaObjectKind.Item, AreaObjectKind.Placeable, AreaObjectKind.Door }
            .Select(k => $"{k} {stage.ModelCounts(k).Built}/{stage.ModelCounts(k).All}"));
        GD.Print($"[editor] models after {clock.Elapsed.TotalSeconds:0.0} s: {Models()}");
        stage.Frame();
        await Wait(1.0);
        await Shot(dir, "small_1_models");
        if (editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Creature) is { } creature)
        {
            editor.DevSelect(creature);
            await Wait(1.0);
            await Shot(dir, "small_2_creature");
            if (stage.ScreenOf(creature) is { } from)
            {
                string before = $"{creature.X:0.00}, {creature.Y:0.00}";
                var to = from + new Vector2(120, 50);
                EditorClick(from, true);
                await Wait(0.1);
                for (int i = 1; i <= 8; i++) { EditorMove(from.Lerp(to, i / 8f)); await Wait(0.05); }
                await Wait(0.3);
                await Shot(dir, "small_3_creature_dragging");
                EditorClick(to, false);
                await Wait(0.5);
                GD.Print($"[editor] creature '{creature.Tag}' dragged: {before} -> {editor.DevSelected?.X:0.00}, {editor.DevSelected?.Y:0.00}; turn: {editor.DevObjectTool("left")}; models {Models()}");
                await Shot(dir, "small_4_creature_dropped");
            }
        }
        if (editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Item) is { } item)
        {
            editor.DevSelect(item);
            await Wait(1.0);
            await Shot(dir, "small_5_item");
        }

        // ---- spawn points ----
        string Spawns(AreaObject? o) => o == null ? "none" : string.Join(" ", SpawnPointEdit.Points(o).Select(p => $"({p.X:0.00}, {p.Y:0.00}, {p.Z:0.00})"));
        var encounter = editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Encounter);
        if (encounter == null && editor.DevFirstStock(AreaObjectKind.Encounter) is { } stockEncounter)
        {
            // An area without one: an encounter of the game is placed first.
            bool chosen = editor.DevChooseBlueprint(stockEncounter);
            GD.Print($"[editor] no encounter here; place {stockEncounter}: chosen {chosen}, placed {editor.DevObjectTool("place")}");
            await Wait(0.5);
            encounter = editor.DevSelected is { Kind: AreaObjectKind.Encounter } placed ? placed : null;
        }
        if (encounter != null)
        {
            editor.DevSelect(encounter);
            await Wait(1.0);
            GD.Print($"[editor] encounter '{encounter.Tag}' at {encounter.X:0.00}, {encounter.Y:0.00}: spawn points {Spawns(editor.DevSelected)}");
            await Shot(dir, "small_6_encounter");
            bool added = editor.DevObjectTool("add-spawn");
            await Wait(0.5);
            GD.Print($"[editor] add spawn point: {added}, chosen {editor.DevSpawn}; now {Spawns(editor.DevSelected)}; status: {editor.DevStatus}");
            await Shot(dir, "small_7_spawn_added");
            if (editor.DevSpawn is { } index && stage.ScreenOfSpawn(index) is { } from)
            {
                var to = from + new Vector2(-150, 70);
                EditorClick(from, true);
                await Wait(0.1);
                for (int i = 1; i <= 8; i++) { EditorMove(from.Lerp(to, i / 8f)); await Wait(0.05); }
                await Wait(0.3);
                await Shot(dir, "small_8_spawn_dragging");
                EditorClick(to, false);
                await Wait(0.5);
                GD.Print($"[editor] spawn point dragged: now {Spawns(editor.DevSelected)}; status: {editor.DevStatus}");
                await Shot(dir, "small_9_spawn_dropped");
            }
            bool second = editor.DevObjectTool("add-spawn");
            await Wait(0.3);
            // A click on the first cone chooses it; Remove then takes that one out.
            if (stage.ScreenOfSpawn(0) is { } first)
            {
                EditorClick(first, true);
                await Wait(0.1);
                EditorClick(first, false);
                await Wait(0.3);
            }
            GD.Print($"[editor] second spawn point: {second}; clicked the first: chosen {editor.DevSpawn}; now {Spawns(editor.DevSelected)}");
            bool removed = editor.DevObjectTool("remove-spawn");
            await Wait(0.3);
            GD.Print($"[editor] remove spawn point: {removed}; now {Spawns(editor.DevSelected)}");
            editor.DevUndo();
            GD.Print($"[editor] undo the removal: {Spawns(editor.DevSelected)}");
            editor.DevRedo();
            GD.Print($"[editor] redo the removal: {Spawns(editor.DevSelected)}");
            // The encounter itself dragged: its spawn points go with it.
            if (editor.DevSelected is { } now && stage.ScreenOf(now) is { } pin)
            {
                var to = pin + new Vector2(90, -40);
                EditorClick(pin, true);
                await Wait(0.1);
                for (int i = 1; i <= 8; i++) { EditorMove(pin.Lerp(to, i / 8f)); await Wait(0.05); }
                await Wait(0.2);
                EditorClick(to, false);
                await Wait(0.5);
                GD.Print($"[editor] encounter dragged to {editor.DevSelected?.X:0.00}, {editor.DevSelected?.Y:0.00}: spawn points {Spawns(editor.DevSelected)}");
                await Shot(dir, "small_10_encounter_moved");
            }
        }
        else GD.Print("[editor] no encounter in this area and none in the game's palette");

        // ---- a blueprint of the game copied into the module ----
        string wanted = _args.GetValueOrDefault("editor-copy", "");
        if (wanted.Length == 0) wanted = editor.DevFirstStock(AreaObjectKind.Creature) ?? "";
        if (wanted.Length > 0)
        {
            string before = editor.DevPaletteCounts();
            bool chosen = editor.DevChooseBlueprint(wanted);
            await Wait(0.3);
            bool copied = editor.DevObjectTool("copy-blueprint");
            await Wait(0.8);
            GD.Print($"[editor] copy {wanted}: chosen {chosen}, copied {copied}; status: {editor.DevStatus}");
            GD.Print($"[editor] palette before {before}; after {editor.DevPaletteCounts()}; copy offered again: {editor.DevObjectTool("copy-blueprint")}");
            editor.DevOpenBlueprints(AreaObjectKind.Creature);
            await Wait(0.5);
            await Shot(dir, "small_11_copied");
            bool placed = editor.DevObjectTool("place");
            await Wait(1.0);
            GD.Print($"[editor] place the copy: {placed}; selected {editor.DevSelected?.Kind} '{editor.DevSelected?.Tag}'; models {Models()}");
            await Shot(dir, "small_12_copy_placed");
            editor.DevUndo();
            editor.DevUndo();
            await Wait(0.3);
            GD.Print($"[editor] undo the placing and the copy: palette {editor.DevPaletteCounts()}; status: {editor.DevStatus}");
            editor.DevRedo();
            editor.DevRedo();
            await Wait(0.5);
            GD.Print($"[editor] redo both: palette {editor.DevPaletteCounts()}; selected {editor.DevSelected?.Kind} '{editor.DevSelected?.Tag}'; unsaved changes: {editor.Dirty}");
        }
    }
}
