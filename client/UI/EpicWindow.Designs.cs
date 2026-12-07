using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// Epic spells of the caster's own making (A4, zh-epicdesign; 專案資料/設計-傳奇法術-自創.md「給 C」): the fourth page lists
/// the spells developed (cast on a clicked target, forget, copy into a draft) and a designer — seeds with their way and
/// steps, the factors — priced by the engine as it changes (epic-design-price), then developed after a confirm.
/// epic-designs {seeds, designs, max}; epic-design-result {op, code, text, slot, dc, gold, xp, days}.
/// </summary>
public partial class EpicWindow
{
    public sealed record DesignSeed(int Seed, string Name, int Dc, bool Known);
    public sealed record OwnSpell(int Slot, int Dc, JsonElement Design);
    /// <summary>A ready-made spell of the book the game lacked (A4 aeefe1df): developed as {name, book, parts: []}; known = all its seeds.</summary>
    public sealed record BookSpell(string Book, string Name, int Dc, int Xp, bool Personal, bool Known, bool StandIn = false);

    /// <summary>Who to aim a cast at (Main hands the world's click-to-target over).</summary>
    public Interaction? Interaction;

    const int DesignsPage = 3, MaxParts = 8;
    List<DesignSeed> _seeds = [];
    List<OwnSpell> _own = [];
    List<BookSpell> _books = [];
    string? _bookSel;   // a book spell looked at (else _ownSel)
    Func<object>? _priceDesign;   // what the price box develops
    string _priceName = "";
    int _ownMax = 20, _ownSel = -1;   // -1: the designer
    bool _designsKnown;

    sealed class DraftPart { public int Seed; public string Choice = ""; public int Extra; public HashSet<string> Options = []; }
    string _draftName = "";
    List<DraftPart> _draft = [];
    readonly Dictionary<string, int> _counts = [];
    readonly HashSet<string> _flags = [];
    readonly List<int> _helpers = [];   // ritual helpers: the slot level each gives up (10 an epic slot)
    const int EpicHelperSlot = 10, MostHelpers = 40;
    static int HelperDiscount(int level) => level == EpicHelperSlot ? 19 : 2 * level - 1;   // ForkEpicRitual.Discount
    static string HelperText(int level) => level == EpicHelperSlot ? UiLanguage.T("Epic slot") : UiLanguage.F("Level {0} slot", level);
    string _area = "";
    (int Code, string Text, int Dc, long Gold, long Xp, long Days)? _price;
    Godot.Timer? _priceTimer;
    int _pricesAsked;   // answers come back in order: only the last one asked is shown
    VBoxContainer? _priceBox;

    /// <summary>Each seed's ways (choice), what one step adds, and its named add-ons (the engine's ForkEpicDesign.PartDc).</summary>
    static readonly Dictionary<int, (string[] Choices, string Step, string[] Options)> Spec = new()
    {
        [0] = (["attack", "save", "skill", "str", "dex", "con", "int", "wis", "cha", "sr"], "Each step: a further −1", []),
        [3] = (["armor", "natural", "deflection", "dodge"], "Each step: +1 AC", []),
        [6] = ([], "", ["displacement", "lasting"]),
        [10] = ([], "Each step: +1d6 damage", []),
        [11] = ([], "Each step: +1 to the dispel check", []),
        [12] = (["acid", "cold", "electrical", "fire", "sonic"], "Each step: +1d6 damage", []),
        [14] = (["str", "dex", "con", "int", "wis", "cha", "fort", "ref", "will", "natural", "temphp", "sr", "dr",
                 "resist-acid", "resist-cold", "resist-electrical", "resist-fire", "resist-sonic"], "Each step: +1", ["epic"]),
        [15] = ([], "", ["drain", "levels"]),
        [16] = ([], "", []),
        [22] = (["death", "levels"], "Each step: +80 HD (death) or +1d4 negative levels", []),
        [27] = (["physical", "acid", "cold", "electrical", "fire", "sonic", "magic", "creature"], "Each step: 1 more point absorbed", ["all"]),
        // A4 zh-epicrest addab3a6: the other ten seeds the engine can act out
        [1] = (["skeleton", "zombie", "ghoul", "shadow", "ghast", "wight", "wraith", "mummy", "spectre", "mohrg", "vampire"], "Each step: +2 HD raised and controlled", []),
        [2] = ([], "", []),
        [4] = (["", "other"], "Each step: +2 HD banished", []),
        [5] = (["charm", "dominate"], "", []),
        [13] = ([], "Each step: one more thing learned", []),
        [19] = (["spells", "melee", "ranged"], "Each step: one spell level more", []),
        [20] = ([], "", []),
        [23] = ([], "Each step: CR +1", []),
        [25] = (["chicken", "penguin", "cow"], "", []),
        [26] = (["", "timestop"], "", []),
        // A4 zh-epicrest 5ed5e7cb: conjure, contact and delude
        [7] = (["torch", "longsword", "dagger", "shield", "armor", "bow", "arrows"], "", []),
        [8] = ([], "Each step: +1", ["tongues"]),
        [9] = ([], "Each step: one more image", ["sound"]),
    };

    /// <summary>What a step adds where it hangs on the way chosen (ward, reflect); "" where the way takes no steps.</summary>
    static string StepText(int seed, string choice, string plain) => (seed, choice) switch
    {
        (27, "magic") => "Each step: one spell level more (up to 8)",
        (27, "creature") => "",
        (27, "physical" or "") => plain,
        (27, _) => "Each step: 1 more point of that energy absorbed",
        (19, "melee" or "ranged") => "Each step: one more attack turned",
        (19, _) => "Each step: one spell level more (up to 9)",
        _ => plain,
    };

    static string Way(string code) => code switch
    {
        "attack" => "Attack rolls", "save" => "Saving throws", "skill" => "Skill checks",
        "str" => "Strength", "dex" => "Dexterity", "con" => "Constitution", "int" => "Intelligence", "wis" => "Wisdom", "cha" => "Charisma",
        "sr" => "Spell resistance", "armor" => "Armour bonus", "natural" => "Natural armour", "deflection" => "Deflection bonus", "dodge" => "Dodge bonus",
        "acid" => "Acid", "cold" => "Cold", "electrical" => "Electricity", "fire" => "Fire", "sonic" => "Sonic",
        "fort" => "Fortitude", "ref" => "Reflex", "will" => "Will", "temphp" => "Temporary hit points", "dr" => "Damage reduction",
        "death" => "Death", "levels" => "Negative levels", "physical" => "Physical damage",
        "displacement" => "Displacement", "lasting" => "Lasting", "epic" => "Epic (DR /epic)",
        "drain" => "Restore drained abilities", "all" => "Against every kind of damage",
        "skeleton" => "Skeleton", "zombie" => "Zombie", "ghoul" => "Ghoul", "shadow" => "Shadow", "ghast" => "Ghast", "wight" => "Wight",
        "wraith" => "Wraith", "mummy" => "Mummy", "spectre" => "Spectre", "mohrg" => "Mohrg", "vampire" => "Vampire",
        "other" => "Any creature (+20)", "charm" => "Charm", "dominate" => "Dominate (+10)", "spells" => "Spells",
        "chicken" => "Chicken", "penguin" => "Penguin", "cow" => "Cow", "timestop" => "Time stop (+8)",
        "magic" => "Spells", "creature" => "One kind of creature", "melee" => "Melee attacks", "ranged" => "Ranged attacks",
        "torch" => "Torch", "longsword" => "Longsword", "dagger" => "Dagger", "shield" => "Shield", "bow" => "Bow", "arrows" => "Arrows",
        "tongues" => "Understood in any tongue (+4)", "sound" => "With sound (+2)",
        _ => code,
    };

    static string WayText(string code) => code.StartsWith("resist-") ? UiLanguage.F("Resist {0}", UiLanguage.T(Way(code[7..]))) : UiLanguage.T(Way(code));
    /// <summary>A seed's way in a list; the empty way is the seed's plain use.</summary>
    static string ChoiceText(int seed, string code) => seed == 7 && code == "armor" ? UiLanguage.T("Armour") : code.Length > 0 ? WayText(code)
        : UiLanguage.T(seed switch { 4 => "Outsiders only", 26 => "To the target", _ => "Plain" });
    static string OptionText(int seed, string code) => seed == 15 && code == "levels" ? UiLanguage.T("Restore lost levels") : WayText(code);

    /// <summary>The factors: the request's name, the label, the most allowed (1 for a flag), whether it lowers the DC.</summary>
    static readonly (string Key, string Label, int Max, bool Flag, bool Lowers)[] FactorList =
    [
        ("oneAction", "Cast as one action (+20)", 1, true, false),
        ("quickened", "Quickened (+28)", 1, true, false),
        ("fasterRounds", "Cast a round faster (+2 each)", 9, false, false),
        ("duration", "Double the duration (+2 each)", 50, false, false),
        ("permanent", "Permanent (DC ×5)", 1, true, false),
        ("dismissible", "Dismissible (+2)", 1, true, false),
        ("range", "Double the range (+2 each)", 50, false, false),
        ("extraTargets", "One more target (+10 each)", 50, false, false),
        ("areaSize", "Double the area (+4 each)", 50, false, false),
        ("saveDc", "Save DC +1 (+2 each)", 50, false, false),
        ("spellResistance", "+1 against spell resistance (+2 each)", 50, false, false),
        ("dispelCheck", "+1 against dispelling (+2 each)", 50, false, false),
        ("dieUp", "Damage die one size up (+10 each)", 3, false, false),
        ("noVerbal", "No spoken words (+2)", 1, true, false),
        ("noSomatic", "No gestures (+2)", 1, true, false),
        ("contingent", "Contingent: goes off when you are badly hurt (+25)", 1, true, false),
        ("backlash", "Backlash: 1d6 damage to you (−1 each)", 200, false, true),
        ("burnXp", "Burn 100 XP when cast (−1 each)", 200, false, true),
        ("slowerMinutes", "Cast a minute slower (−2 each)", 10, false, true),
        ("personal", "Only on yourself (−2)", 1, true, true),
        ("dieDown", "Damage die one size down (−5)", 1, false, true),
        ("days", "A day more of casting (−2 each)", 30, false, true),
        ("material", "Costly material component: 10,000 gold a casting (−4)", 1, true, true),
    ];
    static readonly string[] Areas = ["", "bolt", "cylinder", "cone", "radius"];
    static string AreaText(string a) => UiLanguage.T(a switch { "bolt" => "Bolt", "cylinder" => "Cylinder", "cone" => "Cone", "radius" => "Radius", _ => "Targeted (no area)" });

    static JsonElement? Prop(JsonElement o, string name)
    {
        if (o.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in o.EnumerateObject()) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }
    static int PI(JsonElement o, string k) => Prop(o, k) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out int i) ? i : 0;
    static long PL(JsonElement o, string k) => Prop(o, k) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt64(out long i) ? i : 0;
    static string PS(JsonElement o, string k) => Prop(o, k) is { ValueKind: JsonValueKind.String } v ? v.GetString() ?? "" : "";
    static bool PB(JsonElement o, string k) => Prop(o, k) is { ValueKind: JsonValueKind.True };

    /// <summary>epic-designs and epic-design-result; true when the message was one of them.</summary>
    internal bool OnDesignNotify(NotifyMessage m)
    {
        if (m.Kind == "epic-designs")
        {
            using var doc = JsonDocument.Parse(m.Json);
            var r = doc.RootElement;
            _designsKnown = true;
            _seeds = Prop(r, "seeds") is { ValueKind: JsonValueKind.Array } ss
                ? ss.EnumerateArray().Select(x => new DesignSeed(PI(x, "seed"), PS(x, "name"), PI(x, "dc"), PB(x, "known"))).ToList() : [];
            _own = Prop(r, "designs") is { ValueKind: JsonValueKind.Array } ds
                ? ds.EnumerateArray().Select(x => new OwnSpell(PI(x, "slot"), PI(x, "dc"), Prop(x, "design")?.Clone() ?? default)).ToList() : [];
            _ownMax = PI(r, "max") is > 0 and var mx ? mx : 20;
            _books = Prop(r, "books") is { ValueKind: JsonValueKind.Array } bs
                ? bs.EnumerateArray().Select(x => new BookSpell(PS(x, "book"), PS(x, "name"), PI(x, "dc"), PI(x, "xp"), PB(x, "personal"), PB(x, "known"), PB(x, "standIn"))).Where(b => b.Book.Length > 0).ToList() : [];
            if (_ownSel >= 0 && !_own.Any(o => o.Slot == _ownSel)) _ownSel = -1;
            if (Visible && _page == DesignsPage) Fill();
            return true;
        }
        if (m.Kind != "epic-design-result") return false;
        using (var doc = JsonDocument.Parse(m.Json))
        {
            var r = doc.RootElement;
            string op = PS(r, "op"), text = PS(r, "text");
            int code = PI(r, "code");
            if (op == "price")
            {
                if (_pricesAsked > 0 && --_pricesAsked > 0) return true;   // a later question is on its way
                _price = (code, text, PI(r, "dc"), PL(r, "gold"), PL(r, "xp"), PL(r, "days"));
                ShowPrice();
                return true;
            }
            int n = PI(r, "slot");
            _message.Text = op switch
            {
                "dismiss" => n > 0 ? UiLanguage.F("{0} epic effects dismissed.", n) : UiLanguage.T("You have no dismissible epic effect running."),
                "discharge" => n > 0 ? UiLanguage.F("The stored force strikes for {0} damage.", n) : UiLanguage.T("No stored force to let out, or no creature in reach."),
                _ => text.Length > 0 ? UiLanguage.T(text) : UiLanguage.T(code == 0 ? (op == "cast" ? "The spell is cast." : "Done.") : "That can't be done now."),
            };
            bool good = code == 0 && (op is not ("dismiss" or "discharge") || n > 0);
            _message.AddThemeColorOverride("font_color", good ? Palette.Success : op is "dismiss" or "discharge" ? Palette.TextSecondary : Palette.Danger);
            if (code == 0 && op == "develop") { _bookSel = null; _ownSel = PI(r, "slot"); _draft = []; _draftName = ""; _price = null; _session.Request("epic-state", new { }); }   // gold and XP spent
            if (code == 0 && op == "forget") _ownSel = -1;
            // the slot is spent and XP burnt when the casting ends: ask again then (ForkEpicCasting.CastingSeconds)
            if (code == 0 && op == "cast" && _own.FirstOrDefault(o => o.Slot == PI(r, "slot")) is { } cast)
                GetTree().CreateTimer(CastingSeconds(cast.Design) + 1.5).Timeout += () => { if (IsInstanceValid(this)) _session.Request("epic-state", new { }); };
        }
        return true;
    }

    /// <summary>Verify: turn to a page (3 = spells of one's own) and pick one of them (-1 the designer).</summary>
    internal void Page(int page, int own = -1) { _ownSel = own; _tabs.Select(page); }

    /// <summary>Verify: a one-seed draft, priced; then developed or cast as a player would with the buttons.</summary>
    internal void VerifyDraft(string name, int seed, string choice)
    {
        _ownSel = -1;
        _draftName = name;
        _draft = [new DraftPart { Seed = seed, Choice = choice }];
        _counts.Clear(); _flags.Clear(); _helpers.Clear(); _area = ""; _price = null;
        Fill();
        AskPrice();
    }
    internal void VerifyMultiDraft(string name, (int Seed, string Choice, int Extra)[] parts, params string[] flags)
    {
        _ownSel = -1; _bookSel = null;
        _draftName = name;
        _draft = parts.Select(p => new DraftPart { Seed = p.Seed, Choice = p.Choice, Extra = p.Extra }).ToList();
        _counts.Clear(); _flags.Clear(); _helpers.Clear(); _area = ""; _price = null;
        foreach (var f in flags) { if (FactorList.Any(x => x.Key == f && x.Flag)) _flags.Add(f); else _counts[f] = 1; }
        Fill();
    }
    internal void VerifyBook(string book) { _bookSel = book; _price = null; Fill(); }
    internal void VerifyAskPrice() => AskPrice();
    internal void VerifyScrollDetail() { for (Node? n = _detail; n != null; n = n.GetParent()) if (n is ScrollContainer sc) { sc.ScrollVertical = 100000; return; } }
    internal void VerifyHelpers(params int[] levels) { _helpers.Clear(); _helpers.AddRange(levels); _price = null; Fill(); AskPrice(); }
    internal void VerifyDevelop() => _session.Request("epic-design-develop", new { design = DraftJson() });
    internal int VerifyFirstOwn => _own.Count > 0 ? _own[0].Slot : -1;
    internal void VerifyCast(int slot) => Cast(slot, personal: true);

    void FillDesigns(State st)
    {
        if (!_designsKnown) { _rows.AddChild(Ui.Text(UiLanguage.T("No answer yet: spells of your own need PnP rules with the new epic spell development on."), Ui.TextStyle.Secondary)); return; }
        var add = Ui.Ghost("+ " + UiLanguage.T("New spell"), () => { _ownSel = -1; _bookSel = null; Fill(); });
        add.Name = "EpicDesignNew";
        add.Disabled = _own.Count >= _ownMax;
        _rows.AddChild(add);
        Section(UiLanguage.F("My spells {0}/{1}", _own.Count, _ownMax));
        foreach (var o in _own.OrderBy(o => o.Slot))
        {
            string name = PS(o.Design, "name");
            if (!Matches(name)) continue;
            var b = new Button { Text = $"{name}  ·  {UiLanguage.F("DC {0}", o.Dc)}", ToggleMode = true, ButtonPressed = o.Slot == _ownSel, Alignment = HorizontalAlignment.Left,
                FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "EpicOwn" + o.Slot };
            int slot = o.Slot;
            b.Pressed += () => { _ownSel = slot; _bookSel = null; Fill(); };
            _rows.AddChild(b);
        }
        if (_own.Count == 0) _rows.AddChild(Ui.Text(UiLanguage.T("None yet: design one on the right."), Ui.TextStyle.Caption, Palette.TextMuted));
        if (_books.Count > 0)
        {
            Section(UiLanguage.T("From the book"));
            foreach (var bk in _books.OrderBy(x => UiLanguage.T(x.Name), StringComparer.CurrentCulture))
            {
                string name = UiLanguage.T(bk.Name);
                if (!Matches(name) && !Matches(bk.Name)) continue;
                var b = new Button { Text = $"{name}  ·  {UiLanguage.F("DC {0}", bk.Dc)}", ToggleMode = true, ButtonPressed = bk.Book == _bookSel, Alignment = HorizontalAlignment.Left,
                    FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "EpicBook" + bk.Book };
                if (!bk.Known) b.Modulate = new Color(1, 1, 1, 0.6f);
                var pick = bk;
                b.Pressed += () => { _bookSel = pick.Book; _price = null; Fill(); };
                _rows.AddChild(b);
            }
        }
        if (_bookSel != null && _books.FirstOrDefault(b => b.Book == _bookSel) is { } book) BookDetail(st, book);
        else if (_own.FirstOrDefault(o => o.Slot == _ownSel) is { } own) OwnDetail(st, own);
        else Designer(st);
    }

    string PartText(int seed, string choice, int extra, IEnumerable<string> options)
    {
        string name = _seeds.FirstOrDefault(s => s.Seed == seed)?.Name ?? seed.ToString();
        var bits = new List<string>();
        if (choice.Length > 0) bits.Add(ChoiceText(seed, choice));
        if (extra > 0) bits.Add(UiLanguage.F("{0} steps up", extra));
        bits.AddRange(options.Select(x => OptionText(seed, x)));
        return bits.Count > 0 ? $"{name}（{string.Join("、", bits)}）" : name;
    }

    void OwnDetail(State st, OwnSpell o)
    {
        var d = o.Design;
        var fromBook = _books.FirstOrDefault(b => b.Book.Length > 0 && b.Book == PS(d, "book"));
        _detail.AddChild(Ui.Text(PS(d, "book").Length > 0 ? UiLanguage.T(PS(d, "name")) : PS(d, "name"), Ui.TextStyle.Title));
        if (PS(d, "book").Length > 0) _detail.AddChild(Ui.Text(UiLanguage.T("A ready-made spell from the book."), Ui.TextStyle.Caption, Palette.TextSecondary));
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddChild(Chip.Create(UiLanguage.F("Spellcraft DC {0}", o.Dc), st.Spellcraft + 20 < o.Dc ? Palette.Danger : Palette.Magic));
        chips.AddChild(Chip.Create(UiLanguage.F("Epic spell slots {0}/{1}", st.SlotsLeft, st.SlotsMax), Palette.TextSecondary));
        _detail.AddChild(chips);
        if (Prop(d, "parts") is { ValueKind: JsonValueKind.Array } parts)
        {
            int i = 0;
            foreach (var p in parts.EnumerateArray())
            {
                var opts = Prop(p, "options") is { ValueKind: JsonValueKind.Array } oa ? oa.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0) : [];
                string label = i++ == 0 ? UiLanguage.T("Base seed") : UiLanguage.T("Seed");
                _detail.AddChild(Ui.Text($"{label}：{PartText(PI(p, "seed"), PS(p, "choice"), PI(p, "extra"), opts)}", Ui.TextStyle.Body));
            }
        }
        var f = Prop(d, "factors") ?? default;
        var used = new List<string>();
        foreach (var fac in FactorList)
        {
            if (fac.Flag ? PB(f, fac.Key) : PI(f, fac.Key) > 0)
                used.Add(UiLanguage.T(fac.Label) + (fac.Flag ? "" : " ×" + PI(f, fac.Key)));
        }
        if (PS(f, "area") is { Length: > 0 } area) used.Add(UiLanguage.T("Area") + "：" + AreaText(area));
        if (Prop(f, "helpers") is { ValueKind: JsonValueKind.Array } hs && hs.GetArrayLength() > 0)
            used.Add(UiLanguage.T("Ritual helpers") + "：" + string.Join("、", hs.EnumerateArray().Where(h => h.ValueKind == JsonValueKind.Number)
                .GroupBy(h => h.GetInt32()).OrderByDescending(g => g.Key).Select(g => $"{HelperText(g.Key)} ×{g.Count()}")));
        if (PS(d, "book").Length == 0) _detail.AddChild(Ui.Text(UiLanguage.T("Factors") + "：" + (used.Count > 0 ? string.Join("；", used) : UiLanguage.T("none")), Ui.TextStyle.Caption, Palette.TextSecondary));
        bool personal = PB(f, "personal") || fromBook is { Personal: true };
        var row = Ui.HBox(Palette.Space2);
        var cast = Ui.Primary(UiLanguage.T(personal ? "Cast on yourself" : "Cast (pick a target)"), () => Cast(o.Slot, personal));
        cast.Name = "EpicOwnCast";
        cast.Disabled = st.SlotsLeft <= 0;
        if (st.SlotsLeft <= 0) cast.TooltipText = UiLanguage.T("You have no epic spell slot left.");
        row.AddChild(cast);
        if (PS(d, "book").Length == 0) row.AddChild(Ui.Ghost(UiLanguage.T("Copy into a new design"), () => { Draft(d); _ownSel = -1; Fill(); }));
        var forget = Ui.Ghost(UiLanguage.T("Forget"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.F("Forget {0}?", fromBook != null ? UiLanguage.T(PS(d, "name")) : PS(d, "name")), UiLanguage.T("The gold and experience spent on it don't come back."),
                UiLanguage.T("Forget"), () => _session.Request("epic-design-forget", new { slot = o.Slot }), danger: true));
        forget.Name = "EpicOwnForget";
        row.AddChild(forget);
        _detail.AddChild(row);
        var more = Ui.HBox(Palette.Space2);
        var dismiss = Ui.Ghost(UiLanguage.T("Dismiss my epic effects"), () => { _message.Text = ""; _session.Request("epic-dismiss", new { }); });
        dismiss.Name = "EpicDismiss";
        dismiss.TooltipText = UiLanguage.T("Ends your epic spells that were made dismissible.");
        more.AddChild(dismiss);
        var discharge = Ui.Ghost(UiLanguage.T("Let the stored force out"), Discharge);
        discharge.Name = "EpicDischarge";
        discharge.TooltipText = UiLanguage.T("Kinetic Control: lets the force it has stored out on a creature within reach.");
        more.AddChild(discharge);
        _detail.AddChild(more);
        _detail.AddChild(Ui.Text(UiLanguage.T("Casting takes a minute unless a factor changes it; taking damage meanwhile needs Concentration. It uses an epic spell slot."), Ui.TextStyle.Caption, Palette.TextMuted));
    }

    /// <summary>How long the casting takes (ForkEpicCasting.CastingSeconds): a minute, a round for an affliction, less or more by factors.</summary>
    static double CastingSeconds(JsonElement d)
    {
        var f = Prop(d, "factors") ?? default;
        if (PB(f, "quickened")) return 0.5;
        if (PB(f, "oneAction")) return 3;
        int seed = Prop(d, "parts") is { ValueKind: JsonValueKind.Array } parts && parts.GetArrayLength() > 0 ? PI(parts[0], "seed") : -1;
        int rounds = seed == 0 ? 1 : 10;
        return 6.0 * Math.Max(1, rounds - PI(f, "fasterRounds") + 10 * PI(f, "slowerMinutes"));
    }

    void BookDetail(State st, BookSpell b)
    {
        string name = UiLanguage.T(b.Name);
        _detail.AddChild(Ui.Text(name, Ui.TextStyle.Title));
        _detail.AddChild(Ui.Text(UiLanguage.T("A ready-made spell of the Epic Level Handbook the game didn't have: develop it once, then cast it from your spells."), Ui.TextStyle.Caption, Palette.TextSecondary));
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        if (b.Xp > 0) chips.AddChild(Chip.Create(UiLanguage.F("{0} XP to cast", b.Xp), Palette.Xp));
        if (b.Personal) chips.AddChild(Chip.Create(UiLanguage.T("Only on yourself"), Palette.TextSecondary));
        if (b.StandIn) chips.AddChild(Chip.Create(UiLanguage.T("Played in part"), Palette.Warning));
        if (chips.GetChildCount() > 0) _detail.AddChild(chips);
        if (b.StandIn) _detail.AddChild(Ui.Text(UiLanguage.T("The game acts it out only in part (a stand-in creature, a lesser effect): it needs the \"Epic spell shortcuts\" rule on."), Ui.TextStyle.Caption, Palette.TextMuted));
        // a seed not known: the price below says so (the engine's own sentence)
        if (_own.Any(o => PS(o.Design, "book") == b.Book)) _detail.AddChild(Ui.Text(UiLanguage.T("You have developed it: it is among your spells."), Ui.TextStyle.Caption, Palette.Success));
        _priceBox = Ui.VBox(Palette.Space1);
        _detail.AddChild(_priceBox);
        string book = b.Book, english = b.Name;
        _priceDesign = () => new { name = english, book, parts = Array.Empty<object>() };
        _priceName = name;
        ShowPrice();
        _priceTimer?.Stop();
        if (_price == null) RequestPrice(_priceDesign());
    }

    void Cast(int slot, bool personal)
    {
        _message.Text = "";
        if (personal || Interaction == null) { _session.Request("epic-cast", new { slot }); return; }
        Visible = false;
        Interaction.Targeting = (target, _) =>
        {
            Interaction.Targeting = null;
            if (target != null) _session.Request("epic-cast", new { slot, target = target.ObjectId });
            Visible = true;
        };
    }

    void Discharge()
    {
        _message.Text = "";
        if (Interaction == null) return;
        Visible = false;
        Interaction.Targeting = (target, _) =>
        {
            Interaction.Targeting = null;
            if (target != null) _session.Request("epic-discharge", new { target = target.ObjectId });
            Visible = true;
        };
    }

    void Draft(JsonElement d)
    {
        _draftName = PS(d, "name");
        _draft = Prop(d, "parts") is { ValueKind: JsonValueKind.Array } parts
            ? parts.EnumerateArray().Select(p => new DraftPart
            {
                Seed = PI(p, "seed"), Choice = PS(p, "choice"), Extra = PI(p, "extra"),
                Options = Prop(p, "options") is { ValueKind: JsonValueKind.Array } oa ? oa.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToHashSet() : [],
            }).ToList() : [];
        _counts.Clear();
        _flags.Clear();
        var f = Prop(d, "factors") ?? default;
        foreach (var fac in FactorList)
        {
            if (fac.Flag) { if (PB(f, fac.Key)) _flags.Add(fac.Key); }
            else if (PI(f, fac.Key) > 0) _counts[fac.Key] = PI(f, fac.Key);
        }
        _area = PS(f, "area");
        _helpers.Clear();
        if (Prop(f, "helpers") is { ValueKind: JsonValueKind.Array } hs) _helpers.AddRange(hs.EnumerateArray().Where(h => h.ValueKind == JsonValueKind.Number).Select(h => h.GetInt32()));
        _price = null;
    }

    object DraftJson()
    {
        var factors = new Dictionary<string, object>();
        foreach (var fac in FactorList)
        {
            if (fac.Flag) { if (_flags.Contains(fac.Key)) factors[fac.Key] = true; }
            else if (_counts.GetValueOrDefault(fac.Key) > 0) factors[fac.Key] = _counts[fac.Key];
        }
        if (_area.Length > 0) factors["area"] = _area;
        if (_helpers.Count > 0) factors["helpers"] = _helpers.OrderByDescending(h => h).ToArray();
        return new
        {
            name = _draftName.Trim(),
            parts = _draft.Select(p => new { seed = p.Seed, choice = p.Choice, extra = p.Extra, options = p.Options.ToArray() }).ToArray(),
            factors,
        };
    }

    DraftPart NewPart()
    {
        var seed = _seeds.FirstOrDefault(s => s.Known && !_draft.Any(p => p.Seed == s.Seed)) ?? _seeds.FirstOrDefault(s => s.Known) ?? _seeds.FirstOrDefault();
        int row = seed?.Seed ?? 12;
        return new DraftPart { Seed = row, Choice = Spec.TryGetValue(row, out var sp) && sp.Choices.Length > 0 ? sp.Choices[0] : "" };
    }

    void Designer(State st)
    {
        if (_draft.Count == 0 && _seeds.Count > 0) _draft.Add(NewPart());
        _detail.AddChild(Ui.Text(UiLanguage.T("Design an epic spell"), Ui.TextStyle.Title));
        _detail.AddChild(Ui.Text(UiLanguage.T("Seeds and factors add up to the Spellcraft DC; the DC sets the price (DC × 9,000 gold, 1/25 of that in XP, a day per 50,000 gold)."), Ui.TextStyle.Caption, Palette.TextMuted));
        var name = new LineEdit { Text = _draftName, PlaceholderText = UiLanguage.T("The spell's name"), MaxLength = 40, Name = "EpicDesignName", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        name.TextChanged += t => { _draftName = t; _priceName = t.Trim(); AskPrice(); };
        _detail.AddChild(name);
        _priceDesign = DraftJson;
        _priceName = _draftName.Trim();
        _priceBox = Ui.VBox(Palette.Space1);   // the price and Develop stay in sight above the long list of factors
        _detail.AddChild(_priceBox);
        if (_seeds.Count == 0) { _detail.AddChild(Ui.Text(UiLanguage.T("You know no seed the engine can act out."), Ui.TextStyle.Caption, Palette.Danger)); return; }

        _detail.AddChild(Ui.Text(UiLanguage.T("Seeds"), Ui.TextStyle.Strong, Palette.Accent));
        for (int i = 0; i < _draft.Count; i++) _detail.AddChild(PartRow(i));
        var more = Ui.Ghost("+ " + UiLanguage.T("Add a seed"), () => { _draft.Add(NewPart()); Fill(); AskPrice(); });
        more.Name = "EpicDesignAddSeed";
        more.Disabled = _draft.Count >= MaxParts;
        _detail.AddChild(more);

        _detail.AddChild(Ui.Text(UiLanguage.T("Factors"), Ui.TextStyle.Strong, Palette.Accent));
        var areaRow = Ui.HBox(Palette.Space2);
        var areaLabel = Ui.Text(UiLanguage.T("Area"), Ui.TextStyle.Body);
        areaLabel.CustomMinimumSize = new Vector2(240, 0);
        areaRow.AddChild(areaLabel);
        var area = new OptionButton { Name = "EpicDesignArea", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var a in Areas) area.AddItem(AreaText(a));
        area.Select(Math.Max(0, Array.IndexOf(Areas, _area)));
        area.ItemSelected += i => { _area = Areas[(int)i]; AskPrice(); };
        areaRow.AddChild(area);
        _detail.AddChild(areaRow);
        bool lowering = false;
        foreach (var fac in FactorList)
        {
            if (fac.Lowers && !lowering)
            {
                lowering = true;
                _detail.AddChild(Ui.Text(UiLanguage.T("Lowering the DC"), Ui.TextStyle.Strong, Palette.Accent));
            }
            _detail.AddChild(FactorRow(fac.Key, fac.Label, fac.Max, fac.Flag));
        }
        _detail.AddChild(HelperRow());

        ShowPrice();
        if (_price == null) AskPrice();
    }

    /// <summary>Ritual helpers: other casters close by, each giving up an unused slot that lowers the DC.</summary>
    Control HelperRow()
    {
        var box = Ui.VBox(Palette.Space1);
        var row = Ui.HBox(Palette.Space2);
        var label = Ui.Text(UiLanguage.T("Ritual helpers"), Ui.TextStyle.Body);
        label.CustomMinimumSize = new Vector2(240, 0);
        row.AddChild(label);
        var add = new OptionButton { Name = "EpicDesignHelper", FocusMode = FocusModeEnum.None };
        add.AddItem("+ " + UiLanguage.T("Add a helper"));
        for (int lv = 1; lv <= EpicHelperSlot; lv++) add.AddItem($"{HelperText(lv)}（−{HelperDiscount(lv)}）");
        add.Select(0);
        add.Disabled = _helpers.Count >= MostHelpers;
        add.ItemSelected += i => { if (i > 0) { _helpers.Add((int)i); Fill(); AskPrice(); } };
        row.AddChild(add);
        box.AddChild(row);
        if (_helpers.Count > 0)
        {
            var chips = new HFlowContainer();
            chips.AddThemeConstantOverride("h_separation", 6);
            foreach (var g in _helpers.GroupBy(h => h).OrderByDescending(g => g.Key))
            {
                int level = g.Key;
                var b = Ui.Ghost($"{HelperText(level)} ×{g.Count()}  ×", () => { _helpers.Remove(level); Fill(); AskPrice(); });
                b.TooltipText = UiLanguage.T("Take one helper of this slot out");
                chips.AddChild(b);
            }
            box.AddChild(chips);
        }
        box.AddChild(Ui.Text(UiLanguage.T("Each helper is a companion or another player close by who gives up an unused spell slot of that level when you cast."), Ui.TextStyle.Caption, Palette.TextMuted));
        return box;
    }

    Control PartRow(int index)
    {
        var p = _draft[index];
        var box = Ui.VBox(Palette.Space1);
        var top = Ui.HBox(Palette.Space2);
        top.AddChild(Ui.Text(UiLanguage.T(index == 0 ? "Base seed" : "Seed"), Ui.TextStyle.Caption, Palette.TextSecondary));
        var seed = new OptionButton { Name = $"EpicDesignSeed{index}", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var order = _seeds.OrderByDescending(s => s.Known).ThenBy(s => s.Name, StringComparer.CurrentCulture).ToList();
        for (int i = 0; i < order.Count; i++)
        {
            var s = order[i];
            seed.AddItem($"{s.Name}  ({UiLanguage.F("DC {0}", s.Dc)}){(s.Known ? "" : "  " + UiLanguage.T("(not learned)"))}", s.Seed);
            if (s.Seed == p.Seed) seed.Select(i);
        }
        seed.ItemSelected += i =>
        {
            p.Seed = seed.GetItemId((int)i);
            p.Choice = Spec.TryGetValue(p.Seed, out var s) && s.Choices.Length > 0 ? s.Choices[0] : "";
            p.Extra = 0;
            p.Options.Clear();
            Fill();
            AskPrice();
        };
        top.AddChild(seed);
        if (_draft.Count > 1)
        {
            var drop = Ui.Ghost("×", () => { _draft.RemoveAt(index); Fill(); AskPrice(); });
            drop.TooltipText = UiLanguage.T("Take this seed out");
            top.AddChild(drop);
        }
        box.AddChild(top);
        if (!Spec.TryGetValue(p.Seed, out var spec)) return box;
        var line = Ui.HBox(Palette.Space2);
        if (spec.Choices.Length > 0)
        {
            var way = new OptionButton { Name = $"EpicDesignWay{index}" };
            for (int i = 0; i < spec.Choices.Length; i++)
            {
                way.AddItem(ChoiceText(p.Seed, spec.Choices[i]));
                if (spec.Choices[i] == p.Choice) way.Select(i);
            }
            way.ItemSelected += i => { p.Choice = spec.Choices[(int)i]; if (p.Seed is 19 or 27) { p.Extra = 0; Fill(); } AskPrice(); };
            line.AddChild(way);
        }
        string step = StepText(p.Seed, p.Choice, spec.Step);
        if (step.Length > 0)
        {
            var steps = new SpinBox { MinValue = 0, MaxValue = 500, Value = p.Extra, Name = $"EpicDesignSteps{index}", TooltipText = UiLanguage.T(step) };
            steps.ValueChanged += v => { p.Extra = (int)v; AskPrice(); };
            line.AddChild(Ui.Text(UiLanguage.T("Steps up"), Ui.TextStyle.Caption, Palette.TextSecondary));
            line.AddChild(steps);
        }
        foreach (var o in spec.Options)
        {
            var c = new CheckBox { Text = OptionText(p.Seed, o), ButtonPressed = p.Options.Contains(o), FocusMode = FocusModeEnum.None };
            string code = o;
            c.Toggled += on => { if (on) p.Options.Add(code); else p.Options.Remove(code); AskPrice(); };
            line.AddChild(c);
        }
        if (line.GetChildCount() > 0) box.AddChild(line);
        if (step.Length > 0) box.AddChild(Ui.Text(UiLanguage.T(step), Ui.TextStyle.Caption, Palette.TextMuted));
        return box;
    }

    Control FactorRow(string key, string label, int max, bool flag)
    {
        var row = Ui.HBox(Palette.Space2);
        if (flag)
        {
            var c = new CheckBox { Text = UiLanguage.T(label), ButtonPressed = _flags.Contains(key), FocusMode = FocusModeEnum.None, Name = "EpicFactor_" + key };
            c.Toggled += on => { if (on) _flags.Add(key); else _flags.Remove(key); AskPrice(); };
            row.AddChild(c);
            return row;
        }
        var l = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Body);
        l.CustomMinimumSize = new Vector2(240, 0);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(l);
        var spin = new SpinBox { MinValue = 0, MaxValue = max, Value = _counts.GetValueOrDefault(key), Name = "EpicFactor_" + key };
        spin.ValueChanged += v => { _counts[key] = (int)v; AskPrice(); };
        row.AddChild(spin);
        return row;
    }

    /// <summary>Ask the engine for the price a moment after the last change.</summary>
    void RequestPrice(object design)
    {
        _pricesAsked++;
        _session.Request("epic-design-price", new { design });
    }

    void AskPrice()
    {
        if (_priceTimer == null)
        {
            _priceTimer = new Godot.Timer { OneShot = true, WaitTime = 0.35 };
            _priceTimer.Timeout += () => { if (_draft.Count > 0 && _bookSel == null && _ownSel < 0) RequestPrice(DraftJson()); };
            AddChild(_priceTimer);
        }
        _priceTimer.Start();
    }

    void ShowPrice()
    {
        if (_priceBox == null || !IsInstanceValid(_priceBox)) return;
        foreach (var c in _priceBox.GetChildren()) c.QueueFree();
        if (_price is not { } p) { _priceBox.AddChild(Ui.Text(UiLanguage.T("Working out the price…"), Ui.TextStyle.Caption, Palette.TextMuted)); return; }
        var st = Last;
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        if (p.Dc >= 0)
        {
            chips.AddChild(Chip.Create(UiLanguage.F("Spellcraft DC {0}", p.Dc), st != null && st.Spellcraft + 20 < p.Dc ? Palette.Danger : Palette.Magic));
            chips.AddChild(Chip.Create(UiLanguage.F("{0} gold", p.Gold), p.Code == 10 ? Palette.Danger : Palette.Accent));
            chips.AddChild(Chip.Create(UiLanguage.F("{0} XP", p.Xp), p.Code == 11 ? Palette.Danger : Palette.Xp));
            chips.AddChild(Chip.Create(UiLanguage.F("{0} days", p.Days), Palette.TextSecondary));
        }
        _priceBox.AddChild(chips);
        if (p.Code != 0)
            _priceBox.AddChild(Ui.Text(UiLanguage.T(p.Text.Length > 0 ? p.Text : "Those factors don't go together."), Ui.TextStyle.Caption, Palette.Danger));
        else if (st != null && st.Spellcraft + 20 < p.Dc)
            _priceBox.AddChild(Ui.Text(UiLanguage.T("Beyond you: Spellcraft + 20 is under this spell's DC, so casting it would fail (the book's rule; not enforced here)."), Ui.TextStyle.Caption, Palette.Warning));
        var dev = Ui.Primary(UiLanguage.T("Develop"), () =>
            Dialogs.Confirm(GetParent() ?? this, UiLanguage.F("Develop {0}?", _priceName),
                UiLanguage.F("Research costs {0} gold, {1} experience and {2} days (the calendar moves in single player). It can't be undone.", p.Gold, p.Xp, p.Days),
                UiLanguage.T("Develop"), () => _session.Request("epic-design-develop", new { design = (_priceDesign ?? DraftJson)() })));
        dev.Name = "EpicDesignDevelop";
        dev.Disabled = p.Code != 0;
        _priceBox.AddChild(dev);
    }
}
