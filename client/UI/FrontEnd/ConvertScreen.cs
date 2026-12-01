using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// Convert modules: the modules in the player's modules folder on the left; for the selected one what
/// it runs on now, the two options (install PRC8, the class and race expansion pack), what stands in
/// the way, and Convert, which changes the file in place after backing it up. See docs/MODULE_CONVERTER.zh.md.
/// </summary>
public partial class ConvertScreen : VBoxContainer
{
    public required GamePathsHolder Paths;

    readonly List<(string Path, Button Row)> _rows = new();
    string? _selected;
    ModuleKind _kind;
    bool _filling;
    Label _title = null!, _now = null!, _notes = null!, _result = null!;
    CheckBox _prc8 = null!, _pack = null!, _force = null!;
    Button _convert = null!;
    InstalledFiles _files = null!;
    VBoxContainer _list = null!;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", Palette.Space4);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(FrontEndUi.Header("Modules", "Convert modules", "Install PRC8 into your modules and turn the class and race expansion pack on or off"));

        var paths = Paths.Paths;
        _files = new InstalledFiles(
            name => paths.Hak(name) is { Length: > 0 } p && File.Exists(p) ? p : null,
            name => paths.Tlk(name) is { } p && File.Exists(p) ? p : null,
            name => GamePaths.Find(paths.UserFolder("erf"), name + ".erf"),
            BaseTable);

        var split = Ui.HBox(Palette.Space5);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(split);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(330, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.85f, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = Ui.VBox(2);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var listPad = Ui.Pad(list, 0, 0, 10, 0);
        listPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(listPad);
        split.AddChild(scroll);

        // Right: a framed, opaque pane (the menu's logo and backdrop are behind it) with Convert under it.
        var right = Ui.VBox(Palette.Space3);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.SizeFlagsStretchRatio = 1.15f;
        split.AddChild(right);
        var frame = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        frame.AddThemeStyleboxOverride("panel", Styles.NwnFrameBox(padX: 10, padY: 10));
        right.AddChild(frame);
        var pane = new PanelContainer();
        pane.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.Radius, Palette.LineStrong, 1, 16, 14));
        frame.AddChild(pane);
        var detail = Ui.VBox(Palette.Space3);
        pane.AddChild(detail);

        _title = Ui.Text("", Ui.TextStyle.Heading, Palette.Text, 26);
        _title.ClipText = true;
        detail.AddChild(_title);
        _now = Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary);
        _now.ClipText = true;
        detail.AddChild(_now);

        _prc8 = Option("Install PRC8");
        _pack = Option("Class and race expansion pack");
        _force = Option("Convert even with problems");
        detail.AddChild(_prc8);
        detail.AddChild(_pack);
        detail.AddChild(_force);

        // The wrapped text lives in the scroll area: a wrapping label straight in the column would
        // ask for its narrowest-width height and push Convert off the screen.
        var notesScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var words = Ui.VBox(Palette.Space3);
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _result = Ui.Text("", Ui.TextStyle.Body, Palette.Accent);
        _result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _result.Visible = false;
        words.AddChild(_result);
        _notes = Ui.Text("", Ui.TextStyle.Reading, Palette.TextSecondary, 16);
        _notes.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.AddChild(_notes);
        var wordsPad = Ui.Pad(words, 0, 0, 12, 0);
        wordsPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        notesScroll.AddChild(wordsPad);
        detail.AddChild(notesScroll);

        var actions = Ui.HBox(Palette.Space2);
        actions.Alignment = AlignmentMode.End;
        right.AddChild(actions);
        _convert = Ui.Primary("Convert", Convert);
        _convert.CustomMinimumSize = new Vector2(200, 46);
        if (Styles.HasFrameArt) Styles.NwnButtonFrame(_convert, primary: true);
        _convert.AddThemeFontSizeOverride("font_size", Palette.FontLarge);
        _convert.FocusMode = FocusModeEnum.All;
        actions.AddChild(_convert);

        _list = list;
        List(paths.UserFolder("modules"));
    }

    /// <summary>Lists the modules of a folder (the player's modules folder; another one for the development capture).</summary>
    public void List(string folder)
    {
        foreach (var (_, old) in _rows) old.QueueFree();
        _rows.Clear();
        _selected = null;
        var group = new ButtonGroup();
        if (Directory.Exists(folder))
            foreach (var file in Directory.EnumerateFiles(folder, "*.mod", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string path = file;
                var row = new Button
                {
                    Text = System.IO.Path.GetRelativePath(folder, file), ToggleMode = true, ButtonGroup = group,
                    Alignment = HorizontalAlignment.Left, ClipText = true, FocusMode = FocusModeEnum.All,
                    CustomMinimumSize = new Vector2(0, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                };
                // A file's name, not interface text: never looked up in the translations.
                row.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                row.Pressed += () => Select(path);
                _list.AddChild(row);
                _rows.Add((path, row));
            }
        if (_rows.Count == 0)
        {
            _title.Text = UiLanguage.T("No modules found");
            _now.Text = folder;
            _notes.Text = ""; Say("");
            _prc8.Disabled = _pack.Disabled = _force.Disabled = _convert.Disabled = true;
            return;
        }
        _rows[0].Row.ButtonPressed = true;
        Select(_rows[0].Path);
    }

    CheckBox Option(string text)
    {
        var box = new CheckBox { Text = text, FocusMode = FocusModeEnum.All };
        box.Toggled += _ => { if (!_filling) Preview(); };
        return box;
    }

    public void FocusFirst() => (_rows.Count > 0 ? _rows[0].Row : _convert).GrabFocus();

    /// <summary>True turns the pack on, false off, null leaves it: off is only asked of a module that has it.</summary>
    bool? PackChoice => _pack.ButtonPressed ? true : _kind == ModuleKind.Pack ? false : null;

    /// <summary>Something is ticked that the conversion would act on.</summary>
    bool Asked => _prc8.ButtonPressed && _kind == ModuleKind.Plain || PackChoice != null;

    void Say(string result) { _result.Text = result; _result.Visible = result.Length > 0; }

    void Select(string path)
    {
        _selected = path;
        Say("");
        _title.Text = System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            using var module = ModuleFile.Open(path);
            var check = Prc8Install.Inspect(module, _files.Hak, _files.Tlk, _files.Erf);
            _kind = check.Kind;
            _filling = true;
            // The boxes start as the module is; PRC8 cannot be taken out again.
            _prc8.ButtonPressed = _kind != ModuleKind.Plain;
            _prc8.Disabled = _kind != ModuleKind.Plain;
            _pack.ButtonPressed = _kind == ModuleKind.Pack;
            _pack.Disabled = false;
            _force.ButtonPressed = false;
            _force.Disabled = false;
            _filling = false;
            _now.Text = $"现在：{ConversionText.Kind(check.Kind)}；文本表 {(check.Tlk.Length == 0 ? "（无）" : check.Tlk)}；hak {check.Haks.Count} 个";
            Preview();
        }
        catch (Exception e) when (Expected(e))
        {
            _now.Text = "读不了这个模组：" + e.Message;
            _notes.Text = "";
            _prc8.Disabled = _pack.Disabled = _force.Disabled = _convert.Disabled = true;
        }
    }

    /// <summary>Works the choice out on a copy in memory and says what would happen; nothing is written.</summary>
    void Preview()
    {
        if (_selected == null) return;
        try
        {
            using var module = ModuleFile.Open(_selected);
            var outcome = ModuleConversion.Run(module, _prc8.ButtonPressed && _kind == ModuleKind.Plain, PackChoice, _force.ButtonPressed, _files);
            _notes.Text = Describe(outcome, Asked);
            _convert.Disabled = !outcome.Ready;
        }
        catch (Exception e) when (Expected(e))
        {
            _notes.Text = "出错：" + e.Message;
            _convert.Disabled = true;
        }
    }

    static string Describe(ConversionOutcome outcome, bool asked)
    {
        var lines = outcome.Notes.Select(ConversionText.Line).ToList();
        if (outcome.StoppedAt is { } at)
            lines.Add(outcome.StopIsFinal ? $"不能{ConversionText.Step(at)}。" : $"没有{ConversionText.Step(at)}：勾上「有问题也照转」可以照转，后果见上。");
        else if (outcome.Already) lines.Add(asked ? "已经是要的样子，不用转。" : "勾上面的选项，再按「转换」。");
        else lines.Add($"可以转换：{ConversionText.Steps(outcome.Steps)}。会直接改原文件，改之前自动备份。");
        return string.Join("\n\n", lines);
    }

    ResMan? _base;

    /// <summary>The original game's table of that name, for merging a module's tables with PRC8's.</summary>
    byte[]? BaseTable(string name)
    {
        if (_base == null)
        {
            _base = new ResMan(Paths.Paths);
            _base.AddBaseGame(includeUserOverride: false);
        }
        return _base.Read(name, 2017);
    }

    public override void _ExitTree() => _base?.Dispose();

    void Convert()
    {
        if (_selected == null) return;
        string path = _selected;
        try
        {
            string done, backup;
            using (var module = ModuleFile.Open(path))
            {
                var outcome = ModuleConversion.Run(module, _prc8.ButtonPressed && _kind == ModuleKind.Plain, PackChoice, _force.ButtonPressed, _files);
                if (!outcome.Ready) { _notes.Text = Describe(outcome, Asked); _convert.Disabled = true; return; }
                ModuleConversion.WriteFiles(outcome, Paths.Paths.UserFolder);
                backup = module.Save().Backup ?? "";
                done = ConversionText.Steps(outcome.Steps);
            }
            Select(path);
            Say($"已{done}。原文件备份在：{backup}\n转换前存的档带着旧的模组内容，要用新版本请开新游戏。");
        }
        catch (Exception e) when (Expected(e))
        {
            Say("出错，这个模组没有改动：" + e.Message);
        }
    }

    static bool Expected(Exception e) =>
        e is IOException or UnauthorizedAccessException or InvalidDataException or ErfFormatException or GffFormatException or SaveException or ArgumentException;
}
