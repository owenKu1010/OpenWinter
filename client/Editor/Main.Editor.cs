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
    /// the area's .are; --editor-save then saves. Saving writes the module: run it on a copy.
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
            editor.DevUndo();
            GD.Print($"[editor] undo after save, unsaved changes: {editor.Dirty}");
            await Wait(0.5);
            await Shot(dir, "editor_6_undone");
        }
        if (_args.TryGetValue("editor-text", out var text))
        {
            editor.TypeForCapture(text);
            await Wait(0.5);
            await Shot(dir, "editor_7_filtered");
        }
        GetTree().Quit();
    }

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
        ShowMainMenu();
    }
}
