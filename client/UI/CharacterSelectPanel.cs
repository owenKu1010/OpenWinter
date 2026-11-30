using OpenWinter.Aurora.Formats;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.FrontEnd;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// Character selection after connecting, full screen: the characters as cards on the left (portrait,
/// name, classes, level), the chosen one large on the right (portrait, race and alignment, abilities,
/// description), and Play / New Character. The list is the server's for a server-vault server, or the
/// player's own local vault (whose chosen BIC is uploaded) otherwise.
/// </summary>
public partial class CharacterSelectPanel : Control
{
    public ClientSession Session = null!;
    /// <summary>The player's local vault folder (&lt;user&gt;/localvault).</summary>
    public string LocalVault = "";
    /// <summary>More local vault folders listed after it (development: the sandbox new characters are saved to).</summary>
    public readonly List<string> ExtraVaults = new();
    /// <summary>The tabletop/classic rules switch, offered when this player hosts the game (else null).</summary>
    public sealed record RulesChooser(Func<bool> Classic, Func<bool> FixedByModule, Action<bool> Choose, Func<bool> Remind, Action StopReminding);
    RulesNotice? _notice;
    public RulesChooser? Rules;
    OptionButton _rules = null!;
    Label _rulesLabel = null!;
    /// <summary>"New character" was pressed (the server allows creation).</summary>
    public Action? NewCharacterRequested;
    /// <summary>Back to the main menu / the options window.</summary>
    public Action? ExitToMenu, OpenOptions;
    /// <summary>Don't show the list when it arrives (a saved game is being loaded instead).</summary>
    public bool Suppressed;

    /// <summary>What the panel knows about a character (more from a local BIC than from a server list).</summary>
    sealed class Hero
    {
        public required CharacterEntry Entry;
        public string Race = "", Gender = "", Alignment = "", Deity = "", Description = "";
        public int[]? Abilities;
        public int Experience;
        /// <summary>来自 OW 自己的角色库（userdata\localvault）——只有这种角色能被删除。</summary>
        public bool Own;
    }

    readonly List<Hero> _heroes = new();
    readonly List<PanelContainer> _cards = new();
    int _selected = -1;
    VaultMode _mode;
    VBoxContainer _list = null!;
    Label _kicker = null!, _count = null!, _name = null!, _line = null!, _classes = null!, _level = null!, _empty = null!;
    RichTextLabel _description = null!;
    Control _noPortrait = null!;
    TextureRect _portrait = null!;
    HBoxContainer _stats = null!;
    Button _play = null!, _new = null!, _delete = null!;
    Label _deleteHint = null!;
    Control _detail = null!;

    public static CharacterSelectPanel Create(ClientSession session, string localVault) =>
        new() { Session = session, LocalVault = localVault, Visible = false };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.Theme;
        AddChild(new ColorRect { Color = new Color("07080b"), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new Atmosphere { Smoke = 1, LeftShade = 0.5f, Vignette = 0.8f, Embers = 0.8f });

        // Left: header and the list.
        var left = new VBoxContainer { AnchorBottom = 1, OffsetLeft = 88, OffsetRight = 88 + 470, OffsetTop = 64, OffsetBottom = -104 };
        left.AddThemeConstantOverride("separation", Palette.Space2);
        AddChild(left);
        _kicker = Ui.Text("", Ui.TextStyle.Caption, Palette.Accent, 13);
        _kicker.AddThemeFontOverride("font", new FontVariation { BaseFont = Fonts.UiBold, SpacingGlyph = 3 });
        _kicker.ClipText = true;
        left.AddChild(_kicker);
        left.AddChild(Ui.Text("Choose your hero", Ui.TextStyle.Display, new Color("f4dca6"), 44));
        _count = Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary, Palette.FontSmall + 1);
        left.AddChild(_count);
        left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        left.AddChild(new Divider { Color = Palette.Accent with { A = 0.6f }, Fade = Divider.FadeMode.End, CustomMinimumSize = new Vector2(0, 1) });
        left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = Ui.VBox(Palette.Space2);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var pad = Ui.Pad(_list, 0, 0, 12, 0);
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(pad);
        left.AddChild(scroll);
        _empty = Ui.Text("No characters yet. Create one to begin.", Ui.TextStyle.Secondary, Palette.TextMuted);
        _empty.Visible = false;
        left.AddChild(_empty);

        // Right: the selected hero.
        _detail = new HBoxContainer { AnchorLeft = 0.40f, AnchorRight = 1, AnchorBottom = 1, OffsetRight = -88, OffsetTop = 96, OffsetBottom = -120 };
        _detail.AddThemeConstantOverride("separation", Palette.Space6);
        AddChild(_detail);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(300, 470), SizeFlagsVertical = SizeFlags.ShrinkBegin, ClipContents = true };
        var frameStyle = Styles.Box(Palette.Bg0, Palette.Radius, Palette.Accent with { A = 0.55f }, 1, 0, shadow: 30, shadowAlpha: 0.6f);
        frame.AddThemeStyleboxOverride("panel", frameStyle);
        _noPortrait = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _noPortrait.AddChild(Icons.Rect("character", 96, Palette.TextMuted with { A = 0.35f }));
        frame.AddChild(_noPortrait);
        _portrait = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered };
        frame.AddChild(_portrait);
        _detail.AddChild(frame);
        var info = Ui.VBox(Palette.Space2);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _detail.AddChild(info);
        _level = Ui.Text("", Ui.TextStyle.Caption, Palette.Accent, 13);
        _level.AddThemeFontOverride("font", new FontVariation { BaseFont = Fonts.UiBold, SpacingGlyph = 2 });
        info.AddChild(_level);
        _name = Ui.Text("", Ui.TextStyle.Display, Palette.Text, 46);
        _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.AddChild(_name);
        _classes = Ui.Text("", Ui.TextStyle.Title, Palette.AccentBright, 20);
        _classes.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.AddChild(_classes);
        _line = Ui.Text("", Ui.TextStyle.Secondary);
        _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.AddChild(_line);
        info.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        _stats = Ui.HBox(Palette.Space2);
        info.AddChild(_stats);
        info.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        _description = new RichTextLabel { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, ScrollActive = true, BbcodeEnabled = false, FocusMode = FocusModeEnum.None };
        _description.AddThemeFontOverride("normal_font", Fonts.Reading);
        _description.AddThemeFontSizeOverride("normal_font_size", 18);
        _description.AddThemeColorOverride("default_color", Palette.TextSecondary);
        _description.AddThemeConstantOverride("line_separation", 4);
        info.AddChild(_description);

        // Bottom bar. 74 高：上面 16 给删除按钮那行提示，下面 48 是按钮本身；
        // 所有子项都靠底对齐（ShrinkEnd），否则 HBox 会把按钮拉成 74 高。
        var bar = Ui.HBox(Palette.Space3);
        bar.AnchorTop = bar.AnchorBottom = 1;
        bar.AnchorRight = 1;
        bar.OffsetLeft = 88; bar.OffsetRight = -88; bar.OffsetTop = -110; bar.OffsetBottom = -36;
        AddChild(bar);
        void Bottom(Control c) { c.SizeFlagsVertical = SizeFlags.ShrinkEnd; bar.AddChild(c); }
        var back = Ui.Ghost("Main Menu", () => ExitToMenu?.Invoke());
        back.Icon = Icons.Get("exit", 32);
        Bottom(back);
        var options = Ui.Ghost("Options", () => OpenOptions?.Invoke());
        options.Icon = Icons.Get("options", 32);
        Bottom(options);
        Bottom(new Control { CustomMinimumSize = new Vector2(16, 0) });
        // 规则选择（上游 zh.6）：桌面（PnP）/ 经典
        _rulesLabel = Ui.Text(UiLanguage.T("Rules"), Ui.TextStyle.Secondary);
        _rulesLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Bottom(_rulesLabel);
        _rules = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _rules.AddItem(UiLanguage.T("PnP (by the books)"), 0);
        _rules.AddItem(UiLanguage.T("Classic (as the game plays)"), 1);
        _rules.ItemSelected += index => Rules?.Choose(index == 1);
        Bottom(_rules);
        Bottom(Ui.Spacer());
        Bottom(FrontEndUi.KeyHints(("↑ ↓", "Choose"), ("Enter", "Play")));
        Bottom(new Control { CustomMinimumSize = new Vector2(16, 0) });
        // 删除角色：和「新建角色」同一个框体尺寸与样式，只有字色是红的（红字表示危险动作）。
        // 按钮**上面**留一行说明：删不了的时候就在这里写原因，按钮同时变灰。
        var deleteBox = Ui.VBox(2);
        deleteBox.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _deleteHint = Ui.Text("", Ui.TextStyle.Caption, Palette.Danger, Palette.FontSmall);
        _deleteHint.HorizontalAlignment = HorizontalAlignment.Center;
        _deleteHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _deleteHint.CustomMinimumSize = new Vector2(180, 18);
        _deleteHint.MaxLinesVisible = 1;
        _deleteHint.MouseFilter = MouseFilterEnum.Stop;
        deleteBox.AddChild(_deleteHint);
        _delete = Ui.Button(UiLanguage.T("Delete character"), DeleteSelected);
        _delete.CustomMinimumSize = new Vector2(180, 48);
        _delete.AddThemeColorOverride("font_color", Palette.Danger);
        _delete.AddThemeColorOverride("font_hover_color", Palette.Danger.Lightened(0.3f));
        _delete.Disabled = true;
        deleteBox.AddChild(_delete);
        Bottom(deleteBox);
        _new = Ui.Button("New Character", () => { Visible = false; NewCharacterRequested?.Invoke(); });
        _new.CustomMinimumSize = new Vector2(180, 48);
        _new.Visible = false;
        Bottom(_new);
        _play = Ui.Primary("Play", Play);
        _play.CustomMinimumSize = new Vector2(200, 48);
        _play.AddThemeFontSizeOverride("font_size", Palette.FontLarge);
        _play.Disabled = true;
        Bottom(_play);

        Session.CharacterListReceived += Show;
    }

    /// <summary>Shows the list again (back from character creation).</summary>
    public void Reopen()
    {
        Visible = true;
        Gameplay.PlayerInput.Blocked = true;
    }

    void Show(CharacterListMessage m)
    {
        _mode = m.Mode;
        _new.Visible = m.AllowNew;
        _rules.Visible = _rulesLabel.Visible = Rules != null;
        if (Rules != null)
        {
            _rules.Select(Rules.Classic() ? 1 : 0);
            _rules.Disabled = Rules.FixedByModule();
            _rules.TooltipText = UiLanguage.T(Rules.FixedByModule()
                ? "This module sets the rules itself."
                : "Choose before you enter; saved games and the campaign's later chapters keep the choice.\nPnP: new abilities and systems work as in the tabletop books.\nClassic: closer to how the game plays; many of the tabletop-only parts are off.\nA few things are the same in both. Don't switch for a character already in play.");
        }
        _heroes.Clear();
        if (m.Mode == VaultMode.Server) _heroes.AddRange(m.Characters.Select(c => new Hero { Entry = c }));
        else _heroes.AddRange(ReadLocalVault());
        _kicker.Text = NwnText.Strip(Session.ModuleName).ToUpperInvariant();
        Present();
        if (Suppressed) { Suppressed = false; return; }
        Visible = true;
        Gameplay.PlayerInput.Blocked = true;
        FrontEndUi.Reveal(_detail, 16, 0, 0.3);
        if (Rules != null && !Rules.FixedByModule() && Rules.Remind() && !IsInstanceValid(_notice))
        {
            _notice = RulesNotice.Create();
            _notice.Closed = never => { if (never) Rules.StopReminding(); _notice = null; };
            AddChild(_notice);
        }
        Callable.From(() => { if (_cards.Count > 0) _cards[Math.Max(0, _selected)].GrabFocus(); else if (_new.Visible) _new.GrabFocus(); }).CallDeferred();
    }

    /// <summary>把当前的 <see cref="_heroes"/> 铺到界面上：首次收到列表、以及删掉一个角色之后都走这里。</summary>
    void Present()
    {
        _count.Text = UiLanguage.T(_mode == VaultMode.Server ? "Server vault" : "Local vault") + "  ·  " + UiLanguage.F("{0} characters", _heroes.Count);
        BuildCards();
        _empty.Visible = _heroes.Count == 0;
        _detail.Visible = _heroes.Count > 0;
        _play.Disabled = _heroes.Count == 0;
        if (_heroes.Count > 0) Select(0);
        else UpdateDeleteButton();
        Log($"Present mode={_mode} heroes={_heroes.Count} selected={_selected} deleteDisabled={_delete.Disabled}");
    }

    void BuildCards()
    {
        FrontEndUi.Clear(_list);
        _cards.Clear();
        var (normal, hover, _) = FrontEndUi.CardStyles(10);
        for (int i = 0; i < _heroes.Count; i++)
        {
            int index = i;
            var h = _heroes[i];
            var card = new PanelContainer { FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand };
            card.AddThemeStyleboxOverride("panel", normal);
            var row = Ui.HBox(Palette.Space3);
            row.MouseFilter = MouseFilterEnum.Ignore;
            card.AddChild(row);
            var thumbFrame = new PanelContainer { CustomMinimumSize = new Vector2(46, 64), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            thumbFrame.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, 6, Palette.LineStrong, 1, 0));
            var thumb = Portrait(h.Entry.Portrait, "m", "l");
            if (thumb == null)
            {
                var glyph = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
                glyph.AddChild(Icons.Rect("character", 22, Palette.TextMuted with { A = 0.5f }));
                thumbFrame.AddChild(glyph);
            }
            else thumbFrame.AddChild(new TextureRect { Texture = thumb, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore });
            row.AddChild(thumbFrame);
            var text = Ui.VBox(2);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.Alignment = BoxContainer.AlignmentMode.Center;
            text.MouseFilter = MouseFilterEnum.Ignore;
            var name = Ui.Text(h.Entry.Name.Length > 0 ? h.Entry.Name : "Unnamed", Ui.TextStyle.Strong, Palette.Text, Palette.FontLarge);
            name.ClipText = true;
            text.AddChild(name);
            var sub = Ui.Text(string.Join("  ·  ", new[] { h.Race, h.Entry.Classes }.Where(x => x.Length > 0)), Ui.TextStyle.Small);
            sub.ClipText = true;
            text.AddChild(sub);
            row.AddChild(text);
            var level = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(40, 40), MouseFilter = MouseFilterEnum.Ignore };
            level.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), 20, Palette.Accent with { A = 0.5f }, 1, 4, 4));
            var lv = Ui.Text(h.Entry.Level.ToString(), Ui.TextStyle.Number, Palette.AccentBright);
            lv.HorizontalAlignment = HorizontalAlignment.Center;
            lv.VerticalAlignment = VerticalAlignment.Center;
            level.AddChild(lv);
            level.TooltipText = UiLanguage.F("Level {0}", h.Entry.Level);
            row.AddChild(level);
            card.MouseEntered += () => { if (_selected != index) card.AddThemeStyleboxOverride("panel", hover); };
            card.MouseExited += () => { if (_selected != index) card.AddThemeStyleboxOverride("panel", normal); };
            card.FocusEntered += () => Select(index);
            card.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb)
                {
                    card.GrabFocus();
                    if (mb.DoubleClick) Play();
                }
                else if (e.IsActionPressed("ui_accept")) { Play(); card.AcceptEvent(); }
            };
            _list.AddChild(card);
            _cards.Add(card);
        }
    }

    /// <summary>Characters in the local vault, read the way the server reads them, plus what the preview shows.</summary>
    List<Hero> ReadLocalVault()
    {
        var list = new List<Hero>();
        if (Session.Content is not { } content) return list;
        var rm = content.Resources;
        var classes = rm.TwoDA("classes");
        var races = rm.TwoDA("racialtypes");
        var genders = rm.TwoDA("gender");
        // OW 自己管的角色库（userdata\localvault）里的角色才允许删除；文档里的那个（原版 NWN 的用户目录）只读。
        // 没有单独的 OW 角色库时（live user data 模式），LocalVault 就是 OW 在写的那个，按可删处理。
        var ownVaults = ExtraVaults.Count > 0 ? ExtraVaults : new List<string> { LocalVault };
        var files = new[] { LocalVault }.Concat(ExtraVaults).Where(System.IO.Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(dir => System.IO.Directory.EnumerateFiles(dir, "*.bic")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p => (Path: p, Own: ownVaults.Contains(dir, StringComparer.OrdinalIgnoreCase))));
        foreach (var (path, own) in files)
        {
            try
            {
                var bic = Gff.Read(System.IO.File.ReadAllBytes(path));
                var talk = rm.Talk;
                var cls = bic.GetList("ClassList").Select(c => (Class: (int)c.GetInt("Class"), Level: (int)c.GetInt("ClassLevel"))).ToList();
                int race = (int)bic.GetInt("Race");
                int gender = (int)bic.GetInt("Gender");
                list.Add(new Hero
                {
                    Own = own,
                    Entry = new CharacterEntry
                    {
                        File = path,
                        Name = NwnText.Strip((bic.GetLocString("FirstName").Resolve(talk) + " " + bic.GetLocString("LastName").Resolve(talk)).Trim()),
                        Classes = string.Join(" / ", cls.Select(c => $"{rm.TlkString(unchecked((uint)classes.GetInt(c.Class, "Name", 0)))} {c.Level}")),
                        Level = cls.Sum(c => c.Level),
                        Portrait = ShownPortrait(bic.GetString("Portrait"), gender),
                    },
                    Race = rm.TlkString(unchecked((uint)races.GetInt(race, "Name", 0))),
                    Gender = genders.GetInt(gender, "NAME", 0) is > 0 and var g ? rm.TlkString((uint)g) : gender == 1 ? "Female" : "Male",
                    Alignment = Alignment((int)bic.GetInt("LawfulChaotic"), (int)bic.GetInt("GoodEvil")),
                    Deity = NwnText.Strip(bic.GetString("Deity")),
                    Description = NwnText.Strip(bic.GetLocString("Description").Resolve(talk)).Trim(),
                    Abilities = new[] { "Str", "Dex", "Con", "Int", "Wis", "Cha" }.Select(a => (int)bic.GetInt(a)).ToArray(),
                    Experience = (int)bic.GetInt("Experience"),
                });
            }
            catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or System.IO.EndOfStreamException) { }
        }
        return list;
    }

    static string Alignment(int lawChaos, int goodEvil)
    {
        string a = lawChaos >= 70 ? "Lawful" : lawChaos <= 30 ? "Chaotic" : "Neutral";
        string b = goodEvil >= 70 ? "Good" : goodEvil <= 30 ? "Evil" : "Neutral";
        return a == "Neutral" && b == "Neutral" ? "True Neutral" : $"{a} {b}";
    }

    /// <summary>The character's portrait, or the original's shadowy default for its gender when it isn't installed.</summary>
    string ShownPortrait(string resref, int gender)
    {
        if (resref.Length > 0 && Session.Content is { } content && new[] { "m", "l", "h" }.Any(size => content.Textures.Get(resref + size) != null)) return resref;
        return gender == 1 ? "po_hu_f_99_" : "po_hu_m_99_";
    }

    Texture2D? Portrait(string resref, params string[] sizes)
    {
        if (Session.Content is not { } content || resref.Length == 0) return null;
        foreach (var size in sizes)
        {
            if (content.Textures.Get(resref + size) is not { } tex) continue;
            // Portraits sit in the top 100/128 of their texture.
            var s = tex.Texture.GetSize();
            float h = s.Y * 100f / 128f;
            var atlas = new AtlasTexture { Atlas = tex.Texture, Region = new Rect2(0, tex.FlipV ? s.Y - h : 0, s.X, h) };
            if (!tex.FlipV) return atlas;
            var image = atlas.GetImage();
            if (image == null) return atlas;
            if (image.IsCompressed()) image.Decompress();
            image.FlipY();
            return ImageTexture.CreateFromImage(image);
        }
        return null;
    }

    void Select(int i)
    {
        if (i < 0 || i >= _heroes.Count) return;
        bool changed = _selected != i;
        _selected = i;
        var (normal, _, selected) = FrontEndUi.CardStyles(10);
        for (int c = 0; c < _cards.Count; c++) _cards[c].AddThemeStyleboxOverride("panel", c == i ? selected : normal);
        var h = _heroes[i];
        _name.Text = h.Entry.Name.Length > 0 ? h.Entry.Name : "Unnamed";
        _classes.Text = h.Entry.Classes;
        _level.Text = UiLanguage.F("LEVEL {0}", h.Entry.Level) + (h.Experience > 0 ? $"  ·  {h.Experience:N0} XP" : "");
        _line.Text = string.Join("  ·  ", new[] { $"{UiLanguage.T(h.Gender)} {h.Race}".Trim(), UiLanguage.T(h.Alignment), h.Deity }.Where(x => x.Length > 0));
        _description.Text = h.Description;
        FrontEndUi.Clear(_stats);
        if (h.Abilities is { } ab)
        {
            string[] names = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
            for (int a = 0; a < 6; a++) _stats.AddChild(StatTile(names[a], ab[a]));
        }
        _portrait.Texture = Portrait(h.Entry.Portrait, "h", "l", "m");
        _noPortrait.Visible = _portrait.Texture == null;
        _play.Disabled = false;
        if (_delete != null) UpdateDeleteButton();
        if (changed) FrontEndUi.FadeIn(_portrait, 0.25);
    }

    // ------------------------------------------------------------------ 删除角色

    /// <summary>
    /// 删除选中的角色：只对**本地 vault** 的角色开放（服务器 vault 的列表在服务器上，客户端没有删除接口）。
    /// 默认先弹二次确认；确认框里勾了「不再提醒」之后，以后直接删（设置项 Interface.SkipDeleteConfirm）。
    /// </summary>
    void DeleteSelected()
    {
        Log($"DeleteSelected mode={_mode} selected={_selected} heroes={_heroes.Count} can={CanDelete()} skip={Settings.Current.Interface.SkipDeleteConfirm} file={(_selected >= 0 && _selected < _heroes.Count ? _heroes[_selected].Entry.File : "-")}");
        if (!CanDelete())
        {
            // 以前这里是静默 return，看起来就像「按钮没反应」：说清楚为什么删不了。
            ConfirmOverlay.Show(this, UiLanguage.T("Delete character"),
                _mode == VaultMode.Server
                    ? UiLanguage.T("Server vault characters live on the server and cannot be deleted from here.")
                    : UiLanguage.T("This character is not a file in your local vault, so it cannot be deleted here."),
                UiLanguage.T("Close"), () => { });
            return;
        }
        var entry = _heroes[_selected].Entry;
        if (Settings.Current.Interface.SkipDeleteConfirm) { Delete(entry); return; }
        string name = entry.Name.Length > 0 ? entry.Name : UiLanguage.T("this character");
        var check = new CheckBox { Text = UiLanguage.T("Don't ask again"), FocusMode = FocusModeEnum.All };
        check.AddThemeColorOverride("font_color", Palette.TextSecondary);
        check.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        ConfirmOverlay.Show(this,
            UiLanguage.T("Delete character"),
            UiLanguage.F("{0} will be deleted from your local vault for good. This cannot be undone.", name),
            UiLanguage.T("Delete"),
            () =>
            {
                if (check.ButtonPressed) Settings.Update(s => s.Interface.SkipDeleteConfirm = true);
                Delete(entry);
            },
            extra: check, danger: true);
    }

    /// <summary>
    /// 删除按钮的可用状态与按钮上方那行原因：
    /// 只有 **OW 自己的角色库**（`userdata\localvault`，`ExtraVaults`）里的 .bic 才亮、才删得掉；
    /// 文档里的那个（原版 NWN 的 `Documents\Neverwinter Nights\localvault`）是只读的，按钮变暗并在上方写原因。
    /// </summary>
    void UpdateDeleteButton()
    {
        bool can = CanDelete();
        _delete.Disabled = !can;
        if (can)
        {
            _deleteHint.Text = "";
            _deleteHint.TooltipText = "";
            _delete.TooltipText = UiLanguage.T("Delete the chosen character from your local vault. This cannot be undone.");
            return;
        }
        var (brief, reason) = DeleteBlockedReason();
        _deleteHint.Text = brief;
        _deleteHint.TooltipText = reason;
        _delete.TooltipText = reason;
    }

    /// <summary>选中的角色能不能删：必须是 OW 自己角色库里的文件，而且文件还在。</summary>
    bool CanDelete()
    {
        if (_mode != VaultMode.Local || _selected < 0 || _selected >= _heroes.Count) return false;
        var hero = _heroes[_selected];
        return hero.Own && hero.Entry.File.Length > 0 && System.IO.File.Exists(hero.Entry.File);
    }

    /// <summary>删不了的原因：<c>Brief</c> 是按钮上方那一行的短句，<c>Reason</c> 给悬浮提示用。</summary>
    (string Brief, string Reason) DeleteBlockedReason()
    {
        if (_mode == VaultMode.Server)
            return (UiLanguage.T("Server vault: read only"),
                UiLanguage.T("Server vault characters live on the server and cannot be deleted from here."));
        if (_selected >= 0 && _selected < _heroes.Count && !_heroes[_selected].Own)
            return (UiLanguage.T("NWN user folder: read only"),
                UiLanguage.T("Characters in the NWN user folder (Documents\\Neverwinter Nights\\localvault) belong to the original game; OpenWinter only deletes from its own character library (userdata\\localvault)."));
        return ("", UiLanguage.T("Choose a character first."));
    }

    void Delete(CharacterEntry entry)
    {
        Log($"Delete file={entry.File}");
        if (TryDelete(entry.File))
        {
            Log($"Delete ok, exists now={System.IO.File.Exists(entry.File)}");
            _heroes.Clear();
            _heroes.AddRange(ReadLocalVault());
            _selected = -1;
            Present();
            return;
        }
        string why = DeleteFailure(entry.File);
        Log($"Delete failed: {why}");
        ConfirmOverlay.Show(this, UiLanguage.T("Delete character"),
            UiLanguage.F("Could not delete {0}: {1}", entry.File, why), UiLanguage.T("Close"), () => { }, cancel: false);
    }

    /// <summary>
    /// 删一个文件，尽量把它删掉：
    /// 1. 只读属性会让 <c>File.Delete</c> 报「Access to the path is denied」，先清掉；
    /// 2. 刚拖进角色库的文件常被杀毒 / 资源管理器 / 索引器短暂占用，重试三次、每次等 120 ms。
    /// </summary>
    static bool TryDelete(string file)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var info = new System.IO.FileInfo(file);
                if (info.Exists && info.IsReadOnly) info.IsReadOnly = false;
                System.IO.File.Delete(file);
                if (!System.IO.File.Exists(file)) return true;
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Log($"  attempt {attempt}: {e.GetType().Name}: {e.Message}");
            }
            System.Threading.Thread.Sleep(120);
        }
        return !System.IO.File.Exists(file);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern bool DeleteFileW(string path);

    /// <summary>删不掉时再试一次 Win32 的 DeleteFileW，把真正的 Win32 错误码带出来（5 = 权限/只读，32 = 被占用）。</summary>
    static string DeleteFailure(string file)
    {
        if (DeleteFileW(file) || !System.IO.File.Exists(file)) return UiLanguage.T("OK");
        int code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return code switch
        {
            2 => "Win32 2: file not found",
            5 => "Win32 5 (access denied): the file is read-only, or another program holds it without sharing, or the folder denies deleting files",
            19 => "Win32 19 (write protected)",
            32 => "Win32 32 (sharing violation): another program (Explorer, an antivirus, the search indexer) still has it open",
            _ => $"Win32 {code}",
        };
    }

    /// <summary>删除相关的诊断：写 user://charselect-delete.log（只在出问题时看它）。</summary>
    static void Log(string text)
    {
        try
        {
            using var f = Godot.FileAccess.Open("user://charselect-delete.log", Godot.FileAccess.ModeFlags.ReadWrite);
            if (f == null) return;
            f.SeekEnd();
            f.StoreLine($"{Time.GetDatetimeStringFromSystem()} {text}");
        }
        catch { }
    }

    static Control StatTile(string name, int value)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(64, 0) };
        p.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.35f), Palette.RadiusSmall, Palette.LineStrong, 1, 8, 6));
        var col = Ui.VBox(0);
        var n = Ui.Text(name, Ui.TextStyle.Caption, Palette.TextMuted);
        n.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(n);
        var v = Ui.Text(value.ToString(), Ui.TextStyle.Number, Palette.Text, 22);
        v.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(v);
        int mod = (int)Math.Floor((value - 10) / 2.0);
        var m = Ui.Text(mod >= 0 ? $"+{mod}" : mod.ToString(), Ui.TextStyle.Caption, mod > 0 ? Palette.Success : mod < 0 ? Palette.Danger : Palette.TextMuted);
        m.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(m);
        p.AddChild(col);
        return p;
    }

    /// <summary>Plays the highlighted character (also used by scripted captures).</summary>
    public void Play()
    {
        _notice?.QueueFree();   // scripted captures play without answering it
        _notice = null;
        if (_selected < 0 || _selected >= _heroes.Count) return;
        var e = _heroes[_selected].Entry;
        Session.Send(_mode == VaultMode.Server
            ? new CharacterChoiceMessage { File = e.File }.Write()
            : new CharacterChoiceMessage { Bic = System.IO.File.ReadAllBytes(e.File) }.Write());
        Visible = false;
        Gameplay.PlayerInput.Blocked = false;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Visible || _notice != null || GetChildren().OfType<ConfirmOverlay>().Any() || e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode is Key.Enter or Key.KpEnter) { Play(); GetViewport().SetInputAsHandled(); }
    }
}
