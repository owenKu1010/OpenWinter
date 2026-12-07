using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The spell step of an invoker, truenamer or shadowcaster (the user, 12-04: "learning invocations belongs on the level-up
/// screen, but make it beautiful"): the system's colours as in the book's cards — a banner with its seal, what is left to learn,
/// and the choices as sigils in rings, grouped by grade, lexicon or level. Hovering one describes it; clicking learns or drops it.
/// </summary>
public sealed partial class LevelSteps
{
    /// <summary>A system's colours: the main hue, the deep ground and the ember of what is chosen (as SpellbookPanel's cards).</summary>
    readonly record struct RiteColours(Color Main, Color Deep, Color Ember);

    static RiteColours ColoursOf(string kind) => kind switch
    {
        "invocation" => new(new Color("c2457a"), new Color("2a0f1ef0"), new Color("f2cf86")),
        "utterance" => new(new Color("d9b45a"), new Color("241e10f0"), new Color("fff1c4")),
        _ => new(new Color("8a8ce0"), new Color("15162bf0"), new Color("c9cbff")),
    };

    Control KnownSpells(LevelPlanView plan, LevelPlanView.SpellPickView pick, LevelChoice ch)
    {
        var t = ColoursOf(pick.Kind);
        var box = Ui.VBox(10);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        int picked = ch.Spells.Values.Sum(l => l.Count);
        int needed = pick.AnyLevel > 0 ? pick.AnyLevel : pick.PerLevel.Values.Sum();
        bool done = !plan.ErrorsFor("spells").Any() && picked >= needed;

        // The banner: the seal, the title in the system's hue, the rule of what may be learnt, and how many are left.
        var banner = new PanelContainer();
        var frame = Styles.Box(t.Deep, 2, t.Main with { A = 0.45f }, 1, 16, 12, shadow: 10, shadowAlpha: 0.4f);
        frame.BorderWidthLeft = 5;
        frame.BorderColor = t.Main with { A = 0.7f };
        banner.AddThemeStyleboxOverride("panel", frame);
        var row = Ui.HBox(16);
        banner.AddChild(row);
        row.AddChild(new KnownSeal { Colours = (t.Main, t.Deep, t.Ember), Kind = pick.Kind, Lit = done, CustomMinimumSize = new Vector2(60, 60), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var names = Ui.VBox(4);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        names.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var title = Ui.Text(UiLanguage.T(pick.Kind switch
        {
            "invocation" => "Learn invocations", "utterance" => "Learn utterances", _ => "Learn mysteries",
        }), Ui.TextStyle.Heading, t.Main.Lightened(0.25f), 22);
        title.AddThemeFontOverride("font", Fonts.DisplayBold);
        names.AddChild(title);
        var note = Ui.Text(PrcKnownNote(pick, ch), Ui.TextStyle.Small, Palette.TextSecondary);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(320, 0);
        names.AddChild(note);
        row.AddChild(names);
        var count = Ui.VBox(0);
        count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var left = Ui.Text((needed - picked).ToString(), Ui.TextStyle.Display, done ? t.Ember : t.Main.Lightened(0.35f), 36);
        left.HorizontalAlignment = HorizontalAlignment.Center;
        count.AddChild(left);
        var of = Ui.Text(UiLanguage.F("left of {0}", needed), Ui.TextStyle.Caption, Palette.TextSecondary);
        of.HorizontalAlignment = HorizontalAlignment.Center;
        count.AddChild(of);
        row.AddChild(count);
        box.AddChild(banner);

        if (plan.CanSwapSpells) box.AddChild(SpellSwapRow(plan, ch));
        if (plan.CanSwapMantles) box.AddChild(MantleSwapRow(plan, ch));

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        WizardFrame.KeepScroll(scroll, ScrollMemory, "spells");
        var content = Ui.VBox(12);
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(Ui.Pad(content, 2, 2, 12, 2));
        ((MarginContainer)content.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        foreach (var (key, options) in pick.Choices.OrderBy(k => k.Key))
        {
            if (pick.AnyLevel == 0 && pick.PerLevel.GetValueOrDefault(key) == 0) continue;
            // The group's heading: its name in the hue, what of it is chosen (a truenamer's lexicon has its own count), a rule.
            var head = Ui.HBox(10);
            var name = Ui.Text(PrcKnownGroup(pick.Kind, key), Ui.TextStyle.Strong, t.Main.Lightened(0.2f), 15);
            name.AddThemeFontOverride("font", Fonts.DisplayBold);
            head.AddChild(name);
            if (pick.PerLevel.GetValueOrDefault(key) is > 0 and var of2)
                head.AddChild(Chip.Create($"{ch.Spells.GetValueOrDefault(key)?.Count ?? 0} / {of2}", t.Main, fontSize: 11));
            var rule = new Divider { Fade = Divider.FadeMode.End, Color = t.Main with { A = 0.45f }, CustomMinimumSize = new Vector2(0, 1), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            head.AddChild(rule);
            content.AddChild(head);
            var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 10);
            flow.AddThemeConstantOverride("v_separation", 10);
            content.AddChild(flow);
            foreach (int sp in options.OrderBy(x => SpellbookPanel.ShortName(Model.SpellName(x))))
            {
                bool on = ch.Spells.GetValueOrDefault(key)?.Contains(sp) == true;
                int group = key, spell = sp;
                flow.AddChild(KnownTile(sp, on, t, () => Describe?.Invoke("spell", spell), () =>
                {
                    Describe?.Invoke("spell", spell);
                    var l = ch.Spells.TryGetValue(group, out var existing) ? existing : ch.Spells[group] = new List<int>();
                    if (!l.Remove(spell))
                    {
                        int room = pick.AnyLevel > 0 ? pick.AnyLevel - ch.Spells.Values.Sum(x => x.Count) : pick.PerLevel.GetValueOrDefault(group) - l.Count;
                        if (room <= 0) return;
                        l.Add(spell);
                    }
                    if (l.Count == 0) ch.Spells.Remove(group);
                    Changed?.Invoke();
                }));
            }
        }
        return box;
    }

    /// <summary>A choice: its icon in a ring of the system's hue and its name under; chosen, it glows in the ember.</summary>
    Control KnownTile(int spell, bool on, RiteColours t, Action hover, Action pressed)
    {
        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(116, 112), MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        var normal = Styles.Box(on ? t.Main with { A = 0.28f } : new Color(0, 0, 0, 0.3f), 3, on ? t.Ember : t.Main with { A = 0.25f }, on ? 2 : 1, 6, 8);
        var lit = Styles.Box(t.Main with { A = on ? 0.36f : 0.16f }, 3, t.Ember, on ? 2 : 1, 6, 8);
        tile.AddThemeStyleboxOverride("panel", normal);
        tile.MouseEntered += () => { tile.AddThemeStyleboxOverride("panel", lit); hover(); };
        tile.MouseExited += () => tile.AddThemeStyleboxOverride("panel", normal);
        tile.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) pressed(); };
        var col = Ui.VBox(4);
        col.MouseFilter = Control.MouseFilterEnum.Ignore;
        tile.AddChild(col);
        var ring = new KnownRing
        {
            Colours = (t.Main, t.Deep, t.Ember), Lit = on, CustomMinimumSize = new Vector2(54, 54),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var icon = new TextureRect
        {
            Texture = ChargenModel.Icon(Content, Model.Spells.GetValueOrDefault(spell)?.Icon ?? "") ?? Icons.Get("aura", 64),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        icon.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        icon.OffsetLeft = icon.OffsetTop = 9;
        icon.OffsetRight = icon.OffsetBottom = -9;
        ring.AddChild(icon);
        col.AddChild(ring);
        var label = Ui.Text(SpellbookPanel.ShortName(Model.SpellName(spell)), Ui.TextStyle.Small, on ? t.Ember : Palette.Text, 13);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        label.MaxLinesVisible = 2;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.CustomMinimumSize = new Vector2(100, 0);
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        col.AddChild(label);
        return tile;
    }
}

/// <summary>The ring a choice's icon sits in: a dark disc, a rim of the system's hue with twelve ticks, lit in the ember when chosen.</summary>
public partial class KnownRing : Control
{
    public (Color Main, Color Deep, Color Ember) Colours;
    public bool Lit;

    public override void _Draw()
    {
        var c = Size / 2;
        float r = Mathf.Min(Size.X, Size.Y) / 2 - 2;
        DrawCircle(c, r, Colours.Deep.Lightened(0.08f));
        var rim = Lit ? Colours.Ember : Colours.Main with { A = 0.8f };
        DrawArc(c, r, 0, Mathf.Tau, 48, rim, Lit ? 2.5f : 1.5f, true);
        DrawArc(c, r - 4, 0, Mathf.Tau, 48, rim with { A = 0.35f }, 1, true);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.Tau / 12;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            DrawLine(c + d * (r - 3), c + d * (r + 1), rim with { A = 0.7f }, 1, true);
        }
    }
}

/// <summary>
/// The banner's seal: the warlock's pact (an eye in a flame of points), the truename's word (a gold tablet ringed), the shadow's
/// mark (a crescent eclipsing a disc). Lit in the ember once all is chosen.
/// </summary>
public partial class KnownSeal : Control
{
    public (Color Main, Color Deep, Color Ember) Colours;
    public string Kind = "";
    public bool Lit;

    public override void _Draw()
    {
        var c = Size / 2;
        float r = Mathf.Min(Size.X, Size.Y) / 2 - 2;
        var ink = Lit ? Colours.Ember : Colours.Main.Lightened(0.2f);
        DrawCircle(c, r, Colours.Deep.Lightened(0.05f));
        DrawArc(c, r, 0, Mathf.Tau, 64, ink, 2, true);
        DrawArc(c, r - 5, 0, Mathf.Tau, 64, ink with { A = 0.4f }, 1, true);
        switch (Kind)
        {
            case "invocation":
            {
                // Seven points of a flame around an eye.
                var points = new List<Vector2>();
                for (int i = 0; i < 14; i++)
                {
                    float a = -Mathf.Pi / 2 + i * Mathf.Tau / 14;
                    float rr = i % 2 == 0 ? r * 0.72f : r * 0.42f;
                    points.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr);
                }
                points.Add(points[0]);
                DrawPolyline(points.ToArray(), ink, 1.5f, true);
                DrawCircle(c, r * 0.2f, ink with { A = 0.85f });
                DrawCircle(c, r * 0.08f, Colours.Deep);
                break;
            }
            case "utterance":
            {
                // A tablet with three lines of a name.
                var rect = new Rect2(c - new Vector2(r * 0.42f, r * 0.55f), new Vector2(r * 0.84f, r * 1.1f));
                DrawRect(rect, ink with { A = 0.18f });
                DrawRect(rect, ink, false, 1.5f);
                for (int i = 0; i < 3; i++)
                {
                    float y = rect.Position.Y + rect.Size.Y * (0.3f + i * 0.2f);
                    DrawLine(new Vector2(rect.Position.X + 5, y), new Vector2(rect.End.X - 5 - i * 4, y), ink, 1.5f, true);
                }
                break;
            }
            default:
            {
                // A crescent eclipsing a disc.
                DrawCircle(c, r * 0.55f, ink with { A = 0.85f });
                DrawCircle(c + new Vector2(r * 0.22f, -r * 0.12f), r * 0.5f, Colours.Deep.Lightened(0.05f));
                break;
            }
        }
    }
}
