using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The handbook's seventh batch (the user, 12-06 "之前還沒做完的冒險者手冊繼續做完"): PRC8's other options, the shapes a
/// shifter remembers. Stage 21 lists the shape families the character has (wild, elemental, dragon, aberrant); a family's
/// slots page (23, 25, 27, 44, 50) lists its remembered forms (brown bear, wolf… as their spell values); a slot's shapes page
/// (24, 26, 28, 45, 51) lists prc_polymorph rows the character's hit dice allow (they arrive in batches of a hundred), and
/// the one picked is what that slot turns into. 29 dismisses tabletop familiars and companions. PRC8 still runs every step.
/// </summary>
public partial class DialogPanel
{
    /// <summary>The search over a shapes page, kept while its batches arrive.</summary>
    string _shapeFilter = "";

    bool ShowShapesPage(List<Choice> all, string said, RiteTheme theme, VBoxContainer into) => _riteStage switch
    {
        21 => MiscOptions(all, theme, into),
        23 => ShapeSlots(all, theme, into, "claw", "Wild shape", "The animals you remember. Choose one to set the shape your wild shape of it becomes."),
        25 => ShapeSlots(all, theme, into, "soul", "Elemental shape", "The elementals you remember. Choose one to set the shape it becomes."),
        27 => ShapeSlots(all, theme, into, "scales", "Dragon shape", "The dragons you remember. Choose one to set the shape it becomes."),
        44 => ShapeSlots(all, theme, into, "mind", "Aberrant wild shape", "The forms you remember. Choose one to set the aberration it becomes."),
        50 => ShapeSlots(all, theme, into, "branch", "Plant shape", "The plants you remember. Choose one to set the shape it becomes."),
        24 or 26 or 28 or 45 or 51 => ShapeList(all, theme, into),
        29 => CompanionDismiss(all, theme, into),
        _ => false,
    };

    bool MiscOptions(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "scroll", "Other options", "Choose the shapes your shapechanging takes: each remembered form can be set to a creature your hit dice allow.");
        if (picks.Count == 0) Note(into, theme, "Nothing here for you: these options belong to wild shape, elemental shape, dragon shape and aberrant wild shape.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, c.Value switch
            {
                1 => UiLanguage.T("Wild shape"),
                2 => UiLanguage.T("Elemental shape"),
                3 => UiLanguage.T("Dragon shape"),
                4 => UiLanguage.T("Aberrant wild shape"),
                _ => c.Text,
            }, theme, c.Value switch
            {
                1 => "Set the creature each of your animal forms becomes.",
                2 => "Set the creature each of your elemental forms becomes.",
                3 => "Set the creature each of your dragon forms becomes.",
                4 => "Set the creature each of your aberrant forms becomes.",
                100 => "Add a CD key to your account (persistent worlds).",
                _ => null,
            }, null, false, c.Value switch { 1 => "claw", 2 => "soul", 3 => "scales", 4 => "mind", 100 => "lens", _ => "cog" }));
        Footer(into, back);
        return true;
    }

    bool ShapeSlots(List<Choice> all, RiteTheme theme, VBoxContainer into, string emblem, string title, string line)
    {
        _shapeFilter = "";
        var (picks, back) = Parted(all);
        PageHead(into, theme, emblem, title, line);
        var grid = Cards(into, picks.Count);
        foreach (var c in picks)
            grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, "Choose the shape for this form.", null, false, emblem));
        Footer(into, back);
        return true;
    }

    bool ShapeList(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "claw", "Choose the shape", "What this form turns you into. Only the creatures your hit dice reach are listed; more appear as the list fills in.");
        var table = Polymorphs();
        var search = new LineEdit { Name = "ShapeSearch", Text = _shapeFilter, PlaceholderText = UiLanguage.T("Search shapes…"), ClearButtonEnabled = true };
        into.AddChild(search);
        Note(into, theme, UiLanguage.F("{0} shapes", picks.Count));
        var column = Scrolled(into, 360);
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(grid);
        var cards = new List<(Control Card, string Name)>();
        foreach (var c in picks.OrderBy(c => table != null && c.Value >= 0 && c.Value < table.RowCount ? table.GetInt(c.Value, "HD", 0) : 0).ThenBy(c => c.Text, StringComparer.CurrentCulture))
        {
            var b = (Button)Compact(c, theme);
            b.Name = $"Shape{c.Value}";
            if (table != null && c.Value >= 0 && c.Value < table.RowCount)
            {
                int hd = table.GetInt(c.Value, "HD", 0), cr = table.GetInt(c.Value, "CR", 0);
                if (hd > 0) b.Text = $"{c.Text}  ·  {UiLanguage.F("{0} HD", hd)}";
                b.TooltipText = hd > 0 || cr > 0 ? UiLanguage.F("Hit dice {0}, challenge rating {1}", hd, cr) : "";
            }
            grid.AddChild(b);
            cards.Add((b, c.Text));
        }
        void Filter(string text)
        {
            _shapeFilter = text.Trim();
            foreach (var (card, name) in cards) card.Visible = _shapeFilter.Length == 0 || name.Contains(_shapeFilter, StringComparison.OrdinalIgnoreCase);
        }
        search.TextChanged += Filter;
        Filter(_shapeFilter);
        Footer(into, back);
        return true;
    }

    bool CompanionDismiss(List<Choice> all, RiteTheme theme, VBoxContainer into)
    {
        var (picks, back) = Parted(all);
        PageHead(into, theme, "banner", "Dismiss a companion", "This clears your tabletop familiar or animal companion's record: the next one you call starts anew.");
        var grid = Cards(into, picks.Count);
        foreach (var c in picks) grid.AddChild(OptionCard(c.Index, -1, c.Text, theme, null, null, false, "banner"));
        Footer(into, back);
        return true;
    }

    OpenWinter.Aurora.Formats.TwoDA? Polymorphs()
    {
        try { return Session?.Content?.Resources.TwoDA("prc_polymorph"); } catch (Exception) { return null; }
    }
}
