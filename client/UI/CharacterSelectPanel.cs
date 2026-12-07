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
    /// <summary>Opens the PnP sub-rules; the button beside the rules choice is offered with it, under the PnP rules.</summary>
    public Action? OpenPnpRules;
    Button _pnpRules = null!;
    Label _rulesLabel = null!;
    /// <summary>The turn-based combat switch (unfinished), offered beside the rules choice when this player hosts the game (else null).</summary>
    public sealed record TurnBasedChooser(Func<bool> On, Func<bool> FixedByModule, Action<bool> Choose);
    public TurnBasedChooser? TurnBased;
    CheckBox _turnBased = null!;
    /// <summary>The party control switch, the same arrangement as <see cref="TurnBased"/>; it works under both rule sets.</summary>
    public TurnBasedChooser? PartyControl;
    CheckBox _partyControl = null!;
    /// <summary>One replaced system as the list shows it.</summary>
    public sealed record SystemEntry(string Code, string Name, string Description, bool New, bool Fixed);
    /// <summary>PRC8's or the new version of each replaced system, offered beside the rules choice when this player hosts the game (else null).</summary>
    public sealed record SystemsChooser(Func<IReadOnlyList<SystemEntry>> List, Func<bool> Locked, Action<string, bool> Choose);
    public SystemsChooser? Systems;
    Button _systems = null!;
    PopupMenu _systemList = null!;
    /// <summary>One rule book of fork_books (request 547): its code, name and whether its spells and domains are on offer.</summary>
    public sealed record BookEntry(string Code, string Name, bool On);
    /// <summary>The books whose spells and domains the host lets a character choose from (request 547), beside the rules choice when this player hosts the game.</summary>
    public sealed record BooksChooser(Func<IReadOnlyList<BookEntry>> List, Action<string, bool> Choose);
    public BooksChooser? Books;
    Button _books = null!;
    PopupMenu _bookList = null!;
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
        using var hudSurface = Palette.On(Surface.Hud);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = GameTheme.HudTheme;   // a full screen over black: the HUD surface, not a paper page
        AddChild(new ColorRect { Color = new Color("07080b"), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new Atmosphere { Smoke = 1, LeftShade = 0.5f, Vignette = 0.8f, Embers = 0.8f });

        // Left: header and the list.
        var left = new VBoxContainer { AnchorBottom = 1, OffsetLeft = 88, OffsetRight = 88 + 470, OffsetTop = 64, OffsetBottom = -160 };
        left.AddThemeConstantOverride("separation", Palette.Space2);
        AddChild(left);
        _kicker = Ui.Text("", Ui.TextStyle.Caption, Palette.Accent, 13);
        _kicker.AddThemeFontOverride("font", new FontVariation { BaseFont = Fonts.UiBold, SpacingGlyph = 3 });
        _kicker.ClipText = true;
        left.AddChild(_kicker);
        left.AddChild(Ui.Text("Choose your hero", Ui.TextStyle.Display, UiSkin.Active == UiSkin.Original ? new Color("f4dca6") : Palette.Text, 44));
        _count = Ui.Text("", Ui.TextStyle.Secondary, Palette.TextSecondary, 14);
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
        _detail = new HBoxContainer { AnchorLeft = 0.40f, AnchorRight = 1, AnchorBottom = 1, OffsetRight = -88, OffsetTop = 96, OffsetBottom = -160 };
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
        _description.AddThemeFontSizeOverride("normal_font_size", Palette.Scaled(18));
        _description.AddThemeColorOverride("default_color", Palette.TextSecondary);
        _description.AddThemeConstantOverride("line_separation", 4);
        info.AddChild(_description);

        // 规则那一组单独一排，放在底栏上面：和按钮挤在一排，1600 宽装不下，「开始游戏」会被挤出画面。
        var rulesRow = Ui.HBox(Palette.Space3);
        rulesRow.AnchorTop = rulesRow.AnchorBottom = 1;
        rulesRow.AnchorRight = 1;
        rulesRow.OffsetLeft = 88; rulesRow.OffsetRight = -88; rulesRow.OffsetTop = -150; rulesRow.OffsetBottom = -112;
        AddChild(rulesRow);
        void Switch(Control c) { c.SizeFlagsVertical = SizeFlags.ShrinkCenter; rulesRow.AddChild(c); }
        // 规则选择（上游 zh.6）：桌面（PnP）/ 经典
        _rulesLabel = Ui.Text(UiLanguage.T("Rules"), Ui.TextStyle.Secondary);
        _rulesLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Switch(_rulesLabel);
        _rules = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _rules.AddItem(UiLanguage.T("PnP (by the books)"), 0);
        _rules.AddItem(UiLanguage.T("Classic (as the game plays)"), 1);
        _rules.ItemSelected += index => { Rules?.Choose(index == 1); RefreshTurnBased(); };
        Switch(_rules);
        _pnpRules = Ui.Button(UiLanguage.T("Sub-rules"), () => OpenPnpRules?.Invoke());
        _pnpRules.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _pnpRules.TooltipText = UiLanguage.T("Each part of the tabletop (PnP) rules can be left out by itself; that part is then played as in the classic game.");
        Switch(_pnpRules);
        _turnBased = new CheckBox { Text = UiLanguage.T("Turn-based combat (not finished yet)"), FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _turnBased.Toggled += on => { if (TurnBased != null && on != TurnBased.On()) TurnBased.Choose(on); };
        Switch(_turnBased);
        _partyControl = new CheckBox { Text = UiLanguage.T("Party control (test version)"), FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _partyControl.Toggled += on => { if (PartyControl != null && on != PartyControl.On()) PartyControl.Choose(on); };
        Switch(_partyControl);
        _systems = Ui.Button(UiLanguage.T("Replaced systems"), OpenSystems);
        _systems.FocusMode = FocusModeEnum.None;
        _systems.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Switch(_systems);
        _systemList = new PopupMenu { HideOnCheckableItemSelection = false };
        _systemList.IndexPressed += index => ToggleSystem((int)index);
        AddChild(_systemList);
        _books = Ui.Button(UiLanguage.T("Rule books"), OpenBooks);
        _books.FocusMode = FocusModeEnum.None;
        _books.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _books.TooltipText = UiLanguage.T("Which books' spells and domains a character may choose from. What a character already knows stays.");
        Switch(_books);
        _bookList = new PopupMenu { HideOnCheckableItemSelection = false };
        _bookList.IndexPressed += index => ToggleBook((int)index);
        AddChild(_bookList);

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
        Bottom(Ui.Spacer());
        Bottom(FrontEndUi.KeyHints(("↑ ↓", "Choose"), ("Enter", "Play")));
        Bottom(new Control { CustomMinimumSize = new Vector2(16, 0) });
        // 删除角色：和「新建角色」同一个框体尺寸与样式，只有字色是红的（红字表示危险动作）。
        // 按钮**上面**留一行说明：删不了的时候就在这里写原因，按钮同时变灰。
        var deleteBox = Ui.VBox(2);
        deleteBox.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _deleteHint = Ui.Text("", Ui.TextStyle.Caption, Palette.Danger, 13);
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

    /// <summary>The turn-based switch follows the game; greyed when the module sets it or the classic rules are chosen (it does nothing there).</summary>
    void RefreshTurnBased()
    {
        RefreshPnpRules();
        RefreshSystems();
        _turnBased.Visible = TurnBased != null;
        if (TurnBased == null) return;
        bool fixedByModule = TurnBased.FixedByModule(), classic = Rules?.Classic() ?? false;
        _turnBased.SetPressedNoSignal(TurnBased.On());
        _turnBased.Disabled = fixedByModule || classic;
        _turnBased.TooltipText = UiLanguage.T(fixedByModule ? "This module sets turn-based combat itself."
            : classic ? "Turn-based combat has no effect under the classic rules."
            : "Not finished: turning it on changes nothing for now, combat is not connected to it yet. Off by default. A module that sets it itself decides; it has no effect under the classic rules.");
        RefreshPartyControl();
    }

    /// <summary>The party control switch follows the game; greyed when the module sets it.</summary>
    void RefreshPartyControl()
    {
        _partyControl.Visible = PartyControl != null;
        if (PartyControl == null) return;
        bool fixedByModule = PartyControl.FixedByModule();
        _partyControl.SetPressedNoSignal(PartyControl.On());
        _partyControl.Disabled = fixedByModule;
        _partyControl.TooltipText = UiLanguage.T(fixedByModule ? "This module sets party control itself."
            : "Take direct control of your own henchman, animal companion, familiar or summoned creature from its radial menu, and go back from your own. Off by default; saved games keep the choice. A module that sets it itself decides.");
    }

    /// <summary>The sub-rules mean nothing under the classic rules, so the button is hidden then.</summary>
    void RefreshPnpRules() => _pnpRules.Visible = Rules != null && OpenPnpRules != null && !Rules.Classic();

    /// <summary>The list of replaced systems follows the game: greyed under the classic rules (which play PRC8's), once a
    /// character has entered, and system by system where the module sets it.</summary>
    void RefreshSystems()
    {
        _systems.Visible = Systems != null;
        _books.Visible = Books != null && (Books.List().Count > 0);
        if (Systems == null) return;
        _systems.TooltipText = UiLanguage.T((Rules?.Classic() ?? false) ? "The classic rules always play PRC8's systems."
            : Systems.Locked() ? "A character has entered this game: the versions stay as they are."
            : "PRC8's version or the new one, system by system. Choose before you enter; saved games and the campaign's later chapters keep the choice.");
    }

    void OpenBooks()
    {
        if (Books == null) return;
        FillBooks();
        var at = _books.GetScreenPosition();
        _bookList.ResetSize();
        _bookList.Position = new Vector2I((int)at.X, (int)at.Y - _bookList.Size.Y - 4);
        _bookList.Popup();
    }

    void FillBooks()
    {
        if (Books == null) return;
        _bookList.Clear();
        foreach (var b in Books.List())
        {
            _bookList.AddCheckItem(UiLanguage.T(b.Name));
            _bookList.SetItemChecked(_bookList.ItemCount - 1, b.On);
        }
    }

    void ToggleBook(int index)
    {
        if (Books == null) return;
        var list = Books.List();
        if (index < 0 || index >= list.Count) return;
        Books.Choose(list[index].Code, !list[index].On);
        FillBooks();
    }

    void OpenSystems()
    {
        if (Systems == null) return;
        FillSystems();
        var at = _systems.GetScreenPosition();
        _systemList.ResetSize();
        _systemList.Position = new Vector2I((int)at.X, (int)at.Y - _systemList.Size.Y - 4);
        _systemList.Popup();
    }

    void FillSystems()
    {
        if (Systems == null) return;
        bool classic = Rules?.Classic() ?? false, locked = Systems.Locked();
        _systemList.Clear();
        foreach (var s in Systems.List())
        {
            _systemList.AddCheckItem(UiLanguage.T(s.Name));
            int i = _systemList.ItemCount - 1;
            _systemList.SetItemChecked(i, !classic && s.New);
            _systemList.SetItemDisabled(i, classic || locked || s.Fixed);
            _systemList.SetItemTooltip(i, s.Fixed ? UiLanguage.T("This module sets this system itself.") : UiLanguage.T(s.Description));
        }
    }

    void ToggleSystem(int index)
    {
        if (Systems == null) return;
        var list = Systems.List();
        if (index < 0 || index >= list.Count || _systemList.IsItemDisabled(index)) return;
        Systems.Choose(list[index].Code, !list[index].New);
        FillSystems();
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
                : "Choose before you enter; saved games and the campaign's later chapters keep the choice.\nPnP: new abilities and systems work as in the tabletop books.\nClassic: closer to how the game plays; many of the tabletop-only parts are off, and the new systems (psionics, incarnum and the like) are off by default: PRC8's own are used.\nA few things are the same in both. Don't switch for a character already in play.");
        }
        RefreshTurnBased();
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
    }

    void BuildCards()
    {
        using var hudSurface = Palette.On(Surface.Hud);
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
            var name = Ui.Text(h.Entry.Name.Length > 0 ? h.Entry.Name : "Unnamed", Ui.TextStyle.Strong, Palette.Text, 17);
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
            // 卡片上的 ✕：和底部的「删除角色」同一条路，先弹确认；只给能删的（自己角色库里的）角色
            if (_mode == VaultMode.Local && h.Own)
            {
                var remove = IconButton.Create("close", UiLanguage.T("Move the chosen character to the recycle bin."), 30, 14, () => { card.GrabFocus(); Select(index); DeleteSelected(); });
                remove.FocusMode = FocusModeEnum.None;
                remove.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                remove.Name = "DeleteCard";
                row.AddChild(remove);
            }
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
                else if (e.IsActionPressed("ui_accept") && !Asking) { Play(); card.AcceptEvent(); }   // a question's Enter is its own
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
        UpdateDeleteButton();
        if (changed) FrontEndUi.FadeIn(_portrait, 0.25);
    }

    // ------------------------------------------------------------------ 删除角色

    /// <summary>A question is open over the screen: Enter answers it, not the card under it.</summary>
    bool Asking => GetChildren().OfType<ConfirmOverlay>().Any();

    /// <summary>Moves the chosen character of the player's own vault to the recycle bin, once confirmed.</summary>
    void DeleteSelected()
    {
        if (!CanDelete()) return;
        var entry = _heroes[_selected].Entry;
        string name = entry.Name.Length > 0 ? entry.Name : UiLanguage.T("this character");
        ConfirmOverlay.Show(this, UiLanguage.T("Delete character"),
            UiLanguage.F("{0} will be moved to the recycle bin, and can be restored from there.", name),
            UiLanguage.T("Delete"), () => Delete(entry), danger: true);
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
            _delete.TooltipText = UiLanguage.T("Move the chosen character to the recycle bin.");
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
                UiLanguage.T("Characters in the original game's user folder can't be deleted here, only those in OpenWinter's own vault."));
        return ("", UiLanguage.T("Choose a character first."));
    }

    void Delete(CharacterEntry entry)
    {
        // Windows asks in a box of its own, which stops the game until it is answered, when another program has the file open: look first.
        var error = InUse(entry.File) ? Error.FileAlreadyInUse : OS.MoveToTrash(entry.File);
        _heroes.Clear();
        _heroes.AddRange(ReadLocalVault());
        _selected = -1;
        Present();
        if (error != Error.Ok)
            ConfirmOverlay.Show(this, UiLanguage.T("Delete character"),
                UiLanguage.F("Could not move {0} to the recycle bin: another program may have it open, or it is read-only.", entry.File), UiLanguage.T("Close"), () => { }, cancel: false);
    }

    static bool InUse(string file)
    {
        try { using var f = new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None); return false; }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return true; }
    }

    static Control StatTile(string name, int value)
    {
        using var hudSurface = Palette.On(Surface.Hud);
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
        if (!Visible || _notice != null || Asking || e is not InputEventKey { Pressed: true, Echo: false } k) return;   // the note or question is answered first
        if (k.Keycode is Key.Enter or Key.KpEnter) { Play(); GetViewport().SetInputAsHandled(); }
    }
}
