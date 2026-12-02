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

    /// <summary>Development: screenshots of the editor once its first area shows, then quits. --editor-text fills the text check.</summary>
    async Task CaptureEditor(string dir)
    {
        Directory.CreateDirectory(dir);
        GD.Print($"[editor] IME supported by this window system: {DisplayServer.HasFeature(DisplayServer.Feature.Ime)}");
        var shown = new TaskCompletionSource<string?>();
        _editorStage!.Shown += (_, error) => shown.TrySetResult(error);
        var done = await Task.WhenAny(shown.Task, Task.Delay(120_000));
        GD.Print(done == shown.Task ? $"[editor] area shown: {shown.Task.Result ?? "ok"}" : "[editor] no area after two minutes");
        await Wait(2.0);
        await Shot(dir, "editor_1_area");
        if (_args.TryGetValue("editor-text", out var text)) _editor!.TypeForCapture(text);
        _editorStage.Orbit(1.2f, -0.35f);
        _editorStage.Zoom(0.5f);
        await Wait(1.0);
        await Shot(dir, "editor_2_closer");
        GetTree().Quit();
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
