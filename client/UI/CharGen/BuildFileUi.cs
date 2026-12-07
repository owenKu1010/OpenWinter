using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>Creation's and level-up's "Export build" / "Import build": the file dialogs, and the file's texts.</summary>
static class BuildFileUi
{
    const string Extension = ".json";

    /// <summary>The picks as a file the player names (the system's save dialog).</summary>
    public static void Save(Node window, ClientSession session, ChargenModel model, LevelChoice choice,
        int[]? abilities = null, int lawChaos = -1, int goodEvil = -1, int race = -1)
    {
        if (session.Content?.Resources is not { } resources) return;
        string Name(string table, int id) => NwnText.Strip(table switch
        {
            "classes" => model.ClassName(id),
            "feat" => model.FeatName(id),
            "skills" => model.SkillName(id),
            "spells" => model.SpellName(id),
            "racialtypes" => model.Races.GetValueOrDefault(id)?.Name ?? "",
            "packages" => model.Packages.GetValueOrDefault(id)?.Name ?? "",
            _ => resources.TwoDA(table).Get(id, "Label"),
        });
        var text = BuildFile.Export(resources.TwoDA, Name, session.ModuleName, choice, abilities, lawChaos, goodEvil, race);
        var suggested = string.Concat(Name("classes", choice.Class).Split(System.IO.Path.GetInvalidFileNameChars())) + " build" + Extension;
        Pick(window, FileDialog.FileModeEnum.SaveFile, "Export build", suggested, path =>
        {
            if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) path += Extension;
            try { System.IO.File.WriteAllText(path, text); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Tell(window, "Export build", e.Message); return; }
            Tell(window, "Export build", UiLanguage.F("Saved to {0}", path));
        });
    }

    /// <summary>Asks for a build file and hands over what this module can use of it.</summary>
    public static void Load(Node window, ClientSession session, Action<ImportedBuild> use, int levelsTaken = -1)
    {
        if (session.Content?.Resources is not { } resources) return;
        Pick(window, FileDialog.FileModeEnum.OpenFile, "Import build", "", path =>
        {
            string text;
            try
            {
                if (new System.IO.FileInfo(path).Length > BuildFile.MaxLength) { Tell(window, "Import build", UiLanguage.T("The file is too large to be a build.")); return; }
                text = System.IO.File.ReadAllText(path);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Tell(window, "Import build", e.Message); return; }
            if (BuildFile.Import(text, resources.TwoDA, out var error, levelsTaken) is not { } build) { Tell(window, "Import build", UiLanguage.T(error)); return; }
            use(build);
        });
    }

    /// <summary>What the import did: notes first, then whatever this module doesn't have.</summary>
    public static void Report(Node window, ImportedBuild build, IEnumerable<string> notes)
    {
        var lines = new List<string> { UiLanguage.T("The build is filled in. Check each step: choices the rules refuse are marked there.") };
        if (build.PlanLevel > 0) lines.Add(UiLanguage.F("Taken from level {0} of the plan.", build.PlanLevel));
        lines.AddRange(notes);
        if (build.Missing.Count > 0)
            lines.Add(UiLanguage.T("Left out, not in this module:") + "\n" + string.Join("\n", build.Missing.Take(12)) + (build.Missing.Count > 12 ? "\n…" : ""));
        Tell(window, "Import build", string.Join("\n\n", lines));
    }

    public static void Tell(Node window, string title, string text) => Dialogs.Confirm(window, UiLanguage.T(title), text, "OK", () => { });

    static void Pick(Node window, FileDialog.FileModeEnum mode, string title, string file, Action<string> chosen)
    {
        var dialog = new FileDialog
        {
            FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = UiLanguage.T(title),
            CurrentDir = OS.GetSystemDir(OS.SystemDir.Documents), Filters = new[] { "*" + Extension + " ; OpenWinter build" },
        };
        if (file.Length > 0) dialog.CurrentFile = file;
        dialog.FileSelected += path => { dialog.QueueFree(); chosen(path); };
        dialog.Canceled += dialog.QueueFree;
        window.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }
}
