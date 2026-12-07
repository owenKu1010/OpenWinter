using Godot;
using OpenWinter.Client.Gameplay;

using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The handbook's template list under the tabletop rules (F8-81; the user, 12-07, chose an explaining page for the template card):
/// every template of the game with its level adjustment, how it is gained in play and whether this character could take it now,
/// grouped as the tabletop rules have them — inherited (creation only), acquired (from a creature's bite or drain), by events.
/// From <see cref="RulesInfo.Catalog"/>. The template card itself switches the next game's version.
/// </summary>
public partial class TemplateGuideNotice : PanelContainer
{
    const float Wide = 640;
    /// <summary>F8-82: where the host switch and a pick are sent; null (a capture without a server) shows the list only.</summary>
    ClientSession? _session;
    VBoxContainer? _list;
    string _category = "";   // request 782

    /// <summary>Request 782: "All" and a pill for each category, wrapping onto more lines; <paramref name="pick"/> gets "" for all.</summary>
    public static Control CategoryBar(IReadOnlyList<string> categories, string current, Action<string> pick)
    {
        var bar = new HFlowContainer { Name = "TemplateCategories", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddThemeConstantOverride("h_separation", 6);
        bar.AddThemeConstantOverride("v_separation", 6);
        foreach (var category in categories.Prepend(""))
        {
            var pill = new PillTabs();
            pill.Add(category.Length == 0 ? UiLanguage.T("All") : category);
            if (category == current) pill.Select(0, notify: false);
            string chosen = category;
            pill.Changed += _ => pick(chosen);
            bar.AddChild(pill);
        }
        return bar;
    }

    public static void Show(Node over, ClientSession? session = null)
    {
        over.GetNodeOrNull("TemplateGuideNotice")?.Free();
        over.AddChild(new TemplateGuideNotice { Name = "TemplateGuideNotice", _session = session });
    }

    /// <summary>How a template is gained, in words (UI keys; the names stay as the server sent them).</summary>
    public static string How(RulesInfo.Cat t) => t.Kind switch
    {
        1 => "",   // the heading says it
        2 when t.From.Count > 0 => UiLanguage.F("Acquired: from the {0} of a {1}, unless a Fortitude save resists it.",
            UiLanguage.T(t.Hit == "drain" ? "drain" : "bite"), string.Join("、", t.From)),
        2 => UiLanguage.T("Acquired: nothing in this game gives it yet; a module's script can."),
        _ => UiLanguage.T("Gained by a module's events (its scripts)."),
    };

    /// <summary>Whether this character could take it now, in words.</summary>
    public static string Can(RulesInfo.Cat t) => t.Can switch
    {
        -2 => UiLanguage.T("You have it."),
        _ when t.Kind is not 2 => "",   // inherited: the heading says it; events: the module decides
        1 => UiLanguage.T("Your character could gain it."),
        -3 => UiLanguage.T("It can't stand beside a template you have."),
        -4 => UiLanguage.T("Your race or creature type can't have it."),
        -7 => UiLanguage.T("Your alignment can't have it."),
        _ => "",
    };

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 95;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        AddThemeStyleboxOverride("panel", Styles.Window(20));
        Styles.ApplyGlass(this, 0.96f);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 70;

        var column = Ui.VBox(Palette.Space2);
        AddChild(column);
        column.AddChild(Ui.Text("Templates under the tabletop rules", Ui.TextStyle.Title, Palette.AccentBright));
        var intro = Ui.Text(UiLanguage.T("A template isn't bought here: an inherited one is chosen when the character is made, an acquired one comes from what happens to you in play. PRC8's template option works only in a game that plays PRC8's templates."),
            Ui.TextStyle.Secondary, Palette.TextSecondary);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.CustomMinimumSize = new Vector2(Wide - 44, 0);
        column.AddChild(intro);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(Wide - 40, 380) };
        _list = Ui.VBox(6);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        column.AddChild(scroll);
        Fill();
        RulesInfo.Changed += Refill;
        TreeExiting += () => RulesInfo.Changed -= Refill;

        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Primary("Got it", QueueFree));
        column.AddChild(bottom);
    }

    void Refill() => Callable.From(Fill).CallDeferred();

    /// <summary>The list, again when the rules info changed (a pick or the switch answered).</summary>
    void Fill()
    {
        if (_list == null || !IsInstanceValid(_list)) return;
        foreach (var old in _list.GetChildren()) old.QueueFree();
        var list = _list;
        var info = RulesInfo.Current;
        // F8-82: the host switch (off by default), for the single player or a DM where the module leaves it open.
        if (info is { CanSetFree: true } && _session != null)
        {
            var check = new CheckButton { Text = UiLanguage.T("Let players take templates here (host option; the tabletop rules don't)"), ButtonPressed = info.FreePick };
            check.Toggled += on =>
            {
                Settings.Update(s => s.Gameplay.FreeTemplates = on);
                _session?.Request("template-free", new { on = on ? 1 : 0 });
            };
            list.AddChild(check);
        }
        if (info is { FreePick: true })
        {
            var note = Ui.Text(UiLanguage.T("The host lets players take templates here: a template you could have shows a Take button. Its level adjustment counts at once, and it can't be put down."),
                Ui.TextStyle.Secondary, Palette.Warning);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.CustomMinimumSize = new Vector2(Wide - 64, 0);
            list.AddChild(note);
        }
        var all = info?.Catalog ?? [];
        if (all.Count == 0) list.AddChild(Ui.Text(UiLanguage.T("This game doesn't play the tabletop templates."), Ui.TextStyle.Secondary, Palette.TextSecondary));
        var categories = all.Select(t => t.Category).Where(c => c.Length > 0).Distinct().ToList();
        if (categories.Count > 0)
        {
            if (!categories.Contains(_category)) _category = "";
            var bar = CategoryBar(categories, _category, c => { _category = c; Refill(); });
            bar.CustomMinimumSize = new Vector2(Wide - 64, 0);
            list.AddChild(bar);
            if (_category.Length > 0) all = all.Where(t => t.Category == _category).ToList();
        }
        foreach (var (kind, heading) in new[] { (1, "Inherited templates: chosen at character creation only, a made character can't add one"), (2, "Acquired templates"), (3, "Templates from events") })
        {
            var here = all.Where(t => (t.Kind is 1 or 2 ? t.Kind : 3) == kind).ToList();
            if (here.Count == 0) continue;
            list.AddChild(Ui.Text(UiLanguage.T(heading), Ui.TextStyle.Body, Palette.AccentBright));
            foreach (var t in here)
            {
                string name = t.La != 0 ? UiLanguage.F("{0} (LA {1:+0;-0})", t.Name, t.La) : t.Name;
                if (t.Partial) name += "【" + UiLanguage.T("Partly missing") + "】";
                var row = Ui.Text(name + (How(t) is { Length: > 0 } how ? " — " + how : "") + (Can(t) is { Length: > 0 } can ? " " + can : ""), Ui.TextStyle.Secondary,
                    t.Can == -2 ? Palette.AccentBright : t.Can == 1 && t.Kind != 1 ? Palette.Text : Palette.TextSecondary);
                row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                if (info is { FreePick: true } && t.Can == 1 && _session != null)
                {
                    row.CustomMinimumSize = new Vector2(Wide - 160, 0);
                    row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    var line = Ui.HBox(Palette.Space2);
                    line.AddChild(row);
                    var pick = t;
                    line.AddChild(Ui.Button(UiLanguage.T("Take it"), () => Dialogs.Confirm(this, UiLanguage.T("Take a template"),
                        UiLanguage.F("Take {0}? Its level adjustment ({1:+0;-0;0}) counts at once, and it can't be put down.", pick.Name, pick.La), UiLanguage.T("Take it"),
                        () => _session?.Request("template-pick", new { label = pick.Label }))));
                    list.AddChild(line);
                    continue;
                }
                row.CustomMinimumSize = new Vector2(Wide - 64, 0);
                list.AddChild(row);
            }
        }
    }
}
