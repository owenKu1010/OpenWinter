using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The search row over a grid of class cards (creation and level-up; creation's races too), and the cards' source tag. PRC and translated
/// class tables run to hundreds of rows. The window keeps the instance: picking a card redraws the step, and what was
/// typed has to survive that.
/// </summary>
public class ClassCards
{
    string _query = "";
    bool _availableOnly;
    readonly List<(Control Card, string[] Keys, bool Available, string Origin, bool Prestige, bool Caster, string[] Books, bool Template)> _cards = new();
    readonly HashSet<string> _origins = new(), _kinds = new(), _books = new();
    bool _casterOnly, _showBooks, _templateOnly;
    Button? _templateChip; // request 674: shown only when a listed class is a template class
    int _scrollAt;
    // The source book chips: which books there are is only known once the cards are in, so Apply builds them.
    HFlowContainer? _bookRow;
    Button? _bookToggle;
    readonly Dictionary<string, Button> _bookChips = new();

    /// <summary>The search box (and, where some classes can't be taken, the "available only" switch).</summary>
    public Control Header(bool canHide, string hint = "Search classes: Chinese name, pinyin initials, English, PRC8 / ZH", bool filters = false, bool kindChips = true,
        bool races = false)
    {
        _cards.Clear();
        _bookChips.Clear();
        _bookRow = null;
        _templateChip = null;
        var row = Ui.HBox(10);
        var edit = new LineEdit { Text = _query, PlaceholderText = hint, ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Name = "ClassSearch" };
        edit.TextChanged += q => { _query = q; Apply(); };
        row.AddChild(edit);
        if (canHide)
        {
            var only = new CheckButton { Text = "Available only", ButtonPressed = _availableOnly, FocusMode = Control.FocusModeEnum.None, Name = "ClassAvailableOnly" };
            only.Toggled += on => { _availableOnly = on; Apply(); };
            row.AddChild(only);
        }
        else _availableOnly = false;
        if (!filters) { _origins.Clear(); _kinds.Clear(); _books.Clear(); _casterOnly = false; _templateOnly = false; return row; }
        var box = Ui.VBox(6);
        box.AddChild(row);
        var chips = ChipRow();
        void Chip(string text, bool on, Action<bool> set) => chips.AddChild(Toggle(text, on, set));
        // Races only come from the game, PRC8 or this fork.
        string[] sources = races
            ? new[] { ClassFilter.Original, ProgressionRules.PrcClassTag, ProgressionRules.ForkClassTag }
            : new[] { ClassFilter.Original, ProgressionRules.PrcClassTag, ProgressionRules.ClassicClassTag, ProgressionRules.ForkClassTag, ClassFilter.Monster };
        foreach (var o in sources)
            Chip(o, _origins.Contains(o), v => { if (v) _origins.Add(o); else _origins.Remove(o); });
        _kinds.Clear();
        if (kindChips) foreach (var k in new[] { ClassFilter.Base, ClassFilter.Prestige })
            Chip(k, _kinds.Contains(k), v => { if (v) _kinds.Add(k); else _kinds.Remove(k); });
        if (!races) Chip("Spellcasting", _casterOnly, v => _casterOnly = v);
        if (!races)
        {
            _templateChip = Toggle("Template classes", _templateOnly, v => _templateOnly = v);
            _templateChip.Name = "ClassTemplates";
            _templateChip.Visible = false;
            chips.AddChild(_templateChip);
        }
        _bookToggle = Toggle("Source books", _showBooks, v => _showBooks = v);
        _bookToggle.Name = "ClassBooks";
        chips.AddChild(_bookToggle);
        box.AddChild(chips);
        _bookRow = ChipRow();
        box.AddChild(_bookRow);
        return box;
    }

    /// <summary>Picking a card redraws the step with a new list: put it back where the old one was scrolled to.</summary>
    public void KeepScroll(ScrollContainer scroll)
    {
        int pending = _scrollAt;
        var bar = scroll.GetVScrollBar();
        bar.ValueChanged += v => _scrollAt = (int)v;
        if (pending <= 0) return;
        // The new list has no height until it is laid out: wait for the bar's range to reach the old place.
        bar.Changed += () =>
        {
            if (pending <= 0 || bar.MaxValue - bar.Page < pending) return;
            bar.Value = pending;
            pending = 0;
        };
    }

    /// <summary>The next list is a different one: start at its top.</summary>
    public void ScrollToTop() => _scrollAt = 0;

    static HFlowContainer ChipRow()
    {
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 6);
        return row;
    }

    Button Toggle(string text, bool on, Action<bool> set)
    {
        var b = new Button { Text = text, ToggleMode = true, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None };
        b.Toggled += v => { set(v); Apply(); };
        return b;
    }

    /// <summary>Tags a card with its class's source and puts it under the search. Call <see cref="Apply"/> after the last one.</summary>
    public void Add(SelectCard card, ChargenEntry? entry, string name, bool available = true, string? label = null)
    {
        string source = entry?.Str("source") ?? "";
        var colour = source == ProgressionRules.ForkClassTag ? Palette.Magic : source == ProgressionRules.ClassicClassTag ? Palette.Info
            : source == ProgressionRules.MonsterClassTag ? Palette.Warning : Palette.Accent;
        var books = ClassFilter.Books(entry?.Str("book") ?? "");
        var tags = books.Select(b => (b, Palette.TextSecondary)).ToList();
        if (source.Length > 0) tags.Insert(0, (source, colour));
        bool template = entry?.Bool("templateClass") == true;
        if (template) tags.Add((UiLanguage.T("Template classes"), Palette.Magic));
        if (tags.Count > 0) card.CornerTags(tags);
        string origin = ClassFilter.Origin(entry?.Bool("stock") == true, source, ProgressionRules.MonsterClassTag);
        var keys = new[] { name, label ?? entry?.Str("label") ?? "", source }.Concat(books).ToArray();
        _cards.Add((card, keys, available, origin, entry?.Bool("prestige") == true, entry?.Bool("casting") == true, books, template));
    }

    public void Apply()
    {
        BuildBookChips();
        bool anyTemplate = _cards.Any(c => c.Template);
        if (!anyTemplate) _templateOnly = false;
        if (_templateChip != null) _templateChip.Visible = anyTemplate;
        // The books still reachable under the search and the other chips: each layer shortens the next one's choices.
        var reachable = new HashSet<string>();
        foreach (var (card, keys, available, origin, prestige, caster, books, template) in _cards)
        {
            bool others = (!_availableOnly || available) && (!_templateOnly || template) && ListSearch.Matches(_query, keys)
                && ClassFilter.Matches(_origins, _kinds, _casterOnly, origin, prestige, caster);
            if (others) reachable.UnionWith(books);
            card.Visible = others && ClassFilter.Matches(_origins, _kinds, _casterOnly, origin, prestige, caster, _books, books);
        }
        foreach (var (book, chip) in _bookChips) chip.Visible = ClassFilter.BookChipShown(_showBooks, _books.Contains(book), reachable.Contains(book));
        if (_bookRow != null) _bookRow.Visible = _showBooks || _books.Count > 0;
    }

    void BuildBookChips()
    {
        if (_bookRow == null || _bookChips.Count > 0) return;
        var present = _cards.SelectMany(c => c.Books).GroupBy(b => b).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).ToList();
        _books.IntersectWith(present); // a pick from the other tab must not hide everything
        foreach (var book in present)
        {
            var chip = Toggle(book, _books.Contains(book), v => { if (v) _books.Add(book); else _books.Remove(book); });
            _bookRow.AddChild(chip);
            _bookChips[book] = chip;
        }
        _bookToggle!.Visible = present.Count > 0; // a module without ForkBook has no such layer
    }
}
