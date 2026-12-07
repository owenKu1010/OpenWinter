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
        "Metamagic and casting follow the books: one quickened spell a round, spontaneous casters can't quicken and need a full round for metamagic, bards can't use Silent Spell, and the added metamagic feats work.",
        "Spell Focus gives +1, +2 and +3 to save DCs, and spells reach as far as the caster's level says.",
        "Sorcerers, bards and the like exchange a known spell only at the levels their class gives; prestige classes that raise their casting also give them known spells.",
        "Races follow the books: darkvision has a range, races have their own land speeds, anyone can swim by Swim checks, water races dry out, winged races really fly, and characters feel their age.",
        "Monks and barbarians are faster by the book's feet per round; medium and heavy armour slow everyone but dwarves to two thirds.",
        "Clerics keep one slot of each level for a domain spell; good ones convert prepared spells into cures, evil ones into inflict spells, druids into summons.",
        "Damage reduction is overcome by what the blow is (magic, silver, cold iron, adamantine, alignment, damage type); a monk's fists count as magic from 4th level, lawful from 10th and adamantine from 16th.",
        "Combat: there is a 5-foot step; sunder, trip, disarm, bull rush, overrun, charge, total defense, aid another and shield bash follow the tabletop rules; grapples go on round after round. Not every button is there yet.",
        "Skills have their tabletop uses; Tumble gives no AC, and Spellcraft no bonus on saves against spells.",
        "New familiars are the 3.5 ones where the module has them.",
        "Surroundings: difficult ground a module marks slows walkers and allows no 5-foot step into it; marked cold, heat, dust storms, heights, dry and barren land are dangerous; planes have their traits; characters must eat and drink, and hardship tires them out.",
        "A rest moves the calendar on by eight hours, and the calendar goes on from one module of a campaign to the next.",
        "Making magic items needs the feat and the caster level, costs experience and half the market price, and takes days.",
        "Some class abilities follow the books (the Dragonkith bonds with a dragon that has its own lair).",
        "The armour and shield bonus fix applies (an option of its own, on by default).",
        "Psionics (needs the module data; preview, not play-tested): psions, wilders, psychic warriors and the other manifesting classes use this version's own system of power points, manifesting and augmenting, with powers picked on the level-up screen. Ardents and divine minds can only manifest this way.",
    };

    static readonly string[] Classic =
    {
        "The new systems that replace PRC8's (psionics, incarnum and the like) are off by default: PRC8's own are played.",
        "Only the game's six metamagic feats, and casting as the game plays it.",
        "Spell Focus gives +2, +4 and +6, and spells reach as far as the game's table says.",
        "Known spells are exchanged as the game does it, and prestige classes add spell slots only.",
        "All races move alike, darkvision has no limit, only races with a swim speed go into deep water, winged races leap instead of flying, and age is only a number.",
        "Monks move 10% faster per three levels (to 60%) and barbarians 10%; armour doesn't slow anyone.",
        "Domain spells take any slot of their level; clerics convert prepared spells of the same level into cure or inflict spells, druids convert none.",
        "Damage reduction goes by the weapon's +N; a 16th-level monk's fists count as +3 weapons.",
        "Combat: no 5-foot step unless you have Capricious Step, a hold lasts one round, and of the combat maneuvers only PRC8's own are there.",
        "Tumble gives AC, and Spellcraft a bonus on saves against spells.",
        "Familiars are the game's own (panther, imp and so on).",
        "No difficult ground, surrounding dangers, plane traits, hunger, thirst or fatigue of that kind.",
        "A rest takes no calendar time, and each module starts on its own date.",
        "Making magic items needs the feat and experience and costs the whole market price, but asks no caster level and is done at once.",
        "Some class abilities use a version that plays better in the game (the Dragonkith summons a young dragon that follows).",
        "Psionics are PRC8's own, unchanged; ardents and divine minds can't manifest.",
    };

    static readonly string[] Languages =
    {
        "Characters learn languages: speech in a language you don't know can't be understood. Under classic rules everybody understands everything.",
        "Only dwarves, elves, gnomes, halflings, half-elves, half-orcs and humans are sure to know Common. With the current data pack other races don't get it by themselves, and townsfolk may show up as dots.",
        "What to do: choose Common on the language page of character creation, or in the \"Learn a Language\" window that comes up in the game. It takes a free pick from an Intelligence bonus, or skill points.",
        "To play without languages: Options, Gameplay, Rules, Languages.",
    };

    const float ScreenMargin = 24, TextWidth = 690, BulletWidth = 20;
    PanelContainer _box = null!;
    ScrollContainer _scroll = null!;
    VBoxContainer _text = null!;
    Label _more = null!;

    public static RulesNotice Create() => new() { Name = "RulesNotice" };

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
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
        ShowScrollBar(_scroll.GetVScrollBar());
        _text = Ui.VBox(Palette.Space2);
        inset.AddChild(_text);
        Line(_text, "Pick them with \"Rules\" at the bottom left of this screen, before you enter the game.", Palette.Text);
        // First, so that it is read without scrolling: players of other races are easily caught by it.
        Heading(_text, "Languages (PnP only)");
        foreach (var text in Languages) Line(_text, text, Palette.TextSecondary, "•");
        Heading(_text, "PnP (the default, by the books)");
        foreach (var text in Pnp) Line(_text, text, Palette.TextSecondary, "•");
        Heading(_text, "Classic (as the game plays)");
        foreach (var text in Classic) Line(_text, text, Palette.TextSecondary, "•");
        _text.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        Line(_text, "Each part of the PnP rules can be left out by itself: \"Sub-rules\" beside \"Rules\", or PnP sub-rules on the Gameplay page of the options.", Palette.Text);
        Line(_text, "See the player's manual for the full list. Don't switch for a character already in play.", Palette.Text);
        _more = Ui.Text("Scroll down for more ▼", Ui.TextStyle.Small, Palette.AccentBright);
        _more.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_more);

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
        var bar = _scroll.GetVScrollBar();
        bar.Changed += More;
        bar.ValueChanged += _ => More();
        Fit();
        More();
    }

    /// <summary>The text is as tall as it needs to be, at most what the screen leaves beside the title and the buttons.</summary>
    void Fit()
    {
        float around = _box.GetCombinedMinimumSize().Y - _scroll.GetCombinedMinimumSize().Y;
        float height = Math.Max(80, Math.Min(_text.GetCombinedMinimumSize().Y, Size.Y - 2 * ScreenMargin - around));
        if (!Mathf.IsEqualApprox(_scroll.CustomMinimumSize.Y, height)) _scroll.CustomMinimumSize = new Vector2(0, height);
    }

    /// <summary>The theme's scroll bars are too faint to be noticed here: this one is wide and in the accent colour.</summary>
    static void ShowScrollBar(VScrollBar bar)
    {
        bar.AddThemeStyleboxOverride("scroll", Styles.Box(new Color(1, 1, 1, 0.10f), 5, null, 0, 5, 5));
        bar.AddThemeStyleboxOverride("scroll_focus", Styles.Box(new Color(1, 1, 1, 0.10f), 5, null, 0, 5, 5));
        bar.AddThemeStyleboxOverride("grabber", Styles.Box(Palette.AccentDim, 5, null, 0, 5, 5));
        bar.AddThemeStyleboxOverride("grabber_highlight", Styles.Box(Palette.Accent, 5, null, 0, 5, 5));
        bar.AddThemeStyleboxOverride("grabber_pressed", Styles.Box(Palette.AccentBright, 5, null, 0, 5, 5));
    }

    /// <summary>Says that there is more text below, until the end of it is on the screen.</summary>
    void More()
    {
        var bar = _scroll.GetVScrollBar();
        _more.Modulate = Colors.White with { A = bar.Value + bar.Page < bar.MaxValue - 4 ? 1 : 0 };
    }

    static void Heading(Control into, string text)
    {
        into.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        into.AddChild(Ui.Text(text, Ui.TextStyle.Strong, Palette.Accent, 18));
    }

    /// <summary>
    /// A paragraph. The bullet is a label of its own: in one label with it, unspaced text (Chinese) longer than a line
    /// would all move below the bullet.
    /// </summary>
    static void Line(Control into, string text, Color colour, string bullet = "")
    {
        var label = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Secondary, colour);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(bullet.Length > 0 ? TextWidth - BulletWidth : TextWidth, 0);
        if (bullet.Length == 0) { into.AddChild(label); return; }
        var row = Ui.HBox(0);
        var mark = Ui.Text(bullet, Ui.TextStyle.Secondary, colour);
        mark.CustomMinimumSize = new Vector2(BulletWidth, 0);
        mark.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(mark);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(label);
        into.AddChild(row);
    }
}
