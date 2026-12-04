using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// On entering the game, a word about PRC8's options (the user, 12-04: "prc8选项也做原生", "也是刚进游戏跳出面板提示 有框框可选以后
/// 不提醒"): what the handbook holds, shown as a strip of its chapters' emblems, where to find it (the PRC options button
/// at the bottom right; its feat), and a button that opens it. Once a run, after the home notice is gone so the two don't
/// stack, and only where the module has PRC8; "Don't remind me again" holds for good (GameplaySettings.HidePrcOptionsNotice).
/// </summary>
public partial class PrcOptionsNotice : PanelContainer
{
    const float Wide = 520;
    static bool _shownThisRun;
    readonly ClientSession _session;

    PrcOptionsNotice(ClientSession session) => _session = session;

    public static void Watch(ClientSession session, Node over)
    {
        session.AreaLoaded += () =>
        {
            if (_shownThisRun || Settings.Current.Gameplay.HidePrcOptionsNotice) return;
            if (session.Content?.Resources.Read("prc_switchesc", ResType.Ncs) == null) return;   // no PRC8 here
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
        over.GetNodeOrNull("PrcOptionsNotice")?.Free();
        over.AddChild(new PrcOptionsNotice(session) { Name = "PrcOptionsNotice" });
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 90;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        var leather = new Color("c9a46a");
        var frame = Styles.Box(new Color(0.07f, 0.055f, 0.04f, 0.97f), 8, leather with { A = 0.8f }, 1, 22, 18);
        frame.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", frame);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 120;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        head.AddChild(new OptionEmblem { Kind = "map", Main = leather, Ember = new Color("ffe6b8"), CustomMinimumSize = new Vector2(52, 52), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var titles = Ui.VBox(0);
        titles.AddChild(Ui.Text("Adventurer's handbook", Ui.TextStyle.Caption, leather, 13));
        titles.AddChild(Ui.Text("PRC options", Ui.TextStyle.Title, new Color("ffe6b8")));
        head.AddChild(titles);
        column.AddChild(head);
        Line(column, "PRC8's options are in one handbook: templates and buying off level adjustment, cohorts, epic spells, a shop, identifying your pack, encounter areas, legacy weapons, your looks and the table's rules.", Palette.Text);
        // The chapters at a glance.
        var strip = Ui.HBox(10);
        strip.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var (kind, name) in new[] { ("mask", "Your character"), ("banner", "Companions"), ("star", "Magic"), ("map", "The road"), ("cog", "The table's rules") })
        {
            var cell = Ui.VBox(2);
            cell.AddChild(new OptionEmblem { Kind = kind, Main = leather, Ember = new Color("ffe6b8"), CustomMinimumSize = new Vector2(48, 48), SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
            var label = Ui.Text(UiLanguage.T(name), Ui.TextStyle.Caption, Palette.TextSecondary, 12);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            cell.AddChild(label);
            strip.AddChild(cell);
        }
        column.AddChild(strip);
        Line(column, "Open it any time with the PRC options button at the bottom right, or with the PRC Options feat on your radial menu.", Palette.TextSecondary);

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None, Disabled = Settings.Locked };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        void Close()
        {
            if (never.ButtonPressed && !Settings.Locked) Settings.Update(s => s.Gameplay.HidePrcOptionsNotice = true);
            QueueFree();
        }
        bottom.AddChild(Ui.Button("Got it", Close));
        bottom.AddChild(Ui.Primary("Open the handbook", () => { _session.Request("prc-options"); Close(); }));
        column.AddChild(bottom);
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Wide - 48, 0);
        into.AddChild(label);
    }
}
