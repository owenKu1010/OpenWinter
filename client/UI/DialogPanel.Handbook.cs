using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// PRC8's options (the dynamic conversation prc_switchesc, the PRC Options feat): its first page as an adventurer's
/// handbook. Each entry the script offers this character becomes a card with its own drawn emblem and a line saying
/// what it is for, sorted into chapters (the character, companions, magic, the road, the table's rules). The pages
/// past the first are PRC's own and show as rite cards as before. An entry this table doesn't know still shows, as a
/// plain card in the last chapter.
///
/// The two rule sides differ (request 414, <see cref="RulesInfo"/>): a ribbon says which this game plays; the template
/// and level adjustment cards say what they do on this side, with a corner tag; under the tabletop rules with the new
/// templates the template card doesn't open PRC8's templates but lists the character's own (taken at creation or in
/// play, as 3.5 has it); the table's rules chapter shows each replaced system, the version played and whether it is
/// locked. Without the notify the handbook is as before.
/// </summary>
public partial class DialogPanel
{
    const string OptionsScript = "prc_switchesc";

    /// <summary>The entries of the first page by the value PRC8 gives each: chapter, emblem, what it does.</summary>
    static readonly Dictionary<int, (string Chapter, string Emblem, string Line)> OptionEntries = new()
    {
        [9] = ("Your character", "mask", "Take on a template such as half-celestial or lycanthrope: new powers, a level adjustment."),
        [41] = ("Your character", "scales", "Pay experience to lower your level adjustment, as Unearthed Arcana allows."),
        [10] = ("Your character", "mirror", "Change your face, hair and body."),
        [52] = ("Your character", "grip", "Wield a weapon in one hand or two, or a polearm."),
        [8] = ("Your character", "claw", "Choose which natural weapon strikes first."),
        [6] = ("Companions", "banner", "Register this character as a cohort others can recruit with Leadership."),
        [7] = ("Companions", "crown", "Recruit, dismiss and look after your cohorts."),
        [56] = ("Companions", "moon", "Choose the cohort of a Hathran."),
        [2] = ("Magic", "star", "Research, learn and forget epic spells, and set your contingencies."),
        [12] = ("Magic", "burnt", "Wipe the PRC spellbook clean (testing)."),
        [3] = ("The road", "pouch", "Buy scrolls, components and other common goods."),
        [4] = ("The road", "lens", "Identify everything in your pack at once."),
        [42] = ("The road", "map", "Travel to an encounter area to fight for experience."),
        [35] = ("The road", "sword", "Buy and awaken a legacy weapon (Weapons of Legacy)."),
        [5] = ("The road", "shade", "Join the Shadowlords of Teflammar, a prerequisite of that class."),
        [1] = ("The table's rules", "cog", "Change PRC's switches: how its rules play in this game."),
        [11] = ("The table's rules", "scroll", "Other options: shapes, companions, spells and more."),
    };

    static readonly string[] OptionChapters = ["Your character", "Companions", "Magic", "The road", "The table's rules"];

    /// <summary>
    /// A page of the handbook that isn't PRC8's: another line's own window, opened from a card in a chapter (the dragonblood
    /// rebirth and the bazaar are built in; K's legendary locations add one). Title and Line are UI keys (translated here);
    /// Shown says whether this character sees it (null: always); Tag is a corner tag ("New", "Old version") or null.
    /// </summary>
    public sealed record HandbookPage(string Chapter, string Title, string Line, string Emblem, Action Open, Func<RulesInfo?, bool>? Shown = null, string? Tag = null);

    /// <summary>The extra pages, by any window that wants a card in the handbook (add once, at start).</summary>
    public static readonly List<HandbookPage> HandbookPages = [];

    /// <summary>This rite is the Adventurer's Handbook (its first page or one of its pages).</summary>
    bool IsHandbook => _riteScript.Equals(OptionsScript, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every page of the handbook the same size as its first (the user, 12-06: "再點擊裡面的子選項 他本身頁面不會置底 不流暢"):
    /// the page's words scroll from the top in the room the card has, and its buttons (the trailing right-aligned row:
    /// 离开, 否, 买断 ...) stay at the foot where the first page has 离开. The card's height is set in FitRite.
    /// </summary>
    void PinHandbookFooter(VBoxContainer into)
    {
        var kids = into.GetChildren().OfType<Control>().ToList();
        if (kids.Count == 0) return;
        Control? foot = kids[^1] is HBoxContainer { Alignment: BoxContainer.AlignmentMode.End } row && kids.Count > 1 ? row : null;
        var body = kids.Where(k => k != foot).ToList();
        if (body.Count == 1 && body[0] is ScrollContainer own) own.SizeFlagsVertical = SizeFlags.ExpandFill;   // the first page scrolls itself
        else
        {
            var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "HandbookPageScroll" };
            var page = Ui.VBox(10);
            page.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(page);
            foreach (var k in body) { into.RemoveChild(k); page.AddChild(k); }
            into.AddChild(scroll);
            into.MoveChild(scroll, 0);
        }
    }

    /// <summary>The handbook card's height: the first page's, on every page.</summary>
    /// It ends above the HUD's bottom bars (quickbar, the menu row): the handbook now sits under the HUD (Underneath).
    float HandbookHeight => Math.Min(Math.Min(GetViewportRect().Size.Y * 0.74f, 680), GetViewportRect().Size.Y * 0.84f - 160);

    /// <summary>The options' first page as the handbook, when this is it.</summary>
    bool ShowOptionsHub(DialogMessage m, RiteTheme theme, VBoxContainer into)
    {
        if (!_riteScript.Equals(OptionsScript, StringComparison.OrdinalIgnoreCase) || _riteStage != 0) return false;
        var entries = new List<(int Index, int Value, string Text)>();
        var rest = new List<(int Index, string Text)>();
        foreach (var (index, text) in m.Replies)
        {
            string shown = ChatPhrases.Dialog(ParseReply(text).Text, UiLanguage.T);
            if (string.IsNullOrWhiteSpace(shown)) continue;
            if (_riteValues.TryGetValue(index, out int value) && !IsFooter(shown)) entries.Add((index, value, shown.TrimEnd('。', '.')));
            else rest.Add((index, shown));
        }
        if (entries.Count < 3) return false;

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, 300), SizeFlagsVertical = SizeFlags.ExpandFill };   // the card's height (HandbookHeight) gives it the rest
        var pages = Ui.VBox(12);
        pages.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(pages);
        into.AddChild(scroll);
        var info = RulesInfo.Current;
        if (Session != null) LegacyWindow.Probe(Session);
        if (Session != null) EpicWindow.Probe(Session);
        if (Session != null) CohortRecruitWindow.Probe(Session);   // G6: are cards 6, 7 and 56 the engine's?
        if (Session != null && CharacterPanel.Feats == null) Session.Request("character");   // the feats the extra cards look for (A4 touchstone)   // A4: is card 2 the engine's?   // K2: are cards 4 and 35 the engine's?
        if (info != null) pages.AddChild(SideRibbon(info, theme));
        foreach (string chapter in OptionChapters.Append(""))
        {
            var here = entries.Where(e => (OptionEntries.TryGetValue(e.Value, out var o) ? o.Chapter : "") == chapter).ToList();
            if (chapter.Length == 0) here = entries.Where(e => !OptionEntries.ContainsKey(e.Value)).ToList();
            var systems = chapter == "The table's rules" && info != null ? info.Systems : [];
            if (here.Count == 0 && systems.Count == 0 && !HandbookPages.Any(x => x.Chapter == chapter && (x.Shown?.Invoke(info) ?? true))) continue;
            pages.AddChild(ChapterHeading(chapter.Length > 0 ? UiLanguage.T(chapter) : UiLanguage.T("More"), theme));
            var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 10);
            grid.AddThemeConstantOverride("v_separation", 10);
            foreach (var e in here)
            {
                var side = Side(e.Value, info);
                if (e.Value == 10 && OpenLook != null)
                {
                    // PRC8's appearance pages (510–595) are the appearance workshop now: body, head, wings, tail, portrait
                    // and the look of what is worn, with a 3D preview (CCOH batch 1, request 459).
                    grid.AddChild(OptionCard(-1, e.Value, UiLanguage.T("Appearance workshop"), theme,
                        UiLanguage.T("Change your face, hair and body, your portrait, and the look of what you wear."), null, false, "mirror", OpenLook));
                    continue;
                }
                if (e.Value is 1 or 11 && OpenRules != null && HostsRules?.Invoke() == true)
                {
                    // PRC8's "other options" (11) were the PW CD-key check (a switch, on the rules page now) and the PnP
                    // wild-shape slots (the shapechange window's quick slots, A7 shift-quick): one rules card stands for both.
                    if (e.Value == 11 && here.Any(o => o.Value == 1)) continue;
                    // PRC8's switch pages (a list of variable names, ±1 at a time) are the game's own rules page now: each
                    // switch named, explained, with its default and the book's value (PrcSwitchCatalog), beside the PnP sub-rules.
                    grid.AddChild(OptionCard(-1, e.Value, UiLanguage.T("Game rules"), theme,
                        UiLanguage.T("Every rule of this game in one place: the tabletop parts, the 3.5 behaviours and the finer rules, each explained."), null, false, "cog", OpenRules));
                    continue;
                }
                if (info != null && info.HandbookCards.Contains(e.Value) && Session != null)
                {
                    // Request 679: the server runs this card's own script (fork_handbook.2da: 5 shadowlords, 8 natural weapon,
                    // 42 encounter areas, 52 wielding), which asks with its own prompt-choice; PRC8's page is not opened.
                    int card = e.Value;
                    grid.AddChild(OptionCard(-1, e.Value, e.Text, theme, side.Line, side.Tag, false, null, () => { if (RiteSettled) Session.Request("handbook-card", new { card }); }));
                    continue;
                }
                if (e.Value == 2 && EpicWindow.Last is { Enabled: true } && OpenEpic != null)
                {
                    // A4 zh-epicspells: epic spells in our own window (develop, the radial, seeds, the contingency).
                    grid.AddChild(OptionCard(-1, e.Value, UiLanguage.T("Epic spells"), theme, null, null, false, null, OpenEpic));
                    continue;
                }
                if (e.Value == 4 && LegacyWindow.Native && Session != null)
                {
                    // K2 6de3692c: identify everything the engine's way (identify-all; it answers with a message).
                    grid.AddChild(OptionCard(-1, e.Value, e.Text, theme, null, null, false, null, () => Session.Request("identify-all", new { })));
                    continue;
                }
                if (e.Value == 35 && LegacyWindow.Native && OpenLegacy != null)
                {
                    // K2 6de3692c: Weapons of Legacy in our own window; hidden when the game gives none and the character has none.
                    if (LegacyWindow.Last is { Enabled: false, Owned: 0 }) continue;
                    grid.AddChild(OptionCard(-1, e.Value, UiLanguage.T("Weapons of Legacy"), theme, null, null, false, null, OpenLegacy));
                    continue;
                }
                if (e.Value is 6 or 7 or 56 && CohortRecruitWindow.Native && Session != null)
                {
                    // G6: register, recruit and a Hathran's cohort in our own window (cohort-recruit); PRC8's pages stay when the system is off.
                    int card = e.Value;
                    grid.AddChild(OptionCard(-1, e.Value, e.Text, theme, side.Line, side.Tag, false, null, () => CohortRecruitWindow.OpenFor(Session, card)));
                    continue;
                }
                if (e.Value == 41 && info?.LaBuyoff != null) continue;   // the engine's buy-off card below
                if (e.Value == 12 && OpenSpellbook != null && SpellbookPanel.ResetNative)
                {
                    // P's card 12 (request 682): the spellbook's own reset, class by class, with a preview and choosing again.
                    grid.AddChild(OptionCard(-1, e.Value, UiLanguage.T("Reset a spellbook"), theme,
                        UiLanguage.T("Clear one class's spells and choose them again: the spellbook's Reset button."), null, false, "burnt", OpenSpellbook));
                    continue;
                }
                if (e.Value == 3 && info is { Bazaar: true } && OpenBazaar != null)
                {
                    // The shop is the Curio Bazaar now: the new systems' goods, arms, armour and stock, in its own window.
                    var bazaar = OptionCard(-1, e.Value, UiLanguage.T("Curio Bazaar"), theme, UiLanguage.T("Wares no campaign sells: what the new rules call for, new arms and armour, materials, components, scrolls."), null, false, null, OpenBazaar);
                    grid.AddChild(bazaar);
                    continue;
                }
                if (e.Value == 9 && side.Inert && info != null)
                {
                    grid.AddChild(TemplateSwitchCard(e.Index, e.Text, side.Line!, side.Tag, theme));
                    continue;
                }
                grid.AddChild(OptionCard(e.Index, e.Value, e.Text, theme, side.Line, side.Tag, side.Inert));
            }
            foreach (var sys in systems) grid.AddChild(SystemCard(sys, info!, theme));
            // K3's buy-off (system LABUYOFF): shown whenever there is a level adjustment, whether or not PRC8 listed its option.
            if (chapter == "Your character" && info?.LaBuyoff is { La: > 0 } buy) grid.AddChild(LaBuyoffCard(buy, info, theme));
            // The rebirth has no PRC8 entry: the tabletop rules' own rite (request 425), opened here or by its feat.
            if (chapter == "Your character" && info is { Classic: false } && OpenDragonRite != null)
                grid.AddChild(OptionCard(-1, -1, UiLanguage.T("Dragonblood rebirth"), theme,
                    UiLanguage.T("Fast a day and sleep a day in an egg, and rise a dragonblood (Races of the Dragon)."), "New", false, "scales", OpenDragonRite));
            // F8-81: every template and how it is gained, beside the template card (which switches the next game's version).
            if (chapter == "Your character" && info is { Classic: false } && info.On("TEMPLATES") && info.Catalog.Count > 0)
                grid.AddChild(OptionCard(-1, -1, UiLanguage.T("Templates at a glance"), theme,
                    UiLanguage.T("Every template, how it is gained in play, and whether you could have it."), "Tabletop", false, "mask",
                    () => TemplateGuideNotice.Show(GetParent() ?? this, Session)));
            foreach (var extra in HandbookPages.Where(x => x.Chapter == chapter && (x.Shown?.Invoke(info) ?? true)))
                grid.AddChild(OptionCard(-1, -1, UiLanguage.T(extra.Title), theme, UiLanguage.T(extra.Line), extra.Tag, false, extra.Emblem, extra.Open));
            pages.AddChild(grid);
        }
        Leftovers(rest, into);
        return true;
    }

    /// <summary>What an entry does on this game's side: its line (null: the usual one), the corner tag, and whether it stays shut.</summary>
    static (string? Line, string? Tag, bool Inert) Side(int value, RulesInfo? info)
    {
        if (info == null) return (null, null, false);
        switch (value)
        {
            case 9 when info.Classic:
                return ("Take on one of PRC8's templates, such as half-celestial or lycanthrope: new powers, a level adjustment.", "Classic", false);
            case 9 when info.On("TEMPLATES"):
                string yours = info.Templates.Count == 0 ? UiLanguage.T("none")
                    : string.Join("、", info.Templates.Select(t => t.La != 0 ? UiLanguage.F("{0} (LA {1:+0;-0})", t.Name, t.La) : t.Name));
                return (UiLanguage.F("Under the tabletop rules a template is chosen at creation or gained in play: a bite, a curse, a ritual. Yours: {0}.", yours), "Tabletop", true);
            case 9:
                return ("Take on one of PRC8's templates (this game plays PRC8's templates).", "Old version", false);
            case 41 when info.Classic || !info.PnpLa:
                return (UiLanguage.F("Pay experience to lower your level adjustment, by PRC8's level adjustment table. Yours now: {0}.", info.La), info.Classic ? "Classic" : "Old version", false);
            case 41:
                return (UiLanguage.F("Pay experience to lower your level adjustment, as Unearthed Arcana allows; your race counts its tabletop number. Yours now: {0}.", info.La), "Tabletop", false);
            default:
                return (null, null, false);
        }
    }

    /// <summary>
    /// The template card under the tabletop rules with the new templates (the user, 12-07: "那故意不能點你就應該在pnp顯示只有在prc
    /// 生效 然後也有一個開關"): it says PRC8's template option works only where the game plays PRC8's templates, and a press
    /// switches which templates the next new game plays (GameplaySettings.Systems, as the options' replaced systems do). This
    /// game's version stays: it was written down when the character came in, and the character was checked against it.
    /// </summary>
    Control TemplateSwitchCard(int index, string text, string line, string? tag, RiteTheme theme)
    {
        const string code = Game.Rules.ForkSystems.Templates;
        bool nextNew = Settings.Current.Gameplay.SystemChoices().TryGetValue(code, out bool chosen) ? chosen
            : Game.Rules.ForkSystems.BuiltIn.FirstOrDefault(s => s.Code == code)?.DefaultNew ?? false;
        string words = UiLanguage.T(line) + "\n" + UiLanguage.T("PRC8's template option works only in a game that plays PRC8's templates.")
            + UiLanguage.F(" Next new game: {0}.", UiLanguage.T(nextNew ? "the new templates" : "PRC8's templates"))
            + UiLanguage.T(" Press to switch.");
        Control card = null!;
        card = OptionCard(index, 9, text, theme, words, tag, false, "mask", () =>
        {
            Settings.Update(s => s.Gameplay.ChooseSystem(code, !nextNew));
            if (card.GetParent() is not { } grid) return;
            int at = card.GetIndex();
            var again = TemplateSwitchCard(index, text, line, tag, theme);
            grid.AddChild(again);
            grid.MoveChild(again, at);
            card.QueueFree();
        });
        card.TooltipText = UiLanguage.T("In multiplayer the host's settings decide. The options' Replaced systems page has the same switch.");
        return card;
    }

    /// <summary>
    /// The level-adjustment buy-off done by the engine (K3; the user decided it costs no experience): what may be bought
    /// off and the class levels it asks; a press asks to be sure, then sends la-buyoff {la} (the server answers with a
    /// message and a fresh rules-info).
    /// </summary>
    Control LaBuyoffCard(RulesInfo.Buyoff b, RulesInfo info, RiteTheme theme)
    {
        string state = b.Why switch
        {
            "" => UiLanguage.T("You may buy off 1 now."),
            "levels" => UiLanguage.F("Needs {0} class levels (you have {1}; racial hit dice don't count).", b.Needed, b.ClassLevels),
            _ => UiLanguage.T("Nothing to buy off."),
        };
        string line = UiLanguage.F("No experience is taken: only your level adjustment drops. Yours now: {0}; bought off {1} so far.", info.La, b.Bought) + "\n" + state;
        var card = OptionCard(-1, 41, UiLanguage.T("Buy off level adjustment"), theme, line, "New", b.Why.Length > 0, "scales", () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Buy off level adjustment?"),
                UiLanguage.T("Your level adjustment drops by 1. No experience is taken.")
                + "\n" + UiLanguage.F("Class levels: {0} (needed {1}; racial hit dice don't count).", b.ClassLevels, b.Needed),
                UiLanguage.T("Buy off"), () => Session?.Request("la-buyoff", new { la = b.La })));
        card.Name = "LaBuyoff";
        return card;
    }

    /// <summary>The line above the chapters: which rules this game plays.</summary>
    Control SideRibbon(RulesInfo info, RiteTheme theme)
    {
        var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", Styles.Box(theme.Main with { A = 0.12f }, 4, theme.Main with { A = 0.5f }, 1, 12, 6));
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(new OptionEmblem { Kind = info.Classic ? "shield" : "dice", Main = theme.Main, Ember = theme.Ember, CustomMinimumSize = new Vector2(34, 34), MouseFilter = MouseFilterEnum.Ignore });
        var words = Ui.Text(info.Classic
                ? UiLanguage.T("This game plays the classic rules: every option here is PRC8's own.")
                : UiLanguage.T("This game plays the tabletop rules (D&D 3.5): some options follow the books instead of PRC8. Tagged cards say which."),
            Ui.TextStyle.Caption, theme.Ember.Lightened(0.1f), 13);
        words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        words.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(words);
        box.AddChild(row);
        return box;
    }

    static readonly Dictionary<string, string> SystemEmblems = new()
    {
        ["PSIONICS"] = "mind", ["INCARNUM"] = "soul", ["TEMPLATES"] = "mask", ["COMPONENTS"] = "pouch", ["VARIANTS"] = "branch",
    };

    /// <summary>A replaced system: the version this game plays, whether that can still change, and the character's own record.</summary>
    Control SystemCard(RulesInfo.Sys sys, RulesInfo info, RiteTheme theme)
    {
        bool newOne = !info.Classic && sys.On;
        string line = UiLanguage.F("Played: {0}", UiLanguage.T(newOne ? "the new version" : "PRC8's"));
        if (info.Classic) line += UiLanguage.T(" (the classic rules always play PRC8's)");
        else if (sys.Locked) line += UiLanguage.T(" · locked for this game");
        if (sys.Record is bool mine && mine != newOne)
            line += UiLanguage.F(" · this character was made under {0}", UiLanguage.T(mine ? "the new version" : "PRC8's"));
        var card = OptionCard(-1, -1, UiLanguage.T(sys.Name.Length > 0 ? sys.Name : sys.Code), theme, line, newOne ? "New" : "Old version", true,
            SystemEmblems.GetValueOrDefault(sys.Code, "cog"));
        card.TooltipText = UiLanguage.T(sys.Desc);
        return card;
    }

    Control ChapterHeading(string text, RiteTheme theme)
    {
        var row = Ui.HBox(8);
        var label = Ui.Text(text, Ui.TextStyle.Caption, theme.Ember, 14);
        row.AddChild(label);
        var rule = new ColorRect { Color = theme.Main with { A = 0.35f }, CustomMinimumSize = new Vector2(0, 1), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(rule);
        return row;
    }

    Control OptionCard(int index, int value, string text, RiteTheme theme, string? sideLine = null, string? tag = null, bool inert = false, string? emblemKind = null, Action? pressed = null)
    {
        var known = OptionEntries.TryGetValue(value, out var entry);
        var card = new Button { Name = $"RiteOption{value}", CustomMinimumSize = new Vector2(250, 92), SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
        card.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0.05f, 0.045f, 0.04f, 0.97f), 4, theme.Main with { A = 0.35f }, 1, 10, 8));
        card.AddThemeStyleboxOverride("hover", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.16f), 4, theme.Ember, 1, 10, 8));
        card.AddThemeStyleboxOverride("pressed", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.28f), 4, theme.Ember, 2, 10, 8));
        if (inert)
        {
            // Nothing to open here: a card to read, without the pressed look.
            card.AddThemeStyleboxOverride("hover", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.08f), 4, theme.Main with { A = 0.5f }, 1, 10, 8));
            card.AddThemeStyleboxOverride("pressed", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.08f), 4, theme.Main with { A = 0.5f }, 1, 10, 8));
            card.MouseDefaultCursorShape = CursorShape.Help;
        }
        else if (pressed != null) card.Pressed += pressed;
        else card.Pressed += () => { if (RiteSettled) Reply?.Invoke(index); };
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.SetAnchorsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 10; row.OffsetRight = tag != null ? -50 : -10;   // room for the corner tag
        row.OffsetTop = 8; row.OffsetBottom = -8;
        var emblem = new OptionEmblem { Kind = emblemKind ?? (known ? entry.Emblem : "scroll"), Main = theme.Main, Ember = theme.Ember, CustomMinimumSize = new Vector2(64, 64), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(emblem);
        var words = Ui.VBox(3);
        words.MouseFilter = MouseFilterEnum.Ignore;
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var name = Ui.Text(text, Ui.TextStyle.Body, theme.Ember.Lightened(0.2f), 15);
        name.MouseFilter = MouseFilterEnum.Ignore;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.AddChild(name);
        if (known || sideLine != null)
        {
            var line = Ui.Text(sideLine != null ? UiLanguage.T(sideLine) : UiLanguage.T(entry.Line), Ui.TextStyle.Caption, Palette.TextSecondary, 12);
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            line.MouseFilter = MouseFilterEnum.Ignore;
            words.AddChild(line);
        }
        row.AddChild(words);
        card.AddChild(row);
        // A button doesn't grow with what it holds: grow it to the words once they have wrapped.
        float floor = card.CustomMinimumSize.Y;
        words.MinimumSizeChanged += () => card.CustomMinimumSize = new Vector2(250, Math.Max(floor, words.GetCombinedMinimumSize().Y + 18));
        if (tag != null)
        {
            // The corner tag: which side's rule this card follows.
            var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            badge.AddThemeStyleboxOverride("panel", Styles.Box(tag == "Classic" || tag == "Old version" ? new Color(0.25f, 0.2f, 0.12f, 0.95f) : theme.Main with { A = 0.9f }, 3, null, 0, 6, 1));
            var word = Ui.Text(UiLanguage.T(tag), Ui.TextStyle.Small, tag == "Classic" || tag == "Old version" ? theme.Ember : new Color(0.08f, 0.06f, 0.04f), 11);
            word.MouseFilter = MouseFilterEnum.Ignore;
            badge.AddChild(word);
            badge.SetAnchorsPreset(LayoutPreset.TopRight);
            badge.GrowHorizontal = GrowDirection.Begin;
            badge.OffsetTop = 4; badge.OffsetRight = -4;
            card.AddChild(badge);
        }
        card.MouseEntered += () => emblem.Lit = true;
        card.MouseExited += () => emblem.Lit = false;
        return card;
    }
}

/// <summary>An option's emblem, drawn: a medallion with a small picture of what the entry is for.</summary>
public partial class OptionEmblem : Control
{
    public string Kind = "scroll";
    public Color Main = Colors.Gold, Ember = Colors.White;
    bool _lit;
    public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

    public override void _Draw()
    {
        var c = Size / 2;
        float r = MathF.Min(Size.X, Size.Y) / 2 - 2;
        DrawCircle(c, r, new Color(0.03f, 0.025f, 0.02f, 0.9f));
        DrawArc(c, r, 0, MathF.Tau, 48, Main with { A = _lit ? 1f : 0.7f }, 2, true);
        DrawArc(c, r - 4, 0, MathF.Tau, 48, Main with { A = 0.3f }, 1, true);
        var ink = _lit ? Ember : Ember.Darkened(0.15f);
        float s = r * 0.55f;
        Vector2 P(float x, float y) => c + new Vector2(x, y) * s;
        void Line(float x0, float y0, float x1, float y1, float w = 2) => DrawLine(P(x0, y0), P(x1, y1), ink, w, true);
        void Poly(params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[2 * i], xy[2 * i + 1]);
            DrawColoredPolygon(pts, ink with { A = 0.85f });
        }
        switch (Kind)
        {
            case "mask":   // a theatre mask: a template worn over the self
                DrawCircle(P(0, 0), s * 0.9f, ink with { A = 0.85f });
                DrawCircle(P(-0.35f, -0.15f), s * 0.17f, new Color(0.03f, 0.025f, 0.02f));
                DrawCircle(P(0.35f, -0.15f), s * 0.17f, new Color(0.03f, 0.025f, 0.02f));
                DrawArc(P(0, 0.25f), s * 0.35f, 0.2f, MathF.PI - 0.2f, 12, new Color(0.03f, 0.025f, 0.02f), 2.5f, true);
                break;
            case "scales":
                Line(0, -0.9f, 0, 0.8f); Line(-0.85f, -0.55f, 0.85f, -0.55f); Line(-0.45f, 0.85f, 0.45f, 0.85f, 3);
                foreach (float x in new[] { -0.7f, 0.7f })
                {
                    Line(x, -0.55f, x - 0.25f, 0.1f, 1.2f); Line(x, -0.55f, x + 0.25f, 0.1f, 1.2f);
                    DrawArc(P(x, 0.1f), s * 0.27f, 0, MathF.PI, 10, ink, 2, true);
                }
                break;
            case "mirror":
                DrawArc(P(0, -0.2f), s * 0.62f, 0, MathF.Tau, 32, ink, 2.5f, true);
                Line(0, 0.42f, 0, 0.95f, 3); Line(-0.3f, 0.95f, 0.3f, 0.95f, 2);
                Line(-0.25f, -0.45f, -0.05f, -0.65f, 1.5f);
                break;
            case "grip":
                Line(-0.8f, 0.8f, 0.7f, -0.7f, 3); Line(0.35f, -0.85f, 0.85f, -0.35f, 2.5f);
                DrawCircle(P(-0.3f, 0.3f), s * 0.18f, ink); DrawCircle(P(0.05f, -0.05f), s * 0.18f, ink);
                break;
            case "claw":
                for (int i = -1; i <= 1; i++)
                {
                    var pts = new List<Vector2>();
                    for (int k = 0; k <= 10; k++) { float t = k / 10f; pts.Add(P(i * 0.45f + (t - 0.5f) * 0.5f, -0.8f + t * 1.6f - MathF.Sin(t * MathF.PI) * 0.25f)); }
                    DrawPolyline(pts.ToArray(), ink, 2.5f, true);
                }
                break;
            case "banner":
                Line(-0.6f, -0.9f, -0.6f, 0.95f, 2.5f);
                Poly(-0.6f, -0.85f, 0.7f, -0.85f, 0.45f, -0.4f, 0.7f, 0.05f, -0.6f, 0.05f);
                break;
            case "crown":
                Poly(-0.8f, 0.5f, -0.8f, -0.3f, -0.4f, 0.1f, 0, -0.6f, 0.4f, 0.1f, 0.8f, -0.3f, 0.8f, 0.5f);
                Line(-0.8f, 0.7f, 0.8f, 0.7f, 3);
                break;
            case "moon":
                DrawCircle(P(0, 0), s * 0.8f, ink with { A = 0.85f });
                DrawCircle(P(0.35f, -0.2f), s * 0.7f, new Color(0.03f, 0.025f, 0.02f));
                break;
            case "star":   // an epic spell: an eight-pointed star over an open book
                for (int k = 0; k < 8; k++) { float a = k * MathF.Tau / 8; Line(0, -0.25f, MathF.Cos(a) * (k % 2 == 0 ? 0.75f : 0.4f), -0.25f + MathF.Sin(a) * (k % 2 == 0 ? 0.75f : 0.4f), 1.8f); }
                Line(-0.85f, 0.75f, 0, 0.55f); Line(0, 0.55f, 0.85f, 0.75f);
                break;
            case "burnt":
                Poly(-0.6f, -0.8f, 0.6f, -0.8f, 0.6f, 0.8f, -0.6f, 0.8f);
                DrawCircle(P(0.15f, 0.2f), s * 0.35f, new Color(0.03f, 0.025f, 0.02f));
                break;
            case "pouch":
                DrawCircle(P(0, 0.25f), s * 0.65f, ink with { A = 0.85f });
                Poly(-0.35f, -0.35f, 0.35f, -0.35f, 0.2f, -0.75f, -0.2f, -0.75f);
                Line(-0.5f, -0.35f, 0.5f, -0.35f, 2);
                break;
            case "lens":
                DrawArc(P(-0.15f, -0.15f), s * 0.5f, 0, MathF.Tau, 28, ink, 2.5f, true);
                Line(0.22f, 0.22f, 0.8f, 0.8f, 4);
                break;
            case "map":
                Poly(-0.85f, -0.6f, -0.3f, -0.8f, 0.3f, -0.6f, 0.85f, -0.8f, 0.85f, 0.6f, 0.3f, 0.8f, -0.3f, 0.6f, -0.85f, 0.8f);
                var dark = new Color(0.03f, 0.025f, 0.02f);
                DrawDashedLine(P(-0.6f, 0.4f), P(0.5f, -0.4f), dark, 2, 4);
                DrawLine(P(0.4f, -0.55f), P(0.65f, -0.3f), dark, 2); DrawLine(P(0.65f, -0.55f), P(0.4f, -0.3f), dark, 2);
                break;
            case "sword":
                Line(0, -0.95f, 0, 0.45f, 3.5f); Line(-0.45f, 0.45f, 0.45f, 0.45f, 3); Line(0, 0.45f, 0, 0.9f, 3);
                DrawCircle(P(0, -0.2f), s * 0.12f, Main);
                break;
            case "shade":
                Poly(-0.7f, 0.9f, -0.5f, -0.2f, 0, -0.85f, 0.5f, -0.2f, 0.7f, 0.9f);
                DrawCircle(P(-0.2f, -0.2f), s * 0.08f, Main); DrawCircle(P(0.2f, -0.2f), s * 0.08f, Main);
                break;
            case "cog":
                for (int k = 0; k < 8; k++) { float a = k * MathF.Tau / 8; Line(MathF.Cos(a) * 0.5f, MathF.Sin(a) * 0.5f, MathF.Cos(a) * 0.85f, MathF.Sin(a) * 0.85f, 4); }
                DrawArc(P(0, 0), s * 0.55f, 0, MathF.Tau, 24, ink, 3, true);
                DrawCircle(P(0, 0), s * 0.18f, ink);
                break;
            case "mind":   // psionics: a head in profile with rings of thought
                DrawArc(P(-0.1f, 0.05f), s * 0.6f, MathF.PI * 0.55f, MathF.PI * 2.2f, 24, ink, 2.5f, true);
                Line(-0.45f, 0.55f, -0.35f, 0.9f, 2.5f);
                for (int k = 1; k <= 3; k++) DrawArc(P(0.35f, -0.35f), s * 0.16f * k, -MathF.PI * 0.45f, MathF.PI * 0.2f, 10, ink with { A = 1f - k * 0.2f }, 1.6f, true);
                break;
            case "soul":   // incarnum: a blue soul flame in a gem
                Poly(0, -0.85f, 0.6f, -0.1f, 0, 0.85f, -0.6f, -0.1f);
                DrawPolyline(new[] { P(0, 0.45f), P(-0.2f, 0.05f), P(0, -0.45f), P(0.2f, 0.05f), P(0, 0.45f) }, new Color(0.35f, 0.55f, 1f), 2, true);
                break;
            case "branch":   // class variants: one trunk, branching ways
                Line(0, 0.9f, 0, -0.1f, 3); Line(0, -0.1f, -0.6f, -0.75f, 2.5f); Line(0, -0.1f, 0.6f, -0.75f, 2.5f); Line(0, 0.3f, 0.55f, -0.05f, 2);
                DrawCircle(P(-0.6f, -0.75f), s * 0.12f, ink); DrawCircle(P(0.6f, -0.75f), s * 0.12f, ink); DrawCircle(P(0.55f, -0.05f), s * 0.1f, ink);
                break;
            case "dice":   // the tabletop rules: a d20
                Poly(0, -0.9f, 0.8f, -0.45f, 0.8f, 0.45f, 0, 0.9f, -0.8f, 0.45f, -0.8f, -0.45f);
                var cut = new Color(0.03f, 0.025f, 0.02f);
                DrawPolyline(new[] { P(0, -0.45f), P(0.45f, 0.3f), P(-0.45f, 0.3f), P(0, -0.45f) }, cut, 1.6f, true);
                break;
            case "shield":   // the classic rules: a shield with a bar
                Poly(-0.7f, -0.8f, 0.7f, -0.8f, 0.7f, 0.1f, 0, 0.9f, -0.7f, 0.1f);
                DrawLine(P(-0.7f, -0.2f), P(0.7f, -0.2f), new Color(0.03f, 0.025f, 0.02f), 3);
                break;
            default:   // a scroll
                Poly(-0.55f, -0.7f, 0.55f, -0.7f, 0.55f, 0.7f, -0.55f, 0.7f);
                var shadow = new Color(0.03f, 0.025f, 0.02f);
                for (int k = 0; k < 3; k++) DrawLine(P(-0.35f, -0.35f + k * 0.3f), P(0.35f, -0.35f + k * 0.3f), shadow, 1.5f);
                break;
        }
    }
}
