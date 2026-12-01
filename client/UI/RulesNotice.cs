using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The reminder over the character selection screen that the game can be played by the tabletop (PnP) or the classic
/// rules, with the main differences. It comes up each time until the player ticks "don't remind me again".
/// Only what the code really does is listed.
/// </summary>
public partial class RulesNotice : Control
{
    /// <summary>"OK" was pressed; true when the player doesn't want to be reminded again.</summary>
    public Action<bool>? Closed;

    static readonly string[] Pnp =
    {
        "Metamagic and casting follow the books: one quickened spell a round, spontaneous casters can't quicken, and the added metamagic feats work.",
        "Races follow the books: darkvision has a range, races have their own land speeds, and swimming and water dependency apply.",
        "Monks and barbarians are faster by the book's feet per round; medium and heavy armour slow everyone but dwarves to two thirds.",
        "Clerics keep one slot of each level for a domain spell; good ones convert prepared spells into cures, evil ones into inflict spells, druids into summons.",
        "A 16th-level monk's fists count as adamantine against golems.",
        "The tabletop uses of skills and grappling are in.",
        "Difficult ground a module marks slows walkers and allows no 5-foot step into it; marked cold, heat, dust storms, heights, dry and barren land are dangerous, and tire you out.",
        "Tumble gives no AC, and Spellcraft no bonus on saves against spells.",
        "Some class abilities follow the books (the Dragonkith bonds with a dragon that has its own lair).",
    };

    static readonly string[] Classic =
    {
        "Only the game's six metamagic feats, and casting as the game plays it.",
        "The tabletop-only race, skill and grappling rules above are off.",
        "No difficult ground, fatigue or dangers from the surroundings of that kind.",
        "Tumble gives AC, and Spellcraft a bonus on saves against spells.",
        "Monks move 10% faster per three levels (to 60%) and barbarians 10%; armour doesn't slow anyone.",
        "Domain spells take any slot of their level; clerics convert prepared spells of the same level into cure or inflict spells, druids convert none.",
        "A 16th-level monk's fists count as +3 weapons.",
        "Some class abilities use a version that plays better in the game (the Dragonkith summons a young dragon that follows).",
    };

    public static RulesNotice Create() => new() { Name = "RulesNotice" };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.7f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        var centre = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(centre);
        var box = new PanelContainer { CustomMinimumSize = new Vector2(760, 0) };
        box.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.Radius, Palette.Accent with { A = 0.7f }, 1, 28, 24, shadow: 30, shadowAlpha: 0.6f));
        centre.AddChild(box);
        var column = Ui.VBox(Palette.Space2);
        box.AddChild(column);

        column.AddChild(Ui.Text("You can choose the rules: PnP or classic", Ui.TextStyle.Title, Palette.AccentBright, 24));
        Line(column, "Pick them with \"Rules\" at the bottom left of this screen, before you enter the game.", Palette.Text);
        Heading(column, "PnP (the default, by the books)");
        foreach (var text in Pnp) Line(column, text, Palette.TextSecondary, "•  ");
        Heading(column, "Classic (as the game plays)");
        foreach (var text in Classic) Line(column, text, Palette.TextSecondary, "•  ");
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        Line(column, "Each part of the PnP rules can be left out by itself: Options, Gameplay, D&D 3.5 rule set, PnP sub-rules.", Palette.Text);
        Line(column, "Psionics are still in development: for now they are the same under both rules.", Palette.TextMuted);
        Line(column, "See the player's manual for the full list. Don't switch for a character already in play.", Palette.Text);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var bottom = Ui.HBox(Palette.Space3);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again"), FocusMode = FocusModeEnum.None };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        var ok = Ui.Primary("OK", () => { Closed?.Invoke(never.ButtonPressed); QueueFree(); });
        ok.CustomMinimumSize = new Vector2(160, 42);
        bottom.AddChild(ok);
        column.AddChild(bottom);
    }

    static void Heading(Control into, string text)
    {
        into.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        into.AddChild(Ui.Text(text, Ui.TextStyle.Strong, Palette.Accent, 18));
    }

    static void Line(Control into, string text, Color colour, string bullet = "")
    {
        var label = Ui.Text(bullet + UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(704, 0);
        into.AddChild(label);
    }
}
