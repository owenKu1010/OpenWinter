using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// On entering the game, a word about the Adventurer's Handbook (the user, 12-04: "也是刚进游戏跳出面板提示 有框框可选以后不提醒";
/// 12-05: "PRC選項已改成玩家冒險手冊 在哪裡點 有甚麼功能 然後判別他是用經典還PNP 告訴他差別"): that the old PRC options are
/// now the handbook, where to open it, what each chapter holds, and which rules this game plays with what that changes
/// (from the rules-info notify; the part fills in when it arrives). Once a run, after the home notice is gone so the two
/// don't stack, and only where the module has the options; "Don't remind me again" holds for good
/// (GameplaySettings.HideHandbookNotice, a new flag so the rename shows once to those who hid the old notice).
/// </summary>
public partial class HandbookNotice : PanelContainer
{
    const float Wide = 620;
    static bool _shownThisRun;
    readonly ClientSession _session;
    VBoxContainer _rules = null!;
    static readonly Color Leather = new("c9a46a"), Pale = new("ffe6b8");

    HandbookNotice(ClientSession session) => _session = session;

    public static void Watch(ClientSession session, Node over)
    {
        session.AreaLoaded += () =>
        {
            if (_shownThisRun || Settings.Current.Gameplay.HideHandbookNotice) return;
            if (session.Content?.Resources.Read("prc_switchesc", ResType.Ncs) == null) return;   // no options here
            _shownThisRun = true;
            Later(session, over, 0);
        };
    }

    // Waits for the home notice (and the area's first moments) before showing.
    static void Later(ClientSession session, Node over, int tries)
    {
        var timer = over.GetTree().CreateTimer(tries == 0 ? 2.0 : 0.5);
        timer.Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(over)) return;
            if (over.GetNodeOrNull("HomeIntroNotice") != null && tries < 600) { Later(session, over, tries + 1); return; }
            Show(session, over);
        };
    }

    public static void Show(ClientSession session, Node over)
    {
        over.GetNodeOrNull("HandbookNotice")?.Free();
        over.AddChild(new HandbookNotice(session) { Name = "HandbookNotice" });
    }

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Theme = GameTheme.HudTheme;
        ZIndex = 90;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var frame = Styles.Box(new Color(0.07f, 0.055f, 0.04f, 0.97f), 8, Leather with { A = 0.8f }, 1, 22, 18);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 90;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        head.AddChild(new OptionEmblem { Kind = "map", Main = Leather, Ember = Pale, CustomMinimumSize = new Vector2(52, 52), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var titles = Ui.VBox(0);
        titles.AddChild(Ui.Text(UiLanguage.T("Formerly the PRC options"), Ui.TextStyle.Caption, Leather, 13));
        titles.AddChild(Ui.Text(UiLanguage.T("Adventurer's handbook"), Ui.TextStyle.Title, Pale));
        head.AddChild(titles);
        column.AddChild(head);
        Line(column, "The PRC options are now the Adventurer's Handbook: every option in one book of cards, in this game's own windows.", Palette.Text);
        Line(column, "Open it any time with the Adventurer's handbook button at the bottom right, or with its feat on your radial menu.", Pale);

        // The chapters and what each holds.
        var chapters = Ui.VBox(6);
        foreach (var (kind, name, holds) in new[]
        {
            ("mask", "Your character", "Templates, buying off level adjustment, your looks, how you hold a weapon, the dragonblood rebirth"),
            ("banner", "Companions", "Register as a cohort, recruit and look after cohorts"),
            ("star", "Magic", "Research and learn epic spells, contingencies"),
            ("map", "The road", "The Curio Bazaar, identifying your pack, encounter areas, legacy weapons"),
            ("cog", "The table's rules", "Which version of each system this game plays, and the rule switches"),
        })
        {
            var row = Ui.HBox(10);
            row.AddChild(new OptionEmblem { Kind = kind, Main = Leather, Ember = Pale, CustomMinimumSize = new Vector2(36, 36), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var words = Ui.VBox(0);
            words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            words.AddChild(Ui.Text(UiLanguage.T(name), Ui.TextStyle.Strong, Pale, 14));
            var line = Ui.Text(UiLanguage.T(holds), Ui.TextStyle.Small, Palette.TextSecondary, 12);
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            words.AddChild(line);
            row.AddChild(words);
            chapters.AddChild(row);
        }
        column.AddChild(chapters);

        // This game's rules and what they change; filled when the server says.
        var rulesBox = new PanelContainer();
        rulesBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), 6, Leather with { A = 0.35f }, 1, 12, 10));
        _rules = Ui.VBox(6);
        rulesBox.AddChild(_rules);
        column.AddChild(rulesBox);
        FillRules();
        RulesInfo.Changed += FillRules;
        TreeExiting += () => RulesInfo.Changed -= FillRules;

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None, Disabled = Settings.Locked, Name = "NeverAgain" };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        void Close()
        {
            if (never.ButtonPressed && !Settings.Locked) Settings.Update(s => s.Gameplay.HideHandbookNotice = true);
            QueueFree();
        }
        bottom.AddChild(Ui.Button("Got it", Close));
        bottom.AddChild(Ui.Primary("Open the handbook", () => { _session.Request("prc-options"); Close(); }));
        column.AddChild(bottom);
    }

    /// <summary>The rules part: classic or tabletop, what that means here, and the new systems that are on.</summary>
    void FillRules()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        if (!IsInstanceValid(this)) return;
        foreach (var c in _rules.GetChildren()) { _rules.RemoveChild(c); c.QueueFree(); }
        var info = RulesInfo.Current;
        var head = Ui.HBox(8);
        var badge = new PanelContainer();
        bool classic = info?.Classic ?? false;
        badge.AddThemeStyleboxOverride("panel", Styles.Box(info == null ? new Color(0.25f, 0.22f, 0.18f) : classic ? new Color("6e5634") : new Color("2f5a3a"), 4, null, 0, 8, 2));
        badge.AddChild(Ui.Text(UiLanguage.T(info == null ? "Rules" : classic ? "Classic rules" : "Tabletop rules (D&D 3.5)"), Ui.TextStyle.Strong, Pale, 13));
        head.AddChild(badge);
        head.AddChild(Ui.Text(UiLanguage.T("What this game plays"), Ui.TextStyle.Caption, Palette.TextSecondary, 12));
        _rules.AddChild(head);
        if (info == null)
        {
            Line(_rules, "The server hasn't said yet which rules this game plays; the handbook shows it on its first page.", Palette.TextSecondary);
            return;
        }
        if (classic)
        {
            Line(_rules, "Classic rules: every option works the old way (as PRC8 had it): templates from the old template list, level adjustment bought off by the old table. The tabletop-only cards, such as the dragonblood rebirth, don't appear.", Palette.Text);
            Line(_rules, "Under the tabletop rules instead, options follow the D&D 3.5 books: templates are chosen at creation or come from events, level adjustment is bought off as Unearthed Arcana says, and the rebirth rite is open.", Palette.TextSecondary);
        }
        else
        {
            Line(_rules, "Tabletop rules: options follow the D&D 3.5 books. Templates are chosen at creation or come from events (Monster Manual), level adjustment is bought off as Unearthed Arcana says, and the dragonblood rebirth is open. Cards tagged New play the book; those tagged Old version still play the old way.", Palette.Text);
            Line(_rules, "Under the classic rules instead, every option works the old way and the tabletop-only cards are hidden.", Palette.TextSecondary);
        }
        if (info.Systems.Count > 0)
        {
            var on = info.Systems.Where(s => info.On(s.Code)).Select(s => UiLanguage.T(s.Name.Length > 0 ? s.Name : s.Code)).ToList();
            Line(_rules, on.Count > 0
                ? UiLanguage.F("New versions played here ({0}): {1}", on.Count, string.Join("、", on))
                : UiLanguage.T("No system plays its new version here."), Leather);
        }
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Wide - 70, 0);
        into.AddChild(label);
    }
}
