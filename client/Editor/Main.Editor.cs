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
        _editor = new EditorScreen { Name = "Editor", Paths = _paths, ModulePath = Path.GetFullPath(path), Stage = _editorStage, Closed = CloseEditor };
        _frontLayer.AddChild(_editor);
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
                && !_args.ContainsKey("editor-journal") && !_args.ContainsKey("editor-rename") && !_args.ContainsKey("editor-store"))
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
        var quit = UI.Kit.Ui.Button("Quit", () => GetTree().Quit());
        quit.CustomMinimumSize = new Vector2(120, 38);
        row.AddChild(quit);
        col.AddChild(row);
        _frontLayer.AddChild(chooser);
    }

    /// <summary>Development (--toolset-capture dir): the modules to choose from, then the program ends.</summary>
    async Task CaptureToolset(string dir)
    {
        Directory.CreateDirectory(dir);
        await Wait(4);
        await Shot(dir, "toolset_1_modules");
        GD.Print($"[editor] toolset: title '{GetWindow().Title}', modules shown {_chooser != null}, editor open {_editor != null}");
        GetTree().Quit();
    }
}
