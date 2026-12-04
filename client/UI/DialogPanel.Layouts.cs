using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// Rites with a look of their own besides the forge (DialogPanel.Forge.cs):
/// Conjunctive Gate (true_gate_conv) as a gate of four planes, each a column in its colour: celestials, fiends, elementals,
/// slaadi; any long list whose choices read "kind - name" (a path's bonus feat: "分支专注 - 暗影斗篷") as groups of chips
/// under their kind, with the feat's icon when the values are feat rows (shd_pathconv).
/// Choices are still PRC8's, answered by their reply index.
/// </summary>
public partial class DialogPanel
{
    static readonly (string Name, Color Colour, string[] Members)[] Planes =
    [
        ("Gate: celestials", new Color("e8c96a"), ["Astral Deva", "Bralani Eladrin", "Celestial Avenger", "Hound Archon", "Lantern Archon", "Word Archon"]),
        ("Gate: fiends", new Color("c9503f"), ["Balor", "Bezekira", "Cornugon", "Erinyes", "Gelugon", "Glabrezu", "Hamatula", "Imp", "Marilith", "Osyluth", "Succubus", "Vrock"]),
        ("Gate: elementals", new Color("5fb8b2"), ["Elder Air Elemental", "Elder Earth Elemental", "Elder Fire Elemental", "Elder Water Elemental", "Steam Mephit"]),
        ("Gate: slaadi", new Color("8fbf5a"), ["Green Slaad", "Red Slaadi", "Death Slaadi"]),
    ];

    /// <summary>A rite's own layout for this step in <paramref name="into"/>; false when it has none.</summary>
    bool ShowRiteLayout(DialogMessage m, RiteTheme theme, VBoxContainer into)
    {
        var plain = m.Replies.Select(r => (r.Index, Raw: ParseReply(r.Text).Text)).ToList();
        if (_riteScript.Equals("true_gate_conv", StringComparison.OrdinalIgnoreCase)
            && plain.Count(r => Planes.Any(p => p.Members.Contains(r.Raw))) >= 4)
        {
            BuildGate(plain, theme, into);
            return true;
        }
        if (ShortMenu(plain, theme, into)) return true;
        var split = plain.Select(r => (r.Index, r.Raw, Parts: Split(ChatPhrases.Dialog(r.Raw, UiLanguage.T)))).ToList();
        var kinds = split.Where(r => r.Parts.Kind.Length > 0).Select(r => r.Parts.Kind).Distinct().Count();
        if (split.Count >= 8 && kinds >= 2 && split.Count(r => r.Parts.Kind.Length > 0) * 2 >= split.Count)
        {
            BuildGroups(split.Select(r => (r.Index, r.Parts.Kind, r.Parts.Name)).ToList(), theme, into);
            return true;
        }
        return false;
    }

    /// <summary>"分支专注 - 暗影斗篷" → (分支专注, 暗影斗篷); no kind when the text has no " - ".</summary>
    static (string Kind, string Name) Split(string text)
    {
        int at = text.IndexOf(" - ", StringComparison.Ordinal);
        return at > 0 ? (text[..at].Trim(), text[(at + 3)..].Trim()) : ("", text);
    }

    // ── Conjunctive Gate ─────────────────────────────────────────────────────────────────────────────────────────

    void BuildGate(List<(int Index, string Raw)> choices, RiteTheme theme, VBoxContainer into)
    {
        var row = Ui.HBox(8);
        into.AddChild(row);
        var rest = new List<(int Index, string Raw)>();
        foreach (var plane in Planes)
        {
            var members = choices.Where(c => plane.Members.Contains(c.Raw)).ToList();
            if (members.Count == 0) continue;
            var column = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1 };
            var box = Styles.Box(plane.Colour with { A = 0.07f }, 2, plane.Colour with { A = 0.45f }, 1, 8, 8);
            box.BorderWidthTop = 3;
            column.AddThemeStyleboxOverride("panel", box);
            var list = Ui.VBox(4);
            column.AddChild(list);
            var head = Ui.HBox(6);
            head.AddChild(new PlaneSigil(plane.Colour) { CustomMinimumSize = new Vector2(18, 18), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var name = Ui.Text(UiLanguage.T(plane.Name), Ui.TextStyle.Strong, plane.Colour.Lightened(0.15f), 14);
            name.AddThemeFontOverride("font", Fonts.DisplayBold);
            head.AddChild(name);
            list.AddChild(head);
            list.AddChild(new Divider { Fade = Divider.FadeMode.End, Color = plane.Colour with { A = 0.4f }, CustomMinimumSize = new Vector2(0, 1) });
            foreach (var (index, raw) in members)
                list.AddChild(Summons(index, ChatPhrases.Dialog(raw, UiLanguage.T), plane.Colour));
            row.AddChild(column);
        }
        foreach (var c in choices.Where(c => !Planes.Any(p => p.Members.Contains(c.Raw)))) rest.Add(c);
        Leftovers(rest, into);
    }

    /// <summary>A creature to call: its name on a strip lit in the plane's colour on hover.</summary>
    Control Summons(int index, string text, Color colour)
    {
        var strip = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        var normal = Styles.Box(new Color(0, 0, 0, 0.35f), 2, colour with { A = 0.18f }, 1, 8, 5);
        var hover = Styles.Box(colour with { A = 0.22f }, 2, colour, 1, 8, 5);
        strip.AddThemeStyleboxOverride("panel", normal);
        strip.MouseEntered += () => strip.AddThemeStyleboxOverride("panel", hover);
        strip.MouseExited += () => strip.AddThemeStyleboxOverride("panel", normal);
        var label = Ui.Text(text, Ui.TextStyle.Body, Palette.Text, 14);
        label.MouseFilter = MouseFilterEnum.Ignore;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        strip.AddChild(label);
        strip.TooltipText = text;
        strip.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Reply?.Invoke(index); };
        return strip;
    }

    /// <summary>A plane's mark: a ring with a dot, in its colour.</summary>
    sealed partial class PlaneSigil(Color colour) : Control
    {
        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 1;
            DrawArc(c, r, 0, Mathf.Tau, 24, colour, 1.5f, true);
            DrawArc(c, r * 0.55f, 0, Mathf.Tau, 16, colour with { A = 0.5f }, 1, true);
            DrawCircle(c, r * 0.22f, colour);
        }
    }

    // ── grouped choices ──────────────────────────────────────────────────────────────────────────────────────────

    void BuildGroups(List<(int Index, string Kind, string Name)> choices, RiteTheme theme, VBoxContainer into)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var body = Ui.VBox(10);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(body);
        into.AddChild(scroll);
        bool feats = _riteScript.Equals("shd_pathconv", StringComparison.OrdinalIgnoreCase);
        var table = feats ? Session?.Content?.Resources.TwoDA("feat") : null;
        var rest = new List<(int, string)>();
        foreach (var group in choices.GroupBy(c => c.Kind))
        {
            if (group.Key.Length == 0) { rest.AddRange(group.Select(g => (g.Index, g.Name))); continue; }
            var head = Ui.HBox(8);
            var label = Ui.Text(group.Key, Ui.TextStyle.Strong, theme.Main.Lightened(0.2f), 14);
            label.AddThemeFontOverride("font", Fonts.DisplayBold);
            head.AddChild(label);
            head.AddChild(Chip.Create(group.Count().ToString(), theme.Main, solid: false, fontSize: 10));
            head.AddChild(new Divider { Fade = Divider.FadeMode.End, Color = theme.Main with { A = 0.4f }, CustomMinimumSize = new Vector2(0, 1), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter });
            body.AddChild(head);
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            foreach (var (index, _, name) in group)
            {
                Texture2D? icon = null;
                if (table != null && _riteValues.TryGetValue(index, out var feat))
                    icon = ChargenModel.Icon(Session?.Content, table.Get(feat, "ICON").ToLowerInvariant());
                flow.AddChild(GroupChip(index, name, icon, theme));
            }
            body.AddChild(flow);
        }
        GetTree().CreateTimer(0.06).Timeout += () =>
        {
            scroll.CustomMinimumSize = new Vector2(0, Math.Min(body.GetCombinedMinimumSize().Y, Math.Max(200, Size.Y * 0.6f)));
            FitRite();
        };
        Leftovers(rest, into);
    }

    /// <summary>A choice in a group: its icon if it has one, its name; lit in the system's ember on hover.</summary>
    Control GroupChip(int index, string name, Texture2D? icon, RiteTheme theme)
    {
        var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(150, 0) };
        var normal = Styles.Box(new Color(0, 0, 0, 0.35f), 2, theme.Main with { A = 0.25f }, 1, 6, 4);
        var hover = Styles.Box(theme.Main with { A = 0.2f }, 2, theme.Ember, 1, 6, 4);
        chip.AddThemeStyleboxOverride("panel", normal);
        chip.MouseEntered += () => chip.AddThemeStyleboxOverride("panel", hover);
        chip.MouseExited += () => chip.AddThemeStyleboxOverride("panel", normal);
        var row = Ui.HBox(6);
        row.MouseFilter = MouseFilterEnum.Ignore;
        chip.AddChild(row);
        if (icon != null)
            row.AddChild(new TextureRect
            {
                Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(28, 28), MouseFilter = MouseFilterEnum.Ignore,
            });
        var label = Ui.Text(name, Ui.TextStyle.Body, Palette.Text, 14);
        label.MouseFilter = MouseFilterEnum.Ignore;
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(label);
        chip.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Reply?.Invoke(index); };
        return chip;
    }

    /// <summary>The step's other choices (leave, back) as quiet buttons at the foot.</summary>
    void Leftovers(List<(int Index, string Text)> rest, VBoxContainer into)
    {
        if (rest.Count == 0) return;
        var row = Ui.HBox(8);
        row.Alignment = BoxContainer.AlignmentMode.End;
        foreach (var (index, text) in rest)
        {
            int choice = index;
            row.AddChild(Ui.Ghost(ChatPhrases.Dialog(ParseReply(text).Text, UiLanguage.T), () => Reply?.Invoke(choice)));
        }
        into.AddChild(row);
    }

    // ── short menus ──────────────────────────────────────────────────────────────────────────────────────────────

    static readonly string[] FooterWords = ["离开", "完成", "返回", "上一步", "取消", "Exit", "Back", "Done", "Cancel"];

    /// <summary>A choice that closes or steps back: shown as a quiet button at the foot, not a card.</summary>
    static bool IsFooter(string text) => FooterWords.Any(w => text.Trim().Equals(w, StringComparison.OrdinalIgnoreCase)
        || text.Trim().StartsWith(w + " ", StringComparison.OrdinalIgnoreCase) || text.Trim().StartsWith("[" + w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The kit icon for a choice, by what it speaks of.</summary>
    static string IconOf(string text)
    {
        (string[] Words, string Icon)[] map =
        [
            // The more particular words first: "标记要删除的形态" is about deleting, "快捷变形位" about the slots.
            (["删除", "标记", "delete"], "close"), (["快捷", "quick", "栏位", "slot"], "grid"), (["形态", "变形", "变身", "shape"], "animal"),
            (["选项", "option"], "options"), (["目标", "target"], "target"), (["队友", "传送", "party", "teleport"], "party"),
            (["购买", "金币", "gold", "purchase"], "gold"), (["物品", "灌注", "item"], "wand"), (["召唤", "summon"], "magic"),
            (["查看", "探知", "观察", "scry", "view"], "eye"), (["等级", "level"], "levelup"),
            (["法术", "邪术", "言灵", "秘术", "spell", "invocation", "utterance", "myster"], "spellbook"),
        ];
        foreach (var (words, icon) in map)
            if (words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return icon;
        return "aura";
    }

    /// <summary>
    /// A short menu (up to six choices besides leaving): each choice a card with its sigil, in a row; a plain yes or no
    /// as two buttons, the yes in the system's colour. False when the step has more choices than that.
    /// </summary>
    bool ShortMenu(List<(int Index, string Raw)> plain, RiteTheme theme, VBoxContainer into)
    {
        var shown = plain.Select(p => (p.Index, Text: ChatPhrases.Dialog(p.Raw, UiLanguage.T))).ToList();
        var cards = shown.Where(p => !IsFooter(p.Text)).ToList();
        var rest = shown.Where(p => IsFooter(p.Text)).ToList();
        if (cards.Count == 0 || cards.Count > 6) return false;

        if (cards.Count == 2 && cards[0].Text is "是" or "Yes" && cards[1].Text is "否" or "No")
        {
            var row = Ui.HBox(14);
            row.Alignment = BoxContainer.AlignmentMode.Center;
            var yes = Ui.Button(cards[0].Text, () => Reply?.Invoke(cards[0].Index));
            yes.CustomMinimumSize = new Vector2(160, 44);
            yes.AddThemeStyleboxOverride("normal", Styles.Box(theme.Main with { A = 0.35f }, 2, theme.Main, 1, 16, 8));
            yes.AddThemeStyleboxOverride("hover", Styles.Box(theme.Main with { A = 0.55f }, 2, theme.Ember, 1, 16, 8));
            yes.AddThemeColorOverride("font_color", theme.Ember);
            yes.AddThemeFontSizeOverride("font_size", 18);
            var no = Ui.Ghost(cards[1].Text, () => Reply?.Invoke(cards[1].Index));
            no.CustomMinimumSize = new Vector2(120, 44);
            row.AddChild(yes);
            row.AddChild(no);
            into.AddChild(row);
            Leftovers(rest.Select(r => (r.Index, r.Text)).ToList(), into);
            return true;
        }

        var flow = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center };
        flow.AddThemeConstantOverride("h_separation", 10);
        flow.AddThemeConstantOverride("v_separation", 10);
        int n = 1;
        foreach (var (index, text) in cards) flow.AddChild(RuneCard(n++, index, text, theme));
        into.AddChild(flow);
        Leftovers(rest.Select(r => (r.Index, r.Text)).ToList(), into);
        return true;
    }

    /// <summary>A choice of a short menu: its number, a sigil ring round its icon, its words under; lit on hover.</summary>
    Control RuneCard(int number, int index, string text, RiteTheme theme)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(150, 132) };
        var normal = Styles.Box(new Color(0, 0, 0, 0.38f), 3, theme.Main with { A = 0.3f }, 1, 8, 8);
        var hover = Styles.Box(theme.Main with { A = 0.18f }, 3, theme.Ember, 1, 8, 8);
        card.AddThemeStyleboxOverride("panel", normal);
        var box = Ui.VBox(6);
        box.MouseFilter = MouseFilterEnum.Ignore;
        card.AddChild(box);
        var rune = new RuneSigil(IconOf(text), theme) { CustomMinimumSize = new Vector2(0, 64), MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(rune);
        var label = Ui.Text(text, Ui.TextStyle.Body, Palette.Text, 14);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(134, 0);
        label.MouseFilter = MouseFilterEnum.Ignore;
        box.AddChild(label);
        if (number <= 9)
        {
            var num = Ui.Text(number.ToString(), Ui.TextStyle.Strong, theme.Ember, 12);
            num.AddThemeFontOverride("font", Fonts.DisplayBold);
            num.MouseFilter = MouseFilterEnum.Ignore;
            num.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            num.SizeFlagsVertical = SizeFlags.ShrinkBegin;   // in the card's top-left corner
            card.AddChild(num);
        }
        card.MouseEntered += () => { card.AddThemeStyleboxOverride("panel", hover); rune.Lit = true; };
        card.MouseExited += () => { card.AddThemeStyleboxOverride("panel", normal); rune.Lit = false; };
        card.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Reply?.Invoke(index); };
        return card;
    }

    /// <summary>Two rings in the system's colour, ticks between them, the choice's icon in the middle.</summary>
    sealed partial class RuneSigil(string icon, RiteTheme theme) : Control
    {
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 2;
            DrawCircle(c, r, theme.Main with { A = _lit ? 0.18f : 0.08f });
            DrawArc(c, r, 0, Mathf.Tau, 40, theme.Main with { A = 0.8f }, 1.5f, true);
            DrawArc(c, r * 0.78f, 0, Mathf.Tau, 32, theme.Main with { A = 0.4f }, 1, true);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.Tau / 12;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                DrawLine(c + d * r * 0.8f, c + d * r * 0.96f, theme.Main with { A = 0.6f }, 1, true);
            }
            if (Icons.Get(icon, 28) is { } tex)
                DrawTextureRect(tex, new Rect2(c - tex.GetSize() / 2, tex.GetSize()), false, _lit ? Colors.White : theme.Ember);
        }
    }
}
