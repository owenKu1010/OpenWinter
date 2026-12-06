using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The home's how-to (the user, 12-07: "那你要有做教学吧" "家园"): shown the first time a run puts the player inside their
/// own home, until "Don't remind me again" is ticked (GameplaySettings.HideHomeGuide, for good like the home notice).
/// It says where everything is — the self radial ring's Home slot, who may come in, building, furniture from the pack,
/// companions that stay — and the ring's "How It Works" opens it again. HomeIntroNotice is the door; this is the room.
/// </summary>
public partial class HomeGuideNotice : PanelContainer
{
    const float Wide = 560;
    static bool _shownThisRun;

    /// <summary>The guide's lines, in order (English keys; localization/cn.tsv carries the Chinese).</summary>
    public static readonly string[] Lines =
    [
        "Everything here is on your own radial menu: right-click your character and open Home.",
        "Leave Home takes you back to where you came in. Companions that came in with you go back with you.",
        "Open to Nobody, Open to Party, Open to Anyone: who may come in. Your boxes keep what you put in them; Build Home can open them to guests.",
        "Build Home: Add Room and Add Yard cost gold, Rooms walks you between them, and Furniture Shop sells pieces (it needs the expansion pack).",
        "To set a piece down, right-click it in your pack, choose Furnish and point at the floor. Right-click a piece in the room to turn it or take it back; Build Home's Furniture walks you to one you lost.",
        "Right-click a companion here and choose Stay Here to leave it in your home. Bring Along takes it with you again.",
    ];

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m =>
        {
            if (_shownThisRun || Settings.Current.Gameplay.HideHomeGuide) return;
            if (HomeStatus.Of(m, session.ControlledId) is not { Inside: true }) return;
            _shownThisRun = true;
            Show(over);
        };
    }

    /// <summary>Shows the guide now (the first time in, the ring's "How It Works", --verify-home).</summary>
    public static void Show(Node over)
    {
        over.GetNodeOrNull("HomeGuideNotice")?.Free();
        over.AddChild(new HomeGuideNotice { Name = "HomeGuideNotice" });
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
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 100;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        var head = Ui.HBox(Palette.Space2);
        if (Icons.Get("home", 40) is { } icon)
            head.AddChild(new TextureRect { Texture = icon, Modulate = Palette.AccentBright, CustomMinimumSize = new Vector2(40, 40), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
        var title = Ui.Text("Getting around your home", Ui.TextStyle.Title, Palette.AccentBright);
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(title);
        column.AddChild(head);
        for (int i = 0; i < Lines.Length; i++)
        {
            var label = Ui.Text(UiLanguage.T(Lines[i]), Ui.TextStyle.Secondary, i == 0 ? Palette.Text : Palette.TextSecondary);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(Wide - 44, 0);
            column.AddChild(label);
        }

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None, Disabled = Settings.Locked };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Primary("Got it", () =>
        {
            if (never.ButtonPressed && !Settings.Locked) Settings.Update(s => s.Gameplay.HideHomeGuide = true);
            QueueFree();
        }));
        column.AddChild(bottom);
    }
}
