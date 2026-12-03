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

    const float ScreenMargin = 24, TextWidth = 704;
    PanelContainer _box = null!;
    ScrollContainer _scroll = null!;
    VBoxContainer _text = null!;

    public static RulesNotice Create() => new() { Name = "RulesNotice" };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.7f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        var centre = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(centre);
        _box = new PanelContainer { CustomMinimumSize = new Vector2(760, 0) };
        _box.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.Radius, Palette.Accent with { A = 0.7f }, 1, 28, 24, shadow: 30, shadowAlpha: 0.6f));
        centre.AddChild(_box);
        var column = Ui.VBox(Palette.Space2);
        _box.AddChild(column);

        column.AddChild(Ui.Text("You can choose the rules: PnP or classic", Ui.TextStyle.Title, Palette.AccentBright, 24));
        // Only the text scrolls: the title and the buttons always stay on the screen.
        _scroll = new ScrollContainer { Name = "RulesText", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_scroll);
        var inset = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inset.AddThemeConstantOverride("margin_right", 14);
        _scroll.AddChild(inset);
        _text = Ui.VBox(Palette.Space2);
        inset.AddChild(_text);
        Line(_text, "Pick them with \"Rules\" at the bottom left of this screen, before you enter the game.", Palette.Text);
        Heading(_text, "PnP (the default, by the books)");
        foreach (var text in Pnp) Line(_text, text, Palette.TextSecondary, "•  ");
        Heading(_text, "Classic (as the game plays)");
        foreach (var text in Classic) Line(_text, text, Palette.TextSecondary, "•  ");
        _text.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        Line(_text, "Each part of the PnP rules can be left out by itself: \"Sub-rules\" beside \"Rules\", or PnP sub-rules on the Gameplay page of the options.", Palette.Text);
        Line(_text, "Psionics are still in development: for now they are the same under both rules.", Palette.TextMuted);
        Line(_text, "See the player's manual for the full list. Don't switch for a character already in play.", Palette.Text);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var bottom = Ui.HBox(Palette.Space3);
        var never = new CheckBox { Text = UiLanguage.T("Don't remind me again until the next update"), FocusMode = FocusModeEnum.None };
        bottom.AddChild(never);
        bottom.AddChild(Ui.Spacer());
        var ok = Ui.Primary("OK", () => { Closed?.Invoke(never.ButtonPressed); QueueFree(); });
        ok.CustomMinimumSize = new Vector2(160, 42);
        bottom.AddChild(ok);
        column.AddChild(bottom);

        Resized += Fit;
        _text.MinimumSizeChanged += Fit;
        Fit();
    }

    /// <summary>The text is as tall as it needs to be, at most what the screen leaves beside the title and the buttons.</summary>
    void Fit()
    {
        float around = _box.GetCombinedMinimumSize().Y - _scroll.GetCombinedMinimumSize().Y;
        float height = Math.Max(80, Math.Min(_text.GetCombinedMinimumSize().Y, Size.Y - 2 * ScreenMargin - around));
        if (!Mathf.IsEqualApprox(_scroll.CustomMinimumSize.Y, height)) _scroll.CustomMinimumSize = new Vector2(0, height);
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
        label.CustomMinimumSize = new Vector2(TextWidth, 0);
        into.AddChild(label);
    }
}
