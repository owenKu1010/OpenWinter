using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>The crafting window's page for one's own legacy item (Weapons of Legacy ch.4): left the item and the table of personal costs,
/// middle the abilities of lists A to I, right the plan with the level each pick comes at. The server checks and prices (LegacyDiscovery).</summary>
public partial class EnchantWindow
{
    sealed record LegacyAbility(int Row, string Name, string List, int CasterLevel, string Text, bool Known, string Choice, bool Enhancement);
    sealed record LegacyTable(string Code, string Name, int Least, int Lesser, int Greater, int[][] Levels);

    List<LegacyAbility> _legacyAbilities = new();
    List<LegacyTable> _legacyTables = new();
    List<(uint Id, string Name, string ResRef)> _legacyItems = new();
    readonly List<(int Row, int Choice)> _legacyPicks = new();
    Dictionary<string, List<(int Value, string Name)>> _legacyChoices = new();
    uint _legacyItem;
    int _legacySave;
    /// <summary>The abilities one's unearthed item has already (empty while unearthing a new one).</summary>
    List<(int Level, string Name)> _legacyHave = new();
    bool _legacyAdding;
    List<(int Value, string Name, int Plus)> _legacySpecials = new();
    string _legacyTable = "", _legacyList = "A";
    VBoxContainer? _legacyLeft, _legacyMiddle;
    JsonElement? _legacyQuote;

    static readonly string[] LegacyCostNames = ["Attack", "All saves", "One save", "Skill checks", "Caster level", "Manifester level", "Hit points", "Skill points", "Power points", "Spell slot (circle)"];

    void ShowLegacyForge(JsonElement d)
    {
        _mode = "legacy"; _item = 0; _quote = null; _legacyQuote = null; _legacyItem = 0; _legacyTable = ""; _legacyList = "A"; _legacyPicks.Clear(); _legacySave = 0;
        _legacyItems = d.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("id").GetUInt32(), Str(x, "name"), Str(x, "resref"))).ToList();
        _legacyTables = d.GetProperty("tables").EnumerateArray().Select(x => new LegacyTable(Str(x, "code"), Str(x, "name"), x.GetProperty("least").GetInt32(), x.GetProperty("lesser").GetInt32(),
            x.GetProperty("greater").GetInt32(), x.GetProperty("levels").EnumerateArray().Select(l => l.EnumerateArray().Select(v => v.GetInt32()).ToArray()).ToArray())).ToList();
        _legacyAbilities = d.GetProperty("abilities").EnumerateArray().Select(x => new LegacyAbility(x.GetProperty("row").GetInt32(), Str(x, "name"), Str(x, "list"),
            x.GetProperty("cl").GetInt32(), Str(x, "text"), x.GetProperty("known").GetBoolean(), Str(x, "choice"),
            x.TryGetProperty("enhancement", out var e) && e.ValueKind == JsonValueKind.True)).ToList();
        _legacyChoices = d.GetProperty("choices").EnumerateObject().ToDictionary(p => p.Name,
            p => p.Value.EnumerateArray().Select(c => (c.GetProperty("value").GetInt32(), Str(c, "name"))).ToList());
        _legacyHave = new(); _legacyAdding = false; _legacySpecials = new();
        string ownedLook = "";
        if (d.TryGetProperty("owned", out var o) && o.ValueKind == JsonValueKind.Object)
        {
            _legacyAdding = true;
            _legacyItem = o.GetProperty("id").GetUInt32();
            _legacyTable = Str(o, "table");
            ownedLook = Str(o, "resref");
            _legacyItems = new() { (_legacyItem, Str(o, "name"), ownedLook) };
            _legacyHave = o.GetProperty("abilities").EnumerateArray().Select(a => (a.GetProperty("level").GetInt32(), Str(a, "name"))).ToList();
        }
        Frame(UiLanguage.T("Unearth a legacy"), "magic");
        _left.AddChild(BackButton());
        _legacyLeft = Ui.VBox(Palette.Space1);
        _left.AddChild(_legacyLeft);
        _legacyMiddle = Ui.VBox(Palette.Space1);
        _middle.AddChild(_legacyMiddle);
        FillLegacyLeft();
        FillLegacyMiddle();
        FillLegacySlip();
        if (!_legacyAdding) return;
        ShowModel("item", ownedLook);
        Session.Request("legacyforge-specials", new { item = _legacyItem });
    }

    void LegacySpecials(JsonElement d)
    {
        if (_mode != "legacy" || d.GetProperty("item").GetUInt32() != _legacyItem) return;
        _legacySpecials = d.GetProperty("rows").EnumerateArray().Select(x => (x.GetProperty("value").GetInt32(), Str(x, "name"), x.GetProperty("plus").GetInt32())).ToList();
        FillLegacySlip();
    }

    void FillLegacyLeft()
    {
        if (_legacyLeft == null) return;
        foreach (var c in _legacyLeft.GetChildren()) c.QueueFree();
        _legacyLeft.AddChild(CraftArt.Heading(UiLanguage.T("Table of personal costs")));
        if (_legacyTables.Count == 0) _legacyLeft.AddChild(Wrapped(UiLanguage.T("The legacy tables aren't in the game's data yet.")));
        foreach (var table in _legacyTables.Where(t => !_legacyAdding || t.Code == _legacyTable))
        {
            var t = table;
            _legacyLeft.AddChild(CraftArt.Line(t.Name, () => { _legacyTable = t.Code; FillLegacyLeft(); AskLegacy(); }, chosen: t.Code == _legacyTable));
            if (t.Code != _legacyTable) continue;
            _legacyLeft.AddChild(Wrapped(UiLanguage.F("Rituals: {0} / {1} / {2} gp", t.Least, t.Lesser, t.Greater)));
            foreach (var level in t.Levels)
            {
                var parts = Enumerable.Range(0, LegacyCostNames.Length).Where(i => level[i + 1] != 0)
                    .Select(i => $"{UiLanguage.T(LegacyCostNames[i])} {(i == LegacyCostNames.Length - 1 ? "" : "−")}{level[i + 1]}").ToList();
                if (parts.Count > 0) _legacyLeft.AddChild(Wrapped(UiLanguage.F("Level {0}: {1}", level[0], string.Join("、", parts))));
            }
        }
        _legacyLeft.AddChild(CraftArt.Heading(UiLanguage.T("Your item")));
        foreach (var (id, name, resref) in _legacyItems)
        {
            uint item = id; string look = resref;
            _legacyLeft.AddChild(CraftArt.Line(name, () =>
            {
                if (item != _legacyItem && !_legacyAdding)
                {
                    // the special abilities are the item's own: forget those picked for another
                    for (int i = 0; i < _legacyPicks.Count; i++)
                        if (_legacyAbilities.Any(a => a.Row == _legacyPicks[i].Row && a.Enhancement)) _legacyPicks[i] = (_legacyPicks[i].Row, -1);
                    _legacySpecials = new();
                    Session.Request("legacyforge-specials", new { item });
                }
                _legacyItem = item; ShowModel("item", look); FillLegacyLeft(); AskLegacy();
            }, chosen: item == _legacyItem));
        }
    }

    void FillLegacyMiddle()
    {
        if (_legacyMiddle == null) return;
        foreach (var c in _legacyMiddle.GetChildren()) c.QueueFree();
        _legacyMiddle.AddChild(CraftArt.Heading(UiLanguage.T("Legacy abilities")));
        _legacyMiddle.AddChild(Wrapped(UiLanguage.T("Lists A–C are least, D–F lesser, G–I greater. In its own tier, B, E and H take two slots and C, F and I three.")));
        var tabs = new HFlowContainer();
        foreach (char letter in "ABCDEFGHI")
        {
            string l = letter.ToString();
            var b = Ui.Ghost(l, () => { _legacyList = l; FillLegacyMiddle(); });
            b.Disabled = l == _legacyList;
            tabs.AddChild(b);
        }
        _legacyMiddle.AddChild(tabs);
        foreach (var ability in _legacyAbilities.Where(a => a.List == _legacyList))
        {
            var a = ability;
            var line = CraftArt.Line(a.Name, () => { _legacyPicks.Add((a.Row, -1)); AskLegacy(); }, badge: a.Known ? null : UiLanguage.T("Not in the game"));
            if (line is TipButton tip) tip.Tooltip = () => Tip.Card(a.Name, UiLanguage.F("List {0} · caster level {1}", a.List, a.CasterLevel), a.Text, width: 380);
            _legacyMiddle.AddChild(line);
        }
    }

    void AskLegacy()
    {
        _legacyQuote = null;
        Session.Request("legacyforge-quote", LegacyAsk());
        FillLegacySlip();
    }

    object LegacyAsk() => new { item = _legacyItem, table = _legacyTable, picks = string.Join(',', _legacyPicks.Select(p => $"{p.Row}:{p.Choice}")), save = _legacySave };

    static readonly string[] LegacySaves = ["Fortitude", "Reflex", "Will"];

    void LegacyDone(JsonElement d)
    {
        if (_mode != "legacy") return;
        ClearSlip();
        SlipHead(UiLanguage.T("Legacy item"));
        _right.AddChild(CraftArt.InkText(UiLanguage.F("{0} is your legacy now.", Str(d, "item")), CraftArt.Ink, 15));
        _right.AddChild(CraftArt.InkText(UiLanguage.T("Its later rituals, and giving it up, are in the Weapons of Legacy window of your handbook."), CraftArt.InkMuted, 13));
        _legacyPicks.Clear(); _legacyQuote = null; _legacyItem = 0;
        FillLegacyLeft();
    }

    void LegacyQuoted(JsonElement d)
    {
        if (_mode != "legacy") return;
        _legacyQuote = d.Clone();
        FillLegacySlip();
    }

    void FillLegacySlip()
    {
        ClearSlip();
        SlipHead(UiLanguage.T("Legacy item"));
        var levels = _legacyQuote is { } q ? q.GetProperty("levels").EnumerateArray().Select(x => x.GetInt32()).ToArray() : [];
        var notes = _legacyQuote is { } n ? n.GetProperty("notes").EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [];
        foreach (var (level, name) in _legacyHave) _right.AddChild(CraftArt.InkText(UiLanguage.F("Level {0}: {1}", level, name), CraftArt.InkMuted, 14));
        if (_legacyPicks.Count == 0) _right.AddChild(CraftArt.InkText(UiLanguage.T("Pick abilities in the middle; each takes the next free level."), CraftArt.InkMuted, 14));
        for (int i = 0; i < _legacyPicks.Count; i++)
        {
            int at = i;
            if (_legacyAbilities.FirstOrDefault(a => a.Row == _legacyPicks[at].Row) is not { } ability) continue;
            var row = Ui.HBox(Palette.Space2);
            string when = at < levels.Length && levels[at] > 0 ? UiLanguage.F("Level {0}: {1}", levels[at], ability.Name) : "— " + ability.Name;
            var text = CraftArt.InkText(when, CraftArt.Ink, 14);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(text);
            row.AddChild(Ui.Ghost("×", () => { _legacyPicks.RemoveAt(at); AskLegacy(); }));
            _right.AddChild(row);
            if (at < notes.Length && notes[at].Length > 0) _right.AddChild(CraftArt.InkText(UiLanguage.F("Effective bonus {0}", notes[at]), CraftArt.InkMuted, 13));
            if (_legacyChoices.TryGetValue(ability.Choice, out var options))
            {
                var pick = new OptionButton { FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                pick.AddItem(UiLanguage.T("Choose which one"));
                foreach (var (_, name) in options) pick.AddItem(name);
                pick.Selected = options.FindIndex(o => o.Value == _legacyPicks[at].Choice) + 1;
                pick.ItemSelected += index => { _legacyPicks[at] = (_legacyPicks[at].Row, index == 0 ? -1 : options[(int)index - 1].Value); AskLegacy(); };
                _right.AddChild(pick);
            }
            else if (ability.Enhancement && _legacySpecials.Count > 0)
            {
                var special = new OptionButton { FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                special.AddItem(UiLanguage.T("Enhancement bonus"));
                foreach (var (_, name, plus) in _legacySpecials) special.AddItem($"+{plus} · {name}");
                special.Selected = _legacySpecials.FindIndex(x => x.Value == _legacyPicks[at].Choice) + 1;
                special.ItemSelected += index => { _legacyPicks[at] = (_legacyPicks[at].Row, index == 0 ? -1 : _legacySpecials[(int)index - 1].Value); AskLegacy(); };
                _right.AddChild(special);
            }
        }
        if (_legacyQuote is not { } quote) return;
        if (!_legacyAdding && _legacyTables.FirstOrDefault(t => t.Code == _legacyTable) is { } table && table.Levels.Any(l => l[3] > 0))
        {
            _right.AddChild(CraftArt.InkText(UiLanguage.T("This table lowers one saving throw:"), CraftArt.Ink, 14));
            var save = new OptionButton { FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            save.AddItem(UiLanguage.T("Choose which one"));
            foreach (var name in LegacySaves) save.AddItem(UiLanguage.T(name));
            save.Selected = _legacySave;
            save.ItemSelected += index => { _legacySave = (int)index; AskLegacy(); };
            _right.AddChild(save);
        }
        _right.AddChild(CraftArt.Rule());
        _right.AddChild(CraftArt.InkText(UiLanguage.F("Rituals: {0} / {1} / {2} gp", quote.GetProperty("least").GetInt32(), quote.GetProperty("lesser").GetInt32(), quote.GetProperty("greater").GetInt32())));
        foreach (var p in quote.GetProperty("problems").EnumerateArray())
            _right.AddChild(CraftArt.InkText("✗ " + CraftWindow.Problem(p.GetString() ?? ""), CraftArt.InkRed, 14));
        int price = quote.GetProperty("least").GetInt32();
        string act = UiLanguage.T(_legacyAdding ? "Add these abilities" : "Perform the least ritual");
        var go = Ui.Primary(act, () =>
            Dialogs.Confirm(GetParent() ?? this, _legacyAdding ? act : UiLanguage.T("Least ritual"),
                _legacyAdding ? UiLanguage.T("Add these abilities to your legacy item? They can't be changed afterwards.")
                    : UiLanguage.F("Pay {0} gold? The abilities can't be changed afterwards, and the personal costs stay until you give the legacy up.", price),
                act, () => Session.Request("legacyforge-perform", LegacyAsk())));
        go.Name = "LegacyForgeRitual";
        go.Disabled = quote.GetProperty("problems").GetArrayLength() > 0;
        _right.AddChild(go);
    }
}
