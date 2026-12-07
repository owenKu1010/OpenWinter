using System.Text.Json;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The controls above an invoker's, truenamer's or shadowcaster's page, in place of PRC8's spellbook window rows and the
/// toggle feats of the radial: the warlock's eldritch blast (its shapes, and the essences set on it in two sockets) and the
/// switches of the system (metautterances, metashadows, the pact switches). Each system wears its own colours: the
/// warlock's pact fire, the truename's gold, the shadow's indigo (see 遷移/C.md, the six-line plan).
/// </summary>
public partial class SpellbookPanel
{
    /// <summary>The spells the card already shows (shapes and essences): left out of the level lists below it.</summary>
    readonly HashSet<int> _inCard = new();

    /// <summary>Request 628: the spell-like ability metamagic feat armed on the blast card (0: none); the next shape clicked is thrown with it.</summary>
    int _armedMeta;

    /// <summary>A system's colours: the main hue, the deep ground of its card and the ember that marks what is in force.</summary>
    readonly record struct KnownTheme(Color Main, Color Deep, Color Ember);

    static KnownTheme ThemeOf(string kind) => kind switch
    {
        "invocation" => new(new Color("c2457a"), new Color("2a0f1ef0"), new Color("f2cf86")),
        "utterance" => new(new Color("d9b45a"), new Color("241e10f0"), new Color("fff1c4")),
        _ => new(new Color("8a8ce0"), new Color("15162bf0"), new Color("c9cbff")),
    };

    static StyleBoxFlat KnownCardBox(KnownTheme t)
    {
        // A slab with a heavy spine on the left, squarer than the book's other cards.
        var box = Styles.Box(t.Deep, 2, t.Main with { A = 0.45f }, 1, 12, 8);
        box.BorderWidthLeft = 4;
        box.BorderColor = t.Main with { A = 0.55f };
        return box;
    }

    void RenderKnownControls(JsonElement cls, int classId)
    {
        _inCard.Clear();
        if (!cls.TryGetProperty("knownControls", out var c) || c.ValueKind != JsonValueKind.Object) return;
        var theme = ThemeOf(_knownKind);
        if (c.TryGetProperty("blast", out var blast) && blast.ValueKind == JsonValueKind.Object) RenderBlast(blast, classId, theme);
        if (c.TryGetProperty("dragon", out var dragon) && dragon.ValueKind == JsonValueKind.Object) RenderDragon(dragon, classId);
        if (c.TryGetProperty("abilities", out var abilities) && abilities.GetArrayLength() > 0) RenderAbilities(abilities, classId, theme);
        var switches = c.GetProperty("switches").EnumerateArray().ToList();
        if (switches.Count == 0) return;

        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", KnownCardBox(theme));
        var box = Ui.VBox(6);
        card.AddChild(box);
        _list.AddChild(card);
        box.AddChild(KnownTitle(UiLanguage.T(_knownKind switch
        {
            "utterance" => "Utterance switches", "mystery" => "Metashadows", _ => "Pact switches",
        }), theme, null));
        var row = Flow();
        foreach (var s in switches)
        {
            int feat = I(s, "feat"), spell = I(s, "spell");
            string name = NwnText.Strip(S(s, "name"));
            bool on = B(s, "on"), once = B(s, "once");
            string tip = UiLanguage.F(on ? "{0} is on: click to turn it off" : "{0} is off: click to turn it on", name)
                + (once ? "\n" + UiLanguage.T("Spent by the next mystery that can take it.") : "");
            var b = Switch(row, name, on, () =>
            {
                if (feat > 0) UseOnSelf(feat);
                else if (spell > 0) Casting.Cast(spell, classId, 0, false);
            }, tip, GameIcon(S(s, "icon")));
            Tint(b, theme, on);
        }
        box.AddChild(row);
    }

    /// <summary>
    /// What is still owed (a new character's first level, or missed before): a line and a button opening the level-up's step to
    /// learn it (SpellRelearnWindow, in place of PRC8's level-up window); and a completed path's bonus feat.
    /// </summary>
    string PathFeatName(int feat)
    {
        var res = Session.Content?.Resources;
        if (res == null) return feat.ToString();
        string strref = res.TwoDA("feat").Get(feat, "FEAT");
        return uint.TryParse(strref, out uint n) && res.TlkString(n) is { Length: > 0 } name ? name : res.TwoDA("feat").Get(feat, "LABEL");
    }

    void RenderKnownLearn(JsonElement cls, int classId)
    {
        var theme = ThemeOf(_knownKind);
        int path = cls.TryGetProperty("pathBonus", out var pb) && pb.ValueKind == JsonValueKind.Number ? pb.GetInt32() : 0;
        bool owed = cls.TryGetProperty("knownLearn", out var learn) && learn.ValueKind == JsonValueKind.Object;
        if (!owed && path <= 0) return;

        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var frame = KnownCardBox(theme);
        frame.BorderColor = theme.Ember with { A = 0.7f };   // owed: lit in the ember, not the main hue
        card.AddThemeStyleboxOverride("panel", frame);
        var box = Ui.VBox(6);
        card.AddChild(box);
        _list.AddChild(card);

        if (path > 0)
        {
            var row = Flow();
            row.AddChild(Ui.Text(UiLanguage.F("Completed paths owe {0} bonus feat(s)", path), Ui.TextStyle.Strong, theme.Ember, 14));
            var choices = cls.TryGetProperty("pathFeatChoices", out var pc) && pc.ValueKind == JsonValueKind.Array
                ? pc.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32()).ToList() : null;
            if (choices == null) Small(row, UiLanguage.T("Choose the bonus feat"), () => Session.Request("prc-known", new { action = "path" }));
            box.AddChild(row);
            if (choices != null)
            {
                // A16 179a2577: the engine's own path feats, chosen here (shadow-path-feat; a new spellbook comes back)
                var picks = Flow();
                foreach (int feat in choices)
                {
                    int f = feat;
                    Small(picks, PathFeatName(f), () => Session.Request("shadow-path-feat", new { feat = f }));
                }
                box.AddChild(picks);
            }
        }
        if (!owed) return;

        string what = UiLanguage.T(_knownKind switch { "utterance" => "Utterances", "mystery" => "Mysteries", _ => "Invocations" });
        // Learnt on the level-up's own step (the user, 12-04): the card only says so and opens it.
        var line = Flow();
        line.AddChild(KnownTitle(UiLanguage.F("{0} still to learn: {1}", what, I(learn, "count")), theme, null));
        Small(line, UiLanguage.T("Learn…"), () => Session.Request("spell-relearn-ask", new { @class = classId }));
        box.AddChild(line);
    }

    /// <summary>The eldritch blast: its dice, the essences in their sockets and the shapes it can take.</summary>
    void RenderBlast(JsonElement blast, int classId, KnownTheme theme)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", KnownCardBox(theme));
        var box = Ui.VBox(8);
        card.AddChild(box);
        _list.AddChild(card);
        int dice = I(blast, "dice");
        box.AddChild(KnownTitle(UiLanguage.T("Eldritch Blast"), theme,
            Chip.Create(UiLanguage.F("{0}d6", dice), theme.Ember, tooltip: UiLanguage.T("Damage of the blast at your invoker level, with the epic eldritch blast feats."))));

        var essences = blast.GetProperty("essences").EnumerateArray().ToList();
        int one = I(blast, "one"), two = I(blast, "two"), lordFeat = I(blast, "lordFeat");
        bool second = B(blast, "second");
        var body = Ui.HBox(14);
        box.AddChild(body);

        // The sockets: what is set on the blast; with Lord of All Essences two, and which one the next essence goes into.
        var sockets = Ui.VBox(6);
        sockets.AddChild(Ui.Text(UiLanguage.T("Blast essence"), Ui.TextStyle.Caption, theme.Main.Lightened(0.25f)));
        var pair = Ui.HBox(6);
        sockets.AddChild(pair);
        pair.AddChild(Socket("I", essences.FirstOrDefault(e => I(e, "slot") == 1), one, theme, lordFeat > 0 && !second, lordFeat > 0 && second ? () => UseOnSelf(lordFeat) : null));
        if (lordFeat > 0 || two != 0)
            pair.AddChild(Socket("II", essences.FirstOrDefault(e => I(e, "slot") == 2), two, theme, lordFeat > 0 && second, lordFeat > 0 && !second ? () => UseOnSelf(lordFeat) : null));
        body.AddChild(sockets);
        body.AddChild(new ColorRect { Color = theme.Main with { A = 0.3f }, CustomMinimumSize = new Vector2(1, 0), SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        var right = Ui.VBox(6);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(right);
        right.AddChild(Ui.Text(UiLanguage.T("Blast shape"), Ui.TextStyle.Caption, theme.Main.Lightened(0.25f)));
        var metas = blast.TryGetProperty("meta", out var mm) && mm.ValueKind == JsonValueKind.Array ? mm.EnumerateArray().ToList() : new List<JsonElement>();
        if (!metas.Any(m => I(m, "feat") == _armedMeta && I(m, "left") > 0)) _armedMeta = 0;
        var shapes = Flow();
        foreach (var a in blast.GetProperty("attacks").EnumerateArray())
        {
            int spell = I(a, "spell"), feat = I(a, "feat"), cast = I(a, "cast");
            bool hellfire = B(a, "hellfire");
            // armed with a metamagic feat: the shape (hellfire aside, PRC8's) is thrown with it
            Action? armed = _armedMeta > 0 && !hellfire ? () => MetaThrow(_armedMeta, spell) : null;
            Control tile = feat > 0
                ? SpellTile(spell, classId, 0, true, hellfire ? UiLanguage.T("Hellfire") : "", castable: true, onClick: armed ?? (() => { if (!_buffPage) Casting.CastByFeat(feat, 0, spell); }))
                : SpellTile(cast > 0 ? cast : spell, classId, 0, true, "", castable: true, onClick: armed);
            if (feat > 0) ((SpellTileControl)tile).Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = feat, ["id"] = feat, ["sub"] = 0 };
            _inCard.Add(cast > 0 ? cast : spell);
            shapes.AddChild(tile);
        }
        right.AddChild(shapes);

        if (metas.Count > 0)
        {
            right.AddChild(Ui.Text(UiLanguage.T(_armedMeta > 0 ? "Metamagic armed: click a shape to throw it, or the feat again to put it away"
                : "Spell-like ability metamagic: click one, then a shape"), Ui.TextStyle.Caption, Palette.TextSecondary));
            var row = Flow();
            foreach (var m in metas)
            {
                int feat = I(m, "feat"), left = I(m, "left"), perDay = I(m, "perDay");
                bool ok = B(m, "ok"), quick = B(m, "quick"), on = feat == _armedMeta;
                string name = NwnText.Strip(S(m, "name"));
                string tip = UiLanguage.F("{0}: {1} of {2} uses left today (the feat's own, not the blast's).", name, left, perDay)
                    + (quick ? "\n" + UiLanguage.T("Quickened: a swift action, one a round.") : "")
                    + (ok ? "" : "\n" + UiLanguage.T("The blast as set is too high a level for this feat at your invoker level (half the level, less 2; less 4 to quicken)."));
                var b = Switch(row, UiLanguage.F("{0} ({1}/{2})", name, left, perDay), on, () =>
                {
                    _armedMeta = on ? 0 : feat;
                    Render();
                }, tip, GameIcon(S(m, "icon")), enabled: left > 0);
                Tint(b, theme, on);
            }
            right.AddChild(row);
        }

        if (essences.Count > 0)
        {
            right.AddChild(Ui.Text(UiLanguage.T(lordFeat > 0 ? (second ? "Essences: click one to set it in socket II, again to take it off" : "Essences: click one to set it in socket I, again to take it off")
                : "Essences: click one to set it on the blast, again to take it off"), Ui.TextStyle.Caption, Palette.TextSecondary));
            var flow = Flow();
            foreach (var e in essences.OrderBy(e => _info.GetValueOrDefault(I(e, "spell"))?.Name))
            {
                int spell = I(e, "spell"), feat = I(e, "feat"), slot = I(e, "slot");
                string badge = slot == 1 ? "I" : slot == 2 ? "II" : "";
                Control tile = feat > 0
                    ? SpellTile(spell, classId, 0, true, badge, castable: true, onClick: () => UseOnSelf(feat))
                    : SpellTile(spell, classId, 0, true, badge, castable: true);
                if (slot > 0 && tile is PanelContainer p)
                    p.AddThemeStyleboxOverride("panel", Styles.Box(theme.Main with { A = 0.22f }, Palette.RadiusSmall, theme.Ember, 1, 3, 3));
                _inCard.Add(spell);
                flow.AddChild(tile);
            }
            right.AddChild(flow);
        }
    }

    /// <summary>
    /// Request 628: throws the blast or a shape (its real spell) with the armed metamagic feat; picks the target the way the spell
    /// does (a ray or a chain a creature, a cone or line a creature or the ground). The server answers with the book.
    /// </summary>
    void MetaThrow(int feat, int spell)
    {
        if (_buffPage) return;
        _armedMeta = 0;
        Casting.Info.TryGetValue(spell, out var info);
        if (info is { TargetType: 0 or 1 })
        {
            Session.Request("prc-known", new { action = "slameta", feat, spell });
            return;
        }
        if (Casting.ShowsAoeCursor(spell)) Casting.ShowAoeFor(spell);
        Casting.Interaction.Targeting = (target, ground) =>
        {
            Casting.Interaction.Targeting = null;
            if (target != null) Session.Request("prc-known", new { action = "slameta", feat, spell, target = (long)target.ObjectId });
            else if (ground is { } g) Session.Request("prc-known", new { action = "slameta", feat, spell, pos = new[] { g.X, g.Y, g.Z } });
        };
    }

    /// <summary>A socket of the blast: a round setting holding the essence (or empty), its name below; the next one used is lit.</summary>
    Control Socket(string numeral, JsonElement essence, int real, KnownTheme theme, bool next, Action? choose)
    {
        bool set = essence.ValueKind == JsonValueKind.Object || real != 0;
        int spell = essence.ValueKind == JsonValueKind.Object ? I(essence, "spell") : real;
        var info = set ? _info.GetValueOrDefault(spell) ?? _info.GetValueOrDefault(real) : null;
        var column = Ui.VBox(3);
        column.MouseFilter = MouseFilterEnum.Stop;
        var ring = new PanelContainer { CustomMinimumSize = new Vector2(56, 56), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        ring.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.5f), 28, next ? theme.Ember : theme.Main with { A = set ? 0.85f : 0.4f }, next ? 2 : 1, 8, 8));
        var stack = new Control { MouseFilter = MouseFilterEnum.Ignore };
        ring.AddChild(stack);
        if (set)
        {
            var icon = new TextureRect
            {
                Texture = GameIcon(info?.Icon ?? ""), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            stack.AddChild(icon);
        }
        var mark = Ui.Text(numeral, Ui.TextStyle.Caption, next ? theme.Ember : theme.Main, set ? 10 : 16);
        mark.AddThemeFontOverride("font", Fonts.DisplayBold);
        mark.SetAnchorsAndOffsetsPreset(set ? LayoutPreset.TopLeft : LayoutPreset.FullRect);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        stack.AddChild(mark);
        column.AddChild(ring);
        var name = Ui.Text(set ? ShortName(info?.Name ?? "") : UiLanguage.T("Empty"), Ui.TextStyle.Small, set ? theme.Ember : Palette.TextMuted, 10);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.CustomMinimumSize = new Vector2(66, 0);
        column.AddChild(name);
        column.TooltipText = (set ? UiLanguage.F("Socket {0}: {1}", numeral, info?.Name ?? "") : UiLanguage.F("Socket {0}: empty", numeral))
            + (next ? "\n" + UiLanguage.T("The next essence you use goes here.") : choose != null ? "\n" + UiLanguage.T("Click to set essences in this socket (Lord of All Essences).") : "");
        if (choose != null)
        {
            column.MouseDefaultCursorShape = CursorShape.PointingHand;
            column.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) choose(); };
        }
        return column;
    }

    /// <summary>
    /// A PRC8 choice's name without the class it is listed under ("邪术师 全知之眼" → "全知之眼"; "Warlock: All-Seeing Eyes"),
    /// which leaves the short tile name room for the choice itself.
    /// </summary>
    internal static string ShortName(string name)
    {
        foreach (var prefix in new[] { "邪术师 ", "真名师 ", "影法师 ", "锻影匠 ", "龙火达人 ", "龙萨满 ", "Warlock: ", "Truenamer: ", "Shadowcaster: " })
            if (name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length) return name[prefix.Length..];
        return name;
    }

    static Control KnownTitle(string text, KnownTheme theme, Control? trailing)
    {
        var row = Ui.HBox(10);
        var title = Ui.Text(text, Ui.TextStyle.Strong, theme.Main.Lightened(0.15f), 15);
        title.AddThemeFontOverride("font", Fonts.DisplayBold);
        row.AddChild(title);
        if (trailing != null) row.AddChild(trailing);
        row.AddChild(new Divider { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Fade = Divider.FadeMode.End, Color = theme.Main with { A = 0.4f } });
        return row;
    }

    /// <summary>A switch in the system's colours: lit in its ember while in force.</summary>
    static void Tint(Button b, KnownTheme t, bool on)
    {
        var lit = Styles.Box(t.Main with { A = 0.28f }, 3, t.Ember, 1, 10, 4);
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0, 0, 0, 0.3f), 3, t.Main with { A = 0.35f }, 1, 10, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(t.Main with { A = 0.16f }, 3, t.Main, 1, 10, 4));
        b.AddThemeStyleboxOverride("pressed", lit);
        b.AddThemeStyleboxOverride("hover_pressed", lit);
        if (on) b.AddThemeColorOverride("font_pressed_color", t.Ember);
    }

    /// <summary>A dragon's gifts: the breath (each effect a tile), the auras (switches; one in force, two with Double Draconic Aura) and Touch of Vitality.</summary>
    void RenderDragon(JsonElement dragon, int classId)
    {
        // The dragonfire's own colours: ember red on scorched black, the breath's gold.
        var theme = new KnownTheme(new Color("d8643a"), new Color("2a120bf0"), new Color("ffd08a"));
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", KnownCardBox(theme));
        var box = Ui.VBox(8);
        card.AddChild(box);
        _list.AddChild(card);
        box.AddChild(KnownTitle(UiLanguage.T("Draconic gifts"), theme, null));

        void Tiles(string caption, JsonElement list)
        {
            var items = list.EnumerateArray().ToList();
            if (items.Count == 0) return;
            box.AddChild(Ui.Text(UiLanguage.T(caption), Ui.TextStyle.Caption, theme.Main.Lightened(0.25f)));
            var flow = Flow();
            foreach (var b in items)
            {
                int spell = I(b, "spell"), feat = I(b, "feat"), sub = I(b, "sub");
                var tile = SpellTile(spell, classId, 0, true, "", castable: true, onClick: () => { if (!_buffPage) Casting.CastByFeat(feat, sub, spell); });
                ((SpellTileControl)tile).Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = feat, ["id"] = feat, ["sub"] = sub };
                _inCard.Add(spell);
                flow.AddChild(tile);
            }
            box.AddChild(flow);
        }
        Tiles("Breath weapon", dragon.GetProperty("breaths"));

        var auras = dragon.GetProperty("auras").EnumerateArray().ToList();
        if (auras.Count > 0)
        {
            bool two = B(dragon, "doubleAura");
            box.AddChild(Ui.Text(UiLanguage.T(two ? "Draconic auras: two can be in force at once" : "Draconic auras: one is in force at a time"),
                Ui.TextStyle.Caption, theme.Main.Lightened(0.25f)));
            var row = Flow();
            foreach (var a in auras)
            {
                int feat = I(a, "feat");
                string name = NwnText.Strip(S(a, "name"));
                bool on = B(a, "on");
                var b = Switch(row, name, on, () => UseOnSelf(feat),
                    UiLanguage.F(on ? "{0} is on: click to turn it off" : "{0} is off: click to turn it on", name), GameIcon(S(a, "icon")));
                Tint(b, theme, on);
            }
            box.AddChild(row);
        }
        Tiles("Touch of Vitality", dragon.GetProperty("touch"));
    }

    /// <summary>The class abilities used from the radial (prestige classes' too), as tiles in the system's colours.</summary>
    void RenderAbilities(JsonElement abilities, int classId, KnownTheme theme)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", KnownCardBox(theme));
        var box = Ui.VBox(8);
        card.AddChild(box);
        _list.AddChild(card);
        box.AddChild(KnownTitle(UiLanguage.T("Class abilities"), theme, null));
        var flow = Flow();
        foreach (var b in abilities.EnumerateArray())
        {
            int spell = I(b, "spell"), feat = I(b, "feat"), sub = I(b, "sub");
            var tile = SpellTile(spell, classId, 0, true, "", castable: true, onClick: () => { if (!_buffPage) Casting.CastByFeat(feat, sub, spell); });
            ((SpellTileControl)tile).Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = feat, ["id"] = feat, ["sub"] = sub };
            _inCard.Add(spell);
            flow.AddChild(tile);
        }
        box.AddChild(flow);
    }

    /// <summary>
    /// A16's card fields (zh-truename 58e2e259; PrcKnownControls.CardOf), null under PRC8: resist, an utterance's Law of
    /// Resistance successes today (its DC +2 each); uses / usesMax, a mystery's uses spent and allowed today (-1 at will);
    /// mode, how the mystery is used (1 arcane, 2 spell-like, 3 supernatural). Badge null: none of them came.
    /// </summary>
    static (bool Ready, string? Badge, string? Tip) NativeKnownCard(JsonElement s)
    {
        static int? N(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        int? resist = N(s, "resist"), uses = N(s, "uses"), max = N(s, "usesMax"), mode = N(s, "mode");
        if (resist == null && max == null && mode == null) return (true, null, null);
        var tip = new List<string>();
        string badge = "";
        bool ready = true;
        if (max is int m)
        {
            if (m < 0) { badge = "∞"; tip.Add(UiLanguage.T("At will.")); }
            else
            {
                int left = Math.Max(0, m - (uses ?? 0));
                badge = $"{left}/{m}";
                ready = left > 0;
                tip.Add(UiLanguage.F("Uses left today: {0} of {1}.", left, m));
            }
        }
        if (mode is int md and >= 1 and <= 3)
            tip.Add(UiLanguage.T(md switch
            {
                1 => "Used as an arcane spell (with somatic components).",
                2 => "Used as a spell-like ability.",
                _ => "Used as a supernatural ability.",
            }));
        if (resist is int r and > 0)
        {
            if (badge.Length == 0) badge = UiLanguage.F("DC+{0}", 2 * r);
            tip.Add(UiLanguage.F("Law of Resistance: spoken successfully {0} times today, so its DC is {1} higher (until you rest).", r, 2 * r));
        }
        tip.Add(UiLanguage.T(ready ? "Click to cast  ·  drag to the action bar  ·  right-click: description" : "No uses left before resting."));
        return (ready, badge, string.Join("\n", tip));
    }
}
