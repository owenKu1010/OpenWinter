using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The title screen. A module area slowly circled by the camera (or, until it is built or when there is
/// none, drifting smoke) under a vignette with rising embers; the title and menu on the left; screens
/// (New Game, Load Game, Multiplayer, Options, Credits) open in a glass panel on the right. Keyboard:
/// arrows move, Enter selects, Esc goes back. Choosing hands the main scene the same arguments the
/// command line would (module / load / connect / name / dm).
/// </summary>
public partial class MainMenu : Control
{
    public LocalConfig Config = null!;
    public GamePaths Paths = null!;
    /// <summary>Called with the chosen arguments (module / load / connect / name / dm ...).</summary>
    public Action<Dictionary<string, string>>? Start;
    /// <summary>Rebuilds the menu after the skin picker changed the skin (Main replaces this menu with a new one).</summary>
    public Action? Restyle;
    /// <summary>Module and area for the 3D backdrop ("path|area"); null picks the configured module's most scenic area.</summary>
    public string? Scene;

    GamePathsHolder _paths = null!;
    MenuStage? _stage;
    Atmosphere _atmosphere = null!;
    ColorRect _fade = null!;
    VBoxContainer _rows = null!;
    VBoxContainer _menuColumn = null!;
    IconButton _closeButton = null!;
    PanelContainer _host = null!;
    Control? _screen;
    string _screenId = "";
    readonly Dictionary<string, MenuEntry> _entries = new();
    MenuEntry? _continue;
    SaveEntry? _latest;
    Label _sceneCaption = null!;
    AudioStreamPlayer? _music;
    NewsScroll _news = null!;

    const string ForkTitle = "OpenWinter Community Chinese Edition";
    /// <summary>This fork's name and release tag. The engine version (multiplayer compatibility) stays NetworkVersion's.</summary>
    static string VersionLine => $"{UiLanguage.T(ForkTitle)} · {OpenWinter.Content.ForkRelease.Current}"
        + (Settings.Current.Interface.UpdateChannel == OpenWinter.Content.ForkRelease.DevChannel ? " · dev" : "");

    // While the menu is up the front end is drawn over its 3D scene: the HUD surface's colours (see Palette.Base).
    public override void _EnterTree() => Palette.Base = Surface.Hud;
    public override void _ExitTree() => Palette.Base = Surface.Window;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = GameTheme.Theme; // the root window's theme does not reach through the 3D main node
        _paths = new GamePathsHolder { Paths = Paths, Config = Config };
        FrontEndContent.Begin(Paths);

        // The original's title theme; the front end's content may still be opening in the background.
        _music = new AudioStreamPlayer { Bus = AudioBuses.Music, VolumeDb = -5f };
        AddChild(_music);

        // Backdrop: the 3D stage (if any), smoke and embers over it.
        _atmosphere = new Atmosphere();
        AddChild(_atmosphere);
        StartStage();
        // Another release than at the last start: everything ticked "don't remind me again" comes back.
        if (!Settings.Locked && Settings.Current.Interface.LastRunRelease != OpenWinter.Content.ForkRelease.Current)
            Settings.Update(s => s.RearmNotices(OpenWinter.Content.ForkRelease.Current));
        FrontEnd.UpdateInstaller.PromptOnce(this);

        // Left column: title, menu, footer.
        var column = new VBoxContainer { AnchorBottom = 1, OffsetLeft = 92, OffsetRight = 92 + 470, OffsetTop = 0, OffsetBottom = 0 };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 40), SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.55f });
        // 原版无冬之夜的 Logo（透明 PNG，取自游戏数据），放在画面正中
        var title = new TextureRect
        {
            Texture = Icons.Get("nwnlogo", 1024),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.30f, AnchorBottom = 0.30f,
        };
        if (title.Texture == null)
        {
            var text = new Label { Text = UiLanguage.T(ForkTitle), AnchorRight = 1, AnchorBottom = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ThemeTypeVariation = "HeaderLarge", GrowHorizontal = GrowDirection.Both };
            _titleText = text;
            text.AddThemeFontSizeOverride("font_size", Palette.Scaled(44));
            if (UiSkin.Active != UiSkin.Original)
            {
                // 手册、石刻：中文大标题用宋体（Noto Serif SC），纸色字＋一道暗影，压在 3D 场景上也读得清
                text.AddThemeFontOverride("font", Fonts.DisplayBold);
                text.AddThemeFontSizeOverride("font_size", Palette.Scaled(48));
                text.AddThemeColorOverride("font_color", Palette.Text);
                text.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.75f));
                text.AddThemeConstantOverride("shadow_offset_y", 2);
                text.AddThemeConstantOverride("shadow_outline_size", 6);
            }
            title.AddChild(text);
        }
        // 卷首：手册、石刻皮肤在标题和菜单后面垫一块面板（深靛布／石板），原版照旧没有
        _plate = UiSkin.Active == UiSkin.Original ? null : new Panel { MouseFilter = MouseFilterEnum.Ignore, AnchorLeft = 0.5f, AnchorRight = 0.5f };
        if (_plate != null)
        {
            _plate.AddThemeStyleboxOverride("panel", PlateStyle());
            AddChild(_plate);
        }
        AddChild(title);
        float _logoAspect = 1991f / 2489f;
        // 新游戏/选项等面板：水平居中，最宽 1480，两侧至少留 80
        void CenterHost()
        {
            float vw = GetViewportRect().Size.X;
            if (_host == null || vw <= 0) return;
            float w = Math.Min(1480, vw - 160);
            float left = (vw - w) / 2;
            _host.OffsetLeft = left;
            _host.OffsetRight = -(vw - w - left);
            // 关闭按钮跟着面板右上角走（面板右缘再内缩 12px）
            if (_closeButton != null && IsInstanceValid(_closeButton))
            {
                _closeButton.OffsetRight = _host.OffsetRight - 12;
                _closeButton.OffsetLeft = _closeButton.OffsetRight - 30;
            }
        }

        void Fit()
        {
            CenterHost();
            float w = GetViewportRect().Size.X >= 1500 ? 600 : 420;
            float h = w * _logoAspect;
            // 水平居中，垂直在 30% 处（偏上）
            title.OffsetLeft = -w / 2; title.OffsetRight = w / 2;
            title.OffsetTop = -h / 2; title.OffsetBottom = h / 2;
            FitPlate(title);
            FitNews();
        }
        Resized += Fit;
        Callable.From(Fit).CallDeferred();


        // Right column, bottom: the menu list, pinned to the bottom-right corner.
        _menuColumn = new VBoxContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.55f, AnchorBottom = 0.55f,
            // 屏幕中间、Logo 下方
            OffsetLeft = -300, OffsetRight = 300, OffsetTop = 0, OffsetBottom = 430,
            Alignment = BoxContainer.AlignmentMode.Begin,
        };
        _menuColumn.AddThemeConstantOverride("separation", 0);
        AddChild(_menuColumn);
        _rows = Ui.VBox(2);
        // 铺满菜单列宽度，条目文字才能真正居中
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _menuColumn.AddChild(_rows);
        var group = new ButtonGroup { AllowUnpress = true };
        _latest = SafeLatestSave();
        _continue = Entry("continue", "Continue", _latest == null ? null : ContinueCaption(_latest), Continue, null);
        _continue.Visible = _latest != null;
        Entry("new", "New game", null, () => Open("new"), group);
        Entry("load", "Load game", null, () => Open("load"), group);
        Entry("multiplayer", "Multiplayer", null, () => Open("multiplayer"), group);
        Entry("editor", "Module editor", null, () => Open("editor"), group);
        Entry("convert", "Convert modules", null, () => Open("convert"), group);
        Entry("options", "Options", null, () => Open("options"), group);
        Entry("credits", "Credits", null, () => Open("credits"), group);
        Entry("quit", "Quit", null, () => GetTree().Quit(), null);

        column.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        // Right: the screen host.
        _host = new PanelContainer { AnchorLeft = 0, AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 160, OffsetRight = -160, OffsetTop = 64, OffsetBottom = -76, Visible = false };
        // 原版风格双线金色边框（9 宫格，线宽/间距参照 NWN 原版面板）
        var frameStyle = new StyleBoxTexture { Texture = Icons.Get("nwnframe", 256) };
        frameStyle.TextureMarginLeft = frameStyle.TextureMarginRight = 12;
        frameStyle.TextureMarginTop = frameStyle.TextureMarginBottom = 12;
        frameStyle.ContentMarginLeft = frameStyle.ContentMarginRight = 26;
        frameStyle.ContentMarginTop = frameStyle.ContentMarginBottom = 26;
        frameStyle.ModulateColor = new Color(0.80f, 0.68f, 0.42f);
        _host.AddThemeStyleboxOverride("panel", UiSkin.Active.FrameArt ? frameStyle : Styles.Window(26));
        AddChild(_host);

        // 面板右上角的关闭按钮（Esc 等效）
        _closeButton = IconButton.Create("close", "Close (Esc)", 30, 16, RequestCloseScreen);
        _closeButton.AnchorLeft = _closeButton.AnchorRight = 1;
        _closeButton.AnchorTop = _closeButton.AnchorBottom = 0;
        _closeButton.OffsetLeft = -108; _closeButton.OffsetRight = -78;
        _closeButton.OffsetTop = 76; _closeButton.OffsetBottom = 106;
        _closeButton.Visible = false;
        // 悬停：图标转金色 + 一层淡淡的圆底，白图标直接提亮是看不出来的
        _closeButton.AddThemeColorOverride("icon_normal_color", Palette.TextSecondary);
        _closeButton.AddThemeColorOverride("icon_hover_color", Palette.AccentBright);
        _closeButton.AddThemeColorOverride("icon_pressed_color", Palette.AccentBright);
        _closeButton.AddThemeColorOverride("icon_hover_pressed_color", Palette.AccentBright);
        _closeButton.AddThemeStyleboxOverride("hover", Styles.Box(new Color(1f, 0.92f, 0.75f, 0.12f), 15, null, 0, 7, 7));
        _closeButton.AddThemeStyleboxOverride("pressed", Styles.Box(Palette.Accent with { A = 0.22f }, 15, null, 0, 7, 7));
        _closeButton.AddThemeStyleboxOverride("hover_pressed", Styles.Box(Palette.Accent with { A = 0.22f }, 15, null, 0, 7, 7));
        AddChild(_closeButton);
        CenterHost();

        // 直接接在菜单下面：键位提示 → 场景名 → 版本，整体跟着菜单居中
        _menuColumn.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

        var hints = FrontEndUi.KeyHints(("↑ ↓", "Navigate"), ("Enter", "Select"), ("Esc", "Back"));
        hints.Alignment = BoxContainer.AlignmentMode.Center;
        hints.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _menuColumn.AddChild(hints);
        if (_plate != null) { _rulesBadge = RulesBadge(); AddChild(_rulesBadge); }
        else _menuColumn.AddChild(RulesBadge());
        _menuColumn.VisibilityChanged += () => { if (_plate != null) _plate.Visible = _menuColumn.Visible; if (_rulesBadge != null) _rulesBadge.Visible = _menuColumn.Visible; };
        _menuColumn.Resized += () => FitPlate(title);

        _sceneCaption = Ui.Text(VersionLine, Ui.TextStyle.Caption, Palette.TextMuted);
        // Bottom-left corner, not under the menu: with a logo and a Continue entry the column reaches the screen's edge.
        _sceneCaption.AnchorTop = _sceneCaption.AnchorBottom = 1;
        _sceneCaption.OffsetLeft = 18; _sceneCaption.OffsetTop = -30; _sceneCaption.OffsetBottom = -10;
        AddChild(_sceneCaption);
        AddChild(SkinPicker());

        // 左侧：更新日志与联系方式（可收合，每次启动默认打开）
        _news = new NewsScroll { AnchorTop = 0.08f, AnchorBottom = 1, OffsetLeft = 24, OffsetRight = 24 + 400, OffsetBottom = -44 };
        AddChild(_news);
        FitNews();



        // Fade in from black; the menu entries appear one after another.
        _fade = new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_fade);
        var tw = CreateTween();
        tw.TweenProperty(_fade, "color:a", 0f, 0.9).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        int i = 0;
        foreach (var row in _rows.GetChildren().OfType<Control>())
        {
            row.Modulate = row.Modulate with { A = 0 };
            var t = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            t.TweenProperty(row, "modulate:a", 1f, 0.35).SetDelay(0.25 + i * 0.05);
            i++;
        }
        Callable.From(() => (_continue is { Visible: true } ? _continue : _entries["new"]).GrabFocus()).CallDeferred();

        // The start-up popups, added last so they are over the menu for the mouse and the keys too. What this release
        // brought comes first (it is on top). --show-pack-prompt(-missing), --show-release-notes: show anyway, for screenshots.
        var userArgs = OS.GetCmdlineUserArgs();
        FrontEnd.AssetPackPrompt.ShowOnce(this, Paths, force: userArgs.Any(a => a.StartsWith("--show-pack-prompt")),
            allMissing: userArgs.Contains("--show-pack-prompt-missing"));
        FrontEnd.ReleaseNotesPrompt.ShowOnce(this, force: userArgs.Contains("--show-release-notes"));
    }

    Panel? _plate;

    /// <summary>The title plate behind the title and the menu (handbook: deep blue cloth with a red rule; stone: a slab).</summary>
    static StyleBox PlateStyle()
    {
        if (UiSkin.Active == UiSkin.Stone)
        {
            var stone = StoneFrame.Box(0);
            stone.ModulateColor = new Color(1, 1, 1, 0.9f);
            return stone;
        }
        var box = Styles.Box(Palette.Bg1 with { A = 0.86f }, 2, Palette.Secondary, 1, 0, 0, shadow: 26, shadowAlpha: 0.55f);
        box.BorderColor = Palette.Accent;
        box.BorderWidthTop = box.BorderWidthBottom = 3;
        box.BorderWidthLeft = box.BorderWidthRight = 1;
        return box;
    }

    Label? _titleText;
    Control? _rulesBadge;

    /// <summary>
    /// Spans the plate from just above the title text to below the menu, centred and wide enough for the title.
    /// The rules badge sits under the title, inside the plate (the menu's bottom can run off short screens).
    /// </summary>
    void FitPlate(Control title)
    {
        if (_plate == null || _menuColumn == null) return;
        float vw = GetViewportRect().Size.X;
        float w = vw >= 1500 ? 720 : 600;
        if (_titleText != null)
        {
            // A smaller title below 1500 wide, so the plate leaves the changelog its room.
            int size = Palette.Scaled(vw >= 1500 ? 48 : 40);
            _titleText.AddThemeFontSizeOverride("font_size", size);
            // Measured from the font: the label's minimum size still has the old font size until the next frame.
            float textW = _titleText.GetThemeFont("font").GetStringSize(_titleText.Text, HorizontalAlignment.Left, -1, size).X;
            w = Math.Max(w, textW + 80);
        }
        w = Math.Min(w, vw - 48);
        _plate.OffsetLeft = -w / 2; _plate.OffsetRight = w / 2;
        var t = title.GetRect();
        float textH = _titleText?.GetCombinedMinimumSize().Y ?? t.Size.Y;
        float top = t.GetCenter().Y - textH / 2 - 28;
        var m = _menuColumn.GetRect();
        _plate.Position = _plate.Position with { Y = top };
        _plate.Size = _plate.Size with { Y = Math.Max(120, m.End.Y + 18 - top) };
        if (_rulesBadge != null)
        {
            var size = _rulesBadge.GetCombinedMinimumSize();
            _rulesBadge.Size = new Vector2(w, size.Y);
            _rulesBadge.Position = new Vector2((vw - w) / 2, t.GetCenter().Y + textH / 2 + 6);
            _rulesBadge.Visible = _plate.Visible;
        }
        FitNews();
    }

    /// <summary>
    /// The interface skin, bottom right: the same setting as Options → Interface, but the menu redraws in the new skin at once.
    /// </summary>
    Control SkinPicker()
    {
        var row = Ui.HBox(8);
        row.AnchorLeft = row.AnchorRight = 1;
        row.AnchorTop = row.AnchorBottom = 1;
        row.GrowHorizontal = GrowDirection.Begin;
        row.GrowVertical = GrowDirection.Begin;
        row.OffsetRight = -18; row.OffsetBottom = -12;
        row.Alignment = BoxContainer.AlignmentMode.End;
        var label = Ui.Text(UiLanguage.T("Interface skin"), Ui.TextStyle.Caption, Palette.TextSecondary);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(label);
        var pick = new OptionButton { FocusMode = FocusModeEnum.None, Disabled = Settings.Locked, Name = "SkinPicker" };
        foreach (var skin in UiSkin.All) pick.AddItem(UiLanguage.T(skin.Name));
        pick.Selected = UiSkin.All.ToList().IndexOf(UiSkin.Active);
        pick.AddThemeColorOverride("font_color", Palette.Text);
        pick.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        pick.ItemSelected += i =>
        {
            var chosen = UiSkin.All[(int)i];
            if (chosen == UiSkin.Active) return;
            Settings.Update(s => s.Interface.Skin = chosen.Id);
            Callable.From(() => Restyle?.Invoke()).CallDeferred();
        };
        row.AddChild(pick);
        return row;
    }

    /// <summary>
    /// The rules a new game starts with (the character selection screen changes them): a red d20 and the rules' name.
    /// The d20 is the handbook skin's one strong mark; the other skins show it in their accent.
    /// </summary>
    Control RulesBadge()
    {
        var row = Ui.HBox(6);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.MouseFilter = MouseFilterEnum.Pass;
        string accent = Palette.Hex(Palette.Accent);
        var d20 = new TextureRect
        {
            Texture = GameTheme.Svg($"<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><path d='M8 1l6.5 3.75v6.5L8 15l-6.5-3.75v-6.5z' fill='{accent}'/><path d='M8 1L4 9h8zM4 9l4 6 4-6M1.5 4.75L4 9M14.5 4.75L12 9' stroke='#00000066' stroke-width='0.8' fill='none'/></svg>", 16),
            StretchMode = TextureRect.StretchModeEnum.KeepCentered, MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(d20);
        bool classic = Settings.Current.Gameplay.ClassicRules;
        var label = Ui.Text(UiLanguage.F("New games: {0}", UiLanguage.T(classic ? "Classic rules" : "Tabletop rules (D&D 3.5)")), Ui.TextStyle.Caption, Palette.TextSecondary);
        row.AddChild(label);
        row.TooltipText = UiLanguage.T("The rules a new single-player game starts with. Change them on the character selection screen.");
        Settings.Changed += Refresh;
        row.TreeExiting += () => Settings.Changed -= Refresh;
        void Refresh(GameSettings s) => label.Text = UiLanguage.F("New games: {0}", UiLanguage.T(s.Gameplay.ClassicRules ? "Classic rules" : "Tabletop rules (D&D 3.5)"));
        return row;
    }

    /// <summary>The changelog scroll takes the room left of the menu, and hides when there is too little or a screen is open.</summary>
    void FitNews()
    {
        if (_news == null) return;
        float half = _plate != null ? Math.Max(300, -_plate.OffsetLeft) : 300;
        float room = GetViewportRect().Size.X / 2 - half - 24 - 16;
        _news.OffsetRight = _news.OffsetLeft + Math.Min(400, room);
        _news.Visible = room >= 220 && _screen == null;
    }

    /// <summary>The changelog and contact scroll (captures, tests).</summary>
    public NewsScroll News => _news;

    static Control Tracked(Label l, int spacing)
    {
        // Letter-spaced small caps: a font variation with extra glyph spacing.
        l.AddThemeFontOverride("font", new FontVariation { BaseFont = Fonts.UiMedium, SpacingGlyph = spacing });
        return l;
    }

    MenuEntry Entry(string id, string title, string? caption, Action pressed, ButtonGroup? group)
    {
        var e = MenuEntry.Create(title, caption, pressed, align: HorizontalAlignment.Center);   // 靠右，向左延伸
        if (group != null) { e.ToggleMode = true; e.ButtonGroup = group; }
        _rows.AddChild(e);
        _entries[id] = e;
        return e;
    }

    /// <summary>Backdrop scenes from the official campaign (used when installed), in order of preference.</summary>
    public static readonly (string Id, string Name, string Module, string Area, bool Night)[] Scenes =
    {
        ("city-night", "Neverwinter by night", "Chapter1.nwm", "map_m1q1a", true),
        ("city", "Neverwinter, City Core", "Chapter1.nwm", "map_m1q1a", false),
        ("hilltop", "Hilltop foothills", "XP1-Chapter 1.nwm", "q1rural", false),
        ("waterdeep", "Waterdeep docks", "XP2_Chapter1.nwm", "waterdeep", true),
        ("eastroad", "The East Road", "Chapter2.nwm", "east_road", false),
    };

    /// <summary>The module file and area for a scene setting ("" default, "module", "none", or a scene id); null for none.</summary>
    public static (string Module, string Area, bool Night)? ResolveScene(string setting, LocalConfig config, GamePaths paths)
    {
        if (setting == "none") return null;
        if (setting == "module") return config.Module.Length > 0 ? (config.Module, "", false) : null;
        var campaign = System.IO.Path.Combine(paths.GameRoot, "data", "nwm");
        foreach (var s in Scenes.Where(s => setting.Length == 0 || s.Id == setting))
        {
            var file = System.IO.Path.Combine(campaign, s.Module);
            if (System.IO.File.Exists(file)) return (file, s.Area, s.Night);
        }
        return config.Module.Length > 0 ? (config.Module, "", false) : null;
    }

    bool _musicLoaded;

    public override void _Process(double delta)
    {
        if (_musicLoaded || _music == null) return;
        if (FrontEndContent.Base is not { } content) return;
        _musicLoaded = true;
        _music.Stream = content.Audio.GetLooping("mus_theme_main")
            ?? content.Audio.GetLooping("mus_theme_nwn");
        if (_music.Stream != null) _music.Play();
    }

    void StartStage()
    {
        string module, area;
        bool night = false;
        if (Scene is { Length: > 0 } scene)
        {
            // --menu-scene "module|area[|night]"
            var parts = scene.Split('|');
            module = parts[0];
            area = parts.Length > 1 ? parts[1] : "";
            night = parts.Length > 2 && parts[2] == "night";
        }
        else if (ResolveScene(Settings.Current.Interface.MenuScene, Config, Paths) is { } chosen) (module, area, night) = chosen;
        else return;
        if (module.Length == 0 || (!System.IO.File.Exists(module) && !System.IO.Directory.Exists(module))) return;
        var stage = new MenuStage();
        _stage = stage;
        AddChild(stage);
        stage.Ready_ += ok =>
        {
            if (!ok || !IsInstanceValid(this)) return;
            // 场景名与版本同一行，中间用 · 分隔
        string areaName = stage.AreaName.Length > 0 ? NwnText.Strip(stage.AreaName) : "";
        _sceneCaption.Text = areaName.Length > 0 ? $"{areaName} · {VersionLine}" : VersionLine;
            // Cross-fade from smoke to the scene.
            var tw = CreateTween();
            tw.TweenMethod(Callable.From<float>(v => { _atmosphere.Smoke = v; _atmosphere.Refresh(); }), 1f, 0f, 1.6).SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
        };
        stage.Load(Paths, module, area.Length > 0 ? area : null, night);
    }

    /// <summary>True once the 3D backdrop is showing (captures wait for it).</summary>
    public bool StageReady => _atmosphere.Smoke < 0.01f || _stage == null;

    // ------------------------------------------------------------------ continue

    SaveEntry? SafeLatestSave()
    {
        try { return LoadGameScreen.ReadSaves(_paths.SavesDir).OrderByDescending(s => s.SavedAt).FirstOrDefault(); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }

    static string ContinueCaption(SaveEntry s)
    {
        string name = s.Name switch { "Quick Save" or "Quicksave" => UiLanguage.T("Quick save"), "Auto Save" => UiLanguage.T("Auto save"), _ => s.Name };
        return string.Join(" · ", new[] { name, s.Area, Ago(s.SavedAt) }.Where(x => x.Length > 0));
    }

    /// <summary>How long ago, in words; the date after a month.</summary>
    static string Ago(DateTime when)
    {
        var d = DateTime.Now - when;
        if (d.TotalMinutes < 1) return UiLanguage.T("Just now");
        if (d.TotalHours < 1) return UiLanguage.F("{0} min ago", (int)d.TotalMinutes);
        if (d.TotalDays < 1) return UiLanguage.F("{0} h ago", (int)d.TotalHours);
        if (d.TotalDays < 2) return UiLanguage.T("Yesterday");
        if (d.TotalDays < 30) return UiLanguage.F("{0} days ago", (int)d.TotalDays);
        return when.ToString("yyyy-MM-dd");
    }

    /// <summary>Continues the latest save (the Continue entry; scripted captures).</summary>
    public void Continue()
    {
        if (_latest != null) LoadSave(_latest);
    }

    /// <summary>Loads a save (its module found by path, else by name), or says the module is missing.</summary>
    public void LoadSave(SaveEntry s)
    {
        var module = ResolveModule(s);
        if (module == null)
        {
            Dialogs.Confirm(this, "Module not found", $"The module this game was saved in ({(s.Module.Length > 0 ? s.Module : "unknown")}) is not in your modules folder or the campaign.", "OK", () => { }, cancel: "Close");
            return;
        }
        StartModule(new() { ["module"] = module, ["load"] = s.Folder });
    }

    /// <summary>
    /// Starts a module or save, asking first when haks or the TLK the module needs aren't installed: without them
    /// creatures, items and areas look wrong and their numbers (size, armour class, ...) come out wrong too.
    /// </summary>
    void StartModule(Dictionary<string, string> choice)
    {
        // A damaged hak or texture pack (a copy that didn't finish) stops the load, unless the player, told which files and
        // what goes wrong without them, chooses to go in anyway: then those files are left out.
        var damaged = ResMan.DamagedContent(Paths, choice["module"]);
        if (damaged.Count == 0) { StartIfInstalled(choice); return; }
        string list = string.Join("\n", damaged.Select(d => "• " + System.IO.Path.GetFileName(d.Path) + "\n   " + UiLanguage.T(d.Kind switch
        {
            ResMan.DamagedKind.ModuleHak => "A hak of this module: creatures, items and areas can look wrong and have wrong numbers. Don't keep a save made this way.",
            ResMan.DamagedKind.PatchHak => "A patch hak (userpatch.ini): what it changes won't be there.",
            _ => "A texture pack of the game: textures, tiles or the interface can be missing or white. Verify the game files in Steam to repair it.",
        })));
        Dialogs.Confirm(this, UiLanguage.T("Damaged files"),
            UiLanguage.F("These files are damaged (a copy or download that didn't finish) and can't be read:\n{0}\n\nThe game can start without them, but you may run into the problems above. Go in anyway?", list),
            UiLanguage.T("Play anyway"), () =>
            {
                foreach (var d in damaged) ResMan.GoWithout.Add(d.Path);
                StartIfInstalled(choice);
            }, danger: true);
    }

    void StartIfInstalled(Dictionary<string, string> choice)
    {
        var missing = ResMan.MissingContent(Paths, choice["module"]);
        if (missing.Count == 0) { Start?.Invoke(choice); return; }
        const int shown = 8;
        string names = string.Join(", ", missing.Take(shown));
        if (missing.Count > shown) names = UiLanguage.F("{0} and {1} more", names, missing.Count - shown);
        Dialogs.Confirm(this, UiLanguage.T("Missing files"),
            UiLanguage.F("This module needs {0} hak or tlk files that aren't installed:\n{1}\n\nWithout them, creatures, items and areas can look wrong and have wrong numbers. Don't keep a save made this way.", missing.Count, names),
            UiLanguage.T("Play anyway"), () => Start?.Invoke(choice), danger: true);
    }

    /// <summary>The module a save belongs to: the stored path when it is in a module folder, else a module whose name matches.</summary>
    string? ResolveModule(SaveEntry s)
    {
        if (Paths.IsModulePath(s.ModulePath) && (System.IO.File.Exists(s.ModulePath) || System.IO.Directory.Exists(s.ModulePath))) return s.ModulePath;
        var talk = FrontEndContent.BaseTalk(Paths);
        foreach (var m in FrontEndContent.FindModules(Paths))
        {
            FrontEndContent.Describe(m, Paths, talk);
            if (m.Name.Equals(s.Module, StringComparison.OrdinalIgnoreCase)) return m.Path;
        }
        return null;
    }

    // ------------------------------------------------------------------ screens

    /// <summary>Opens the module browser (scripted captures).</summary>
    public void ShowModules() => Open("new");

    /// <summary>Opens a screen by id: new, load, multiplayer, options, credits.</summary>
    public void Open(string id)
    {
        if (_screenId == id && _screen != null) { RequestCloseScreen(); return; }
        if (_screen is OptionsHost { View: { } options } && options.IsInsideTree())
        {
            // Leaving options with unapplied changes asks first.
            string next = id;
            options.Done = () => { _screenId = ""; ReplaceScreen(next); };
            options.RequestClose();
            return;
        }
        ReplaceScreen(id);
    }

    void ReplaceScreen(string id)
    {
        _screen?.QueueFree();
        _screen = null;
        Control screen = id switch
        {
            "new" => new ModuleBrowser { Paths = _paths, OfferPack = true, Play = m => StartModule(Settings.Current.Gameplay.StartAsDm ? new() { ["module"] = m.Path, ["dm"] = "true" } : new() { ["module"] = m.Path }) },
            "editor" => new ModuleBrowser { Paths = _paths, PlayText = "Edit", Heading = ("Module editor", "Choose a module to edit", "The game's own modules open to look at only; yours can be changed and saved"), Play = m => Start?.Invoke(new() { ["editor"] = m.Path }) },
            "load" => new LoadGameScreen { Paths = _paths, Load = LoadSave },
            "multiplayer" => new MultiplayerScreen { Join = args => Start?.Invoke(args) },
            "convert" => new ConvertScreen { Paths = _paths },
            "options" => OptionsScreen(),
            "credits" => CreditsScreen(),
            _ => new Control(),
        };
        _screenId = id;
        _screen = screen;
        _host.AddChild(screen);
        if (!_host.Visible)
        {
            _host.Visible = true;
            FrontEndUi.Reveal(_host, 24, 0, 0.24);
        }
        else FrontEndUi.FadeIn(screen, 0.2);
        foreach (var (key, e) in _entries) e.SetActive(key == id);
        _menuColumn.Visible = false;               // the screen takes the right side
        _news.Visible = false;
        _closeButton.Visible = true;
    }

    Control OptionsScreen()
    {
        var col = Ui.VBox(Palette.Space4);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(FrontEndUi.Header("Settings", "Options"));
        var view = new OptionsView { Done = CloseScreen };
        col.AddChild(view);
        return new OptionsHost(col, view);
    }

    static Control CreditsScreen()
    {
        var col = Ui.VBox(Palette.Space4);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(FrontEndUi.Header("About", "Credits"));
        col.AddChild(new CreditsView());
        return col;
    }

    void RequestCloseScreen()
    {
        if (_screen is OptionsHost { View: var v }) { v.Done = CloseScreen; v.RequestClose(); }
        else CloseScreen();
    }

    void CloseScreen()
    {
        if (_screen == null) return;
        var screen = _screen;
        string id = _screenId;
        _screen = null;
        _screenId = "";
        foreach (var e in _entries.Values) e.SetActive(false);
        var tw = _host.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tw.TweenProperty(_host, "modulate:a", 0f, 0.14);
        tw.TweenCallback(Callable.From(() =>
        {
            screen.QueueFree();
            if (_screen == null) { _host.Visible = false; _menuColumn.Visible = true; _closeButton.Visible = false; FitNews(); }
            _host.Modulate = Colors.White;
        }));
        (_entries.GetValueOrDefault(id) ?? _entries["new"]).GrabFocus();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _screen != null)
        {
            RequestCloseScreen();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>The options screen, so leaving it can ask the view about unapplied changes.</summary>
    sealed partial class OptionsHost : MarginContainer
    {
        public OptionsView View = null!;
        public OptionsHost() { }
        public OptionsHost(Control content, OptionsView view)
        {
            View = view;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(content);
        }
    }

    /// <summary>The screen shown (captures).</summary>
    public Control? Screen => _screen;
}
