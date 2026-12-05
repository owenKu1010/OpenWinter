using System.Text.RegularExpressions;
using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Gameplay;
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
            _ => false,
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

    /// <summary>Verification: answer the open step's choice that has this value (false when it isn't offered).</summary>
    internal bool ChooseValue(int value)
    {
        foreach (var (index, v) in _riteValues)
            if (v == value) { Reply?.Invoke(index); return true; }
        return false;
    }

    /// <summary>Verification: the open step of the options' script and the values it offers.</summary>
    internal (int Stage, int[] Values) RiteStep => (_riteStage, _riteValues.Values.ToArray());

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
        into.AddChild(box);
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
