using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// On entering the game, a word about the home system (the user, 12-04: "进游戏提示家园系统 一样可以按不再提醒 以后游戏都不会出现提醒"):
/// what a home is, where its door is (the HUD's buttons, bottom right; by the portrait in the classic interface; the
/// self radial ring), and the door itself — claim a home or go home. Shown once a run, on the first home-state, until
/// "Don't remind me again" is ticked, which holds for good (GameplaySettings.HideHomeNotice). Same under both interfaces.
/// </summary>
public partial class HomeIntroNotice : PanelContainer
{
    const float Wide = 480;
    static bool _shownThisRun;

    readonly ClientSession _session;
    readonly HomeStatus _status;

    HomeIntroNotice(ClientSession session, HomeStatus status) { _session = session; _status = status; }

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (_shownThisRun || Settings.Current.Gameplay.HideHomeNotice) return;
            if (HomeStatus.Of(m, session.ControlledId) is not { } status || status.Away) return;
            _shownThisRun = true;
            Show(session, over, status);
        };
    }

    /// <summary>Shows the notice now (also --verify-home, where the server of this branch sends no home-state).</summary>
    public static void Show(ClientSession session, Node over, HomeStatus status)
    {
        over.GetNodeOrNull("HomeIntroNotice")?.Free();
        over.AddChild(new HomeIntroNotice(session, status) { Name = "HomeIntroNotice" });
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 90;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        AddThemeStyleboxOverride("panel", Styles.Window(20));
        Styles.ApplyGlass(this, 0.94f);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 120;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        if (Icons.Get("home", 40) is { } icon)
            head.AddChild(new TextureRect { Texture = icon, Modulate = Palette.AccentBright, CustomMinimumSize = new Vector2(40, 40), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
        var title = Ui.Text("A home of your own", Ui.TextStyle.Title, Palette.AccentBright);
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(title);
        column.AddChild(head);
        Line(column, "You can have a private room that is yours alone. What you put in it stays there, and you can open it to your party or to anyone.", Palette.Text);
        Line(column, "Its door is the Home button among the buttons at the bottom right (beside the portrait in the classic interface), and the Home entry on your own radial menu.", Palette.TextSecondary);

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None, Disabled = Settings.Locked };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        void Close()
        {
            if (never.ButtonPressed && !Settings.Locked) Settings.Update(s => s.Gameplay.HideHomeNotice = true);
            QueueFree();
        }
        bottom.AddChild(Ui.Button("Got it", Close));
        bottom.AddChild(Ui.Primary(_status.Label, () => { _status.Act(_session); Close(); }));
        column.AddChild(bottom);
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Wide - 44, 0);
        into.AddChild(label);
    }
}
