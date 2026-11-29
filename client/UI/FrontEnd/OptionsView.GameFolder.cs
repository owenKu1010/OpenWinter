using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// 选项 → 更新（安装相关）：NWN:EE 的安装目录。
///
/// 别人拿到绿色包时，OW 的自动探测（Steam 库表 / GOG / Beamdog / 各盘符）可能找不到游戏，
/// 表现就是「看不到原版战役」。这里给一个目录选择框，选完写回 <c>config/local.json</c> 的
/// <c>gameRoot</c>，重启后生效。
/// </summary>
public partial class OptionsView
{
    void GameFolderSection()
    {
        Section(UiLanguage.T("Game folder"));
        var cfg = LocalConfig.Find(ProjectSettings.GlobalizePath("res://"));
        string current = cfg?.GameRoot ?? "";

        var row = Ui.HBox(12);
        var label = Ui.Text(current.Length > 0 ? current : UiLanguage.T("Neverwinter Nights: Enhanced Edition was not found; use the button on the right to point at its install folder."),
            Ui.TextStyle.Secondary);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(label);
        row.AddChild(Ui.Button(UiLanguage.T("Choose folder…"), () => PickGameFolder(label)));
        _content.AddChild(row);   // 加进页面内容里（和 Section 同一个容器），别直接加到这个 VBox 上
    }

    void PickGameFolder(Label label)
    {
        var dialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = UiLanguage.T("Choose the Neverwinter Nights: Enhanced Edition install folder (the one holding data\\nwn_base.key)"),
        };
        var cfg = LocalConfig.Find(ProjectSettings.GlobalizePath("res://"));
        if (cfg is { GameRoot.Length: > 0 } && Directory.Exists(cfg.GameRoot)) dialog.CurrentDir = cfg.GameRoot;
        dialog.DirSelected += path =>
        {
            dialog.QueueFree();
            // 选中了 data 或 data/nwm 之类的子目录时，向上找到真正含 data/nwn_base.key 的根
            string root = GameRootOf(path);
            if (root.Length == 0)
            {
                Dialogs.Confirm(GetTree().Root, UiLanguage.T("Wrong folder"),
                    UiLanguage.F("There is no data/nwn_base.key in this folder, so it is not a Neverwinter Nights: Enhanced Edition install: \n{0}", path),
                    "OK", () => { });
                return;
            }
            var target = cfg ?? new LocalConfig();
            target.GameRoot = root;
            string file = cfg?.SourcePath ?? Path.Combine(ProgramFolder(), "config", "local.json");
            target.SaveTo(file);
            label.Text = UiLanguage.F("{0}\n(saved to {1}; it takes effect after restarting OpenWinter)", root, file);
        };
        dialog.Canceled += dialog.QueueFree;
        GetTree().Root.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    /// <summary>给的目录本身或往上最多三层里，找含 data/nwn_base.key 的那一级。</summary>
    static string GameRootOf(string dir)
    {
        var d = new DirectoryInfo(dir);
        for (int i = 0; i < 3 && d != null; i++, d = d.Parent)
            if (LocalConfig.IsGameFolder(d.FullName)) return d.FullName;
        return "";
    }
}
