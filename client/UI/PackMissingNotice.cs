using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The warning, on entering a module without the class and race expansion pack, of what doesn't work in it (the server's
/// "pack-missing"). "Don't remind me again" silences it, except for a character the module can't play in full. It doesn't
/// block the game, and is the same under both interfaces.
/// </summary>
public partial class PackMissingNotice : PanelContainer
{
    const float Wide = 620, ListHeight = 250;

    string[] _systems = [], _hidden = [];
    int _unknownLevels;
    bool _unknownRace;

    public static void Watch(ClientSession session, Node over)
    {
        session.NotifyReceived += m => { if (m.Kind == ForkPackNotice.NotifyKind) Show(m, over); };
    }

    static void Show(NotifyMessage m, Node over)
    {
        using var doc = JsonDocument.Parse(m.Json);
        var root = doc.RootElement;
        static string[] Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        var notice = new PackMissingNotice
        {
            Name = "PackMissingNotice",
            _systems = Strings(root.GetProperty("systems")),
            _hidden = Strings(root.GetProperty("hiddenPowers")),
            _unknownLevels = root.GetProperty("unknownLevels").GetInt32(),
            _unknownRace = root.GetProperty("unknownRace").GetBoolean(),
        };
        if (!notice.Affected && Settings.Current.Gameplay.HidePackNotice) { notice.Free(); return; }
        over.GetNodeOrNull("PackMissingNotice")?.Free();
        over.AddChild(notice);
    }

    bool Affected => _hidden.Length > 0 || _unknownLevels > 0 || _unknownRace;

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        ZIndex = 91;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Wide, 0);
        AddThemeStyleboxOverride("panel", Styles.Window(20));
        Styles.ApplyGlass(this, 0.95f);
        AnchorLeft = AnchorRight = 0.5f;
        OffsetLeft = -Wide / 2; OffsetRight = Wide / 2; OffsetTop = 80;

        var column = Ui.VBox(Palette.Space3);
        AddChild(column);
        column.AddChild(Ui.Text("This module doesn't use the expansion pack", Ui.TextStyle.Title, Palette.AccentBright));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, ListHeight), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        var text = Ui.VBox(Palette.Space2);
        scroll.AddChild(text);
        if (Affected)
        {
            if (_hidden.Length > 0)
                Line(text, UiLanguage.F("This character's powers of {0} are not shown here. Don't choose them again with PRC8's psionics, and don't save over your original character.",
                    string.Join(UiLanguage.T(", "), _hidden)), Palette.AccentBright);
            if (_unknownLevels > 0)
                Line(text, UiLanguage.F("This character has {0} levels in classes this module doesn't have.", _unknownLevels), Palette.AccentBright);
            if (_unknownRace) Line(text, UiLanguage.T("This module doesn't have this character's race."), Palette.AccentBright);
        }
        Line(text, UiLanguage.T("Not available in this module:"), Palette.Text);
        foreach (var system in _systems) Line(text, "•  " + UiLanguage.T(system), Palette.TextSecondary);
        Line(column, UiLanguage.T("To use them: start a new game with \"Use the class and race expansion pack\" ticked, or turn the pack on for the module under \"Convert modules\" in the main menu."), Palette.Text);

        var bottom = Ui.HBox(Palette.Space2);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again until the next update"), FocusMode = FocusModeEnum.None };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        bottom.AddChild(Ui.Primary("OK", () =>
        {
            if (never.ButtonPressed) Settings.Update(s => s.Gameplay.HidePackNotice = true);
            QueueFree();
        }));
        column.AddChild(bottom);
    }

    static void Line(Control into, string text, Color colour)
    {
        var label = Ui.Text(text, Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = ClassPanelWindow.Wrap;
        label.CustomMinimumSize = new Vector2(Wide - 56, 0);
        into.AddChild(label);
    }
}
