using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;
using OpenWinter.Game.Diagnostics;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// Options → Updates → Problem report: puts the recent logs, the settings and what is installed into one zip on the
/// desktop, masked (see <see cref="ProblemReport"/>), and shows it in the file manager. Nothing is sent.
/// </summary>
public partial class OptionsView
{
    void ProblemReportSection()
    {
        Section(UiLanguage.T("Problem report"));
        var row = Ui.HBox(12);
        var label = Ui.Text(UiLanguage.T("Hit a bug? This puts the recent game logs, your settings and the list of installed haks into one zip on your desktop. Folder paths, your Windows user name and e-mail addresses are masked. Nothing is sent: you decide whether to send the file."),
            Ui.TextStyle.Secondary);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(label);
        row.AddChild(Ui.Button(UiLanguage.T("Create report"), () => CreateProblemReport(label)));
        _content.AddChild(row);
    }

    static void CreateProblemReport(Label label)
    {
        try
        {
            var cfg = LocalConfig.Find(ProjectSettings.GlobalizePath("res://")) ?? LocalConfig.Detect(Path.Combine(OS.GetUserDataDir(), "userdata"));
            string userData = OS.GetUserDataDir();
            string desktop = System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)) desktop = userData;
            string zip = Path.Combine(desktop, $"OpenWinter-report-{System.DateTime.Now:yyyyMMdd-HHmmss}.zip");
            var input = new ProblemReport.Input(
                ProjectSettings.GlobalizePath("user://logs"),
                Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "OpenWinter", "perf.log"),
                ProjectSettings.GlobalizePath("user://settings.json"),
                cfg?.UserRoot, cfg?.GameRoot,
                [
                    new("Version", ForkRelease.Current),
                    new("Language", cfg?.Language ?? ""),
                    new("System", System.Runtime.InteropServices.RuntimeInformation.OSDescription),
                    new("Godot", Engine.GetVersionInfo()["string"].AsString()),
                    new("Graphics card", RenderingServer.GetVideoAdapterName() + " / " + RenderingServer.GetVideoAdapterApiVersion()),
                    new("Screen", DisplayServer.ScreenGetSize().ToString()),
                    new("Created", System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
                ],
                [
                    new(cfg?.UserRoot ?? "", "<用户文件夹>"),
                    new(cfg?.GameRoot ?? "", "<游戏文件夹>"),
                    new(UpdateInstaller.ProgramFolder(), "<OpenWinter文件夹>"),
                    new(userData, "<游戏数据文件夹>"),
                ]);
            ProblemReport.Build(input, zip);
            label.Text = UiLanguage.F("Saved to {0}. Nothing was sent; attach it to your bug report if you want.", zip);
            OS.ShellShowInFileManager(zip);
        }
        catch (System.Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            label.Text = UiLanguage.F("Could not create the report: {0}", e.Message);
        }
    }
}
