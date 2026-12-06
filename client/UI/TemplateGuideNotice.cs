using Godot;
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

    public static void Show(Node over)
    {
        over.GetNodeOrNull("TemplateGuideNotice")?.Free();
        over.AddChild(new TemplateGuideNotice { Name = "TemplateGuideNotice" });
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
        var list = Ui.VBox(6);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        column.AddChild(scroll);
        var all = RulesInfo.Current?.Catalog ?? [];
        if (all.Count == 0) list.AddChild(Ui.Text(UiLanguage.T("This game doesn't play the tabletop templates."), Ui.TextStyle.Secondary, Palette.TextSecondary));
        foreach (var (kind, heading) in new[] { (1, "Inherited templates: chosen at character creation only, a made character can't add one"), (2, "Acquired templates"), (3, "Templates from events") })
        {
            var here = all.Where(t => (t.Kind is 1 or 2 ? t.Kind : 3) == kind).ToList();
            if (here.Count == 0) continue;
            list.AddChild(Ui.Text(UiLanguage.T(heading), Ui.TextStyle.Body, Palette.AccentBright));
            foreach (var t in here)
            {
                string name = t.La != 0 ? UiLanguage.F("{0} (LA {1:+0;-0})", t.Name, t.La) : t.Name;
                var row = Ui.Text(name + (How(t) is { Length: > 0 } how ? " — " + how : "") + (Can(t) is { Length: > 0 } can ? " " + can : ""), Ui.TextStyle.Secondary,
                    t.Can == -2 ? Palette.AccentBright : t.Can == 1 && t.Kind != 1 ? Palette.Text : Palette.TextSecondary);
                row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                row.CustomMinimumSize = new Vector2(Wide - 64, 0);
                list.AddChild(row);
            }
        }

        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Primary("Got it", QueueFree));
        column.AddChild(bottom);
    }
}
