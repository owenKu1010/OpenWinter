using OpenWinter.Game.Scripting;
using OpenWinter.Client.Editor;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    EditorScreen? _editor;
    EditorStage? _editorStage;

    /// <summary>
    /// Opens the module editor on a module: a path, or a name in the user's modules folder
    /// (--editor "My Module"). Closing it returns to the main menu.
    /// </summary>
    void ShowEditor(string module)
    {
        string path = module;
        if (!File.Exists(path))
        {
            var folder = Path.Combine(_paths.UserRoot, "modules");
            var named = Path.Combine(folder, module.EndsWith(".mod", StringComparison.OrdinalIgnoreCase) ? module : module + ".mod");
            if (File.Exists(named)) path = named;
        }
        _editorStage = new EditorStage { Name = "EditorStage" };
        AddChild(_editorStage);
        _editor = new EditorScreen { Name = "Editor", Paths = _paths, ModulePath = Path.GetFullPath(path), Stage = _editorStage, Closed = CloseEditor, Play = PlayFromEditor, StartArea = _areaAfterPlay };
        _areaAfterPlay = null;
        _frontLayer.AddChild(_editor);
        if (_args.TryGetValue("editor-play", out var playDir)) _ = CaptureEditorPlay(playDir);
        if (_args.TryGetValue("editor-capture", out var dir)) _ = CaptureEditor(dir);
    }

    /// <summary>
    /// Development: screenshots of the editor once its first area shows, then quits.
    /// --editor-text narrows the lists; --editor-set "Label=text" changes a top-level field of
    /// the area's .are; --editor-objects adds, drags, turns, copies and deletes objects
    /// (--editor-place name.utp places that blueprint, --editor-entry "List,index" copies and
    /// removes a list entry of the selected object); --editor-palette places the game's
    /// blueprints and reshapes a trigger's outline; --editor-ground "brush@x,y;brush@x,y>x,y"
    /// paints the ground (see <see cref="CaptureEditorGround"/>); --editor-small shows creature
    /// and item models, edits an encounter's spawn points and copies a blueprint of the game
    /// into the module (--editor-copy name.utc names it); --editor-areas resizes the area and
    /// adds a new one (see <see cref="CaptureEditorAreas"/>); --editor-save then saves. Saving writes
    /// the module: run it on a copy.
    /// </summary>
    async Task CaptureEditor(string dir)
    {
        Directory.CreateDirectory(dir);
        GD.Print($"[editor] IME supported by this window system: {DisplayServer.HasFeature(DisplayServer.Feature.Ime)}");
        var stage = _editorStage!;
        var editor = _editor!;
        var shown = new TaskCompletionSource<string?>();
        stage.Shown += (_, error) => shown.TrySetResult(error);
        var done = await Task.WhenAny(shown.Task, Task.Delay(120_000));
        GD.Print(done == shown.Task ? $"[editor] area shown: {shown.Task.Result ?? "ok"}" : "[editor] no area after two minutes");
        await Wait(2.0);
        await Shot(dir, "editor_1_area");

        if (_args.TryGetValue("editor-set", out var set) && set.IndexOf('=') is > 0 and var eq)
        {
            bool found = editor.DevEdit(set[..eq], set[(eq + 1)..]);
            GD.Print($"[editor] set {set[..eq]}: {(found ? "applied" : "no such field")}, read only: {editor.DevReadOnly}, unsaved changes: {editor.Dirty}");
            await Wait(0.5);
            if (editor.DevModal is { } question)
            {
                // The encoding question: the module's text does not agree on one encoding.
                await Shot(dir, "editor_2a_question");
                string answer = _args.GetValueOrDefault("editor-answer", "GBK");
                GD.Print($"[editor] a question is up; answered {answer}: {question.DevAnswer(answer)}, unsaved changes: {editor.Dirty}");
                await Wait(0.5);
            }
            await Shot(dir, "editor_2_edited");
            editor.DevClose();
            await Wait(0.5);
            await Shot(dir, "editor_3_leaving");
            EditorKey(Godot.Key.Escape);
            await Wait(0.3);
        }

        // A real click on a marker: through the window's input, so the screen's own picking is what is tried.
        if (editor.DevObject() is { } target)
        {
            stage.LookAt(target);
            await Wait(0.5);
            if (stage.ScreenOf(target) is { } at)
            {
                EditorClick(at, true);
                await Wait(0.1);
                EditorClick(at, false);
                await Wait(0.5);
                GD.Print($"[editor] clicked {target.Kind} '{target.Tag}' at {at}: {(editor.DevSelected == target ? "picked" : "picked " + (editor.DevSelected?.Tag ?? "nothing"))}");
            }
            await Shot(dir, "editor_4_picked");
        }

        if (_args.ContainsKey("editor-objects")) await CaptureEditorObjects(dir, editor, stage);

        if (_args.ContainsKey("editor-palette")) await CaptureEditorPalette(dir, editor, stage);

        if (_args.TryGetValue("editor-ground", out var ground)) await CaptureEditorGround(dir, editor, stage, ground);

        if (_args.ContainsKey("editor-small")) await CaptureEditorSmall(dir, editor, stage);

        if (_args.ContainsKey("editor-areas")) await CaptureEditorAreas(dir, editor, stage);

        if (_args.ContainsKey("editor-scripts")) await CaptureEditorScripts(dir, editor, stage);
        if (_args.ContainsKey("editor-dialogs")) await CaptureEditorDialogs(dir, editor, stage);
        if (_args.ContainsKey("editor-journal")) await CaptureEditorJournal(dir, editor, stage);
        if (_args.ContainsKey("editor-rename")) await CaptureEditorRename(dir, editor, stage);
        if (_args.ContainsKey("editor-store")) await CaptureEditorStore(dir, editor, stage);
        if (_args.ContainsKey("editor-sheet")) await CaptureEditorSheet(dir, editor);
        if (_args.ContainsKey("editor-factions")) await CaptureEditorFactions(dir, editor);
        if (_args.ContainsKey("editor-hold")) await CaptureEditorHold(dir, editor);
        if (_args.ContainsKey("editor-place")) await CaptureEditorPlace(dir, editor);
        if (_args.ContainsKey("editor-more")) await CaptureEditorMore(dir, editor);
        if (_args.ContainsKey("editor-twenty")) await CaptureEditorTwenty(dir, editor);
        if (_args.ContainsKey("editor-twentyone")) await CaptureEditorTwentyOne(dir, editor);
        if (_args.ContainsKey("editor-twentytwo")) await CaptureEditorTwentyTwo(dir, editor);
        if (_args.ContainsKey("editor-twentyfive")) await CaptureEditorTwentyFive(dir, editor);
        if (_args.ContainsKey("editor-mouse")) await CaptureEditorMouse(dir, editor, stage);
        if (_args.TryGetValue("editor-imports", out var importFile)) await CaptureEditorImports(dir, editor, importFile);

        if (_args.ContainsKey("editor-save"))
        {
            // --editor-block-save: another reader that does not allow the file to be replaced, as a program holding the module would.
            var blocker = _args.ContainsKey("editor-block-save") ? new FileStream(editor.ModulePath, FileMode.Open, System.IO.FileAccess.Read, FileShare.Read) : null;
            var saved = new TaskCompletionSource<bool>();
            editor.Saved += ok => saved.TrySetResult(ok);
            editor.DevSave();
            await Task.WhenAny(saved.Task, Task.Delay(120_000));
            GD.Print($"[editor] saved: {(saved.Task.IsCompleted ? saved.Task.Result : "no answer")}, unsaved changes: {editor.Dirty}");
            await Wait(3.0);
            await Shot(dir, "editor_5_saved");
            if (blocker != null)
            {
                blocker.Dispose();
                editor.DevModal?.DevAnswer("OK");
                saved = new TaskCompletionSource<bool>();
                editor.DevSave();
                await Task.WhenAny(saved.Task, Task.Delay(120_000));
                GD.Print($"[editor] saved again with the file free: {(saved.Task.IsCompleted ? saved.Task.Result : "no answer")}, unsaved changes: {editor.Dirty}");
                await Wait(3.0);
                await Shot(dir, "editor_5b_saved_again");
            }
            if (!_args.ContainsKey("editor-objects") && !_args.ContainsKey("editor-small") && !_args.ContainsKey("editor-areas") && !_args.ContainsKey("editor-scripts") && !_args.ContainsKey("editor-dialogs")
                && !_args.ContainsKey("editor-journal") && !_args.ContainsKey("editor-rename") && !_args.ContainsKey("editor-store") && !_args.ContainsKey("editor-sheet") && !_args.ContainsKey("editor-factions") && !_args.ContainsKey("editor-hold") && !_args.ContainsKey("editor-place") && !_args.ContainsKey("editor-more") && !_args.ContainsKey("editor-twenty") && !_args.ContainsKey("editor-twentyone") && !_args.ContainsKey("editor-twentytwo") && !_args.ContainsKey("editor-twentyfive") && !_args.ContainsKey("editor-mouse") && !_args.ContainsKey("editor-imports"))
            {
                editor.DevUndo();
                GD.Print($"[editor] undo after save, unsaved changes: {editor.Dirty}");
                await Wait(0.5);
                await Shot(dir, "editor_6_undone");
            }
        }
        if (_args.TryGetValue("editor-text", out var text))
        {
            editor.TypeForCapture(text);
            await Wait(0.5);
            await Shot(dir, "editor_7_filtered");
        }
        GetTree().Quit();
    }

    /// <summary>Development: the object tools, each through the screen's own buttons and the window's own mouse input.</summary>
    async Task CaptureEditorObjects(string dir, EditorScreen editor, EditorStage stage)
    {
        string Count() => string.Join(" ", editor.DevObjects.GroupBy(o => o.Kind).Select(g => $"{g.Key}:{g.Count()}"));
        string Where(OpenWinter.Editor.Browse.AreaObject? o) => o == null ? "none" : $"{o.Kind} [{o.Index}] '{o.Tag}' at {o.X:0.00}, {o.Y:0.00}, {o.Z:0.00}";
        GD.Print($"[editor] objects at the start: {Count()}");

        GD.Print($"[editor] add waypoint: {editor.DevObjectTool("waypoint")}; selected {Where(editor.DevSelected)}; now {Count()}");
        await Wait(0.5);
        await Shot(dir, "objects_1_waypoint");

        // Drag: a placeable when the area has one, so the model can be seen to follow; else what was just added.
        var target = editor.DevObjects.FirstOrDefault(o => o.Kind == OpenWinter.Editor.Browse.AreaObjectKind.Placeable) ?? editor.DevSelected;
        if (target != null)
        {
            editor.DevSelect(target);
            await Wait(0.8);
            await Shot(dir, "objects_2_before_drag");
            if (stage.ScreenOf(target) is { } from)
            {
                string before = Where(target);
                var to = from + new Vector2(140, 60);
                EditorClick(from, true);
                await Wait(0.1);
                for (int i = 1; i <= 8; i++)
                {
                    EditorMove(from.Lerp(to, i / 8f));
                    await Wait(0.05);
                }
                await Wait(0.3);
                await Shot(dir, "objects_3_dragging");
                EditorClick(to, false);
                await Wait(0.6);
                GD.Print($"[editor] drag: {before} -> {Where(editor.DevSelected)}; unsaved changes: {editor.Dirty}");
                await Shot(dir, "objects_4_dropped");
            }
            GD.Print($"[editor] turn left: {editor.DevObjectTool("left")}");
            await Wait(0.5);
            await Shot(dir, "objects_5_turned");
        }

        GD.Print($"[editor] duplicate: {editor.DevObjectTool("duplicate")}; selected {Where(editor.DevSelected)}; now {Count()}");
        await Wait(0.5);
        await Shot(dir, "objects_6_duplicated");
        GD.Print($"[editor] delete: {editor.DevObjectTool("delete")}; selected {Where(editor.DevSelected)}; now {Count()}");
        await Wait(0.3);
        editor.DevUndo();
        GD.Print($"[editor] undo the delete: now {Count()}");
        editor.DevRedo();
        GD.Print($"[editor] redo the delete: now {Count()}");
        await Wait(0.3);

        if (_args.TryGetValue("editor-place", out var blueprint))
        {
            bool shown = editor.DevShowResource(blueprint);
            GD.Print($"[editor] place {blueprint}: shown {shown}, placed {editor.DevObjectTool("place")}; selected {Where(editor.DevSelected)}; now {Count()}");
            await Wait(0.8);
            await Shot(dir, "objects_7_placed");
        }

        if (_args.TryGetValue("editor-entry", out var entry) && entry.Split(',') is [var list, var index] && target != null)
        {
            var holder = editor.DevObjects.FirstOrDefault(o => o.Node.GetList(list).Count > int.Parse(index));
            if (holder != null) editor.DevSelect(holder);
            GD.Print($"[editor] entry: on {Where(holder)}");
            int Entries() => editor.DevSelected?.Node.GetList(list).Count ?? -1;
            int had = Entries();
            bool picked = editor.DevSelectEntry(list, int.Parse(index));
            await Wait(0.3);
            await Shot(dir, "objects_8a_entry_picked");
            bool copied = editor.DevObjectTool("entry-copy");
            await Wait(0.3);
            await Shot(dir, "objects_8_entry_copied");
            int after = Entries();
            bool again = editor.DevSelectEntry(list, int.Parse(index));
            bool removed = editor.DevObjectTool("entry-remove");
            GD.Print($"[editor] entry of {list}: picked {picked}, copied {copied} ({had} -> {after}), picked again {again}, removed {removed} (-> {Entries()})");
            await Wait(0.3);
        }
        GD.Print($"[editor] objects at the end: {Count()}; unsaved changes: {editor.Dirty}");
    }

    /// <summary>
    /// Development (--editor-ground): the ground brushes through the window's own mouse input.
    /// The value is a list of strokes apart by semicolons: a brush as the log names it, then @
    /// and where to click in tiles from the area's lower left corner ("terrain:water@2,3"),
    /// with more points after > for a drag. Empty: only the brushes are listed and shown.
    /// </summary>
    async Task CaptureEditorGround(string dir, EditorScreen editor, EditorStage stage, string script)
    {
        static float Num(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        Vector2? Screen(string point)
        {
            var xy = point.Split(',');
            float x = Num(xy[0]), y = Num(xy[1]);
            float z = editor.DevCorner(Mathf.RoundToInt(x), Mathf.RoundToInt(y))?.Z ?? 0;
            return stage.ScreenOfSpot(new Vector3(x * 10f, y * 10f, z));
        }
        if (_args.TryGetValue("editor-area", out var resref))
        {
            // Another area than the module's first: --editor-area <resref>.
            var shown = new TaskCompletionSource<string?>();
            void OnShown(string _, string? error) => shown.TrySetResult(error);
            stage.Shown += OnShown;
            bool found = editor.DevShowArea(resref);
            if (found) await Task.WhenAny(shown.Task, Task.Delay(120_000));
            stage.Shown -= OnShown;
            GD.Print($"[editor] area {resref}: {(found ? shown.Task.IsCompleted ? shown.Task.Result ?? "shown" : "not shown in two minutes" : "not in the module")}");
            await Wait(1.5);
        }
        stage.Frame();
        await Wait(0.5);
        editor.DevGround(true);
        await Wait(0.5);
        GD.Print($"[editor] ground: {editor.DevGroundState()}");
        GD.Print($"[editor] brushes: {editor.DevBrushes()}");
        await Shot(dir, "ground_1_panel");
        int n = 1, done = 0;
        foreach (var stroke in script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int at = stroke.LastIndexOf('@');
            if (at < 0) continue;
            bool chosen = editor.DevBrush(stroke[..at]);
            await Wait(0.2);
            var points = stroke[(at + 1)..].Split('>').Select(Screen).ToList();
            if (!chosen || points.Any(p => p == null)) { GD.Print($"[editor] stroke {stroke}: brush chosen {chosen}, a point is off the screen: {points.Any(p => p == null)}"); continue; }
            string was = editor.DevGroundState();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EditorMove(points[0]!.Value, false);
            await Wait(0.15);
            if (n == 1) await Shot(dir, "ground_2_hover");
            EditorClick(points[0]!.Value, true);
            await Wait(0.1);
            for (int i = 1; i < points.Count; i++)
                for (int k = 1; k <= 6; k++) { EditorMove(points[i - 1]!.Value.Lerp(points[i]!.Value, k / 6f)); await Wait(0.05); }
            long ms = clock.ElapsedMilliseconds;
            if (points.Count > 1) await Shot(dir, $"ground_{n + 2}a_dragging");
            EditorClick(points[^1]!.Value, false);
            await Wait(0.4);
            if (editor.DevGroundState() != was) done++;
            GD.Print($"[editor] stroke {stroke}: {ms} ms to the release; {editor.DevStatus}; unsaved changes: {editor.Dirty}; {editor.DevGroundState()}");
            await Shot(dir, $"ground_{n + 2}_{stroke[..at].Replace(':', '_')}");
            n++;
        }
        if (done == 0) return;
        string after = editor.DevGroundState();
        for (int i = 0; i < done; i++) editor.DevUndo();
        await Wait(0.5);
        GD.Print($"[editor] all undone: {editor.DevGroundState()}");
        await Shot(dir, "ground_8_undone");
        for (int i = 0; i < done; i++) editor.DevRedo();
        await Wait(0.5);
        GD.Print($"[editor] all redone, same as before the undo: {editor.DevGroundState() == after}");
        editor.DevGround(false);
        await Wait(0.3);
        await Shot(dir, "ground_9_objects_again");
    }

    /// <summary>
    /// Development (--editor-palette): the blueprint palette, the game's blueprints placed, a
    /// trigger's outline reshaped and drawn anew through the window's own mouse input, and a layer hidden.
    /// </summary>
    async Task CaptureEditorPalette(string dir, EditorScreen editor, EditorStage stage)
    {
        string Count() => string.Join(" ", editor.DevObjects.GroupBy(o => o.Kind).Select(g => $"{g.Key}:{g.Count()}"));
        string Outline() => editor.DevSelected is { } o ? string.Join(" ", o.Outline().Select(p => $"({p.X:0.0},{p.Y:0.0})")) : "none";
        string Sel() => editor.DevSelected is { } o ? $"{o.Kind} [{o.Index}] '{o.Tag}' at {o.X:0.00}, {o.Y:0.00}, {o.Z:0.00}" : "none";
        async Task Click(Vector2 at)
        {
            EditorMove(at, false);
            await Wait(0.05);
            EditorClick(at, true);
            await Wait(0.08);
            EditorClick(at, false);
            await Wait(0.15);
        }
        GD.Print($"[editor] palette (module/game palette/game unlisted): {editor.DevPaletteCounts()}");
        GD.Print($"[editor] objects before: {Count()}");
        stage.Frame();
        stage.Zoom(0.45f);
        await Wait(0.5);

        editor.DevOpenBlueprints(OpenWinter.Editor.Browse.AreaObjectKind.Creature);
        await Wait(0.4);
        await Shot(dir, "palette_1_open");

        foreach (var kind in new[] { OpenWinter.Editor.Browse.AreaObjectKind.Creature, OpenWinter.Editor.Browse.AreaObjectKind.Store, OpenWinter.Editor.Browse.AreaObjectKind.Encounter })
        {
            string? name = editor.DevFirstStock(kind);
            bool chosen = name != null && editor.DevChooseBlueprint(name);
            bool placed = chosen && editor.DevObjectTool("place");
            GD.Print($"[editor] {kind}: {name ?? "none"} chosen {chosen}, placed {placed}; selected {Sel()}; outline {Outline()}");
            await Wait(0.4);
        }
        await Shot(dir, "palette_2_placed");

        // A trigger, dropped on a point of the view as a drag from the palette ends.
        string? trigger = editor.DevFirstStock(OpenWinter.Editor.Browse.AreaObjectKind.Trigger);
        bool got = trigger != null && editor.DevChooseBlueprint(trigger);
        var centre = stage.ScreenCentre;
        editor.DevDropBlueprint(centre + new Vector2(-60, 40));
        await Wait(0.5);
        GD.Print($"[editor] Trigger: {trigger ?? "none"} chosen {got}; dropped: selected {Sel()}; outline {Outline()}");
        await Shot(dir, "palette_3_trigger");

        if (editor.DevSelected is { } t && OpenWinter.Editor.Commands.OutlineEdit.Has(t.Kind))
        {
            if (stage.ScreenOfPoint(2) is { } from)
            {
                var to = from + new Vector2(90, -50);
                EditorClick(from, true);
                await Wait(0.1);
                for (int i = 1; i <= 8; i++) { EditorMove(from.Lerp(to, i / 8f)); await Wait(0.05); }
                await Wait(0.2);
                await Shot(dir, "palette_4_corner_dragging");
                EditorClick(to, false);
                await Wait(0.4);
                GD.Print($"[editor] corner 3 dragged: chosen corner {editor.DevPoint}; outline {Outline()}");
            }
            else GD.Print("[editor] corner 3 is not on the screen");
            GD.Print($"[editor] add corner: {editor.DevObjectTool("add-corner")}; outline {Outline()}");
            await Wait(0.3);
            await Shot(dir, "palette_5_corner_added");
            GD.Print($"[editor] remove corner: {editor.DevObjectTool("remove-corner")}; outline {Outline()}");
            editor.DevUndo();
            GD.Print($"[editor] undo: outline {Outline()}");
            editor.DevRedo();

            GD.Print($"[editor] draw outline: {editor.DevObjectTool("draw")}, drawing {editor.DevDrafting}");
            foreach (var off in new[] { new Vector2(-150, -90), new Vector2(120, -110), new Vector2(170, 60), new Vector2(0, 130), new Vector2(-170, 70) })
                await Click(centre + off);
            EditorMove(centre + new Vector2(-160, -20), false);
            await Wait(0.3);
            await Shot(dir, "palette_6_drawing");
            EditorKey(Godot.Key.Enter);
            await Wait(0.5);
            GD.Print($"[editor] drawn: drawing {editor.DevDrafting}; selected {Sel()}; outline {Outline()}");
            await Shot(dir, "palette_7_drawn");
        }

        stage.SetKindShown(OpenWinter.Editor.Browse.AreaObjectKind.Placeable, false);
        stage.SetKindShown(OpenWinter.Editor.Browse.AreaObjectKind.Door, false);
        await Wait(0.4);
        await Shot(dir, "palette_8_layers_hidden");
        stage.SetKindShown(OpenWinter.Editor.Browse.AreaObjectKind.Placeable, true);
        stage.SetKindShown(OpenWinter.Editor.Browse.AreaObjectKind.Door, true);
        GD.Print($"[editor] objects after: {Count()}; unsaved changes: {editor.Dirty}");
    }

    static void EditorMove(Vector2 at, bool held) =>
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = held ? MouseButtonMask.Left : 0 });

    static void EditorMove(Vector2 at) =>
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });

    /// <summary>--capture-menu dir --menu-editor: the main menu's editor entry, then Edit on the module it selects.</summary>
    async Task CaptureMenuEditor(string dir, UI.MainMenu menu)
    {
        menu.Open("editor");
        await Wait(3.0);
        await Shot(dir, "editor_menu_1_modules");
        var edit = Buttons(menu).FirstOrDefault(b => b.Text == "Edit" && b.IsVisibleInTree());
        GD.Print($"[editor] menu: Edit button {(edit == null ? "not found" : "pressed")}");
        edit?.EmitSignal(BaseButton.SignalName.Pressed);
        if (_editor == null || _editorStage == null) { GD.Print("[editor] menu: the editor did not open"); GetTree().Quit(); return; }
        var shown = new TaskCompletionSource<string?>();
        _editorStage.Shown += (_, error) => shown.TrySetResult(error);
        var done = await Task.WhenAny(shown.Task, Task.Delay(120_000));
        GD.Print($"[editor] menu: opened {_editor.ModulePath}, area shown: {(done == shown.Task ? shown.Task.Result ?? "ok" : "none after two minutes")}, read only: {_editor.DevReadOnly}");
        await Wait(2.0);
        await Shot(dir, "editor_menu_2_opened");
        GetTree().Quit();

        static IEnumerable<Button> Buttons(Node n) => n.GetChildren().SelectMany(c => (c is Button b ? new[] { b } : []).Concat(Buttons(c)));
    }

    static void EditorClick(Vector2 at, bool pressed) =>
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });

    static void EditorKey(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
    }

    void CloseEditor()
    {
        _editor?.QueueFree();
        _editorStage?.QueueFree();
        _editor = null;
        _editorStage = null;
        if (_toolset) ShowEditorChooser();
        else ShowMainMenu();
    }

    // ---- test play from the editor ----

    // The game starts by loading the scene anew, as leaving a game does; these outlive that.
    static string? _playModule, _editAfterPlay, _playCapture, _areaAfterPlay;
    // The editor set aside while the game runs: out of the tree, so it neither draws nor
    // runs, and it comes back with its area, camera, panels and Undo history.
    static EditorScreen? _parkedEditor;
    static EditorStage? _parkedStage;

    /// <summary>Sets the editor aside and starts the game on the module; leaving the game brings the editor back.</summary>
    void PlayFromEditor(string playPath, string modulePath)
    {
        _playModule = playPath;
        _editAfterPlay = modulePath;
        _areaAfterPlay = _editor?.ShownArea;
        if (_editor != null && _editorStage != null)
        {
            _editor.GetParent()?.RemoveChild(_editor);
            _editorStage.GetParent()?.RemoveChild(_editorStage);
            _parkedEditor = _editor;
            _parkedStage = _editorStage;
        }
        _editor = null;
        _editorStage = null;
        GetTree().ReloadCurrentScene();
    }

    /// <summary>The editor set aside for a test play, put back; false when there is none for this module.</summary>
    bool UnparkEditor(string module)
    {
        var editor = _parkedEditor;
        var stage = _parkedStage;
        _parkedEditor = null;
        _parkedStage = null;
        if (editor == null || stage == null || !IsInstanceValid(editor) || !IsInstanceValid(stage)
            || !string.Equals(editor.ModulePath, Path.GetFullPath(module), StringComparison.OrdinalIgnoreCase))
        {
            if (editor != null && IsInstanceValid(editor)) editor.Free();
            if (stage != null && IsInstanceValid(stage)) stage.Free();
            return false;
        }
        _editorStage = stage;
        AddChild(stage);
        _editor = editor;
        editor.Closed = CloseEditor;
        editor.Play = PlayFromEditor;
        _frontLayer.AddChild(editor);
        editor.BackFromPlay();
        _areaAfterPlay = null;
        return true;
    }

    /// <summary>The panel of a stopped script (request 267) is drawn on the front layer while the script waits.</summary>
    void WireScriptDebug()
    {
        ScriptDebugSession.Overlay?.Free(); // the old scene's canvas is gone
        ScriptDebugSession.Overlay = null;
        ScriptDebugSession.Stopped = pause =>
        {
            var panel = ScriptDebugSession.Overlay ??= new ScriptDebugPanel(_windowLayer.GetCanvas());
            panel.Show(pause);
            if (_args.ContainsKey("debug-capture")) DebugCapture(pause);
        };
        ScriptDebugSession.Continued = () => ScriptDebugSession.Overlay?.Hide();
    }

    int _debugStops;

    /// <summary>
    /// Development (--debug-capture dir [--debug-steps into,over,out,resume]): at each stop, prints where and the variables,
    /// saves the screen as debug_N.png and takes the next step of the list (the last one repeats; a list ending in
    /// quit leaves the game).
    /// </summary>
    void DebugCapture(ScriptPause pause)
    {
        string dir = _args["debug-capture"];
        Directory.CreateDirectory(dir);
        int n = ++_debugStops;
        var f = pause.Frames[0];
        GD.Print($"[debug] stop {n}: {pause.Script}:{pause.Line} in {f.Function}, breakpoint {pause.AtBreakpoint}, frames {pause.Frames.Count}");
        foreach (var row in ScriptDebugSession.Overlay!.Lines()) GD.Print($"[debug]   {row}");
        // The panel lays itself out on the next frames: the picture and the step come after a few redraws.
        int pumps = 0;
        ScriptDebugSession.Pumped = () =>
        {
            if (++pumps < 4) return;
            ScriptDebugSession.Pumped = null;
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"debug_{n}.png"));
            var steps = (_args.TryGetValue("debug-steps", out var list) ? list : "resume").Split(',');
            string step = steps[Math.Min(n - 1, steps.Length - 1)];
            var d = ScriptDebugSession.Debugger;
            switch (step)
            {
                case "into": d.StepInto(); break;
                case "over": d.StepOver(); break;
                case "out": d.StepOut(); break;
                case "quit": GetTree().Quit(); d.Abort(); break;
                default: d.Resume(); break;
            }
        };
    }

    /// <summary>At the start: a test play asked for by the editor becomes this run's module.</summary>
    void TakeEditorPlay()
    {
        if (_playModule is not { } play) return;
        _playModule = null;
        _args["module"] = play;
        // The quest capture plays a character no vault holds: the game makes a plain one and skips choosing.
        if (_playCapture != null && (_args.ContainsKey("editor-quest") || _args.ContainsKey("editor-sit"))) _args["character"] = "ow_nobody_pc";
        if (_playCapture != null) _ = CaptureEditorPlayGame(_playCapture);
    }

    /// <summary>At the start: back from a test play, the editor opens on the module that was played. False when there was none.</summary>
    bool BackToEditor()
    {
        if (_editAfterPlay is not { } module) return false;
        _editAfterPlay = null;
        if (_args.ContainsKey("toolset"))
        {
            _toolset = true;
            GetWindow().Title = UI.Kit.UiLanguage.T("OpenWinter module editor");
        }
        if (!UnparkEditor(module)) ShowEditor(module);
        if (_playCapture is { } dir) { _playCapture = null; _ = CaptureEditorPlayBack(dir); }
        return true;
    }

    /// <summary>Development (--editor module --editor-play dir): presses Test play, pictures the game, leaves it, pictures the editor it comes back to.</summary>
    async Task CaptureEditorPlay(string dir)
    {
        if (_playCapture != null || _editAfterPlay != null) return;
        Directory.CreateDirectory(dir);
        await Wait(8);
        if (_args.ContainsKey("editor-quest") && !await PrepareEditorQuest()) { GetTree().Quit(); return; }
        if (_args.ContainsKey("editor-sit") && !await PrepareEditorSit()) { GetTree().Quit(); return; }
        _playCapture = dir;
        GD.Print("[editor] test play pressed");
        _editor?.DevTestPlay(_args.ContainsKey("editor-play-here"));
        await Wait(1);
        if (_editor?.DevModal is { } modal) GD.Print($"[editor] before play asked; played anyway {modal.DevAnswer("Play anyway")}");
    }

    async Task CaptureEditorPlayGame(string dir)
    {
        if (_args.ContainsKey("editor-quest")) { await PlayEditorQuest(dir); return; }
        if (_args.ContainsKey("editor-sit")) { await PlayEditorSit(dir); return; }
        await Wait(40);
        await Shot(dir, "play_1_game");
        GD.Print($"[editor] in the game: module {_args.GetValueOrDefault("module")}, server {_server != null}");
        ExitToMainMenu();
    }

    async Task CaptureEditorPlayBack(string dir)
    {
        if (_args.ContainsKey("editor-quest")) { await CheckEditorQuestBack(dir); return; }
        if (_args.ContainsKey("editor-sit")) { await Wait(6); await Shot(dir, "sit_back"); GetTree().Quit(); return; }
        await Wait(8);
        await Shot(dir, "play_2_back");
        GD.Print($"[editor] back in the editor: {_editor != null}, module {_editor?.ModulePath}, area {_editor?.ShownArea}, undo {_editor?.DevCanUndo}");
        GetTree().Quit();
    }

    // ---- the editor on its own (--toolset) ----

    bool _toolset;
    Control? _chooser;

    /// <summary>
    /// The editor as a program of its own, without the game's main menu: --toolset shows the
    /// modules to choose from, --toolset with a path or a module's name opens that module.
    /// Closing the editor comes back to the modules; Quit there ends the program.
    /// </summary>
    void ShowToolset(string module)
    {
        _toolset = true;
        GetWindow().Title = UI.Kit.UiLanguage.T("OpenWinter module editor");
        if (module != "true") ShowEditor(module);
        else ShowEditorChooser();
        if (_args.TryGetValue("toolset-capture", out var dir)) _ = CaptureToolset(dir);
    }

    void ShowEditorChooser()
    {
        _chooser?.QueueFree();
        var chooser = _chooser = new Control { Name = "EditorChooser", Theme = UI.Kit.GameTheme.Theme };
        chooser.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        chooser.AddChild(new ColorRect { Color = UI.Kit.Palette.Bg1, AnchorRight = 1, AnchorBottom = 1 });
        var margin = new MarginContainer { AnchorRight = 1, AnchorBottom = 1 };
        foreach (string side in new[] { "left", "right" }) margin.AddThemeConstantOverride("margin_" + side, 48);
        foreach (string side in new[] { "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 32);
        chooser.AddChild(margin);
        var col = UI.Kit.Ui.VBox(UI.Kit.Palette.Space3);
        margin.AddChild(col);
        var browser = new UI.FrontEnd.ModuleBrowser
        {
            Paths = new UI.FrontEnd.GamePathsHolder { Paths = _paths, Config = _cfg }, PlayText = "Edit", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Heading = ("Module editor", "Choose a module to edit", "The game's own modules open to look at only; yours can be changed and saved"),
            Play = m => { chooser.QueueFree(); if (_chooser == chooser) _chooser = null; ShowEditor(m.Path); },
        };
        col.AddChild(browser);
        var row = UI.Kit.Ui.HBox(UI.Kit.Palette.Space2);
        row.Alignment = BoxContainer.AlignmentMode.End;
        var open = UI.Kit.Ui.Button("Open a file…", () =>
        {
            // A module anywhere on the disk, not only those of the modules folder.
            var dialog = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
                Title = UI.Kit.UiLanguage.T("Open a module"), Filters = ["*.mod ; " + UI.Kit.UiLanguage.T("Modules")],
            };
            dialog.FileSelected += path => { dialog.QueueFree(); if (_chooser != chooser) return; chooser.QueueFree(); _chooser = null; ShowEditor(path); };
            dialog.Canceled += dialog.QueueFree;
            chooser.AddChild(dialog);
            dialog.PopupCentered(new Vector2I(900, 600));
        });
        open.TooltipText = UI.Kit.UiLanguage.T("Opens a module file from anywhere on the disk.");
        open.CustomMinimumSize = new Vector2(160, 38);
        var fresh = UI.Kit.Ui.Button("New module…", () => AskNewModule(chooser));
        fresh.TooltipText = UI.Kit.UiLanguage.T("Makes an empty module in your modules folder and opens it. Its first area becomes where players start.");
        fresh.CustomMinimumSize = new Vector2(160, 38);
        row.AddChild(fresh);
        row.AddChild(open);
        var quit = UI.Kit.Ui.Button("Quit", () => GetTree().Quit());
        quit.CustomMinimumSize = new Vector2(120, 38);
        row.AddChild(quit);
        col.AddChild(row);
        _frontLayer.AddChild(chooser);
    }

    /// <summary>Asks for a name, writes an empty module of it in the modules folder, and opens it.</summary>
    void AskNewModule(Control chooser)
    {
        var dialog = new ConfirmationDialog { Title = UI.Kit.UiLanguage.T("New module"), OkButtonText = UI.Kit.UiLanguage.T("Create"), Theme = UI.Kit.GameTheme.Theme };
        var col = UI.Kit.Ui.VBox(8);
        var name = new LineEdit { PlaceholderText = UI.Kit.UiLanguage.T("Module name"), MaxLength = 32, CustomMinimumSize = new Vector2(360, 0) };
        var note = new Label { Text = UI.Kit.UiLanguage.T("The file takes the same name: letters, digits, '_', '-' and spaces."), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        col.AddChild(name);
        col.AddChild(note);
        dialog.AddChild(col);
        dialog.Confirmed += () =>
        {
            string typed = name.Text.Trim();
            string path = Path.Combine(_paths.UserRoot, "modules", typed + ".mod");
            string? error = !global::OpenWinter.Editor.Commands.ModuleNew.IsFileName(typed) ? UI.Kit.UiLanguage.T("A module name is 1 to 32 letters, digits, '_', '-' or spaces.")
                : File.Exists(path) ? UI.Kit.UiLanguage.T("There is a module of this name already.") : null;
            if (error == null)
                try { global::OpenWinter.Editor.Commands.ModuleNew.Write(path, typed); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = UI.Kit.UiLanguage.F("Could not write the file: {0}", e.Message); }
            dialog.QueueFree();
            if (error != null)
            {
                var say = new AcceptDialog { Title = UI.Kit.UiLanguage.T("New module"), DialogText = error, Theme = UI.Kit.GameTheme.Theme };
                say.Confirmed += say.QueueFree;
                say.Canceled += say.QueueFree;
                chooser.AddChild(say);
                say.PopupCentered();
                return;
            }
            if (_chooser != chooser) return;
            chooser.QueueFree();
            _chooser = null;
            ShowEditor(path);
        };
        dialog.Canceled += dialog.QueueFree;
        chooser.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(440, 180));
        name.GrabFocus();
    }

    /// <summary>Development (--toolset-capture dir): the modules to choose from, then the program ends.</summary>
    async Task CaptureToolset(string dir)
    {
        Directory.CreateDirectory(dir);
        await Wait(4);
        await Shot(dir, "toolset_1_modules");
        GD.Print($"[editor] toolset: title '{GetWindow().Title}', modules shown {_chooser != null}, editor open {_editor != null}");
        // --toolset-new name: the New module button, its dialog filled in and confirmed.
        if (_args.TryGetValue("toolset-new", out var fresh) && _chooser is { } chooser)
        {
            AskNewModule(chooser);
            await Wait(0.5);
            var dialog = chooser.GetChildren().OfType<ConfirmationDialog>().LastOrDefault();
            if (dialog?.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().FirstOrDefault() is { } box)
            {
                box.Text = fresh;
                await Shot(dir, "toolset_2_new_module");
                dialog.EmitSignal(AcceptDialog.SignalName.Confirmed);
                await Wait(8);
                await Shot(dir, "toolset_3_new_module_open");
                GD.Print($"[editor] new module: editor open {_editor != null}, path {_editor?.ModulePath}, unsaved {_editor?.Dirty}");
            }
            else GD.Print("[editor] new module: no dialog");
        }
        GetTree().Quit();
    }
}
