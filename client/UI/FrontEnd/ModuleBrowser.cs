using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// New Game: the playable modules as cards (loading-screen art, name, where it comes from), and the
/// selected one in detail: large art, facts (haks, size, areas), its description and Play.
/// </summary>
public partial class ModuleBrowser : VBoxContainer
{
    public required GamePathsHolder Paths;
    public Action<FrontEndContent.ModuleInfo>? Play;
    /// <summary>What the button that takes the chosen module says; the module editor's list says Edit.</summary>
    public string PlayText = "Play";
    /// <summary>The page header, for a host that lists modules for something other than playing.</summary>
    public (string Section, string Title, string Caption) Heading = ("New game", "Choose an adventure", "Modules from your modules folder and the official campaign");

    readonly List<FrontEndContent.ModuleInfo> _modules = new();
    readonly List<(FrontEndContent.ModuleInfo Module, PanelContainer Card, TextureRect Thumb, Label Name, Label Caption)> _cards = new();
    FrontEndContent.ModuleInfo? _selected;
    VBoxContainer _list = null!;
    Control _hero = null!;
    TextureRect _heroImage = null!;
    Label _title = null!, _description = null!;
    HBoxContainer _chips = null!;
    Button _play = null!;
    LineEdit _filter = null!;
    Button _sortButton = null!;
    const string SortPath = "user://module-sort.txt";
    /// <summary>How the local modules are listed: by name or by when they were last updated (newest first). Remembered.</summary>
    bool _byUpdated = Godot.FileAccess.FileExists(SortPath) && Godot.FileAccess.GetFileAsString(SortPath).Trim() == "updated";
    bool _sortedAfterRead;

    string SortLabel => _byUpdated ? UiLanguage.T("Sort: updated") : UiLanguage.T("Sort: name");

    /// <summary>The local modules in the chosen order (the folders they sit in stay by name).</summary>
    IEnumerable<FrontEndContent.ModuleInfo> Ordered(IEnumerable<FrontEndContent.ModuleInfo> list) =>
        _byUpdated ? list.OrderByDescending(m => m.Modified).ThenBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase)
                   : list.OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase);
    readonly Dictionary<string, Texture2D?> _art = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Texture2D?> _covers = new(StringComparer.OrdinalIgnoreCase);
    FrontEndContent.CampaignRepo? _repo;
    /// <summary>Which groups are open, so rebuilding the list (e.g. after starring) keeps them open.</summary>
    readonly Dictionary<string, bool> _foldOpen = new();

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", Palette.Space4);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var head = Ui.HBox(Palette.Space4);
        var title = FrontEndUi.Header(Heading.Section, Heading.Title, Heading.Caption);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        _filter = new LineEdit { PlaceholderText = "Search modules", CustomMinimumSize = new Vector2(240, 36), SizeFlagsVertical = SizeFlags.ShrinkEnd, ClearButtonEnabled = true };
        _filter.RightIcon = Icons.Get("search", 18);
        _filter.TextChanged += _ => Filter();
        head.AddChild(_filter);
        _sortButton = Ui.Button(SortLabel, () =>
        {
            _byUpdated = !_byUpdated;
            using (var f = Godot.FileAccess.Open(SortPath, Godot.FileAccess.ModeFlags.Write)) f?.StoreString(_byUpdated ? "updated" : "name");
            _sortButton.Text = SortLabel;
            Rebuild();
        });
        _sortButton.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _sortButton.CustomMinimumSize = new Vector2(0, 36);
        head.AddChild(_sortButton);
        AddChild(head);

        var split = Ui.HBox(Palette.Space5);
        split.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(split);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(330, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.85f, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space2);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var listPad = Ui.Pad(_list, 0, 0, 10, 0);
        listPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(listPad);
        split.AddChild(scroll);

        // Detail pane.
        var detail = Ui.VBox(Palette.Space3);
        detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detail.SizeFlagsStretchRatio = 1.15f;
        split.AddChild(detail);
        var heroFrame = new PanelContainer { CustomMinimumSize = new Vector2(0, 250), ClipContents = true };
        heroFrame.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.Radius, Palette.LineStrong, 1, 0));
        _hero = FrontEndUi.CoverImage(null, 0.9f);
        heroFrame.AddChild(_hero);
        _heroImage = _hero.GetNode<TextureRect>("Image");
        var heroText = Ui.VBox(4);
        heroText.AnchorTop = 1; heroText.AnchorBottom = 1; heroText.AnchorRight = 1;
        heroText.OffsetLeft = 20; heroText.OffsetRight = -20; heroText.OffsetTop = -86; heroText.OffsetBottom = -16;
        heroText.Alignment = AlignmentMode.End;
        heroText.MouseFilter = MouseFilterEnum.Ignore;
        _hero.AddChild(heroText);
        _title = Ui.Text("", Ui.TextStyle.Heading, Palette.Text, 30);
        _title.ClipText = true;
        _title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        _title.AddThemeConstantOverride("shadow_outline_size", 6);
        heroText.AddChild(_title);
        _chips = Ui.HBox(6);
        heroText.AddChild(_chips);


        var descScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _description = Ui.Text("", Ui.TextStyle.Reading, Palette.TextSecondary, 18);
        _description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _description.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var descPad = Ui.Pad(_description, 2, 0, 12, 0);
        descPad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        descScroll.AddChild(descPad);

        // 右半部分的整体边框（不含搜索框与开始游戏按钮）
        var detailFrame = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        detailFrame.AddThemeStyleboxOverride("panel", Styles.NwnFrameBox(padX: 10, padY: 10));
        var detailColumn = Ui.VBox(Palette.Space3);
        detailColumn.SizeFlagsVertical = SizeFlags.ExpandFill;
        detailColumn.AddChild(heroFrame);
        detailColumn.AddChild(descScroll);
        detailFrame.AddChild(detailColumn);
        detail.AddChild(detailFrame);

        var actions = Ui.HBox(Palette.Space2);
        actions.Alignment = AlignmentMode.End;
        detail.AddChild(actions);
        AddPackChoice(actions);
        AddDmChoice(actions);
        _play = Ui.Primary(PlayText, () => { if (_selected != null) Launch(_selected); });
        _play.CustomMinimumSize = new Vector2(200, 46);
        Styles.NwnButtonFrame(_play, primary: true);
        _play.AddThemeFontSizeOverride("font_size", Palette.FontLarge);
        _play.FocusMode = FocusModeEnum.All;
        actions.AddChild(_play);

        foreach (var m in FrontEndContent.FindModules(Paths.Paths)) _modules.Add(m);
        _repo = FrontEndContent.LoadCampaignRepo(Paths.Paths);
        BuildCards();
        if (_modules.Count == 0) _description.Text = "No modules found. Put modules (.mod files or module folders) in your Neverwinter Nights modules folder.";
        _ = DescribeAll();
        NwSyncStart();
    }

    /// <summary>Cover art from the official repository (absolute path), cached.</summary>
    Texture2D? Cover(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_covers.TryGetValue(path, out var cached)) return cached;
        Texture2D? tex = null;
        var img = new Image();
        if (img.Load(path) == Error.Ok) tex = ImageTexture.CreateFromImage(img);
        _covers[path] = tex;
        return tex;
    }

    /// <summary>官方库里的战役名映射（原文是“哀泣之死”，界面上叫“无冬之夜”）。</summary>
    static string CampaignName(string name) => name switch
    {
        "哀泣之死" => UiLanguage.T("Neverwinter Nights"),
        _ => name,
    };

    string? AssetPath(string rel) =>
        rel.Length == 0 ? null : System.IO.Path.Combine(Paths.Paths.GameRoot, "data", "nwm", rel.Replace('/', System.IO.Path.DirectorySeparatorChar));

    static bool IsTutorial(FrontEndContent.ModuleInfo m) =>
        m.FileName.Equals("OW_Academy", StringComparison.OrdinalIgnoreCase);

    void BuildCards()
    {
        var (normal, hover, selected) = FrontEndUi.CardStyles(8);

        void AddCard(FrontEndContent.ModuleInfo m, Container into)
        {
            var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, FocusMode = FocusModeEnum.All };
            card.AddThemeStyleboxOverride("panel", normal);
            var row = Ui.HBox(Palette.Space3);
            row.MouseFilter = MouseFilterEnum.Ignore;
            card.AddChild(row);
            var thumbFrame = new PanelContainer { CustomMinimumSize = new Vector2(104, 60), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            thumbFrame.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, 6, Palette.Line, 1, 0));
            var thumb = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
            // A glyph until the art arrives (the art covers it).
            if (Cover(m.CoverPath) is { } cover)
                thumb.Texture = cover;
            else if (m.IconName != null)
            {
                thumb.Texture = Icons.Get(m.IconName, 256);
                thumb.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            }
            thumbFrame.AddChild(new CenterContainer { MouseFilter = MouseFilterEnum.Ignore });
            thumbFrame.GetChild(0).AddChild(Icons.Rect(m.Official ? "book" : "map", 22, Palette.TextMuted with { A = 0.6f }));
            thumbFrame.AddChild(thumb);
            row.AddChild(thumbFrame);
            var text = Ui.VBox(2);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.Alignment = AlignmentMode.Center;
            text.MouseFilter = MouseFilterEnum.Ignore;
            string cardName = m.DisplayTitle ?? (m.Official ? ChapterLabel(m) : m.FileName);
            if (!m.Official && ModuleFavorites.Has(m.Path)) cardName = "★ " + cardName;
            var name = Ui.Text(cardName, Ui.TextStyle.Strong, Palette.Text, 16);
            name.ClipText = true;
            text.AddChild(name);
            bool tutor = !m.Official && IsTutorial(m);
            var caption = Ui.Text(
                tutor ? "Tutorial module (OW_Academy)"
                : m.NwSyncChinese ? "NWSync · Chinese version on this computer"
                : m.NwSyncManifest != null ? (NwPending(m) ? "NWSync · not downloaded" : "NWSync · downloaded")
                : m.Synthetic ? "Campaign · all chapters"
                : m.Official ? "Official chapter"
                : System.IO.Directory.Exists(m.Path) ? "Module folder" : "Module file",
                Ui.TextStyle.Caption, tutor ? Palette.AccentBright : Palette.TextMuted);
            caption.ClipText = true;
            text.AddChild(caption);
            row.AddChild(text);
            var module = m;
            card.MouseEntered += () => { if (_selected != module) card.AddThemeStyleboxOverride("panel", hover); };
            card.MouseExited += () => { if (_selected != module) card.AddThemeStyleboxOverride("panel", normal); };
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb)
                {
                    Select(module);
                    if (mb.DoubleClick) Launch(module);
                }
                else if (e.IsActionPressed("ui_accept")) Launch(module);
            };
            card.FocusEntered += () => Select(module);
            if (!m.Official && m.Path.Length > 0)
                card.GuiInput += e =>
                {
                    if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                    {
                        ModuleFavorites.Toggle(module.Path);
                        Rebuild();
                        card.AcceptEvent();
                    }
                };
            into.AddChild(card);
            _cards.Add((m, card, thumb, name, caption));
        }

        // 官方战役按 原版 (Prelude/Chapter…) → 古城阴影 (XP1) → 幽城魔影 (XP2) 置顶
        static string ChapterLabel(FrontEndContent.ModuleInfo m) => m.FileName switch
        {
            "Prelude" => UiLanguage.T("Prologue"),
            "Chapter1" => UiLanguage.T("Chapter 1"),
            "Chapter1E" => UiLanguage.T("Chapter 1 epilogue"),
            "Chapter2" => UiLanguage.T("Chapter 2"),
            "Chapter2E" => UiLanguage.T("Chapter 2 epilogue"),
            "Chapter3" => UiLanguage.T("Chapter 3"),
            "Chapter4" => UiLanguage.T("Chapter 4"),
            "XP1-Interlude" => UiLanguage.T("Interlude"),
            "XP1-Chapter 1" => UiLanguage.T("Chapter 1"),
            "XP1-Chapter 2" => UiLanguage.T("Chapter 2"),
            "XP2_Chapter1" => UiLanguage.T("Chapter 1"),
            "XP2_Chapter2" => UiLanguage.T("Chapter 2"),
            "XP2_Chapter3" => UiLanguage.T("Chapter 3"),
            _ => m.FileName,
        };

        // 官方战役只认原版的三部曲：Prelude/Chapter 属 OC，XP1/XP2 是资料片，其余官方模组单列
        static string CampaignOf(FrontEndContent.ModuleInfo m)
        {
            var n = m.FileName;
            if (n.StartsWith("XP1", StringComparison.OrdinalIgnoreCase)) return "xp1";
            if (n.StartsWith("XP2", StringComparison.OrdinalIgnoreCase)) return "xp2";
            if (n.StartsWith("Prelude", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Chapter", StringComparison.OrdinalIgnoreCase)) return "oc";
            return "premium";
        }

        var official = _modules.Where(m => m.Official).ToList();
        // The NWSync library's module files show in the library, not under the local modules.
        var custom = _modules.Where(m => !m.Official && !IsNwSyncFile(m)).ToList();

        // The tutorial module sits above everything, outside the folded "Local modules", with a line pointing at
        // it. Its file and module name stay plain ASCII (other names have failed to save), so the title is ours.
        var tutorial = custom.FirstOrDefault(IsTutorial);
        if (tutorial != null)
        {
            custom.Remove(tutorial);
            tutorial.DisplayTitle = UiLanguage.T("★ Start here: tutorial and test grounds");
            tutorial.DisplayDesc = UiLanguage.T("New here? Play this module first: a tutorial, practice dummies, a casting range, an arena and test areas.\n\nIt needs the 3rd-edition class and race expansion (Feitian 507) and PRC8.");
            var hint = Ui.Text(UiLanguage.T("▼ First time playing? Click this one first!"), Ui.TextStyle.Strong, Palette.AccentBright, 19);
            _list.AddChild(hint);
            AddCard(tutorial, _list);
            _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        }

        // 折叠标题
        Button Fold(string key, string title, VBoxContainer body, int fontSize, bool framed = false, bool openByDefault = false)
        {
            bool open = _foldOpen.TryGetValue(key, out var saved) ? saved : openByDefault;
            body.Visible = open;
            var head = Ui.Button((open ? "▾ " : "▸ ") + title, () => { }, "GhostButton");
            head.Alignment = HorizontalAlignment.Left;
            head.AddThemeFontSizeOverride("font_size", fontSize);
            if (framed)
            {
                // 一级标题：套与窗口同款的双线金框
                foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                    head.AddThemeStyleboxOverride(state, Styles.NwnFrameBox(padX: 16, padY: 8));
            }
            head.Pressed += () =>
            {
                body.Visible = !body.Visible;
                _foldOpen[key] = body.Visible;
                head.Text = (body.Visible ? "▾ " : "▸ ") + title;
            };
            return head;
        }

        var byFile = official.ToDictionary(m => m.FileName, m => m, StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 一个战役：二级标题按钮 + 三级章节
        static string IdOf(FrontEndContent.CampaignRepo repo, string uuid) =>
            repo.Modules.FirstOrDefault(x => x.Uuid == uuid)?.Identifier ?? "";

        static bool IsClassicCampaign(FrontEndContent.CampaignRepo repo, FrontEndContent.CampaignRepo.Campaign camp)
        {
            foreach (var id in camp.Modules)
            {
                var ident = IdOf(repo, id);
                if (ident.StartsWith("Prelude", StringComparison.OrdinalIgnoreCase)
                    || ident.StartsWith("Chapter", StringComparison.OrdinalIgnoreCase)
                    || ident.StartsWith("XP1", StringComparison.OrdinalIgnoreCase)
                    || ident.StartsWith("XP2", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        void CampaignGroup(FrontEndContent.CampaignRepo.Campaign camp, VBoxContainer into, bool open, int indent)
        {
            var mods = camp.Modules
                .Select(id => _repo!.Modules.FirstOrDefault(x => x.Uuid == id))
                .Where(x => x != null && x.Identifier.Length > 0 && byFile.ContainsKey(x.Identifier))
                .Select(x => x!)
                .ToList();
            if (mods.Count == 0) return;

            string stateKey = "camp:" + camp.Name;
            bool isOpen = _foldOpen.TryGetValue(stateKey, out var savedOpen) ? savedOpen : open;
            var body = Ui.VBox(Palette.Space2);
            body.Visible = isOpen;

            var first = byFile[mods[0].Identifier];
            var entry = new FrontEndContent.ModuleInfo
            {
                Path = first.Path, Group = first.Group,
                Synthetic = true, Read = true, Readable = false,
                DisplayTitle = CampaignName(camp.Name),
                DisplayDesc = camp.Description.Trim(),
                CoverPath = AssetPath(camp.HeaderImage),
            };

            var nameButton = Ui.Button((isOpen ? "▾ " : "▸ ") + CampaignName(camp.Name), () => { }, "GhostButton");
            nameButton.Alignment = HorizontalAlignment.Left;
            nameButton.AddThemeFontSizeOverride("font_size", Palette.FontBody + 1);
            nameButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nameButton.Pressed += () =>
            {
                body.Visible = !body.Visible;
                _foldOpen[stateKey] = body.Visible;
                nameButton.Text = (body.Visible ? "▾ " : "▸ ") + CampaignName(camp.Name);
                if (body.Visible) Select(entry);
            };

            into.AddChild(Ui.Pad(nameButton, indent, 0, 0, 0));
            into.AddChild(Ui.Pad(body, indent + 14, 0, 0, 0));

            foreach (var rm in mods)
            {
                var m = byFile[rm.Identifier];
                used.Add(m.FileName);
                m.CoverPath = AssetPath(rm.HeaderImage);
                m.DisplayTitle = ChapterLabel(m);
                m.DisplayDesc = rm.Description.Trim().Length > 0 ? rm.Description.Trim() : null;
                AddCard(m, body);
            }
        }

        if (_repo != null)
        {
            var classic = _repo.Campaigns.Where(c => IsClassicCampaign(_repo, c)).ToList();
            var extra = _repo.Campaigns.Where(c => !IsClassicCampaign(_repo, c)).ToList();

            // 一级：经典战役（展开，但只到二级）
            var classicBody = Ui.VBox(Palette.Space2);
            _list.AddChild(Fold("classic", UiLanguage.T("Classic campaigns"), classicBody, Palette.FontBody + 3, framed: true, openByDefault: true));
            _list.AddChild(classicBody);

            // 若一个经典战役都没有，退化为按文件名前缀分组
            if (classic.Count == 0)
                foreach (var (key, title) in new[] { ("oc", UiLanguage.T("Neverwinter Nights")), ("xp1", UiLanguage.T("Shadows of Undrentide")), ("xp2", UiLanguage.T("Hordes of the Underdark")) })
                {
                    var chapters = official.Where(m => CampaignOf(m) == key).ToList();
                    if (chapters.Count == 0) continue;
                    var body = Ui.VBox(Palette.Space2);
                    body.Visible = false;
                    var head = Fold("classic/" + title, title, body, Palette.FontBody + 1);
                    classicBody.AddChild(Ui.Pad(head, 28, 0, 0, 0));
                    classicBody.AddChild(Ui.Pad(body, 42, 0, 0, 0));
                    foreach (var m in chapters) { used.Add(m.FileName); AddCard(m, body); }
                }
            else
                foreach (var camp in classic) CampaignGroup(camp, classicBody, open: false, indent: 28);

            // 一级：附加内容（默认收起）
            var extraBody = Ui.VBox(Palette.Space2);
            extraBody.Visible = false;
            var extraHead = Fold("extra", UiLanguage.T("Add-ons"), extraBody, Palette.FontBody + 3, framed: true);
            _list.AddChild(extraHead);
            _list.AddChild(extraBody);

            foreach (var camp in extra) CampaignGroup(camp, extraBody, open: false, indent: 28);

            // 附加内容里没有归入任何战役的官方条目
            foreach (var rm in _repo.Modules)
            {
                if (rm.Identifier.Length == 0 || used.Contains(rm.Identifier)) continue;
                if (!byFile.TryGetValue(rm.Identifier, out var m)) continue;
                m.CoverPath = AssetPath(rm.HeaderImage);
                if (rm.Name.Length > 0) m.DisplayTitle = rm.Name;
                if (rm.Description.Trim().Length > 0) m.DisplayDesc = rm.Description.Trim();
                used.Add(m.FileName);
                AddCard(m, extraBody);
            }
        }
        else
        {
            // 没有 repository.json：只保留经典战役的分组回退
            var classicBody = Ui.VBox(Palette.Space2);
            _list.AddChild(Fold("classic", UiLanguage.T("Classic campaigns"), classicBody, Palette.FontBody + 3, framed: true, openByDefault: true));
            _list.AddChild(classicBody);
            foreach (var (key, title) in new[] { ("oc", UiLanguage.T("Neverwinter Nights")), ("xp1", UiLanguage.T("Shadows of Undrentide")), ("xp2", UiLanguage.T("Hordes of the Underdark")) })
            {
                var chapters = official.Where(m => CampaignOf(m) == key).ToList();
                if (chapters.Count == 0) continue;
                var body = Ui.VBox(Palette.Space2);
                body.Visible = false;
                classicBody.AddChild(Ui.Pad(Fold("classic/" + title, title, body, Palette.FontBody + 1), 28, 0, 0, 0));
                classicBody.AddChild(Ui.Pad(body, 42, 0, 0, 0));
                foreach (var m in chapters) { used.Add(m.FileName); AddCard(m, body); }
            }
        }

        // 一级：本地模组（自定义模块全部收在二级）
        if (custom.Count > 0)
        {
            var localBody = Ui.VBox(Palette.Space2);
            localBody.Visible = false;
            if (_list.GetChildCount() > 0)
            {
                _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
                _list.AddChild(new Divider
                {
                    Color = Palette.LineStrong, Fade = Divider.FadeMode.None,
                    CustomMinimumSize = new Vector2(0, 1),
                });
                _list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
            }
            _list.AddChild(Fold("local", UiLanguage.T("Local modules"), localBody, Palette.FontBody + 3, framed: true));
            _list.AddChild(localBody);

            // 收藏的模组单独置顶（右键卡片切换）
            var favorites = Ordered(custom.Where(m => ModuleFavorites.Has(m.Path))).ToList();
            custom = custom.Where(m => !ModuleFavorites.Has(m.Path)).ToList();
            if (favorites.Count > 0)
            {
                var favBody = Ui.VBox(Palette.Space2);
                localBody.AddChild(Ui.Pad(Fold("local/fav", UiLanguage.T("★ Favorites"), favBody, Palette.FontBody + 1, openByDefault: true), 28, 0, 0, 0));
                localBody.AddChild(Ui.Pad(favBody, 42, 0, 0, 0));
                foreach (var m in favorites) AddCard(m, favBody);
            }

            // 玩家用 modules 下的文件夹自行组织：第一层目录 → 二级菜单，第二层目录 → 三级菜单
            static string Seg(FrontEndContent.ModuleInfo m, int index)
            {
                var parts = m.RelPath.Split(new[] { System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);
                return index < parts.Length - 1 ? parts[index] : "";
            }

            // 有分组（二级菜单）的排前面，未分组的模块排在最后
            foreach (var g2 in custom.GroupBy(m => Seg(m, 0))
                         .OrderBy(g => g.Key.Length == 0 ? 1 : 0)
                         .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (g2.Key.Length == 0)
                {
                    foreach (var m in Ordered(g2)) AddCard(m, localBody);      // 根目录下的模块直接列出
                    continue;
                }
                var body2 = Ui.VBox(Palette.Space2);
                body2.Visible = false;
                localBody.AddChild(Ui.Pad(Fold("local/" + g2.Key, g2.Key, body2, Palette.FontBody + 1), 28, 0, 0, 0));
                localBody.AddChild(Ui.Pad(body2, 42, 0, 0, 0));

                foreach (var g3 in g2.GroupBy(m => Seg(m, 1)).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (g3.Key.Length == 0)
                    {
                        foreach (var m in Ordered(g3)) AddCard(m, body2);
                        continue;
                    }
                    var body3 = Ui.VBox(Palette.Space2);
                    body3.Visible = false;
                    body2.AddChild(Ui.Pad(Fold("local/" + g2.Key + "/" + g3.Key, g3.Key, body3, Palette.FontBody + 1), 14, 0, 0, 0));
                    body2.AddChild(Ui.Pad(body3, 28, 0, 0, 0));
                    foreach (var m in Ordered(g3)) AddCard(m, body3);
                }
            }
        }

        NwSyncGroups((m, into) => AddCard(m, into), (key, title, body, size, framed, open) => Fold(key, title, body, size, framed, open));

        if (_modules.Count > 0) Select(tutorial ?? (official.Count > 0 ? official[0] : _modules[0]));
    }

    /// <summary>Rebuilds the list after the player starred or regrouped something.</summary>
    void Rebuild()
    {
        foreach (var child in _list.GetChildren()) child.QueueFree();
        _cards.Clear();
        Callable.From(() => { BuildCards(); _ = DescribeAll(); }).CallDeferred();
    }

    void Filter()
    {
        var q = _filter.Text.Trim();
        foreach (var (m, card, _, _, _) in _cards)
            card.Visible = q.Length == 0 || m.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || m.FileName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (m.NwSyncName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    public void Select(FrontEndContent.ModuleInfo m)
    {
        _selected = m;
        var (normal, _, selected) = FrontEndUi.CardStyles(8);
        foreach (var c in _cards) c.Card.AddThemeStyleboxOverride("panel", c.Module == m ? selected : normal);
        _title.Text = m.Title;
        FrontEndUi.Clear(_chips);
        _chips.AddChild(FrontEndUi.Chip(m.Synthetic ? "Campaign" : m.Official ? "Official chapter" : "Custom module", m.Official ? Palette.Accent : Palette.Info));
        if (m.Read)
        {
            if (m.SizeBytes > 0) _chips.AddChild(FrontEndUi.Chip(FrontEndContent.FormatSize(m.SizeBytes)));
            if (m.AreaCount > 0) _chips.AddChild(FrontEndUi.Chip($"{m.AreaCount} areas"));
            if (m.Haks.Count > 0) _chips.AddChild(FrontEndUi.Chip(m.Haks.Count == 1 ? "1 hak" : $"{m.Haks.Count} haks", m.MissingHaks.Count > 0 ? Palette.Danger : null));
            var text = m.DisplayDesc ?? (m.Description.Length > 0 ? m.Description : UiLanguage.T("No description."));
            if (m.MissingHaks.Count > 0) text = UiLanguage.F("Missing hak files: {0}. Their content will be absent.", string.Join(", ", m.MissingHaks)) + "\n\n" + text;
            _description.Text = text;
        }
        else _description.Text = "Reading module…";
        _heroImage.Texture = Cover(m.CoverPath) ?? (m.IconName != null ? Icons.Get(m.IconName, 1024) : _art.GetValueOrDefault(m.Path));
        FrontEndUi.FadeIn(_heroImage, 0.25);
        NwSyncSelected(m);
    }

    async Task DescribeAll()
    {
        var paths = Paths.Paths;
        var talk = await Task.Run(() => FrontEndContent.BaseTalk(paths));
        foreach (var m in _modules)
        {
            await Task.Run(() => FrontEndContent.Describe(m, paths, talk));
            if (!IsInstanceValid(this)) return;
            var card = _cards.FirstOrDefault(c => c.Module == m);
            if (card.Name != null && !m.Official) card.Name.Text = m.Title;
            if (card.Caption != null && m.Official && m.Title.Length > 0) card.Caption.Text = UiLanguage.F("Official chapter · {0}", m.Title);
            if (_selected == m) Select(m);
        }
        // Names are known now: list the local modules by them (only once, and only if the order depends on them).
        if (!_byUpdated && !_sortedAfterRead && IsInstanceValid(this)) { _sortedAfterRead = true; Rebuild(); return; }
        // Art needs the base game's textures.
        var content = await FrontEndContent.BaseAsync;
        if (content == null || !IsInstanceValid(this)) return;
        foreach (var m in _modules)
        {
            if (!m.Readable) continue;
            string resref = FrontEndContent.LoadScreen(content.Resources, m.LoadScreen, m.Tileset, m.FileName.GetHashCode() & 0x7fffffff);
            var tex = FrontEndContent.LoadScreenShots(content, resref).FirstOrDefault();
            _art[m.Path] = tex;
            var card = _cards.FirstOrDefault(c => c.Module == m);
            // 有官方封面（repository.json 的 header_image）时优先用它，不用载入画面截图
            if (card.Thumb != null && m.CoverPath == null)
            {
                card.Thumb.Texture = tex;
                FrontEndUi.FadeIn(card.Thumb, 0.3);
            }
            if (_selected == m && m.CoverPath == null) { _heroImage.Texture = tex; FrontEndUi.FadeIn(_heroImage, 0.35); }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(this)) return;
        }
    }

    public void FocusFirst() => _play.GrabFocus();
}

/// <summary>Passes the game paths to screens built in code (required members need a reference type).</summary>
public sealed class GamePathsHolder
{
    public required OpenWinter.Aurora.Resources.GamePaths Paths;
    public required OpenWinter.Content.LocalConfig Config;
    /// <summary>The saves folder single player writes to (the sandbox in development runs).</summary>
    public string SavesDir => System.IO.Path.Combine(Config.WriteRoot ?? Config.UserRoot, "saves");
}
