using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// PRC8's own conversations of the invoker, truenamer and shadowcaster (the server's "dialog-style" notify names the system
/// and the rite): shown as a rite card in the system's colours, centred, with the choices as a grid of tablets,
/// in place of a conversation with oneself at the foot of the screen. The choices are PRC8's, sent back as replies.
/// </summary>
public partial class DialogPanel
{
    string _riteKind = "", _riteTitle = "";
    PanelContainer? _rite;
    Label _riteSystem = null!, _riteName = null!;
    RichTextLabel _riteText = null!;
    GridContainer _riteGrid = null!;
    ScrollContainer _riteScroll = null!, _riteTextScroll = null!, _riteCodexScroll = null!;
    VBoxContainer _riteCodex = null!, _riteChoices = null!;
    /// <summary>A long list's way out (完成, 离开): a quiet row under the tablets, not a tablet of its own.</summary>
    VBoxContainer? _riteFooter;
    Control _riteSide = null!;
    RiteSeal _riteSeal = null!;
    RiteBackdrop _riteBackdrop = null!;
    bool _riteLong, _riteCompact;

    bool InRite => _riteKind.Length > 0;

    readonly record struct RiteTheme(Color Main, Color Deep, Color Ember);

    static RiteTheme RiteColours(string kind) => kind switch
    {
        "invocation" => new(new Color("c2457a"), new Color("1f0a16f4"), new Color("f2cf86")),
        "utterance" => new(new Color("d9b45a"), new Color("1d180cf4"), new Color("fff1c4")),
        "mystery" => new(new Color("8a8ce0"), new Color("111226f4"), new Color("c9cbff")),
        "binder" => new(new Color("5fae9a"), new Color("0c1a17f4"), new Color("c8f0e2")),
        "incarnum" => new(new Color("4f9fe0"), new Color("0b1424f4"), new Color("bfe2ff")),
        "maneuver" => new(new Color("d0563c"), new Color("1f0c09f4"), new Color("ffd2a8")),
        "teleport" => new(new Color("6ac6d6"), new Color("0b1a1ef4"), new Color("d2f6fb")),
        "shift" => new(new Color("a7b85a"), new Color("151a0bf4"), new Color("eef5c4")),
        "divine" => new(new Color("e0b54a"), new Color("1e180af4"), new Color("fff0bf")),
        "psionic" => new(new Color("b073d8"), new Color("170c22f4"), new Color("ecd2ff")),
        "exalted" => new(new Color("d8d2b8"), new Color("17161af4"), new Color("fffbe8")),
        "forsaker" => new(new Color("9c8b78"), new Color("15110df4"), new Color("e8c39a")),
        "heritage" => new(new Color("6fae5a"), new Color("0f1a0bf4"), new Color("d6f2c4")),
        "factotum" => new(new Color("c98d4a"), new Color("1d1309f4"), new Color("ffe0b8")),
        "vampire" => new(new Color("b2333d"), new Color("1c080af4"), new Color("ff9fa2")),
        "options" => new(new Color("c9a46a"), new Color("17120cf4"), new Color("ffe6b8")),
        // Arcane magic: the wizard's azure lit by candle gold. A single choice: plain brass, the card itself the only ornament.
        "arcane" or "spellbook" => new(new Color("6b8ce8"), new Color("0d1226f4"), new Color("ffd98a")),
        // Crafting: worked iron lit by the forge's glow.
        "craft" => new(new Color("a9a196"), new Color("15120ef4"), new Color("ff9a4a")),
        "choice" => new(new Color("b39a74"), new Color("17130ef4"), new Color("f5e2c0")),
        _ => new(Palette.Accent, new Color("15130ff4"), Palette.AccentBright),
    };

    void ListenForRites()
    {
        if (Session == null) return;
        Session.NotifyReceived += n =>
        {
            if (n.Kind != "dialog-style") return;
            using var doc = JsonDocument.Parse(n.Json);
            _riteKind = doc.RootElement.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
            _riteTitle = doc.RootElement.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        };
    }

    void BuildRite()
    {
        _rite = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        // Hangs from a little above the middle and grows down with its choices.
        _rite.AnchorLeft = _rite.AnchorRight = 0.5f;
        _rite.AnchorTop = _rite.AnchorBottom = 0.16f;
        _rite.GrowHorizontal = GrowDirection.Both;
        _rite.GrowVertical = GrowDirection.End;
        AddChild(_rite);
        _riteBackdrop = new RiteBackdrop();
        _rite.AddChild(_riteBackdrop);
        var box = Ui.VBox(8);
        box.MouseFilter = MouseFilterEnum.Ignore;
        _rite.AddChild(box);
        // The heading: the system's seal, large, beside its name and the rite's.
        var head = Ui.HBox(14);
        head.MouseFilter = MouseFilterEnum.Ignore;
        box.AddChild(head);
        _riteSeal = new RiteSeal { CustomMinimumSize = new Vector2(64, 64), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_riteSeal);
        var names = Ui.VBox(2);
        names.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(names);
        _riteSystem = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary, 12);
        _riteSystem.AddThemeFontOverride("font", Fonts.UiBold);
        names.AddChild(_riteSystem);
        _riteName = Ui.Text("", Ui.TextStyle.Heading, Palette.AccentBright, 26);
        _riteName.AddThemeFontOverride("font", Fonts.DisplayBold);
        names.AddChild(_riteName);
        box.AddChild(new Divider { Fade = Divider.FadeMode.End, CustomMinimumSize = new Vector2(0, 1), Name = "RiteRule" });
        _riteText = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Pass, SelectionEnabled = false,
        };
        ReadingFonts(_riteText, 18);
        _riteText.AddThemeColorOverride("default_color", Palette.Text);
        // A long line (a vestige's whole description on the confirmation step) scrolls on its own, so the choices stay on screen.
        _riteTextScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _riteTextScroll.AddChild(_riteText);
        box.AddChild(_riteTextScroll);
        // A long description (a vestige's, a soulmeld's) is a codex in a column of its own; the choices beside it.
        var body = Ui.HBox(18);
        body.MouseFilter = MouseFilterEnum.Ignore;
        box.AddChild(body);
        var side = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.5f, Visible = false };
        side.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.28f), 3, null, 0, 16, 12));
        _riteSide = side;
        body.AddChild(side);
        _riteCodexScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        side.AddChild(_riteCodexScroll);
        _riteCodex = Ui.VBox(6);
        _riteCodex.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _riteCodexScroll.AddChild(_riteCodex);
        _riteChoices = Ui.VBox(8);
        _riteChoices.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(_riteChoices);
        _riteScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _riteChoices.AddChild(_riteScroll);
        _riteGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _riteGrid.AddThemeConstantOverride("h_separation", 8);
        _riteGrid.AddThemeConstantOverride("v_separation", 6);
        _riteScroll.AddChild(_riteGrid);
    }

    /// <summary>A step of a rite: the system and the rite's name, PRC8's line, and its choices as tablets.</summary>
    void ShowRite(DialogMessage m, bool opening)
    {
        if (_rite == null) BuildRite();
        var theme = RiteColours(_riteKind);
        _content.Visible = false;
        _rite!.Visible = true;
        _riteShownAt = Time.GetTicksMsec();
        Underneath(true);
        _scrim.QueueRedraw();

        var frame = Styles.Box(theme.Deep, 4, theme.Main with { A = 0.5f }, 1, 24, 18, shadow: 28, shadowAlpha: 0.75f);
        frame.BorderWidthTop = 3;
        frame.BorderColor = theme.Main with { A = 0.65f };
        _rite.AddThemeStyleboxOverride("panel", frame);
        _riteSystem.Text = UiLanguage.T(_riteKind switch
        {
            "invocation" => "Invocation rite", "utterance" => "Truename rite", "mystery" => "Shadow rite",
            "binder" => "Pact magic", "incarnum" => "Incarnum", "maneuver" => "Martial discipline",
            "teleport" => "Teleportation", "shift" => "Shapeshifting",
            "divine" => "Divine magic", "psionic" => "Psionics", "exalted" => "Exalted vow", "forsaker" => "Forsaker",
            "heritage" => "Racial heritage", "factotum" => "Factotum", "vampire" => "Template", "options" => "Adventurer's handbook",
            "arcane" => "Arcane magic", "choice" => "Choose one", "spellbook" => "Spellbook", "craft" => "Crafting", _ => "Rite",
        });
        _riteSystem.AddThemeColorOverride("font_color", theme.Main);
        _riteName.Text = UiLanguage.T(_riteTitle);
        _riteName.AddThemeColorOverride("font_color", theme.Main.Lightened(0.25f));
        if (_rite.FindChild("RiteRule", true, false) is Divider rule) { rule.Color = theme.Main with { A = 0.55f }; rule.QueueRedraw(); }
        foreach (var seal in new[] { _riteSeal, _riteBackdrop.Seal })
        {
            seal.Kind = _riteKind;
            seal.Theme = theme;
            seal.Seed = SeedOf(_riteTitle);
            seal.QueueRedraw();
        }
        string said = ChatPhrases.Dialog(m.Text, UiLanguage.T);
        _riteLong = IsLong(said);
        _riteCompact = false;   // set by a short menu laid out as a circle (DialogPanel.Layouts.cs)
        foreach (var c in _riteCodex.GetChildren()) { _riteCodex.RemoveChild(c); c.QueueFree(); }
        _riteSide.Visible = _riteLong;
        _riteTextScroll.Visible = !_riteLong;
        if (_riteLong) BuildCodex(said, theme, _riteCodex);
        else _riteText.Text = Markup(said);

        foreach (var c in _riteGrid.GetChildren()) { _riteGrid.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _replies.GetChildren()) { _replies.RemoveChild(c); c.QueueFree(); }
        _indexes.Clear();
        // Every choice at once (the server unpages PRC8's ten a page): a long list in three columns.
        _riteGrid.Columns = _riteLong ? 1 : m.Replies.Count > 16 ? 3 : m.Replies.Count > 6 ? 2 : 1;
        if (_riteFooter == null)
        {
            _riteFooter = Ui.VBox(0);
            _riteChoices.AddChild(_riteFooter);
        }
        foreach (var c in _riteFooter.GetChildren()) { _riteFooter.RemoveChild(c); c.QueueFree(); }
        var footers = new List<(int Index, string Text)>();
        int n = 1;
        foreach (var (index, text) in m.Replies)
        {
            int choice = index;
            _indexes.Add(choice);
            if (m.Replies.Count > 6 && ParseReply(text).Kind == ReplyKind.Normal && IsFooter(ChatPhrases.Dialog(ParseReply(text).Text, UiLanguage.T)))
            {
                footers.Add((index, text));
                continue;
            }
            _riteGrid.AddChild(Tablet(n, text, theme, () => Reply?.Invoke(choice), choice));
            n++;
        }
        // A layout of the rite's own lays its footers out itself; the tablets' go in the row under them.
        if (!ShowForge(m, theme)) Leftovers(footers, _riteFooter);
        _riteFooter.Visible = _riteFooter.GetChildCount() > 0;
        Callable.From(FitRite).CallDeferred();
        GetTree().CreateTimer(0.05).Timeout += FitRite;   // again once the tablets have their wrapped height
        GetTree().CreateTimer(0.2).Timeout += FitRite;    // and once a long line has wrapped (its scroll's height)
        if (opening)
        {
            Modulate = Modulate with { A = 0 };
            var tw = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tw.TweenProperty(this, "modulate:a", 1f, 0.2);
        }
        _speakerId = m.Speaker;
    }

    void FitRite()
    {
        if (_rite == null) return;
        // The forge lays more pieces in a row; a codex sits beside the choices. The card keeps clear of the minimap and clock
        // column on the right (about 240 wide), centred so the left side matches: at 1280×720 a long card is 800 wide.
        float width = Math.Min(_riteLong ? 1080 : _riteCompact ? 560 : _forge is { Visible: true } ? 880 : 780, Math.Max(520, Size.X - 480));
        // The handbook keeps one size on every page, so moving between them doesn't jump (PinHandbookFooter).
        bool book = IsHandbook && _forge is { Visible: true };
        _rite.CustomMinimumSize = new Vector2(width, book ? HandbookHeight : 0);
        if (_riteChoices.GetParent() is Control body) body.SizeFlagsVertical = book ? SizeFlags.ExpandFill : SizeFlags.Fill;
        if (_forge != null) _forge.SizeFlagsVertical = book ? SizeFlags.ExpandFill : SizeFlags.Fill;
        _rite.OffsetLeft = -width / 2;
        _rite.OffsetRight = width / 2;
        _riteText.CustomMinimumSize = new Vector2(width - 50, 0);   // wrap at the card's width before measuring
        // Choices scroll rather than run under the menu bar at the bottom right: on a short screen (720) 240 is what is left
        // between the card's heading and the bar.
        float choices = Math.Min(_riteGrid.GetCombinedMinimumSize().Y, Math.Max(160, Math.Min(Size.Y * 0.55f, Size.Y - 480)));
        _riteScroll.CustomMinimumSize = new Vector2(0, choices);
        // Everything else on the card as laid out (heading, choices, the exit line): what is left of 84% of the screen below
        // the card's top is the most the text may take. A tablet's wrapping label asks for a tall size before it has its width,
        // so the grid's minimum is no guide; the card's laid-out height is (the later passes see it).
        float others = _rite.Size.Y > 0 ? _rite.Size.Y - _riteTextScroll.Size.Y : 260;
        float room = Math.Max(140, GetViewportRect().Size.Y * 0.8f - others);
        _riteTextScroll.CustomMinimumSize = new Vector2(0, Math.Min(Math.Max(_riteText.GetContentHeight(), _riteText.GetCombinedMinimumSize().Y), room));
        if (_riteLong)
        {
            _riteChoices.CustomMinimumSize = new Vector2(Math.Min(380, width * 0.36f), 0);
            _riteCodex.CustomMinimumSize = new Vector2(width - _riteChoices.CustomMinimumSize.X - 100, 0);
            _riteCodexScroll.CustomMinimumSize = new Vector2(0, Math.Min(_riteCodex.GetCombinedMinimumSize().Y, GetViewportRect().Size.Y * 0.62f));
        }
        else _riteChoices.CustomMinimumSize = Vector2.Zero;
        _rite.OffsetTop = 0;
        _rite.OffsetBottom = 0;
        _rite.Size = Vector2.Zero;
        _rite.ResetSize();
    }

    /// <summary>
    /// A rite card (the handbook and the other restyled PRC8 windows) sits under the HUD's windows, so a window one of its
    /// choices opens (appearance workshop, bazaar, racial choices…) comes up on top of it (the user, 12-06 "彈窗應該要在最上面").
    /// A spoken conversation keeps its own layer above the HUD and the script fades.
    /// </summary>
    /// <summary>
    /// When this step's cards came up. A click in the first moments after a page changes is the tail of the click (or the
    /// second of a double click) that opened it, landing on whatever card now sits under the pointer: the user's video
    /// (12-07) shows the handbook's natural weapon page opening with 徒手 right where 选择主自然武器 was, and 徒手 being sent.
    /// </summary>
    ulong _riteShownAt;

    /// <summary>A card may answer: not within 0.4 s of its page coming up.</summary>
    bool RiteSettled => Time.GetTicksMsec() - _riteShownAt >= 400;

    void Underneath(bool under)
    {
        if (GetParent() is CanvasLayer layer) layer.Layer = under ? -1 : 6;
    }

    void HideRite()
    {
        Underneath(false);
        if (_rite != null) _rite.Visible = false;
        if (_forge != null) _forge.Visible = false;
        _content.Visible = true;
    }

    /// <summary>A choice: its text, no number (the user, 12-04: the keys 1-9 still pick); lit in the system's colour on hover.</summary>
    Control Tablet(int number, string raw, RiteTheme theme, Action chosen, int index = -1)
    {
        var (kind, _, text) = ParseReply(raw);
        if (kind == ReplyKind.Normal) text = ChatPhrases.Dialog(text, UiLanguage.T);
        else text = UiLanguage.T(text);
        text = NwnText.Strip(text);   // a choice PRC8 colours (ActionString) is shown in the card's own colours
        text = text.Replace("DC ", "DC ");   // 「攀爬 DC 10」 never breaks between DC and its number
        var tablet = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var normal = Styles.Box(new Color(0, 0, 0, 0.35f), 2, theme.Main with { A = 0.3f }, 1, 10, 6);
        var hover = Styles.Box(theme.Main with { A = 0.2f }, 2, theme.Ember, 1, 10, 6);
        tablet.AddThemeStyleboxOverride("panel", normal);
        tablet.MouseEntered += () => tablet.AddThemeStyleboxOverride("panel", hover);
        tablet.MouseExited += () => tablet.AddThemeStyleboxOverride("panel", normal);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        tablet.AddChild(row);
        if (kind == ReplyKind.Normal)
        {
            // The feat's, skill's or soulmeld's own icon when the value names one, else the system's mark.
            Control glyph = SpellIcon(index) is { } picture
                ? new RuneSigil("aura", theme) { MouseFilter = MouseFilterEnum.Ignore, Picture = picture, CustomMinimumSize = new Vector2(34, 34), SizeFlagsVertical = SizeFlags.ShrinkCenter }
                : Glyph(text, theme, 30);
            row.AddChild(glyph);
            tablet.MouseEntered += () => LightAny(glyph, true);
            tablet.MouseExited += () => LightAny(glyph, false);
        }
        var label = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        ReadingFonts(label, 16);
        label.AddThemeColorOverride("default_color", kind == ReplyKind.Normal ? Palette.Text : Palette.TextSecondary);
        label.Text = Markup(text);
        row.AddChild(label);
        tablet.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && RiteSettled) chosen(); };
        return tablet;
    }

    /// <summary>A choice's mark: where a chakra sits on a body, a vestige's own seal, else the system's seal.</summary>
    Control Glyph(string text, RiteTheme theme, float size)
    {
        string plain = NwnText.Strip(text);
        Control g = AbilityMark.Of(plain) is var ability and >= 0 ? new AbilityMark { Ability = ability, Theme = theme }
            : _riteKind == "incarnum" && ChakraFigure.Knows(plain)
            ? new ChakraFigure { Theme = theme, Chakra = plain }
            : new RiteSeal { Kind = _riteKind, Theme = theme, Seed = SeedOf(plain), Alpha = 0.95f };
        g.CustomMinimumSize = new Vector2(size, size);
        g.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return g;
    }

    static void SetLit(Control glyph, bool on)
    {
        if (glyph is RiteSeal s) s.Lit = on;
        else if (glyph is AbilityMark a) a.Lit = on;
        else if (glyph is ChakraFigure f) f.Lit = on;
    }

    /// <summary>The scrim of a rite: the whole screen dimmed in the system's deep colour.</summary>
    bool DrawRiteScrim()
    {
        if (!InRite || _rite is not { Visible: true }) return false;
        var s = _scrim.Size;
        var deep = RiteColours(_riteKind).Deep with { A = 0.62f };
        _scrim.DrawRect(new Rect2(Vector2.Zero, s), deep);
        return true;
    }
}
