using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The one-time offer of a home, shown when a character first enters the world with none and no answer given. Taking it
/// opens the home (the server claims one); "Later" only records that the question was asked, so it is not asked on every
/// login. The door stays on the self ring either way. The server keeps the answer per character (ForkHomes.MarkOffered).
/// </summary>
public partial class HomeNotice : PanelContainer
{
    const float Wide = 440;

    readonly ClientSession _session;

    public HomeNotice(ClientSession session) => _session = session;

    public override void _Ready()
    {
        Name = "HomeNotice";
        Theme = GameTheme.Theme;
        ZIndex = 90;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        AddThemeStyleboxOverride("panel", Styles.Window(20));
        Styles.ApplyGlass(this, 0.92f);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 120;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        column.AddChild(Ui.Text("A home of your own", Ui.TextStyle.Title, Palette.AccentBright));
        var body = Ui.Text(UiLanguage.T("You can have a private room that is yours alone. What you put in it stays there, and you can open it to your party or to anyone."),
            Ui.TextStyle.Secondary, Palette.Text);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(Wide - 44, 0);
        column.AddChild(body);
        var hint = Ui.Text(UiLanguage.T("You can claim it any time from the Home entry on your own radial menu."),
            Ui.TextStyle.Secondary, Palette.TextSecondary);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(Wide - 44, 0);
        column.AddChild(hint);

        var bottom = Ui.HBox(Palette.Space2);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Button("Later", Done));
        bottom.AddChild(Ui.Primary("Claim my home", () => { _session.Request("home-enter"); Done(); }));
        column.AddChild(bottom);
    }

    void Done()
    {
        _session.Request("home-offered");
        QueueFree();
    }
}
