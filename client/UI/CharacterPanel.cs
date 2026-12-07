using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// Character sheet (C): a header with portrait, name, race, classes, level and experience (with the
/// Level Up call to action); ability cards and saving throws; combat numbers; then Skills, Feats and
/// Details tabs. Every number explains itself in a tooltip. Filled from the server's "character-sheet" notify.
/// </summary>
public partial class CharacterPanel : UiTheme.Window
{
    public ClientSession Session = null!;
    /// <summary>The Level Up button was pressed (opens the level-up window).</summary>
    public Action? LevelUpRequested;
    VBoxContainer _content = null!;
    Button? _levelUp;
    bool _canLevelUp;
    int _tab;
    /// <summary>专长页的搜索关键字（重绘后保留）。</summary>
    string _featFilter = "";
    /// <summary>The feat whose details are open on the Feats page (feat.2da row), -1 for none; kept across redraws.</summary>
    int _featSelected = -1;
    bool _trainedOnly;
    JsonDocument? _last;
    readonly Dictionary<string, Texture2D?> _icons = new();

    static readonly string[] AbilityFull = { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" };
    static readonly string[] AbilityAffects =
    {
        "Melee attack and damage rolls, how much you can carry, and Strength skills such as Discipline.",
        "Armour Class (up to your armour's limit), ranged attack rolls, Reflex saves, and skills such as Hide, Move Silently, Parry and Tumble.",
        "Hit points gained every level, Fortitude saves, and Concentration.",
        "Skill points every level, a wizard's spells (bonus spells and save DCs), and skills such as Lore, Search and Spellcraft.",
        "Will saves, the spells of clerics, druids, paladins and rangers, and skills such as Heal, Listen and Spot.",
        "The spells of sorcerers and bards, turning undead, and social skills such as Persuade, Bluff and Intimidate.",
    };

    /// <summary>The character's feats as the last sheet gave them (null before one came): what the handbook's extra cards ask.</summary>
    public static HashSet<int>? Feats { get; private set; }

    public static CharacterPanel Create(ClientSession session)
    {
        var p = Create<CharacterPanel>("Character", new Vector2(1010, 690));
        p.Session = session;
        p.OffsetLeft = 40; p.OffsetTop = 70;
        return p;
    }

    public override void _Ready()
    {
        // The HUD is a CanvasLayer, which stops the root window's theme reaching its windows.
        Theme = GameTheme.Theme;
        _content = Ui.VBox(14);
        _content.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(_content);
        _content.AddChild(Ui.Text("Loading…", Ui.TextStyle.Secondary));
        CharacterSheetRefresh.Attach(this, Session);
        Session.NotifyReceived += OnNotify;
        VariantPickWindow.Changed += OnVariantPicks;
        RacePickWindow.Changed += OnVariantPicks;
        TreeExiting += () => { Session.NotifyReceived -= OnNotify; VariantPickWindow.Changed -= OnVariantPicks; RacePickWindow.Changed -= OnVariantPicks; };
    }

    /// <summary>The classes and levels the variant choices were last asked for (asked again when they change).</summary>
    string _variantAsked = "";
    Button? _variantButton, _raceButton;
    /// <summary>The creature the racial choices were last asked for (request 457).</summary>
    uint _raceAsked;

    void OnVariantPicks()
    {
        if (_raceButton != null && IsInstanceValid(_raceButton))
        {
            _raceButton.Visible = RacePickWindow.Any;
            _raceButton.Modulate = RacePickWindow.AnyPending ? Palette.AccentBright : Colors.White;
            _raceButton.TooltipText = UiLanguage.T(RacePickWindow.AnyPending ? "Your race leaves a choice still to make." : "The choices your race leaves to you.");
        }
        if (_variantButton == null || !IsInstanceValid(_variantButton)) return;
        _variantButton.Visible = VariantPickWindow.Any;
        _variantButton.Modulate = VariantPickWindow.AnyPending ? Palette.AccentBright : Colors.White;
        _variantButton.TooltipText = UiLanguage.T(VariantPickWindow.AnyPending
            ? "A class variant of yours leaves a choice still to make."
            : "The choices your class variants leave to you.");
    }

    /// <summary>Asks the server, once per change of classes or levels, what each class's variants leave to choose.</summary>
    void AskVariantPicks(JsonElement d)
    {
        var classes = d.GetProperty("classes").EnumerateArray().Select(c => (Id: I(c, "id"), Level: I(c, "level"))).ToList();
        string key = Session.ControlledId + "|" + string.Join(";", classes.Select(c => $"{c.Id}:{c.Level}"));
        if (_raceAsked != Session.ControlledId) { _raceAsked = Session.ControlledId; Session.Request("race-pick-list", new { }); }
        if (key == _variantAsked) return;
        if (_variantAsked.Split('|')[0] != key.Split('|')[0]) VariantPickWindow.ByClass.Clear();   // another character
        _variantAsked = key;
        foreach (var c in classes) Session.Request("variant-pick-list", new { @class = c.Id });
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        Visible = true;
        Session.Request("character");
    }

    /// <summary>
    /// PRC8's /relevel (back to level 1, XP kept, to level again) and /resetSpells (every PRC class's spell choices made
    /// again) as a menu: each asks first, then sends PRC8's command twice, as its chat script wants it said twice to confirm.
    /// </summary>
    Control StartOverMenu()
    {
        var menu = new MenuButton { Text = UiLanguage.T("Rebuild character"), Name = "StartOver", Flat = false, ThemeTypeVariation = "GhostButton" };
        menu.TooltipText = UiLanguage.T("Level again from level 1, or choose your spells again.");
        var popup = menu.GetPopup();
        popup.AddItem(UiLanguage.T("Level again from level 1…"), 0);
        popup.AddItem(UiLanguage.T("Choose spells again…"), 1);
        popup.IdPressed += id =>
        {
            var (title, text, command) = id == 0
                ? ("Level again from level 1", "Your character goes back to level 1 and keeps all experience, then levels up again from the start. Your classes, feats, skills and spells are chosen again.", "/relevel")
                : ("Choose spells again", "Every spell choice of all PRC classes is cleared, to be chosen again.", "/resetSpells");
            Dialogs.Confirm(GetParent(), title, UiLanguage.T(text), "Confirm", () =>
            {
                Session.Send(new ChatSendMessage { Text = command }.Write());
                GetTree().CreateTimer(0.5).Timeout += () => Session.Send(new ChatSendMessage { Text = command }.Write());
            }, danger: true);
        };
        return menu;
    }

    /// <summary>Shows a tab (0 skills, 1 feats, 2 details).</summary>
    public void ShowTab(int tab)
    {
        _tab = tab;
        if (_last != null) Fill(_last.RootElement);
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind == "xp-changed" && m.Subject == Session.ControlledId)
        {
            using var xp = JsonDocument.Parse(m.Json);
            _canLevelUp = xp.RootElement.TryGetProperty("canLevelUp", out var can) && can.ValueKind == JsonValueKind.True;
            if (_levelUp != null && IsInstanceValid(_levelUp)) _levelUp.Visible = _canLevelUp;
            if (Visible) Session.Request("character");
            return;
        }
        if (m.Kind == VariantPickWindow.Kind) { VariantPickWindow.Take(m); return; }
        if (m.Kind == RacePickWindow.Kind) { RacePickWindow.Take(m); return; }
        if (TakeNumbers(m)) return;
        if (m.Kind != "character-sheet" || m.Subject != Session.ControlledId) return;
        using (var feats = JsonDocument.Parse(m.Json))
            if (feats.RootElement.TryGetProperty("feats", out var fs) && fs.ValueKind == JsonValueKind.Array)
                Feats = fs.EnumerateArray().Select(f => I(f, "id")).ToHashSet();
        if (_last?.RootElement.GetRawText() == m.Json) return;
        _last?.Dispose();
        _last = JsonDocument.Parse(m.Json);
        Fill(_last.RootElement);
        AskVariantPicks(_last.RootElement);
        AskNumbers();
    }

    /// <summary>
    /// A weapon's damage as the original's sheet gives it: the dice, what is added to them, then each damage property
    /// ("1-6 + 3, +1d10 Fire Damage, +5 Bludgeoning Damage").
    /// </summary>
    static string WeaponDamage(JsonElement weapon)
    {
        if (!weapon.TryGetProperty("diceMin", out _)) return $"{I(weapon, "min")}-{I(weapon, "max")}";
        int flat = I(weapon, "flat");
        var text = $"{I(weapon, "diceMin")}-{I(weapon, "diceMax")}" + (flat > 0 ? $" + {flat}" : flat < 0 ? $" - {-flat}" : "");
        if (weapon.TryGetProperty("bonuses", out var bonuses) && bonuses.ValueKind == JsonValueKind.Array)
            foreach (var b in bonuses.EnumerateArray())
            {
                text += $", +{S(b, "amount")} {S(b, "type")}";
                if (S(b, "vs") is { Length: > 0 } vs) text += " " + UiLanguage.F("vs {0}", UiLanguage.T(vs));
            }
        return text;
    }

    static string SourceText(string source) => UiLanguage.T(source switch
    {
        "strength" => "Strength", "enhancement" => "Enhancement", "feat" => "Feat", "class" => "Class feature",
        "effect" => "Effect", "precision" => "Precision damage", "item" => "Item", _ => "Other",
    });

    /// <summary>A damage type bit (1 bludgeoning, 2 piercing, 4 slashing, 8 magical, 16 acid ...) beyond the weapon's own.</summary>
    static string DamageTypeText(int bits)
    {
        var names = new List<string>();
        foreach (var (bit, name) in new[] { (8, "Magical"), (16, "Acid"), (32, "Cold"), (64, "Divine"), (128, "Electrical"), (256, "Fire"), (512, "Negative"), (1024, "Positive"), (2048, "Sonic") })
            if ((bits & bit) != 0) names.Add(UiLanguage.T(name));
        return string.Join("/", names);
    }

    /// <summary>
    /// J3 749 (W029, "like Pathfinder: Wrath of the Righteous, the damage dice listed apart"): one line a source - the weapon's
    /// dice, Strength, enhancement, feats, effects; then each damage property; then what counts only now and then, with its
    /// condition; the range last. Null when the server sends no parts (the line above says it all).
    /// </summary>
    static Control? DamageParts(JsonElement weapon)
    {
        if (!weapon.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array) return null;
        var box = Ui.VBox(1);
        box.MouseFilter = MouseFilterEnum.Ignore;
        void Line(string what, string amount, string note = "", Color? tint = null)
        {
            var h = Ui.HBox(8);
            h.MouseFilter = MouseFilterEnum.Ignore;
            h.AddChild(new Control { CustomMinimumSize = new Vector2(36, 0) });
            var a = Ui.Text(amount, Ui.TextStyle.Small, tint ?? Palette.Text, 13);
            a.CustomMinimumSize = new Vector2(64, 0);
            h.AddChild(a);
            // the note (a condition, "vs evil", the dice range) goes under the name so a long one never squeezes the name column
            var col = Ui.VBox(0);
            col.MouseFilter = MouseFilterEnum.Ignore;
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var w = Ui.Text(what, Ui.TextStyle.Small, Palette.TextSecondary, 13);
            w.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(w);
            if (note.Length > 0)
            {
                var n = Ui.Text(note, Ui.TextStyle.Caption, Palette.TextMuted, 12);
                n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                col.AddChild(n);
            }
            h.AddChild(col);
            box.AddChild(h);
        }
        static string Amount(JsonElement x)
        {
            if (!x.TryGetProperty("amount", out var v)) return "";
            if (v.ValueKind == JsonValueKind.Number) { int n = v.GetInt32(); return n >= 0 ? "+" + n : n.ToString(); }
            string t = v.GetString() ?? "";
            return t.StartsWith('-') || t.StartsWith('+') ? t : "+" + t;
        }
        string dice = S(weapon, "dice");
        Line(UiLanguage.T("Weapon dice"), dice.Length > 0 ? dice : $"{I(weapon, "diceMin")}-{I(weapon, "diceMax")}", dice.Length > 0 ? $"({I(weapon, "diceMin")}-{I(weapon, "diceMax")})" : "");
        foreach (var x in parts.EnumerateArray())
        {
            string name = S(x, "name"), type = DamageTypeText(I(x, "type"));
            string what = name.Length > 0 ? $"{UiLanguage.T(name)}（{SourceText(S(x, "source"))}）" : SourceText(S(x, "source"));
            Line(what + (type.Length > 0 ? " · " + type : ""), Amount(x));
        }
        if (weapon.TryGetProperty("bonuses", out var bonuses) && bonuses.ValueKind == JsonValueKind.Array)
            foreach (var b in bonuses.EnumerateArray())
            {
                if (S(b, "source") == "enhancement") continue;   // the same as the enhancement line among the parts
                string from = S(b, "name");
                string what = UiLanguage.T(S(b, "type")) + (from.Length > 0 ? $"（{UiLanguage.T(from)}）" : "");
                string vs = S(b, "vs");
                Line(what, "+" + S(b, "amount"), vs.Length > 0 ? UiLanguage.F("vs {0}", UiLanguage.T(vs)) : "");
            }
        if (weapon.TryGetProperty("conditional", out var cond) && cond.ValueKind == JsonValueKind.Array)
            foreach (var c in cond.EnumerateArray())
            {
                string name = S(c, "name");
                Line((name.Length > 0 ? UiLanguage.T(name) : SourceText(S(c, "source"))), Amount(c), UiLanguage.T(S(c, "condition")), Palette.Warning);
            }
        Line(UiLanguage.T("Total"), $"{I(weapon, "min")}-{I(weapon, "max")}", "", Palette.Accent);
        return box;
    }

    /// <summary>Resistances, damage reduction, immunities, fast healing and templates; spell effects carry a tag.</summary>
    static void AddProtections(Control list, JsonElement d)
    {
        if (!d.TryGetProperty("protections", out var p) || p.ValueKind != JsonValueKind.Object) return;
        string Tag(JsonElement x)
        {
            if (!B(x, "temp")) return "";
            int sec = I(x, "left");
            string left = sec <= 0 ? "" : sec < 600 ? UiLanguage.F(", {0} rounds left", (sec + 5) / 6) : UiLanguage.F(", {0} min left", (sec + 59) / 60);
            return left.Length == 0 ? UiLanguage.T(" (spell)") : UiLanguage.F(" (spell{0})", left);
        }
        string Join(IEnumerable<string> xs) => string.Join(UiLanguage.T(", "), xs);
        string Types(string keys) => string.Join(" / ", keys.Split(" / ").Select(UiLanguage.T));
        if (p.TryGetProperty("templates", out var ts) && ts.ValueKind == JsonValueKind.Array && ts.GetArrayLength() > 0)
            list.AddChild(StatRow("book", UiLanguage.T("Templates"), Join(ts.EnumerateArray().Select(t => S(t, "name"))),
                UiLanguage.T("Creature templates applied to this character (lycanthropy, vampirism and the like)."), UiLanguage.T("Templates")));
        if (p.TryGetProperty("resists", out var rs) && rs.ValueKind == JsonValueKind.Array && rs.GetArrayLength() > 0)
            list.AddChild(StatRow("magic", UiLanguage.T("Energy resistance"), Join(rs.EnumerateArray().Select(r => Types(S(r, "type")) + " " + I(r, "amount") + Tag(r))),
                UiLanguage.T("The first points of each listed kind of damage are ignored with every blow."), UiLanguage.T("Energy resistance")));
        if (p.TryGetProperty("reductions", out var dr) && dr.ValueKind == JsonValueKind.Array && dr.GetArrayLength() > 0)
            list.AddChild(StatRow("armor", UiLanguage.T("Damage reduction"), Join(dr.EnumerateArray().Select(r => I(r, "amount") + "/" + Bypass(S(r, "bypass")) + (I(r, "pool") > 0 ? UiLanguage.F(" (left {0})", I(r, "pool")) : "") + Tag(r))),
                UiLanguage.T("Each blow loses this many points unless it is made with the material or magic named after the slash."), UiLanguage.T("Damage reduction")));
        if (p.TryGetProperty("immunities", out var im) && im.ValueKind == JsonValueKind.Array && im.GetArrayLength() > 0)
            list.AddChild(StatRow("shield", UiLanguage.T("Immunities"), Join(im.EnumerateArray().Select(x => UiLanguage.T(S(x, "name")) + Tag(x))),
                UiLanguage.T("Effects of these kinds do not affect you at all."), UiLanguage.T("Immunities")));
        if (p.TryGetProperty("damageImmunities", out var di) && di.ValueKind == JsonValueKind.Array && di.GetArrayLength() > 0)
            list.AddChild(StatRow("shield", UiLanguage.T("Damage immunity"), Join(di.EnumerateArray().Select(r => Types(S(r, "type")) + " " + I(r, "percent") + "%" + Tag(r))),
                UiLanguage.T("This share of each listed kind of damage is ignored."), UiLanguage.T("Damage immunity")));
        int regen = I(p, "regen");
        if (regen > 0)
            list.AddChild(StatRow("heart", UiLanguage.T("Fast healing"), UiLanguage.F("{0} per round", regen),
                UiLanguage.T("Hit points regained every round, even in combat."), UiLanguage.T("Fast healing")));
    }

    /// <summary>"silver|coldiron" or "good+silver" in the player's language; "" (any weapon) and "-" (nothing) stay short.</summary>
    static string Bypass(string text)
    {
        if (text.Length == 0) return UiLanguage.T("magic");
        if (text == "-") return "-";
        string Name(string t) => UiLanguage.T(t.ToLowerInvariant() switch
        {
            "coldiron" => "Cold iron", "silver" => "Silver", "adamantine" => "Adamantine", "magic" => "Magic", "epic" => "Epic",
            "good" => "Good", "evil" => "Evil", "lawful" => "Lawful", "chaotic" => "Chaotic",
            "bludgeoning" => "Bludgeoning", "piercing" => "Piercing", "slashing" => "Slashing", _ => t,
        });
        return string.Join(UiLanguage.T(" or "), text.Split('|').Select(a => string.Join("+", a.Split('+').Select(Name))));
    }

    static string Signed(int v) => v >= 0 ? $"+{v}" : v.ToString();
    static int[] ISeq(JsonElement d, string name) =>
        d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(e => e.TryGetInt32(out int n) ? n : 0).ToArray()
            : Array.Empty<int>();

    static int I(JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : fallback;
    /// <summary>A string field with NWN colour tokens removed (module text carries &lt;cRGB&gt;...&lt;/c&gt;).</summary>
    static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? NwnText.Strip(v.GetString() ?? "") : "";
    static bool B(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    Texture2D? GameIcon(string resref)
    {
        if (resref.Length == 0) return null;
        if (_icons.TryGetValue(resref, out var t)) return t;
        return _icons[resref] = ChargenModel.Icon(Session.Content, resref);
    }

    void Fill(JsonElement d)
    {
        var scrollOffsets = _content.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>()
            .ToDictionary(s => s.Name.ToString(), s => s.ScrollVertical);
        foreach (var c in _content.GetChildren()) { _content.RemoveChild(c); c.QueueFree(); }
        TitleLabel.Text = "Character";
        _content.AddChild(Header(d));
        var main = Ui.HBox(20);
        main.SizeFlagsVertical = SizeFlags.ExpandFill;
        _content.AddChild(main);
        main.AddChild(AbilityColumn(d));
        main.AddChild(CombatColumn(d));
        main.AddChild(Tabs(d));
        Callable.From(() =>
        {
            if (!IsInstanceValid(_content)) return;
            foreach (var scroll in _content.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>())
                if (scrollOffsets.TryGetValue(scroll.Name.ToString(), out int offset)) scroll.ScrollVertical = offset;
        }).CallDeferred();
    }

    // ------------------------------------------------------------------ header

    Control Header(JsonElement d)
    {
        var card = new PanelContainer();
        var bg = Styles.Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, 14, 12);
        card.AddThemeStyleboxOverride("panel", bg);
        var row = Ui.HBox(18);
        card.AddChild(row);

        // Portrait in a brass hairline frame.
        var frame = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        frame.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg0, Palette.RadiusSmall, Palette.AccentDim, 1, 2));
        var portrait = ChargenModel.Portrait(Session.Content, S(d, "portrait"), "l");
        if (portrait != null)
            frame.AddChild(new TextureRect { Texture = portrait, CustomMinimumSize = new Vector2(78, 100), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered });
        else
            frame.AddChild(Icons.Rect("character", 78, Palette.TextMuted));
        row.AddChild(frame);

        // Identity.
        var who = Ui.VBox(6);
        who.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        who.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(who);
        var name = Ui.Text(S(d, "name"), Ui.TextStyle.Heading);
        name.ClipText = true;
        who.AddChild(name);
        var race = S(d, "race");
        who.AddChild(Ui.Text($"{UiLanguage.T(S(d, "gender"))} {race}   ·   {UiLanguage.T(S(d, "alignment"))}" + (S(d, "deity") is { Length: > 0 } deity ? $"   ·   {deity}" : ""), Ui.TextStyle.Secondary));
        var classes = new HFlowContainer(); // wraps: up to eight classes (MULTICLASS_LIMIT)
        classes.AddThemeConstantOverride("h_separation", 8);
        foreach (var c in d.GetProperty("classes").EnumerateArray())
        {
            var chip = new PanelContainer();
            chip.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), Palette.RadiusSmall, Palette.LineStrong, 1, 8, 3));
            var h = Ui.HBox(6);
            if (GameIcon(S(c, "icon")) is { } ci)
                h.AddChild(new TextureRect { Texture = ci, CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
            h.AddChild(Ui.Text(S(c, "name"), Ui.TextStyle.Strong, null, 14));
            h.AddChild(Ui.Text(I(c, "level").ToString(), Ui.TextStyle.Strong, Palette.AccentBright, 14));
            chip.AddChild(h);
            classes.AddChild(chip);
        }
        who.AddChild(classes);

        // Level medallion, experience bar and the Level Up call to action.
        int level = I(d, "level"), xp = I(d, "xp"), next = I(d, "xpNext"), start = I(d, "xpLevel");
        bool last = next < 0;
        _canLevelUp = !last && xp >= next;
        row.AddChild(new LevelMedallion { Level = level, Glow = _canLevelUp, CustomMinimumSize = new Vector2(76, 76), SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = UiLanguage.F("Character level {0}", level) });
        var lvl = Ui.VBox(6);
        lvl.CustomMinimumSize = new Vector2(280, 0);
        lvl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(lvl);
        var top = Ui.HBox(8);
        var xpLabel = Ui.Text("EXPERIENCE", Ui.TextStyle.Caption, Palette.TextSecondary, 11);
        xpLabel.AddThemeFontOverride("font", Fonts.UiBold);
        xpLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(xpLabel);
        top.AddChild(Ui.Text(last ? $"{xp:N0}" : $"{xp:N0} / {next:N0}", Ui.TextStyle.Strong, null, 13));
        lvl.AddChild(top);
        var bar = new Bar
        {
            Fill = Palette.Xp.Darkened(0.3f), FillTop = Palette.Xp.Lightened(0.25f), ShowTrail = false, CustomMinimumSize = new Vector2(0, 10),
            ShowText = false, Radius = 5,
        };
        bar.Set(Math.Max(0, xp - start), Math.Max(1, next - start));
        lvl.AddChild(bar);
        var bottom = Ui.HBox(8);
        var hint = last ? "Maximum level" : _canLevelUp ? UiLanguage.F("Ready for level {0}!", level + 1) : UiLanguage.F("{0:N0} XP to level {1}", next - xp, level + 1);
        var hl = Ui.Text(hint, Ui.TextStyle.Caption, _canLevelUp ? Palette.AccentBright : Palette.TextMuted);
        hl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bottom.AddChild(hl);
        var planner = Ui.Button("Plan levels", () => ClassPlannerWindow.Show(GetParent(), Session));
        planner.TooltipText = UiLanguage.T("Lay out your next levels and see when a prestige class can be taken.");
        bottom.AddChild(planner);
        bottom.AddChild(StartOverMenu());
        if (S(d, "race").Contains("kobold", StringComparison.OrdinalIgnoreCase) || S(d, "race").Contains("狗头"))
        {
            var rite = Ui.Button("Dragon rite", () => KoboldRiteWindow.Show(GetParent(), Session));
            rite.TooltipText = UiLanguage.T("The kobold's Dragon Rite and Greater Dragon Rite (table-top rules).");
            bottom.AddChild(rite);
        }
        var classIds = d.GetProperty("classes").EnumerateArray().Select(c => I(c, "id")).ToArray();
        _variantButton = Ui.Button("Variant choices", () => VariantPickWindow.Show(GetParent(), Session, classIds));
        _variantButton.Name = "VariantChoices";
        bottom.AddChild(_variantButton);
        _raceButton = Ui.Button("Racial choices", () => RacePickWindow.Show(GetParent(), Session));
        _raceButton.Name = "RaceChoices";
        bottom.AddChild(_raceButton);
        OnVariantPicks();
        _levelUp = Ui.Button("Level Up", () => LevelUpRequested?.Invoke(), "PrimaryButton", "levelup");
        _levelUp.CustomMinimumSize = new Vector2(128, 34);
        _levelUp.TooltipText = UiLanguage.F("You have enough experience to reach level {0}.", level + 1);
        _levelUp.Visible = _canLevelUp;
        bottom.AddChild(_levelUp);
        lvl.AddChild(bottom);
        return card;
    }

    // ------------------------------------------------------------------ abilities and saves

    Control AbilityColumn(JsonElement d)
    {
        var col = Ui.VBox(10);
        col.CustomMinimumSize = new Vector2(252, 0);
        col.AddChild(Ui.Section("Abilities"));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        col.AddChild(grid);
        int i = 0;
        foreach (var a in d.GetProperty("abilities").EnumerateArray())
        {
            int index = i++;
            int score = I(a, "score"), bas = I(a, "base"), plain = I(a, "plain"), mod = I(a, "mod");
            var card = new TipPanel { CustomMinimumSize = new Vector2(122, 84), MouseFilter = MouseFilterEnum.Stop };
            card.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, 10, 8));
            Hover(card, Styles.Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, 10, 8), Styles.Box(Palette.Bg3, Palette.Radius, Palette.AccentDim, 1, 10, 8));
            var v = Ui.VBox(0);
            v.MouseFilter = MouseFilterEnum.Ignore;
            card.AddChild(v);
            var label = Ui.Text(AbilityFull[index].ToUpperInvariant(), Ui.TextStyle.Caption, Palette.TextSecondary, 11);
            label.AddThemeFontOverride("font", Fonts.UiBold);
            v.AddChild(label);
            var nums = Ui.HBox(8);
            nums.MouseFilter = MouseFilterEnum.Ignore;
            var color = score > plain ? Palette.Success : score < plain ? Palette.Danger : Palette.Text;
            var big = Ui.Text(score.ToString(), Ui.TextStyle.Display, color, 32);
            nums.AddChild(big);
            nums.AddChild(Ui.Spacer());
            var modChip = Chip.Create(Signed(mod), mod > 0 ? Palette.Accent : mod < 0 ? Palette.Danger : Palette.TextSecondary, fontSize: 13);
            nums.AddChild(modChip);
            v.AddChild(nums);
            var rows = new List<(string, string, Color?)> { ("Modifier", Signed(mod), null), ("Base score", bas.ToString(), null) };
            if (plain != bas) rows.Add(("From the creature skin", Signed(plain - bas), null));
            if (score != plain) rows.Add(("From effects and items", Signed(score - plain), score > plain ? Palette.Success : Palette.Danger));
            // 772-2: ability damage and drain; the breakdown (when the engine gives ability:N) replaces the rows above
            int damage = I(a, "damage"), drain = I(a, "drain");
            if (damage > 0) rows.Add(("Ability damage", $"-{damage}", Palette.Danger));
            if (drain > 0) rows.Add(("Ability drain", $"-{drain}", Palette.Danger));
            if (damage > 0 || drain > 0) color = Palette.Danger;
            big.AddThemeColorOverride("font_color", color);
            card.Tooltip = () => Tip.Card(AbilityFull[index], $"Score {score}", AbilityAffects[index],
                rows: BreakdownRows($"ability:{index}") is { } br ? br.Prepend(("Modifier", Signed(mod), (Color?)null)) : rows);
            grid.AddChild(card);
        }

        col.AddChild(Ui.Section("Saving throws"));
        var saves = Ui.HBox(8);
        col.AddChild(saves);
        var total = d.GetProperty("saves");
        var bases = d.TryGetProperty("baseSaves", out var bs) ? bs : default;
        var abil = d.GetProperty("abilities").EnumerateArray().Select(a => I(a, "mod")).ToArray();
        foreach (var (key, title, ability, what) in new[]
        {
            ("fortitude", "Fortitude", 2, "Resists poison, disease, death magic and other attacks on your body."),
            ("reflex", "Reflex", 1, "Lets you dodge area attacks such as fireballs and traps for half damage or less."),
            ("will", "Will", 4, "Resists charms, fear, compulsions and other attacks on your mind."),
        })
        {
            int value = I(total, key);
            int b = bases.ValueKind == JsonValueKind.Object ? I(bases, key) : value;
            int abilityMod = ability < abil.Length ? abil[ability] : 0;
            var tile = StatTile(title.ToUpperInvariant(), Signed(value), null, new Vector2(78, 64));
            tile.Tooltip = NumberTip(title + " save", Signed(value), what, key == "fortitude" ? "fort" : key, new (string, string, Color?)[]
            {
                ("Class base", Signed(b), null), ($"{AbilityFull[ability]} modifier", Signed(abilityMod), null),
                ("Feats, items and effects", Signed(value - b - abilityMod), null),
            });
            saves.AddChild(tile);
        }
        return col;
    }

    // ------------------------------------------------------------------ combat

    Control CombatColumn(JsonElement d)
    {
        var col = Ui.VBox(10);
        col.CustomMinimumSize = new Vector2(232, 0);
        col.AddChild(Ui.Section("Combat"));
        var vitals = Ui.HBox(8);
        col.AddChild(vitals);

        int hp = I(d, "hp"), max = I(d, "maxHp"), temp = I(d, "tempHp");
        var hpTile = StatTile("Hit points", hp.ToString(), "heart", new Vector2(112, 84), Palette.HealthBright, $"/ {max}");
        var hpBar = new Bar { CustomMinimumSize = new Vector2(0, 5), ShowText = false, Radius = 2, ShowTrail = false };
        hpBar.Set(hp, max, temp);
        ((VBoxContainer)hpTile.GetChild(0)).AddChild(hpBar);
        hpTile.Tooltip = () => Tip.Card("Hit points", $"{hp} / {max}", "When your hit points fall to zero you fall unconscious and die. Resting restores them.",
            rows: temp > 0 ? new (string, string, Color?)[] { ("Temporary", $"+{temp}", Palette.TempHealth) } : null);
        vitals.AddChild(hpTile);

        int ac = I(d, "ac");
        var acTile = StatTile("Armor Class", ac.ToString(), "shield", new Vector2(112, 84), Palette.Info);
        var parts = d.TryGetProperty("acParts", out var p) ? p : default;
        acTile.Tooltip = () =>
        {
            var rows = new List<(string, string, Color?)> { ("Base", "10", null) };
            if (parts.ValueKind == JsonValueKind.Object)
            {
                foreach (var (k, label) in new[] { ("armour", "Armour"), ("shield", "Shield"), ("dex", "Dexterity"), ("size", "Size"), ("natural", "Natural"), ("deflection", "Deflection"), ("dodge", "Dodge") })
                    if (I(parts, k) != 0) rows.Add((label, Signed(I(parts, k)), null));
                if (I(parts, "penalty") != 0) rows.Add(("Penalties", $"-{I(parts, "penalty")}", Palette.Danger));
            }
            return Tip.Card("Armor Class", $"AC {ac}", "How hard you are to hit: an attack hits when its roll plus attack bonus reaches your AC.", rows: (IEnumerable<(string, string, Color?)>?)BreakdownRows("ac") ?? rows);
        };
        vitals.AddChild(acTile);

        // 战斗明细放自己的滚动区：展开伤害行只在列内滚动，不再把整个界面撑高
        var list = Ui.VBox(2);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer
        {
            Name = "CombatScroll",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        scroll.AddChild(list);
        col.AddChild(scroll);
        // 服务端算好的两条攻击链：主手 / 副手，顺序与真正出招一致
        var mainChain = ISeq(d, "attackSequence");
        var offChain = ISeq(d, "attackSequenceOff");
        if (d.TryGetProperty("weapons", out var weapons))
        {
            var hands = new List<(string Hand, JsonElement Weapon)>();
            foreach (var h in new[] { "main", "off" })
                if (weapons.TryGetProperty(h, out var w) && w.ValueKind == JsonValueKind.Object) hands.Add((h, w));
            // J3 749 (W029): each natural weapon (bite, claws, tail...) has its own attack and damage
            if (weapons.TryGetProperty("naturals", out var nats) && nats.ValueKind == JsonValueKind.Array)
                foreach (var n in nats.EnumerateArray()) if (n.ValueKind == JsonValueKind.Object) hands.Add(("natural", n));
            foreach (var (hand, weapon) in hands)
            {
                string damage = WeaponDamage(weapon);
                string weaponName = S(weapon, "name");
                // 有攻击链就显示整条（+15 / +10），否则退回单个加值
                var chain = hand == "main" ? mainChain : hand == "off" ? offChain : [];
                string attack = chain.Length > 0 ? string.Join(" / ", chain.Select(Signed)) : Signed(I(weapon, "attack"));

                // 伤害做成可折叠的二级行：点攻击加值展开/收起，状态记在设置里
                bool main = hand != "off";
                bool open = main ? Settings.Current.Interface.SheetMainDamage : Settings.Current.Interface.SheetOffDamage;
                string label = hand switch
                {
                    "main" => UiLanguage.T("Attack bonus"),
                    "off" => UiLanguage.T("Off-hand attack"),
                    _ => UiLanguage.F(B(weapon, "primary") ? "{0} (primary)" : "{0} (secondary)", weaponName),
                };
                var row = StatRow("combat", label, attack,
                    UiLanguage.F("{0} · damage {1}", weaponName, damage), UiLanguage.T("Weapon attack bonus"));
                if (hand != "natural")   // 744: the first attack of the hand, line by line
                    row.Tooltip = NumberTip(UiLanguage.T("Weapon attack bonus"), attack, UiLanguage.F("{0} · damage {1}", weaponName, damage), hand == "main" ? "attack" : "attack-off");
                var chevron = Ui.Text(open ? "▾" : "▸", Ui.TextStyle.Caption, Palette.TextSecondary, 13);
                chevron.MouseFilter = MouseFilterEnum.Ignore;
                ((HBoxContainer)row.GetChild(0)).AddChild(chevron);

                var damageRow = DamageRow(weaponName, damage);
                // 重击属性是这一手武器的二级行，和伤害行放在**同一个二级容器**里，
                // 一起收纳 / 放出（副手的落在副手那一段）。用一个容器包住，折叠就只有一个开关，
                // 不会出现「伤害收起了、重击还挂着」这种分叉。
                // 数值由服务端 CreatureCombatRules.Critical() 算好，锐锋 / 精通重击 / 武器大师（Ki Critical、
                // Increased Multiplier）/ NWNX 覆盖都已经在里面。
                var detail = Ui.VBox(0);
                detail.MouseFilter = MouseFilterEnum.Ignore;
                detail.AddChild(damageRow);
                if (DamageParts(weapon) is { } partRows) detail.AddChild(partRows);
                detail.AddChild(CritRow(weaponName, I(weapon, "threat", 20), Math.Max(1, I(weapon, "mult", 2))));
                detail.Visible = open;
                row.MouseDefaultCursorShape = CursorShape.PointingHand;
                row.GuiInput += e =>
                {
                    if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                    open = !open;
                    chevron.Text = open ? "▾" : "▸";
                    detail.Visible = open;
                    SaveDamageFold(main, open);
                    row.AcceptEvent();
                };
                list.AddChild(row);
                list.AddChild(detail);
            }
        }
        int bab = I(d, "bab"), attacks = Math.Max(1, I(d, "attacks"));
        // 基本攻击加值只显示 BAB 本身（固定值：10 级战士 +10、10 级法师 +5）；
        // 多次攻击的完整命中链在上面主手/副手的攻击加值里。
        list.AddChild(StatRow("combat", UiLanguage.T("Base attack"), Signed(bab), UiLanguage.F("{0} attacks per round; extra attacks (haste, flurry and the like) count at the highest bonus.", attacks), UiLanguage.T("Base attack bonus")));
        AddMoreCombat(list, d);
        var sr = StatRow("magic", UiLanguage.T("Spell resistance"), I(d, "spellResistance").ToString(), UiLanguage.T("A hostile spell must roll d20 + caster level to reach this number before it can affect you."), UiLanguage.T("Spell resistance"));
        sr.Tooltip = NumberTip(UiLanguage.T("Spell resistance"), I(d, "spellResistance").ToString(), UiLanguage.T("A hostile spell must roll d20 + caster level to reach this number before it can affect you."), "sr");
        list.AddChild(sr);
        AddPowerResistance(list, d);
        AddProtections(list, d);
        int asf = I(d, "arcaneFailure");
        list.AddChild(StatRow("book", "Arcane failure", asf + "%", "The chance that an arcane spell with a somatic component fails because of the armour and shield you wear.", "Arcane failure",
            asf > 0 ? Palette.Warning : null));
        int acp = I(d, "armourCheckPenalty");
        list.AddChild(StatRow("armor", "Armour check", acp > 0 ? $"-{acp}" : "0", "Penalty from armour and shield to skills marked with the armour icon (Hide, Move Silently, Tumble...).", "Armour check penalty",
            acp > 0 ? Palette.Warning : null));
        float run = d.TryGetProperty("runSpeed", out var rs) ? rs.GetSingle() : 0;
        list.AddChild(StatRow("boots", "Speed", $"{run:0.0} m/s", "How fast you run. Walking, stealth and detect mode are slower.", "Movement speed"));

        // Carried weight: the 3.5 loads when load-actions has answered, otherwise against the game's capacity.
        if (Load35() is { } load35) { list.AddChild(load35); return col; }
        int weight = I(d, "weight"), normal = I(d, "carryNormal"), heavy = I(d, "carryHeavy");
        var load = Ui.VBox(4);
        load.MouseFilter = MouseFilterEnum.Ignore;
        var loadRow = Ui.HBox(8);
        loadRow.MouseFilter = MouseFilterEnum.Ignore;
        loadRow.AddChild(Icons.Rect("inventory", 16, Palette.TextMuted));
        var ll = Ui.Text("Carried weight", Ui.TextStyle.Small);
        ll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        loadRow.AddChild(ll);
        bool burdened = normal > 0 && weight > normal;
        loadRow.AddChild(Ui.Text(normal > 0 ? $"{weight / 10.0:0.#} / {normal / 10.0:0} lb" : $"{weight / 10.0:0.#} lb", Ui.TextStyle.Strong, burdened ? Palette.Warning : null, 14));
        load.AddChild(loadRow);
        if (normal > 0)
        {
            var loadBar = new Bar { CustomMinimumSize = new Vector2(0, 5), ShowText = false, Radius = 2, Fill = burdened ? Palette.Warning : Palette.AccentDim, FillTop = Palette.Accent, ShowTrail = false };
            loadBar.Set(weight, normal);
            load.AddChild(loadBar);
        }
        var loadTip = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var loadNormal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 6, 5);
        loadTip.AddThemeStyleboxOverride("panel", loadNormal);
        Hover(loadTip, loadNormal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 6, 5));
        loadTip.AddChild(load);
        loadTip.Tooltip = () => Tip.Card("Carried weight", UiLanguage.F("{0:0.#} lb carried", weight / 10.0), "Carrying more than your Strength allows slows you down; far more and you can barely move.",
            rows: normal > 0 ? new (string, string, Color?)[] { ("Unencumbered up to", $"{normal / 10.0:0} lb", null), ("Overloaded beyond", $"{heavy / 10.0:0} lb", null) } : null);
        list.AddChild(loadTip);
        return col;
    }

    /// <summary>A tile: caption, big number (with an optional suffix), optional icon in the corner.</summary>
    static TipPanel StatTile(string caption, string value, string? icon, Vector2 size, Color? valueColor = null, string? suffix = null)
    {
        var tile = new TipPanel { CustomMinimumSize = size, MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var normal = Styles.Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, 10, 8);
        tile.AddThemeStyleboxOverride("panel", normal);
        Hover(tile, normal, Styles.Box(Palette.Bg3, Palette.Radius, Palette.AccentDim, 1, 10, 8));
        var v = Ui.VBox(2);
        v.MouseFilter = MouseFilterEnum.Ignore;
        tile.AddChild(v);
        var head = Ui.HBox(4);
        head.MouseFilter = MouseFilterEnum.Ignore;
        var cap = Ui.Text(caption, Ui.TextStyle.Caption, Palette.TextSecondary, 10);
        cap.AddThemeFontOverride("font", Fonts.UiBold);
        cap.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(cap);
        if (icon != null) head.AddChild(Icons.Rect(icon, 16, (valueColor ?? Palette.Accent) with { A = 0.8f }));
        v.AddChild(head);
        var nums = Ui.HBox(4);
        nums.MouseFilter = MouseFilterEnum.Ignore;
        nums.AddChild(Ui.Text(value, Ui.TextStyle.Display, valueColor ?? Palette.Text, 26));
        if (suffix != null)
        {
            var s = Ui.Text(suffix, Ui.TextStyle.Small, Palette.TextMuted);
            s.SizeFlagsVertical = SizeFlags.ShrinkEnd;
            nums.AddChild(s);
        }
        v.AddChild(nums);
        return tile;
    }

    static TipPanel StatRow(string icon, string label, string value, string explain, string title, Color? color = null)
    {
        var row = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var normal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 6, 5);
        row.AddThemeStyleboxOverride("panel", normal);
        Hover(row, normal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 6, 5));
        var h = Ui.HBox(8);
        h.MouseFilter = MouseFilterEnum.Ignore;
        h.AddChild(Icons.Rect(icon, 16, Palette.TextMuted));
        var l = Ui.Text(label, Ui.TextStyle.Small);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        h.AddChild(l);
        h.AddChild(Ui.Text(value, Ui.TextStyle.Strong, color, 14));
        row.AddChild(h);
        row.Tooltip = () => Tip.Card(title, value, explain);
        return row;
    }

    /// <summary>
    /// The damage dealt by the weapon in one hand, on its own line under that hand's attack row, so the two read
    /// together: name, damage dice, flat bonus and each bonus damage type.
    /// </summary>
    static TipPanel DamageRow(string weaponName, string damage)
    {
        var row = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var normal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 6, 2);
        row.AddThemeStyleboxOverride("panel", normal);
        Hover(row, normal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 6, 2));
        var h = Ui.HBox(8);
        h.MouseFilter = MouseFilterEnum.Ignore;
        h.AddChild(new Control { CustomMinimumSize = new Vector2(24, 0) });   // 与上方图标列对齐
        var text = Ui.Text(UiLanguage.F("{0} - damage {1}", weaponName, damage), Ui.TextStyle.Small, Palette.TextSecondary, 13);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        h.AddChild(text);
        row.AddChild(h);
        row.Tooltip = () => Tip.Card(UiLanguage.T("Weapon damage"), damage,
            UiLanguage.F("{0} deals this damage on a hit.", weaponName));
        return row;
    }

    /// <summary>
    /// 这一手武器的重击属性：威胁范围（从哪一点 d20 起算重击）和倍数，显示在武器那一行下面。
    /// 副手武器走同一个循环，所以副手的落在副手那一段里。
    /// 数值由服务端算好（<c>CreatureCombatRules.Critical</c>：底材 + 锐锋 + 精通重击 + Ki Critical / Increased
    /// Multiplier + NWNX 覆盖），装备、专长、效果一变人物界面就重新取一次，所以这里是实时的。
    /// </summary>
    static TipPanel CritRow(string weaponName, int threat, int mult)
    {
        var row = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var normal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 6, 2);
        row.AddThemeStyleboxOverride("panel", normal);
        Hover(row, normal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 6, 2));
        var h = Ui.HBox(8);
        h.MouseFilter = MouseFilterEnum.Ignore;
        h.AddChild(new Control { CustomMinimumSize = new Vector2(24, 0) });   // 与上方图标列对齐
        string range = CritRange(threat);
        var text = Ui.Text(UiLanguage.F("Critical: {0} / x{1}", range, mult), Ui.TextStyle.Small, Palette.TextSecondary, 13);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        h.AddChild(text);
        row.AddChild(h);
        row.Tooltip = () => Tip.Card(UiLanguage.T("Weapon critical"),
            UiLanguage.F("Critical: {0} / x{1}", range, mult),
            UiLanguage.T("The lowest d20 attack roll that threatens a critical hit, and how many times the damage is multiplied when that critical is confirmed. Keen, Improved Critical, Ki Critical and Increased Multiplier are already counted."),
            rows: new (string, string, Color?)[]
            {
                (UiLanguage.T("Threat range"), range, null),
                (UiLanguage.T("Multiplier"), $"x{mult}", null),
                (UiLanguage.T("Weapon"), weaponName, null),
            });
        return row;
    }

    /// <summary>重击威胁范围：服务端给的是「最低能威胁到的那一点 d20」（21 = 永远不会重击）。</summary>
    static string CritRange(int threat) => threat switch
    {
        >= 21 => "—",
        20 => "20",
        1 => "1-20",
        _ => $"{threat}-20",
    };

    /// <summary>Remembers whether the main or off-hand damage row is open, so it survives closing the sheet.</summary>
    static void SaveDamageFold(bool main, bool open)
    {
        var next = Settings.Current.Clone();
        if (main) next.Interface.SheetMainDamage = open;
        else next.Interface.SheetOffDamage = open;
        Settings.Commit(next);
    }

    static void Hover(Control c, StyleBox normal, StyleBox hover)
    {
        c.MouseEntered += () => c.AddThemeStyleboxOverride("panel", hover);
        c.MouseExited += () => c.AddThemeStyleboxOverride("panel", normal);
    }

    // ------------------------------------------------------------------ tabs

    Control Tabs(JsonElement d)
    {
        var tabs = new TabContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        tabs.AddChild(SkillsTab(d));
        tabs.AddChild(FeatsTab(d));
        tabs.AddChild(DetailsTab(d));
        tabs.SetTabTitle(0, "Skills");
        tabs.SetTabTitle(1, "Feats");
        tabs.SetTabTitle(2, "Details");
        tabs.CurrentTab = Math.Clamp(_tab, 0, 2);
        tabs.TabChanged += t => _tab = (int)t;
        return tabs;
    }

    Control SkillsTab(JsonElement d)
    {
        var box = Ui.VBox(8);
        box.Name = "Skills";
        var tools = Ui.HBox(10);
        var trained = new CheckBox { Text = UiLanguage.T("Trained only"), ButtonPressed = _trainedOnly, FocusMode = FocusModeEnum.None };
        trained.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        tools.AddChild(trained);
        box.AddChild(tools);

        var head = Ui.HBox(8);
        head.AddChild(new Control { CustomMinimumSize = new Vector2(26, 0) });
        var hn = Ui.Text("SKILL", Ui.TextStyle.Caption);
        hn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(hn);
        head.AddChild(Fixed(Ui.Text("Ranks", Ui.TextStyle.Caption), 52, HorizontalAlignment.Right));
        head.AddChild(Fixed(Ui.Text("Total", Ui.TextStyle.Caption), 52, HorizontalAlignment.Right));
        box.AddChild(Ui.Pad(head, 8, 0, 14, 0));

        var scroll = new ScrollContainer { Name = "SkillsList", SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        var list = Ui.VBox(1);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        int acp = I(d, "armourCheckPenalty");
        var abil = d.GetProperty("abilities").EnumerateArray().ToDictionary(a => S(a, "name"), a => I(a, "mod"));
        var rows = new List<(Control Row, string Name, bool Trained)>();
        foreach (var s in d.GetProperty("skills").EnumerateArray())
        {
            string name = S(s, "name"), key = S(s, "ability");
            int ranks = I(s, "ranks"), total = I(s, "total");
            bool armour = B(s, "armourCheck");
            var row = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
            var normal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 8, 4);
            row.AddThemeStyleboxOverride("panel", normal);
            Hover(row, normal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 8, 4));
            var h = Ui.HBox(8);
            h.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(h);
            var icon = GameIcon(S(s, "icon"));
            h.AddChild(new TextureRect { Texture = icon, CustomMinimumSize = new Vector2(26, 26), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore });
            var n = Ui.Text(name, ranks > 0 ? Ui.TextStyle.Body : Ui.TextStyle.Secondary, null, 14);
            n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            n.ClipText = true;
            h.AddChild(n);
            if (armour) h.AddChild(Icons.Rect("armor", 14, acp > 0 ? Palette.Warning : Palette.TextMuted with { A = 0.5f }));
            if (key.Length > 0) h.AddChild(Fixed(Chip.Create(key, Palette.TextSecondary, fontSize: 10), 36, HorizontalAlignment.Center));
            h.AddChild(Fixed(Ui.Text(ranks.ToString(), Ui.TextStyle.Secondary, ranks > 0 ? Palette.TextSecondary : Palette.TextMuted, 14), 40, HorizontalAlignment.Right));
            var tl = Ui.Text(total < 0 ? "—" : total.ToString(), Ui.TextStyle.Number, total < 0 ? Palette.TextMuted : ranks > 0 ? Palette.AccentBright : Palette.Text, 17);
            h.AddChild(Fixed(tl, 46, HorizontalAlignment.Right));
            int abilityMod = abil.GetValueOrDefault(key);
            row.Tooltip = () =>
            {
                var r = new List<(string, string, Color?)> { ("Ranks", ranks.ToString(), null) };
                if (key.Length > 0) r.Add(($"{key} modifier", Signed(abilityMod), null));
                if (armour && acp > 0) r.Add(("Armour check penalty", $"-{acp}", Palette.Warning));
                if (total >= 0)
                {
                    int other = total - ranks - abilityMod + (armour ? acp : 0);
                    if (other != 0) r.Add(("Feats, items and effects", Signed(other), null));
                    r.Add(("Total", total.ToString(), Palette.AccentBright));
                }
                var sub = (key.Length > 0 ? $"Key ability: {key}" : "") + (armour ? "   ·   Armour check penalty applies" : "") + (total < 0 ? "   ·   Needs training" : "");
                return Tip.Card(name, sub, S(s, "description"), icon, r);
            };
            list.AddChild(row);
            rows.Add((row, name, ranks > 0));
        }
        void Apply()
        {
            foreach (var (row, name, isTrained) in rows)
                row.Visible = !_trainedOnly || isTrained;
        }
        trained.Toggled += on => { _trainedOnly = on; Apply(); };
        Apply();
        return box;
    }

    static Control Fixed(Control c, int width, HorizontalAlignment align)
    {
        c.CustomMinimumSize = new Vector2(width, c.CustomMinimumSize.Y);
        if (c is Label l) l.HorizontalAlignment = align;
        c.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return c;
    }

    readonly HashSet<string> _openFeatGroups = new();

    Control FeatsTab(JsonElement d)
    {
        var box = Ui.VBox(8);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        // 搜索框：按名字、分类或描述过滤（和升级界面的专长搜索是一个用法）；内容重绘后仍保留关键字
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search feats…"), ClearButtonEnabled = true, Text = _featFilter };
        box.AddChild(search);
        box.AddChild(Ui.Text(UiLanguage.T("Click a feat to read its full description."), Ui.TextStyle.Small));

        var scroll = new ScrollContainer
        {
            Name = "Feats",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var list = Ui.VBox(10);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var padded = Ui.Pad(list, 0, 2, 10, 4);
        padded.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(padded);
        box.AddChild(scroll);

        var feats = d.GetProperty("feats").EnumerateArray().ToList();
        // 分类和升级界面的专长列表是一套：服务器给的 kind（"class:N" 按授予职业单列一组），没有就退回 TOOLSCATEGORIES。
        string GroupOf(JsonElement f) => S(f, "kind").StartsWith("class:", StringComparison.Ordinal) ? S(f, "kind")
            : FeatPicking.TabOf(S(f, "name"), I(f, "category").ToString(), S(f, "kind"));
        string LabelOf(JsonElement f)
        {
            string g = GroupOf(f);
            return g.StartsWith("class:", StringComparison.Ordinal) && S(f, "kindName").Length > 0 ? S(f, "kindName")
                : UiLanguage.T(FeatPicking.Tabs.FirstOrDefault(t => t.Key == FeatPicking.TabOf(S(f, "name"), I(f, "category").ToString(), S(f, "kind"))).Label ?? "Other");
        }
        int OrderOf(string g) => Math.Max(0, Array.FindIndex(FeatPicking.Tabs, t => t.Key == (g.StartsWith("class:", StringComparison.Ordinal) ? "class" : g)));

        // 点一个专长，下面就展开它的详情（名字、分类、完整说明）；悬停提示还在，但不是每个人都方便悬停。
        var detail = new PanelContainer { Name = "FeatDetail", SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        detail.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.RadiusSmall, Palette.AccentDim, 1, 10, 8));
        box.AddChild(detail);

        void ShowDetail()
        {
            foreach (var c in detail.GetChildren()) { detail.RemoveChild(c); c.QueueFree(); }
            var f = feats.Where(x => I(x, "id") == _featSelected).Cast<JsonElement?>().FirstOrDefault();
            detail.Visible = f != null;
            if (f is not { } feat) return;
            var v = Ui.VBox(6);
            detail.AddChild(v);
            var head = Ui.HBox(10);
            var iconFrame = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            iconFrame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.4f), 4, Palette.Line, 1, 1));
            iconFrame.AddChild(new TextureRect { Texture = GameIcon(S(feat, "icon")), CustomMinimumSize = new Vector2(40, 40), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
            head.AddChild(iconFrame);
            var titles = Ui.VBox(2);
            titles.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            titles.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            titles.AddChild(Ui.Text(S(feat, "name"), Ui.TextStyle.Body, null, 17));
            titles.AddChild(Ui.Text(LabelOf(feat) + UiLanguage.T("feat"), Ui.TextStyle.Small));
            head.AddChild(titles);
            var close = Ui.Ghost("✕");
            close.TooltipText = UiLanguage.T("Close");
            close.Pressed += () => { _featSelected = -1; ShowDetail(); };
            head.AddChild(close);
            v.AddChild(head);
            string text = S(feat, "description");
            var body = Ui.Text(text.Length > 0 ? text : UiLanguage.T("No description."), text.Length > 0 ? Ui.TextStyle.Reading : Ui.TextStyle.ReadingItalic, null, 15);
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            body.CustomMinimumSize = new Vector2(300, 0);
            var scrollBody = new ScrollContainer { CustomMinimumSize = new Vector2(0, 150), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            scrollBody.AddChild(body);
            v.AddChild(scrollBody);
        }

        void Fill()
        {
            _featFilter = search.Text.Trim();
            foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }

            bool Match(JsonElement f)
            {
                if (_featFilter.Length == 0) return true;
                if (S(f, "name").Contains(_featFilter, StringComparison.OrdinalIgnoreCase)) return true;
                if (LabelOf(f).Contains(_featFilter, StringComparison.OrdinalIgnoreCase)) return true;
                return S(f, "description").Contains(_featFilter, StringComparison.OrdinalIgnoreCase);
            }

            var shown = feats.Where(Match).ToList();
            foreach (var group in shown.GroupBy(GroupOf).OrderBy(g => OrderOf(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                list.AddChild(Ui.Section($"{LabelOf(group.First())}  ·  {group.Count()}"));
                var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                grid.AddThemeConstantOverride("h_separation", 6);
                grid.AddThemeConstantOverride("v_separation", 6);
                list.AddChild(grid);
                void Tile(JsonElement f, GridContainer into)
                {
                    string name = S(f, "name");
                    var icon = GameIcon(S(f, "icon"));
                    var tile = new TipPanel { MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 44) };
                    bool selected = I(f, "id") == _featSelected;
                    var normal = Styles.Box(selected ? Palette.Bg3 : Palette.Bg2, Palette.RadiusSmall, selected ? Palette.Accent : Palette.Line, 1, 6, 4);
                    tile.AddThemeStyleboxOverride("panel", normal);
                    Hover(tile, normal, Styles.Box(Palette.Bg3, Palette.RadiusSmall, Palette.AccentDim, 1, 6, 4));
                    int featId = I(f, "id");
                    tile.GuiInput += e =>
                    {
                        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                        _featSelected = _featSelected == featId ? -1 : featId;
                        ShowDetail();
                        Fill();
                    };
                    var h = Ui.HBox(8);
                    h.MouseFilter = MouseFilterEnum.Ignore;
                    tile.AddChild(h);
                    var iconFrame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
                    iconFrame.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.4f), 4, Palette.Line, 1, 1));
                    iconFrame.AddChild(new TextureRect { Texture = icon, CustomMinimumSize = new Vector2(32, 32), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore });
                    h.AddChild(iconFrame);
                    var n = Ui.Text(name, Ui.TextStyle.Body, null, 14);
                    n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    n.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    n.CustomMinimumSize = new Vector2(110, 0);
                    h.AddChild(n);
                    string label = LabelOf(f);
                    tile.Tooltip = () => Tip.Card(name, label + UiLanguage.T("feat"), S(f, "description"), icon, width: 380);
                    into.AddChild(tile);
                }
                // Feats of one kind (Weapon Focus of the simple weapons...) fold into one entry, the way the book lists them.
                string FoldKey(JsonElement f) => I(f, "master") >= 0 ? I(f, "master") + "|" + S(f, "tier") : "";
                var folds = group.Where(f => FoldKey(f).Length > 0).GroupBy(FoldKey).Where(g => g.Count() >= 2).ToDictionary(g => g.Key, g => g.ToList());
                foreach (var f in group.Where(f => !folds.ContainsKey(FoldKey(f)))) Tile(f, grid);
                foreach (var (key, members) in folds)
                {
                    string kind = S(members[0], "masterName"), tier = S(members[0], "tier");
                    string title = tier.Length > 0 ? $"{kind}（{UiLanguage.T(tier)}）" : kind;
                    bool open = _featFilter.Length > 0 || _openFeatGroups.Contains(key);
                    var fold = Ui.Ghost($"{(open ? "▾" : "▸")} {title}  ·  {members.Count}");
                    fold.Name = "FeatFold";
                    fold.TooltipText = UiLanguage.T("Click to show or hide the feats of this kind.");
                    string foldKey = key;
                    fold.Pressed += () => { if (!_openFeatGroups.Remove(foldKey)) _openFeatGroups.Add(foldKey); Fill(); };
                    list.AddChild(fold);
                    if (!open) continue;
                    var sub = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    sub.AddThemeConstantOverride("h_separation", 6);
                    sub.AddThemeConstantOverride("v_separation", 6);
                    list.AddChild(sub);
                    foreach (var f in members) Tile(f, sub);
                }
            }
            if (shown.Count == 0)
                list.AddChild(Ui.Text(feats.Count == 0 ? UiLanguage.T("No feats.") : UiLanguage.T("No matching feats."), Ui.TextStyle.Secondary));
        }

        search.TextChanged += _ => Fill();
        Fill();
        ShowDetail();
        return box;
    }

    Control DetailsTab(JsonElement d)
    {
        var scroll = new ScrollContainer { Name = "Details", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var box = Ui.VBox(12);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var padded = Ui.Pad(box, 0, 2, 10, 4);
        padded.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(padded);
        var top = Ui.HBox(18);
        box.AddChild(top);
        var facts = Ui.VBox(4);
        facts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(facts);
        facts.AddChild(Ui.Section("Identity"));
        void Fact(string label, string value)
        {
            if (value.Length == 0) return;
            var row = Ui.HBox(8);
            var l = Ui.Text(label, Ui.TextStyle.Small);
            l.CustomMinimumSize = new Vector2(84, 0);
            row.AddChild(l);
            var v = Ui.Text(value, Ui.TextStyle.Body, null, 14);
            v.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            v.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(v);
            facts.AddChild(row);
        }
        Fact("Race", S(d, "baseRace") is { Length: > 0 } br ? br : S(d, "race"));
        Fact("Subrace", S(d, "subrace"));
        Fact("Gender", S(d, "gender"));
        Fact("Age", I(d, "age") > 0
            ? (I(d, "ageStage") is >= 1 and <= 3 and var stage
                ? UiLanguage.F("{0} ({1})", I(d, "age"), UiLanguage.T(stage switch { 1 => "middle age", 2 => "old", _ => "venerable" }))
                : I(d, "age").ToString())
            : "");
        Fact("Deity", S(d, "deity") is { Length: > 0 } deity ? deity : "None");
        Fact("Alignment", S(d, "alignment"));

        // Alignment grid with the character's place in it.
        var align = Ui.VBox(4);
        top.AddChild(align);
        align.AddChild(Ui.Section("Alignment"));
        align.AddChild(new AlignmentGrid { LawChaos = I(d, "lawChaos", 50), GoodEvil = I(d, "goodEvil", 50), CustomMinimumSize = new Vector2(150, 150), TooltipText = $"Law–chaos {I(d, "lawChaos", 50)}, good–evil {I(d, "goodEvil", 50)}" });

        AddRecord(box, d);
        box.AddChild(Ui.Section("Description"));
        var text = S(d, "description");
        var desc = Ui.Text(text.Length > 0 ? text : "No description.", text.Length > 0 ? Ui.TextStyle.Reading : Ui.TextStyle.ReadingItalic, null, 18);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        desc.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        desc.CustomMinimumSize = new Vector2(360, 0);
        box.AddChild(desc);
        return scroll;
    }

    /// <summary>The nine alignments as a 3x3 grid (lawful at the left, good at the top) with a marker at the character's values.</summary>
    partial class AlignmentGrid : Control
    {
        public int LawChaos = 50, GoodEvil = 50;

        public override void _Draw()
        {
            float cell = Math.Min(Size.X, Size.Y) / 3f;
            var font = Fonts.UiBold;
            string[] labels = { "LG", "NG", "CG", "LN", "N", "CN", "LE", "NE", "CE" };
            int col = LawChaos >= 70 ? 0 : LawChaos <= 30 ? 2 : 1, row = GoodEvil >= 70 ? 0 : GoodEvil <= 30 ? 2 : 1;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    var rect = new Rect2(c * cell + 2, r * cell + 2, cell - 4, cell - 4);
                    bool on = r == row && c == col;
                    DrawStyleBox(Styles.Box(on ? Palette.Accent with { A = 0.22f } : new Color(0, 0, 0, 0.3f), 6, on ? Palette.Accent : Palette.Line, 1), rect);
                    var s = labels[r * 3 + c];
                    var w = font.GetStringSize(s, HorizontalAlignment.Left, -1, 12).X;
                    DrawString(font, rect.GetCenter() + new Vector2(-w / 2, 4), s, HorizontalAlignment.Left, -1, 12, on ? Palette.AccentBright : Palette.TextMuted);
                }
            // Precise position: law (100) at the left, good (100) at the top.
            var p = new Vector2((100 - LawChaos) / 100f * cell * 3, (100 - GoodEvil) / 100f * cell * 3);
            p = p.Clamp(new Vector2(6, 6), new Vector2(cell * 3 - 6, cell * 3 - 6));
            DrawCircle(p, 5, Palette.AccentBright);
            DrawArc(p, 7, 0, Mathf.Tau, 24, Palette.TextOnAccent, 1.5f, true);
        }
    }

    /// <summary>The character level in a brass ring; glows when a level up is waiting.</summary>
    partial class LevelMedallion : Control
    {
        public int Level;
        public bool Glow;

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 3;
            if (Glow) { DrawCircle(c, r + 3, Palette.AccentGlow); DrawCircle(c, r + 1.5f, Palette.AccentGlow); }
            DrawCircle(c, r, Palette.Bg0);
            DrawArc(c, r, 0, Mathf.Tau, 64, Glow ? Palette.AccentBright : Palette.Accent, 2f, true);
            DrawArc(c, r - 5, 0, Mathf.Tau, 64, Palette.AccentDim with { A = 0.6f }, 1f, true);
            var font = Fonts.DisplayBold;
            var cap = Fonts.UiBold;
            string s = Level.ToString();
            int size = s.Length > 1 ? 24 : 28;
            var w = font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
            DrawString(font, new Vector2(c.X - w / 2, c.Y + 19), s, HorizontalAlignment.Left, -1, size, Palette.AccentBright);
            var lw = cap.GetStringSize(UiLanguage.T("LEVEL"), HorizontalAlignment.Left, -1, 9).X;
            DrawString(cap, new Vector2(c.X - lw / 2, c.Y - 11), UiLanguage.T("LEVEL"), HorizontalAlignment.Left, -1, 9, Palette.TextSecondary);
        }
    }
}
