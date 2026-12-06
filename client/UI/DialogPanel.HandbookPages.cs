using System.Text.RegularExpressions;
using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The Adventurer's Handbook past its first page (the user, 12-05: "手冊各項點進去之後的子頁面，要也逐頁改成我們自己的視窗"),
/// first batch: the small pages of PRC8's prc_switchesc, each drawn as a page of the handbook rather than a list of
/// tablets. PRC8 still runs them: every button answers the choice its script offered (the "rite-choices" notify gives
/// the stage and each choice's value), so the rules and the classic side play as before.
///
/// Stages: 52 how to hold the weapon, 53–55 its result; 30 the first natural weapon; 42–43 the encounter areas;
/// 9 the Shadowlords of Teflammar; 41 buying off level adjustment.
/// </summary>
public partial class DialogPanel
{
    readonly record struct Choice(int Index, string Text, int Value);

    bool ShowHandbookPage(DialogMessage m, RiteTheme theme, VBoxContainer into)
    {
        if (!_riteScript.Equals(OptionsScript, StringComparison.OrdinalIgnoreCase)) return false;
        var all = m.Replies.Select(r => new Choice(r.Index, ChatPhrases.Dialog(ParseReply(r.Text).Text, UiLanguage.T).Trim().TrimEnd('。', '.'),
            _riteValues.TryGetValue(r.Index, out var v) ? v : int.MinValue)).Where(c => c.Text.Length > 0).ToList();
        string said = ChatPhrases.Dialog(m.Text, UiLanguage.T).Trim();
        bool shown = _riteStage switch
        {
            52 => GripPage(said, all, theme, into),
            53 or 54 or 55 => GripDone(said, all, theme, into),
            30 => NaturalPage(all, theme, into),
            42 => EncounterPage(all, theme, into),
            43 => EncounterConfirm(said, all, theme, into),
            9 => ShadowlordPage(all, theme, into),
            41 => BuyoffPage(said, all, theme, into),
            31 => TemplatePage(m, all, theme, into),
            32 => TemplateConfirm(said, all, theme, into),
            33 => HalfDragonPage(said, all, theme, into),
            34 => HalfDragonConfirm(said, all, theme, into),
            10 => CohortMenu(all, theme, into),
            11 => CohortList(all, theme, into, false),
            19 => CohortList(all, theme, into, true),
            12 or 20 or 17 => CohortConfirm(said, all, theme, into, _riteStage),
            13 => CustomStep(all, theme, into, 0, "Race", "Choose your cohort's race.", true),
            14 => CustomStep(all, theme, into, 1, "Gender", "Choose your cohort's gender.", false),
            15 => CustomStep(all, theme, into, 2, "Class", "Choose your cohort's class. Only the base classes: the cohort's own mind can't play the others.", false),
            16 => AlignmentStep(all, theme, into),
            200 => RegisterConfirm(all, theme, into),
            56 => HathranPage(all, theme, into),
            3 => EpicMenu(all, theme, into),
            4 => EpicSpellList(all, theme, into, true),
            5 => EpicSpellList(all, theme, into, false),
            6 => EpicContingencies(all, theme, into),
            1 => SwitchList(all, theme, into),
            2 => SwitchValue(said, all, theme, into),
            38 => WolHeader(all, theme, into),
            35 => WolList(all, theme, into, false),
            39 => WolList(all, theme, into, true),
            36 => WolPage(said, all, theme, into, true),
            40 => WolPage(said, all, theme, into, false),
            37 => WolRituals(all, theme, into),
            _ => ShowShapesPage(all, said, theme, into),   // 21–29, 44–45, 50–51: DialogPanel.HandbookShapes.cs
        };
        if (shown)
        {
            // The page carries its own heading and words: PRC8's line above it would say the same twice.
            _riteTextScroll.Visible = false;
            _riteSide.Visible = false;
        }
        return shown;
    }

    // ── The pages ───────────────────────────────────────────────────────────────────────────────────────────────

    bool GripPage(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "grip", "How you hold your weapon", "Swing the weapon in your hand with one hand or two. This changes only how the swings look; attack and damage stay as they are.");
        // PRC8 answers a pick on the same step, its line turned to "…已设置。": say so above the cards.
        if (said.Contains("已设置") || said.Contains("set.", StringComparison.OrdinalIgnoreCase))
            Note(into, theme, said + " " + UiLanguage.T("Draw the weapon again if the swings haven't changed yet."));
        if (picks.Count == 0)
            Note(into, theme, "Nothing to change: hold a melee weapon in your main hand, and nothing in the other hand but a shield or a torch.");
        else
        {
            var grid = Cards(into, picks.Count);
            foreach (var c in picks)
                grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, c.Value switch
                {
                    1 => "Swing it with one hand, the other hand free.",
                    2 => "Swing it with both hands, as a greatsword.",
                    _ => "Swing it with both hands, as a staff or a polearm.",
                }, null, false, "grip"));
        }
        Footer(into, back);
        return true;
    }

    bool GripDone(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        PageHead(into, theme, "grip", "How you hold your weapon", said.Length > 0 ? said : "Set.");
        Note(into, theme, "Draw the weapon again if the swings haven't changed yet.");
        Footer(into, all);
        return true;
    }

    bool NaturalPage(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "claw", "Your first natural weapon", "Which of your natural weapons strikes first in a full attack: the others follow as secondary attacks, or fight unarmed.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
        {
            bool bare = c.Value == -1;
            string name = bare ? c.Text : ItemName(c.Text);
            grid.AddChild(OptionCard(c.Index, -1, name, theme,
                bare ? "No natural weapon first: fists, or the weapon in your hand." : "Strikes first, at your full attack bonus.",
                null, false, bare ? "grip" : "claw"));
        }
        Footer(into, back);
        return true;
    }

    bool EncounterPage(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "map", "Encounter areas", "Areas made to fight in for experience. The EL is the level of character the area is meant for; you come back here when you leave.");
        if (picks.Count == 0) Note(into, theme, "No encounter area is open in this game.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
        {
            var el = Regex.Match(c.Text, @"[（(]\s*EL\s*(\d+)\s*[)）]");
            string name = el.Success ? c.Text[..el.Index].Trim() : c.Text;
            grid.AddChild(OptionCard(c.Index, -1, name, theme, el.Success ? UiLanguage.F("Encounter level {0}", el.Groups[1].Value) : null, null, false, "map"));
        }
        Footer(into, back);
        return true;
    }

    bool EncounterConfirm(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        // PRC8's line: "你已选择：<name>\n<description>\n\n确定要前往这个遭遇区域吗？"
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        string name = lines.Count > 0 ? Regex.Replace(lines[0], @"^[^：:]*[：:]\s*", "") : "";
        var desc = lines.Skip(1).Where(l => !l.EndsWith('？') && !l.EndsWith('?')).ToList();
        PageHead(into, theme, "map", name.Length > 0 ? name : "Encounter areas", "Go there now? You come back to where you stand when you leave.");
        if (desc.Count > 0) Parchment(into, theme, string.Join("\n", desc));
        Deal(into, theme, all, "Set out", null);
        return true;
    }

    bool ShadowlordPage(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        PageHead(into, theme, "shade", "The Shadowlords of Teflammar", "Join the guild of the Shadowlords: the step the Teflammar Shadowlord class asks for before its first level.");
        Ledger(into, theme, [("Price", UiLanguage.F("{0} gold", 10000)), ("You gain", UiLanguage.T("Membership, for good: the class's requirement is met"))]);
        bool can = all.Any(c => c.Value == 1);
        Deal(into, theme, all, "Pay and join", can ? null : "You don't have 10,000 gold.");
        return true;
    }

    bool BuyoffPage(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var info = RulesInfo.Current;
        var cost = Regex.Match(said, @"(\d[\d,]*)");
        string costText = cost.Success ? UiLanguage.F("{0} experience", cost.Groups[1].Value) : said;
        bool tabletop = info is { Classic: false, PnpLa: true };
        PageHead(into, theme, "scales", "Buy off level adjustment",
            tabletop ? "Lower your level adjustment by one, as Unearthed Arcana allows: you pay experience, and later levels cost less."
                     : "Lower your level adjustment by one, by PRC8's table: you pay experience, and later levels cost less.");
        var rows = new List<(string, string)> { ("Price", costText) };
        if (info != null) rows.Add(("Level adjustment", UiLanguage.F("{0} → {1}", info.La, Math.Max(0, info.La - 1))));
        Ledger(into, theme, rows);
        Deal(into, theme, all, "Buy it off", null);
        return true;
    }

    // ── Cohorts (stages 10–20, 200, 56) ─────────────────────────────────────────────────────────────────────────

    bool CohortMenu(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "crown", "Cohorts", "With the Leadership feat a cohort follows you: one recruited from the characters others have saved, or one you make here.");
        if (picks.Count == 0) Note(into, theme, "No cohort can join you now: you have as many as your Leadership allows, or one joined today.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, c.Value switch
            {
                1 => "From the characters registered as cohorts: their own build, gear and look.",
                4 => "Make one here: race, gender, class and alignment; the rest is chosen for them.",
                3 => "Remove a saved cohort from the list for good.",
                _ => null,
            }, null, false, c.Value switch { 1 => "banner", 4 => "crown", 3 => "burnt", _ => "scroll" }));
        Footer(into, back);
        return true;
    }

    bool CohortList(List<Choice> all, RiteTheme theme, VBoxContainer into, bool deleting)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, deleting ? "burnt" : "banner", deleting ? "Delete a saved cohort" : "Recruit a saved cohort",
            deleting ? "Choose the saved cohort to remove from the list." : "Characters registered as cohorts that may follow you: open one to see who they are.");
        if (picks.Count == 0) Note(into, theme, "No saved cohort fits you: they must be of a lower level than you and of a suited alignment.");
        var grid = Cards(picks.Count > 9 ? Scrolled(into, 400) : into, Math.Max(picks.Count, 5));
        foreach (var c in picks) grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, null, null, false, deleting ? "burnt" : "banner"));
        Footer(into, back);
        return true;
    }

    /// <summary>Recruit (12), make (17) or delete (20): PRC8's line is "确定要…吗？" then the name, race and classes, a line each.</summary>
    bool CohortConfirm(string said, List<Choice> all, RiteTheme theme, VBoxContainer into, int stage)
    {
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Skip(1).ToList();
        if (stage == 17) CustomTrail(into, theme, 4);
        string title = stage switch { 20 => "Delete this cohort?", 17 => "Your new cohort", _ => "Recruit this cohort?" };
        PageHead(into, theme, stage == 20 ? "burnt" : "crown", title, stage switch
        {
            20 => "It is gone from the saved list for good; a cohort already following someone stays.",
            17 => "They join you at once, a few levels below you, and grow as you do.",
            _ => "They join you at once and follow you until dismissed.",
        });
        var rows = new List<(string, string)>();
        var labels = stage == 17 ? new[] { "Race", "Class" } : new[] { "Name", "Race", "Class" };
        for (int i = 0; i < lines.Count && i < labels.Length; i++) rows.Add((labels[i], lines[i]));
        if (rows.Count > 0) Ledger(into, theme, rows);
        bool can = all.Any(c => c.Value == 1);
        Deal(into, theme, all, stage switch { 20 => "Delete", 17 => "Make the cohort", _ => "Recruit" },
            can ? null : "This cohort can't follow you: too high a level, or an alignment your class won't take.");
        return true;
    }

    static readonly string[] CustomSteps = ["Race", "Gender", "Class", "Alignment", "Confirm"];

    /// <summary>Where the new cohort stands in its making: race › gender › class › alignment › confirm.</summary>
    static void CustomTrail(VBoxContainer into, RiteTheme theme, int at)
    {
        var row = Ui.HBox(6);
        for (int i = 0; i < CustomSteps.Length; i++)
        {
            if (i > 0) row.AddChild(Ui.Text("›", Ui.TextStyle.Caption, Palette.TextMuted, 13));
            row.AddChild(Ui.Text(UiLanguage.T(CustomSteps[i]), i == at ? Ui.TextStyle.Strong : Ui.TextStyle.Caption,
                i == at ? theme.Ember : i < at ? theme.Main : Palette.TextMuted, 13));
        }
        into.AddChild(row);
    }

    bool CustomStep(List<Choice> all, RiteTheme theme, VBoxContainer into, int step, string title, string line, bool filter)
    {
        var (picks, back) = Parted(all);
        CustomTrail(into, theme, step);
        PageHead(into, theme, step == 1 ? "mirror" : step == 2 ? "sword" : "mask", title, line);
        GridContainer grid;
        if (filter)
        {
            // Two hundred races: a search over a scrolling list.
            var search = new LineEdit { PlaceholderText = UiLanguage.T("Search races…"), ClearButtonEnabled = true, Name = "CohortSearch" };
            into.AddChild(search);
            grid = Cards(Scrolled(into, 360), 5);
            void Fill(string text)
            {
                foreach (var ch in grid.GetChildren()) { grid.RemoveChild(ch); ch.QueueFree(); }
                foreach (var c in picks.Where(c => text.Length == 0 || c.Text.Contains(text, StringComparison.OrdinalIgnoreCase)))
                    grid.AddChild(Compact(c, theme));
            }
            search.TextChanged += t => Fill(t.Trim());
            Fill("");
        }
        else
        {
            grid = Cards(into, Math.Max(picks.Count, step == 2 ? 5 : 1));
            foreach (var c in picks) grid.AddChild(Compact(c, theme));
        }
        Footer(into, back);
        return true;
    }

    /// <summary>A small card for long lists (races, classes): the name alone.</summary>
    Control Compact(Choice c, RiteTheme theme)
    {
        int index = c.Index;
        var b = new Button { Text = c.Text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 40), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0.05f, 0.045f, 0.04f, 0.97f), 4, theme.Main with { A = 0.35f }, 1, 10, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.16f), 4, theme.Ember, 1, 10, 4));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.28f), 4, theme.Ember, 2, 10, 4));
        b.AddThemeColorOverride("font_color", theme.Ember.Lightened(0.2f));
        b.Pressed += () => { if (RiteSettled) Reply?.Invoke(index); };
        return b;
    }

    /// <summary>The nine alignments as the usual three-by-three; the ones the class forbids stay as empty squares.</summary>
    bool AlignmentStep(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        CustomTrail(into, theme, 3);
        PageHead(into, theme, "cog", "Alignment", "Choose your cohort's alignment. Those the class doesn't allow are left empty.");
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        into.AddChild(grid);
        for (int v = 0; v < 9; v++)
        {
            var c = picks.FirstOrDefault(p => p.Value == v);
            if (c.Text is { Length: > 0 }) grid.AddChild(Compact(c, theme));
            else
            {
                var gap = new PanelContainer { CustomMinimumSize = new Vector2(0, 40), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                gap.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.15f), 4, theme.Main with { A = 0.12f }, 1, 10, 4));
                grid.AddChild(gap);
            }
        }
        Footer(into, back);
        return true;
    }

    bool RegisterConfirm(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        PageHead(into, theme, "banner", "Register as a cohort", "Save this character so that other players with the Leadership feat can recruit them as a cohort: their build, gear and look as they are now.");
        Deal(into, theme, all, "Register", null);
        return true;
    }

    bool HathranPage(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "moon", "A Hathran's cohort", "A Hathran of Rashemen is guarded by a cohort of her people: choose which.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, c.Value == 0 ? "A berserker of Rashemen, to fight at your side." : "A Rashemi wizard, to cast beside you.", null, false, c.Value == 0 ? "sword" : "star"));
        Footer(into, back);
        return true;
    }

    // ── Epic spells (stages 3–6): the menu, readying and unreadying on the radial, contingencies ──────────────────

    bool EpicMenu(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "star", "Epic spells", "Spells past the ninth level, researched from seeds. Up to seven known epic spells sit on your radial menu at a time, ready to cast.");
        var grid = Cards(into, Math.Max(picks.Count, 3));
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, c.Value switch
            {
                1 => UiLanguage.T("Take a spell off the radial"),
                2 => UiLanguage.T("Ready a spell on the radial"),
                3 => UiLanguage.T("Contingencies"),
                4 => UiLanguage.T("Research an epic spell"),
                5 => UiLanguage.T("Spells you know"),
                6 => UiLanguage.T("Seeds you know"),
                _ => c.Text,
            }, theme, c.Value switch
            {
                1 => "Free a place on the radial menu; the spell stays known.",
                2 => "Put a known epic spell on the radial menu, up to seven.",
                3 => "Contingent spells waiting on you, such as a contingent resurrection: end them to free their epic spell slots.",
                4 => "Open the research table: spend gold, experience and days to learn a spell whose seeds you know.",
                5 => "Every epic spell you have learned, listed in the chat log.",
                6 => "Every epic seed you have learned, listed in the chat log.",
                _ => null,
            }, null, false, c.Value switch { 1 => "burnt", 2 => "star", 3 => "moon", 4 => "lens", 5 => "soul", 6 => "branch", _ => "star" }));
        Footer(into, back);
        return true;
    }

    /// <summary>Ready (4) or unready (5) a spell: its value is its epicspells row; the icon is its feat's.</summary>
    bool EpicSpellList(List<Choice> all, RiteTheme theme, VBoxContainer into, bool adding)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, adding ? "star" : "burnt", adding ? "Ready a spell on the radial" : "Take a spell off the radial",
            adding ? "Known epic spells not yet on your radial menu. It holds seven at a time." : "Epic spells on your radial menu now. Taken off, a spell stays known and can be readied again.");
        if (picks.Count == 0)
            Note(into, theme, adding ? "Every epic spell you know is already on the radial, or you know none yet: research one first." : "No epic spell is on your radial menu.");
        var table = EpicSpells();
        var grid = Cards(picks.Count > 12 ? Scrolled(into, 400) : into, Math.Max(picks.Count, 3));
        foreach (var c in picks) grid.AddChild(EpicSpellCard(c, theme, table));
        Footer(into, back);
        return true;
    }

    bool EpicContingencies(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "moon", "Contingencies", "Ending a contingency early gives back the epic spell slot it holds.");
        if (picks.Count == 0) Note(into, theme, "No contingency is waiting on you.");
        var grid = Cards(into, Math.Max(picks.Count, 2));
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, UiLanguage.T("End every contingent resurrection"), theme,
                "The resurrections waiting for your death end now; their slots come back.", null, false, "moon"));
        Footer(into, back);
        return true;
    }

    Control EpicSpellCard(Choice c, RiteTheme theme, OpenWinter.Aurora.Formats.TwoDA? table)
    {
        int index = c.Index;
        var b = new Button { Text = Regex.Replace(c.Text, @"^(传奇法术|Epic Spell)\s*[：:]\s*", ""), FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 52), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, Alignment = HorizontalAlignment.Left };
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0.05f, 0.045f, 0.04f, 0.97f), 4, theme.Main with { A = 0.35f }, 1, 8, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.16f), 4, theme.Ember, 1, 8, 4));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.28f), 4, theme.Ember, 2, 8, 4));
        b.AddThemeColorOverride("font_color", theme.Ember.Lightened(0.2f));
        b.AddThemeConstantOverride("icon_max_width", 40);
        b.AddThemeConstantOverride("h_separation", 10);
        if (table != null && c.Value >= 0 && c.Value < table.RowCount && Session?.Content is { } content)
        {
            int feat = table.GetInt(c.Value, "SpellFeatID", -1);
            if (feat >= 0)
            {
                string icon = content.Resources.TwoDA("feat").Get(feat, "ICON").ToLowerInvariant();
                if (icon.Length > 0 && icon != "****") b.Icon = ChargenModel.Icon(content, icon);
            }
            string school = table.Get(c.Value, "School") switch
            {
                "A" => "Abjuration", "C" => "Conjuration", "D" => "Divination", "E" => "Enchantment",
                "V" => "Evocation", "I" => "Illusion", "N" => "Necromancy", "T" => "Transmutation", _ => "",
            };
            int dc = table.GetInt(c.Value, "DC", 0);
            b.TooltipText = string.Join(" · ", new[] { school.Length > 0 ? UiLanguage.T(school) : "", dc > 0 ? UiLanguage.F("Spellcraft DC {0}", dc) : "" }.Where(s => s.Length > 0));
        }
        b.Pressed += () => { if (RiteSettled) Reply?.Invoke(index); };
        return b;
    }

    // ── The old version's code switches (stages 1–2): the list with a search, a switch's value ───────────────────

    const int SwitchesFrom2da = unchecked((int)0xEFFFFFFE);

    bool SwitchList(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        var load = picks.Where(c => c.Value == SwitchesFrom2da).ToList();
        picks = picks.Where(c => c.Value != SwitchesFrom2da).ToList();
        PageHead(into, theme, "cog", "Code switches (old version)", "Every switch of the old version's rules code, by its variable name. For most, 0 is off and any other value on. The host's choice holds for everyone in the game.");
        if (load.Count > 0)
        {
            var top = Cards(into, 2);
            top.AddChild(OptionCard(load[0].Index, -1, UiLanguage.T("Load personal_switch.2da"), theme,
                "Set every switch the way the personal_switch.2da table in your override folder says.", null, false, "scroll"));
        }
        Note(into, theme, "Each switch says what it does and whether it does anything in this game: \"Works\", \"Tabletop: fixed\" (the tabletop rules set it, so your value counts only under the classic rules) or \"No effect\". Hover for the whole text, open one to change it.");
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search switches (name or what it does)…"), ClearButtonEnabled = true, Name = "SwitchSearch" };
        into.AddChild(search);
        var grid = Cards(Scrolled(into, 380), 2);
        void Fill(string text)
        {
            foreach (var ch in grid.GetChildren()) { grid.RemoveChild(ch); ch.QueueFree(); }
            foreach (var c in picks)
            {
                var note = PrcSwitchNotes.Of(c.Text);
                if (text.Length > 0 && !c.Text.Contains(text, StringComparison.OrdinalIgnoreCase)
                    && !(note is { } n && (n.English.Contains(text, StringComparison.OrdinalIgnoreCase) || n.Chinese.Contains(text, StringComparison.Ordinal)))) continue;
                grid.AddChild(SwitchCard(c, note, theme));
            }
        }
        search.TextChanged += t => Fill(t.Trim());
        Fill("");
        Note(into, theme, UiLanguage.F("{0} switches.", picks.Count));
        Footer(into, back);
        return true;
    }

    /// <summary>One switch in the list: its name, what it does in a line, and a tag saying whether it does anything here.</summary>
    Control SwitchCard(Choice c, PrcSwitchNotes.Note? note, RiteTheme theme)
    {
        int index = c.Index;
        var b = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 62), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, Name = "Switch_" + c.Text };
        b.AddThemeStyleboxOverride("normal", Styles.Box(new Color(0.05f, 0.045f, 0.04f, 0.97f), 4, theme.Main with { A = 0.35f }, 1, 10, 4));
        b.AddThemeStyleboxOverride("hover", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.16f), 4, theme.Ember, 1, 10, 4));
        b.AddThemeStyleboxOverride("pressed", Styles.Box(new Color(0.05f, 0.045f, 0.04f).Lerp(theme.Main, 0.28f), 4, theme.Ember, 2, 10, 4));
        b.TooltipText = note is { } t ? string.Join("\n\n", c.Text, t.Text, PrcSwitchNotes.Effect(t)) : c.Text;
        var col = new VBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 10, OffsetRight = -10, OffsetTop = 5, OffsetBottom = -5, MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 2);
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var name = Ui.Text(c.Text, Ui.TextStyle.Small, theme.Ember.Lightened(0.2f));
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ClipText = true;
        top.AddChild(name);
        if (note is { } n)
        {
            var color = n.Dead ? new Color(0.55f, 0.52f, 0.48f) : n.Fixed ? theme.Ember : new Color(0.55f, 0.8f, 0.5f);
            var tag = Ui.Text(UiLanguage.T(PrcSwitchNotes.Tag(n)), Ui.TextStyle.Caption, color, 11);
            top.AddChild(tag);
        }
        col.AddChild(top);
        var line = Ui.Text(note is { } d ? d.Text : UiLanguage.T("No description yet."), Ui.TextStyle.Caption, new Color(0.78f, 0.74f, 0.68f, note?.Dead == true ? 0.55f : 0.9f), 12);
        line.ClipText = true;
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        col.AddChild(line);
        b.AddChild(col);
        b.Pressed += () => { if (RiteSettled) Reply?.Invoke(index); };
        return b;
    }

    /// <summary>One switch (2): PRC8's line is "当前值：N", "当前变量：NAME", then a prompt; the choices step the value.</summary>
    bool SwitchValue(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        // PRC8 doesn't mark this step set up, so each answer adds its choices again: one of each.
        var (picks, back) = Parted(all.GroupBy(c => (c.Value, c.Text)).Select(g => g.First()).ToList());
        var value = Regex.Match(said, @"当前值[：:]\s*(-?\d+)");
        var name = Regex.Match(said, @"当前变量[：:]\s*(\S+)");
        var note = name.Success ? PrcSwitchNotes.Of(name.Groups[1].Value) : null;
        PageHead(into, theme, "cog", name.Success ? name.Groups[1].Value : "Code switches (old version)", note is { } n ? n.Text : "Step the value up or down. For most switches, 0 is off and any other value on.");
        var rows = new List<(string, string)>();
        if (note is { } e)
        {
            rows.Add(("Does it work", PrcSwitchNotes.Effect(e)));
            rows.Add(("When unset", UiLanguage.T("0 (off), unless the module sets it")));
        }
        if (value.Success)
        {
            int v = int.Parse(value.Groups[1].Value);
            rows.Add(("Value now", v == 0 ? UiLanguage.F("{0} (off)", v) : UiLanguage.F("{0} (on)", v)));
        }
        if (rows.Count > 0) Ledger(into, theme, rows);
        var steps = new GridContainer { Columns = Math.Max(1, picks.Count), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        steps.AddThemeConstantOverride("h_separation", 6);
        into.AddChild(steps);
        foreach (var c in picks.OrderBy(c => c.Value))
        {
            var b = (Button)Compact(c, theme);
            b.ClipText = false;
            b.CustomMinimumSize = new Vector2(52, 40);
            steps.AddChild(b);
        }
        Footer(into, back);
        return true;
    }

    // ── Weapons of Legacy (stages 35–40): buy or research, the weapon's page, the rituals ─────────────────────────

    bool WolHeader(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "sword", "Weapons of Legacy", "Weapons with a history: you pay to bind one, then perform its rituals as you rise, and it wakes a little more each time. You can hold only one legacy.");
        var grid = Cards(into, Math.Max(picks.Count, 2));
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, UiLanguage.T(c.Value == 1 ? "Take up a legacy" : "Study the legacies"), theme,
                c.Value == 1 ? "Buy a legacy weapon, or, if you hold one, perform its next ritual." : "Read the story and powers of every legacy weapon, without buying.",
                null, false, c.Value == 1 ? "sword" : "lens"));
        Footer(into, back);
        return true;
    }

    /// <summary>The weapons to buy (35) or to read about (39): their values are wol_items rows.</summary>
    bool WolList(List<Choice> all, RiteTheme theme, VBoxContainer into, bool research)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, research ? "lens" : "sword", research ? "Study the legacies" : "Take up a legacy",
            research ? "Every legacy weapon in this game: open one to read its story." : "The legacies you meet the call of and can pay for. You can hold only one.");
        if (picks.Count == 0)
            Note(into, theme, research ? "No legacy weapon is in this game." : "None to take up now: you already hold a legacy, or none you meet the call of is within your gold.");
        var table = Legacies();
        var grid = Cards(picks.Count > 9 ? Scrolled(into, 420) : into, Math.Max(picks.Count, 3));
        foreach (var c in picks)
        {
            int cost = table != null && c.Value > 0 && c.Value < table.RowCount ? table.GetInt(c.Value, "Cost", 0) : 0;
            grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, cost > 0 ? UiLanguage.F("{0} gold", cost) : null, null, false, "sword"));
        }
        Footer(into, back);
        return true;
    }

    /// <summary>A weapon's page (36 to buy, 40 to read): PRC8's line is "你已选择：name", its description, then the question.</summary>
    bool WolPage(string said, List<Choice> all, RiteTheme theme, VBoxContainer into, bool buying)
    {
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        string name = lines.Count > 0 ? Regex.Replace(lines[0], @"^[^：:]*[：:]\s*", "") : "";
        var desc = lines.Skip(1).Where(l => !(l.EndsWith('？') || l.EndsWith('?'))).ToList();
        PageHead(into, theme, "sword", name.Length > 0 ? name : "Weapons of Legacy",
            buying ? "Bind it to you now? It is the only legacy you can hold." : "A legacy weapon's story and powers.");
        if (desc.Count > 0) Parchment(into, theme, string.Join("\n", desc));
        if (buying) Deal(into, theme, all, "Take it up", null);
        else Footer(into, all);
        return true;
    }

    /// <summary>The legacy's next ritual (37): PRC8 offers it with its gold as the value, when you can pay.</summary>
    bool WolRituals(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "star", "Legacy rituals", "Each ritual wakes more of your weapon: the least, the lesser, then the greater. Pay for the next one here.");
        if (picks.Count == 0) Note(into, theme, "No ritual to pay for now: all are done, or you lack the gold for the next.");
        var grid = Cards(into, Math.Max(picks.Count, 2));
        foreach (var c in picks)
        {
            string tier = c.Text.Contains("高级") ? "Greater legacy ritual" : c.Text.Contains("次级") ? "Lesser legacy ritual" : c.Text.Contains("初级") ? "Least legacy ritual" : "";
            grid.AddChild(OptionCard(c.Index, -1, tier.Length > 0 ? UiLanguage.T(tier) : c.Text, theme,
                c.Value > 999 ? UiLanguage.F("{0} gold", c.Value) : null, null, false, "star"));
        }
        Footer(into, back);
        return true;
    }

    OpenWinter.Aurora.Formats.TwoDA? Legacies()
    {
        try { return Session?.Content?.Resources.TwoDA("wol_items"); } catch (Exception) { return null; }
    }

    OpenWinter.Aurora.Formats.TwoDA? EpicSpells()
    {
        try { return Session?.Content?.Resources.TwoDA("epicspells"); } catch (Exception) { return null; }
    }

    // ── Templates (stages 31–34): the list, a template's page, the half-dragon's bloodline ─────────────────────────

    bool TemplatePage(DialogMessage m, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "mask", "Templates", "A template is laid over what you are: new powers, and a level adjustment that slows your levels. Greyed ones aren't open to you now; open one to read why.");
        var table = Templates();
        // PRC8 greys a template it won't give (a colour tag on the text): kept, but dimmed.
        var greyed = m.Replies.Where(r => r.Text.Contains("<c", StringComparison.Ordinal)).Select(r => r.Index).ToHashSet();
        var list = Scrolled(into, 430);
        foreach (var (type, heading) in new[] { (1, "Inherited: only at 1st level"), (2, "Acquired: any time"), (0, "Other templates") })
        {
            var here = picks.Where(c => TemplateType(table, c.Value) == type || type == 0 && TemplateType(table, c.Value) is not (1 or 2)).ToList();
            if (here.Count == 0) continue;
            list.AddChild(ChapterHeading(UiLanguage.T(heading), theme));
            var grid = Cards(list, Math.Max(here.Count, 5));
            foreach (var c in here)
            {
                int la = table?.GetInt(c.Value, "LA", 0) ?? 0;
                var card = OptionCard(c.Index, -1, NwnText.Strip(c.Text), theme,
                    greyed.Contains(c.Index) ? UiLanguage.T("Not open to you now") : null,
                    la != 0 ? UiLanguage.F("LA +{0}", la) : null, false, "mask");
                if (greyed.Contains(c.Index)) card.Modulate = new Color(1, 1, 1, 0.5f);
                grid.AddChild(card);
            }
        }
        Footer(into, back);
        return true;
    }

    bool TemplateConfirm(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        // PRC8's line: "你已选择：<name> / <description> / 确定要这个模板吗？", or the description alone when it can't be taken.
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        bool can = all.Any(c => c.Value == 1);
        string name = can && lines.Count > 0 ? Regex.Replace(lines[0], @"^[^：:]*[：:]\s*", "") : "";
        var desc = (can ? lines.Skip(1) : lines).Where(l => !l.EndsWith('？') && !l.EndsWith('?')).ToList();
        int la = Templates() is { } t && TemplateRow(t, name) is var row and >= 0 ? t.GetInt(row, "LA", 0) : 0;
        PageHead(into, theme, "mask", name.Length > 0 ? name : "Templates",
            can ? "Take this template? It can't be laid down again." : "This template isn't open to you now: what it asks for is below.");
        if (desc.Count > 0) Parchment(into, theme, string.Join("\n", desc));
        if (can && la != 0) Ledger(into, theme, [("Level adjustment", UiLanguage.F("+{0}", la))]);
        Deal(into, theme, all, "Take the template", null);
        return true;
    }

    bool HalfDragonPage(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all.Where(c => c.Value != 0 || IsFooter(c.Text)).ToList());
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.EndsWith('：') && !l.EndsWith(':')).ToList();
        PageHead(into, theme, "claw", "Half-dragon", picks.Count > 0 ? "Choose the dragon whose blood you carry: it sets your breath, your immunity and your colour." : "This template isn't open to you now: what it asks for is below.");
        if (lines.Count > 0 && picks.Count == 0) Parchment(into, theme, string.Join("\n", lines));
        var grid = Cards(picks.Count > 9 ? Scrolled(into, 430) : into, Math.Max(picks.Count, 5));
        foreach (var c in picks)
        {
            var card = OptionCard(c.Index, -1, c.Text, theme, null, null, false, "claw");
            if (DragonColour(c.Text) is { } hue && FindEmblem(card) is { } emblem) { emblem.Main = hue; emblem.Ember = hue.Lightened(0.35f); }
            grid.AddChild(card);
        }
        Footer(into, back.Concat(all.Where(c => c.Value == 0 && !IsFooter(c.Text))).ToList());
        return true;
    }

    bool HalfDragonConfirm(string said, List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        // PRC8's line: "你已选择 <dragon> template. / <its text> / 这样对吗？"
        var lines = said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        string name = lines.Count > 0 ? Regex.Replace(Regex.Replace(lines[0], @"^你已选择\s*", ""), @"\s*template\.?$", "", RegexOptions.IgnoreCase) : "";
        var desc = lines.Skip(1).Where(l => !l.EndsWith('？') && !l.EndsWith('?')).ToList();
        PageHead(into, theme, "claw", name.Length > 0 ? name : "Half-dragon", "Your bloodline, for good: take it?");
        if (desc.Count > 0) Parchment(into, theme, string.Join("\n", desc));
        Deal(into, theme, all, "Take the bloodline", null);
        return true;
    }

    /// <summary>A scrolling column for a long list, so the card stays on screen.</summary>
    static VBoxContainer Scrolled(VBoxContainer into, float height)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, height), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var column = Ui.VBox(10);
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(column);
        into.AddChild(scroll);
        return column;
    }

    static OptionEmblem? FindEmblem(Node n) => n as OptionEmblem ?? n.GetChildren().Select(FindEmblem).FirstOrDefault(e => e != null);

    /// <summary>A dragon's colour from its name (半红龙, 半金龙…), or null.</summary>
    static Color? DragonColour(string name)
    {
        (string Word, string Hex)[] hues =
        [
            ("黄铜", "c9a14a"), ("青铜", "a8743a"), ("紫晶", "9b6fd0"), ("水晶", "bfe6f2"), ("绿宝石", "3fae74"), ("蓝宝石", "3f6fd0"),
            ("黄玉", "e2c04a"), ("黑", "6a6a78"), ("蓝", "4f8fe0"), ("绿", "4fae5a"), ("红", "d0503c"), ("白", "e8eef2"),
            ("金", "e8c24a"), ("银", "c8ccd4"), ("铜", "c07a45"), ("风", "9fd0d8"), ("江", "5f9fb0"), ("璃", "a8d8e0"),
        ];
        foreach (var (word, hex) in hues) if (name.Contains(word, StringComparison.Ordinal)) return new Color(hex);
        return null;
    }

    OpenWinter.Aurora.Formats.TwoDA? Templates()
    {
        try { return Session?.Content?.Resources.TwoDA("templates"); } catch (Exception) { return null; }
    }

    static int TemplateType(OpenWinter.Aurora.Formats.TwoDA? t, int row) => t == null || row < 0 || row >= t.RowCount ? 0 : t.GetInt(row, "Type", 0);

    /// <summary>The templates row whose name (talk table) is this one, or -1.</summary>
    int TemplateRow(OpenWinter.Aurora.Formats.TwoDA t, string name)
    {
        if (name.Length == 0 || Session?.Content?.Resources is not { } rm) return -1;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Name", 0) is > 0 and var id && rm.TlkString((uint)id).Trim() == name) return r;
        return -1;
    }

    /// <summary>Verification: answer the open step's choice that has this value (false when it isn't offered).</summary>
    internal bool ChooseValue(int value)
    {
        foreach (var (index, v) in _riteValues)
            if (v == value) { Reply?.Invoke(index); return true; }
        return false;
    }

    /// <summary>Verification: the open step of the options' script and the values it offers.</summary>
    internal (int Stage, int[] Values) RiteStep => (_riteStage, _riteValues.Values.ToArray());

    /// <summary>
    /// Verification: draw a step of the open options' script from given choices (text and value), as the server would
    /// send it, for pages a test character can't reach (the epic spells want 21 hit dice). Only the look: a click would
    /// answer the real conversation.
    /// </summary>
    internal void PreviewStep(int stage, string said, params (string Text, int Value)[] choices)
    {
        _riteStage = stage;
        _riteValues.Clear();
        var m = new DialogMessage { Text = said };
        for (int i = 0; i < choices.Length; i++) { m.Replies.Add((i, choices[i].Text)); _riteValues[i] = choices[i].Value; }
        ShowStep(m);
    }

    // ── Pieces ──────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The choices to pick from, and the ways back (返回, 否) for the foot.</summary>
    static (List<Choice> Picks, List<Choice> Back) Parted(List<Choice> all) =>
        (all.Where(c => !IsFooter(c.Text)).ToList(), all.Where(c => IsFooter(c.Text)).ToList());

    void PageHead(VBoxContainer into, RiteTheme theme, string emblem, string title, string line)
    {
        var head = Ui.HBox(14);
        head.AddChild(new OptionEmblem { Kind = emblem, Main = theme.Main, Ember = theme.Ember, CustomMinimumSize = new Vector2(72, 72), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
        var words = Ui.VBox(4);
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var name = Ui.Text(UiLanguage.T(title), Ui.TextStyle.Title, theme.Ember.Lightened(0.15f), 22);
        name.AddThemeFontOverride("font", Fonts.DisplayBold);
        words.AddChild(name);
        var said = Ui.Text(UiLanguage.T(line), Ui.TextStyle.Secondary, Palette.Text, 14);
        said.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        said.CustomMinimumSize = new Vector2(480, 0);
        words.AddChild(said);
        head.AddChild(words);
        into.AddChild(head);
        into.AddChild(ChapterHeading("", theme));
    }

    static GridContainer Cards(VBoxContainer into, int count)
    {
        var grid = new GridContainer { Columns = count > 4 ? 3 : count > 1 ? 2 : 1, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        into.AddChild(grid);
        return grid;
    }

    static void Note(VBoxContainer into, RiteTheme theme, string text)
    {
        var line = Ui.Text(UiLanguage.T(text), Ui.TextStyle.Caption, theme.Ember.Darkened(0.1f), 13);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        into.AddChild(line);
    }

    static void Parchment(VBoxContainer into, RiteTheme theme, string text)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), 4, theme.Main with { A = 0.3f }, 1, 14, 10));
        var words = Ui.Text(text, Ui.TextStyle.Reading, Palette.Text, 15);
        words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.CustomMinimumSize = new Vector2(520, 0);
        box.AddChild(words);
        // A long story (a legacy weapon's) scrolls, so the card stays on screen.
        (text.Count(ch => ch == '\n') > 12 ? Scrolled(into, 380) : into).AddChild(box);
    }

    /// <summary>What it costs and what it gives, as a small ledger.</summary>
    static void Ledger(VBoxContainer into, RiteTheme theme, IEnumerable<(string Label, string Value)> rows)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.3f), 4, theme.Main with { A = 0.3f }, 1, 14, 10));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 18);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var (label, value) in rows)
        {
            grid.AddChild(Ui.Text(UiLanguage.T(label), Ui.TextStyle.Caption, Palette.TextSecondary, 13));
            var v = Ui.Text(value, Ui.TextStyle.Strong, theme.Ember, 15);
            v.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.CustomMinimumSize = new Vector2(380, 0);
            grid.AddChild(v);
        }
        box.AddChild(grid);
        into.AddChild(box);
    }

    /// <summary>A yes-or-back step: the confirm button answers PRC8's yes (value 1), the quiet one its no or back.</summary>
    void Deal(VBoxContainer into, RiteTheme theme, List<Choice> all, string yes, string? why)
    {
        var row = Ui.HBox(10);
        row.Alignment = BoxContainer.AlignmentMode.End;
        if (why != null) row.AddChild(Ui.Text(UiLanguage.T(why), Ui.TextStyle.Caption, new Color("d9826a"), 13));
        row.AddChild(Ui.Spacer());
        foreach (var c in all.Where(c => c.Value != 1))
        {
            int index = c.Index;
            row.AddChild(Ui.Ghost(c.Text, () => Reply?.Invoke(index)));
        }
        if (all.FirstOrDefault(c => c.Value == 1) is { Text.Length: > 0 } ok)
        {
            int index = ok.Index;
            var button = Ui.Primary(yes, () => Reply?.Invoke(index));
            button.Name = "HandbookConfirm";
            row.AddChild(button);
        }
        into.AddChild(row);
    }

    void Footer(VBoxContainer into, List<Choice> back) => Leftovers(back.Select(c => (c.Index, c.Text)).ToList(), into);

    /// <summary>An item blueprint's name (PRC8 lists natural weapons by resref), or the resref when it can't be read.</summary>
    string ItemName(string resref)
    {
        try
        {
            if (Session?.Content?.Resources is { } rm && rm.ReadGff(resref, ResType.Uti) is { } uti)
            {
                string name = NwnText.Strip(uti.GetLocString("LocalizedName").Resolve(rm.Talk)).Trim();
                if (name.Length > 0) return name;
            }
        }
        catch (Exception) { }
        return resref;
    }
}
