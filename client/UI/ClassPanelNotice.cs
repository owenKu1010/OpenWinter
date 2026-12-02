using Godot;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Rules;

namespace OpenWinter.Client.UI;

/// <summary>
/// The reminder, on entering the game with a character whose classes have something to show, that there is a class panel and
/// how to open it. Like <see cref="RulesNotice"/> it comes up each time until the player ticks "don't remind me again". It
/// doesn't block the game, and is the same under both interfaces.
/// </summary>
public partial class ClassPanelNotice : PanelContainer
{
    const float Wide = 460;

    ClassPanelWindow _panel = null!;

    /// <summary>
    /// Watches the panel and shows the reminder over <paramref name="over"/> the first time it has something in it: once each time
    /// the game is entered, unless the player has ticked it away.
    /// </summary>
    public static void Watch(ClassPanelWindow panel, Node over)
    {
        bool shown = false;
        panel.Changed += () =>
        {
            if (shown || panel.Groups.Count == 0) return;
            shown = true;
            if (!Settings.Current.Gameplay.HideClassPanelNotice) over.AddChild(new ClassPanelNotice { _panel = panel, Name = "ClassPanelNotice" });
        };
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 90;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        AddThemeStyleboxOverride("panel", Styles.Window(20));
        Styles.ApplyGlass(this, 0.92f);
        // Drawn as large as the player has zoomed the class panel itself.
        if (UiLayout.Get("window:ClassPanelWindow:zoom") is { } zoom)
        {
            PivotOffset = new Vector2(Wide / 2, 0);
            Scale = new Vector2(zoom.X, zoom.X);
        }
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 120;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        column.AddChild(Ui.Text("Class abilities", Ui.TextStyle.Title, Palette.AccentBright));
        Line(column, UiLanguage.T("Your classes have a panel of their own: what they have to show, what is left today, and the switches and buttons to use."), Palette.Text);
        string comma = UiLanguage.T(", ");
        Line(column, UiLanguage.F("In it now: {0}", string.Join(comma, _panel.Groups.Select(g => UiLanguage.T(g.Title)))), Palette.TextSecondary);
        Line(column, UiLanguage.F("Classes it covers so far: {0}", string.Join(comma, ClassPanels.CoveredClasses.Select(UiLanguage.T))), Palette.TextSecondary);
        // The key as the player has bound it; each interface also has a button by its bar.
        string key = InputBindings.KeyText(ActionCatalog.ClassPanel);
        bool classic = Settings.Current.Interface.Classic;
        string how = key.Length > 0
            ? UiLanguage.F(classic ? "Open it with the {0} key, or the Class button beside the quickbar." : "Open it with the {0} key, or the book button by the action bar.", key)
            : UiLanguage.T(classic ? "Open it with the Class button beside the quickbar. No key opens it yet." : "Open it with the book button by the action bar. No key opens it yet.");
        Line(column, how, Palette.Text);
        Line(column, UiLanguage.T("Its buttons can be dragged onto the quickbar."), Palette.TextSecondary);

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again until the next update"), FocusMode = FocusModeEnum.None };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        void Done(bool open)
        {
            if (never.ButtonPressed) Settings.Update(s => s.Gameplay.HideClassPanelNotice = true);
            if (open && !_panel.Visible) _panel.Toggle();
            QueueFree();
        }
        bottom.AddChild(Ui.Button("Open it now", () => Done(true)));
        bottom.AddChild(Ui.Primary("OK", () => Done(false)));
        column.AddChild(bottom);
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(text, Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = ClassPanelWindow.Wrap;
        label.CustomMinimumSize = new Vector2(Wide - 44, 0);
        into.AddChild(label);
    }
}
