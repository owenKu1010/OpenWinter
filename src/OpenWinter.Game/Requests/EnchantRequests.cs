using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The enchanting page (see ItemEnchanting): the client asks which items can be enchanted, what one can be given, and what a
/// choice would cost; "enchant-start" begins the work. Answers come as "enchant-*" notifications.
/// </summary>
static class EnchantRequests
{
    /// <summary>The player's items that can be enchanted now (worn or carried, not already under work).</summary>
    [ClientRequest("enchant-pick")]
    static void Pick(Request r) => ShowPick(r.World, r.Player);

    /// <summary>The page's first step; under a wish (request 690) with what can be conjured.</summary>
    internal static void ShowPick(World w, Creature pc)
    {
        bool wish = ForkWishEnchant.Level(pc) > 0;
        var blanks = !wish ? [] : ForkWishEnchant.Blanks(w).Select(b => new { baseItem = b.Key, resref = b.Value.ResRef, name = ForkWishEnchant.BaseName(w, b.Key) })
            .OrderBy(b => b.name, StringComparer.Ordinal).ToArray();
        var items = w.Inventory.AllItems(pc)
            .Where(i => ItemEnchanting.KindOf(w, i) != null && !ForkItemLock.Locked(i))
            .Select(i => new { id = i.Id, name = ItemName(w, i), kind = ItemEnchanting.KindOf(w, i)!.Value.ToString(), resref = i.ResRef })
            .ToArray();
        w.Output?.Notify("enchant-pick", pc, new { items, wish, blanks }, pc);
    }

    [ClientRequest("wish-conjure")]
    static void WishConjure(Request r)
    {
        if (ForkWishEnchant.Conjure(r.World, r.Player, r.Int("baseItem", -1)) is { } item) ShowItem(r.World, r.Player, item);
    }

    [ClientRequest("wish-close")]
    static void WishClose(Request r)
    {
        if (ForkWishEnchant.Level(r.Player) > 0) ForkWishEnchant.End(r.World, r.Player);
    }

    /// <summary>One item: what it has, and the kinds of ability it may be given.</summary>
    [ClientRequest("enchant-open")]
    static void Open(Request r)
    {
        if (r.Obj<Item>("item") is { } item && r.World.Inventory.Owner(item) == r.Player) ShowItem(r.World, r.Player, item);
    }

    /// <summary>Opens the enchanting page of an item <paramref name="pc"/> owns.</summary>
    internal static void ShowItem(World w, Creature pc, Item item)
    {
        var kind = ItemEnchanting.KindOf(w, item);
        if (kind == null) { w.Output?.SendMessage(pc, "This item can't be enchanted."); return; }
        var types = ItemProperties.Choices(w, item.BaseItem, item)
            .Select(c => new { type = c.Type, name = TypeName(w, c.Type), subs = c.SubTypes.Length == 1 && c.SubTypes[0] < 0 ? 0 : c.SubTypes.Length })
            .Where(t => t.name.Length > 0)
            .ToArray();
        w.Output?.Notify("enchant-item", pc, new
        {
            item = item.Id, name = ItemName(w, item), kind = kind.Value.ToString(), resref = item.ResRef,
            masterwork = !ItemEnchanting.NeedsMasterwork(w, item), wish = ForkWishEnchant.Level(pc) > 0,
            masterworkGold = ForkWishEnchant.Level(pc) == 0 && ItemEnchanting.NeedsMasterwork(w, item) ? ItemEnchanting.MasterworkGold(w, item) : 0,
            have = item.Properties.Where(p => p.Valid).Select(p => Examine.PropertyText(w, p)).Where(t => t.Length > 0).ToArray(),
            types,
        }, pc);
    }

    /// <summary>The values one kind of ability takes on this item: its subtypes, its strengths, its parameter.</summary>
    [ClientRequest("enchant-type")]
    static void TypeValues(Request r)
    {
        var w = r.World;
        if (r.Obj<Item>("item") is not { } item || w.Inventory.Owner(item) != r.Player) return;
        if (TypePayload(w, item, r.Int("type", -1)) is { } values) w.Output?.Notify("enchant-type", r.Player, values, r.Player);
    }

    /// <summary>What <c>enchant-type</c> answers (the cheat console asks the same); null when the item can't take the kind.</summary>
    internal static object? TypePayload(World w, Item item, int type)
    {
        var c = ItemProperties.Choices(w, item.BaseItem, item).FirstOrDefault(x => x.Type == type);
        if (c == null) return null;
        var def = w.Resources.TwoDA("itempropdef");
        string sub = def.Get(type, "SubTypeResRef");
        var costTables = w.Resources.TwoDA("iprp_costtable");
        var paramTables = w.Resources.TwoDA("iprp_paramtable");
        string cost = c.CostTable > 0 && c.CostTable < costTables.RowCount ? costTables.Get(c.CostTable, "Name") : "";
        string param = c.ParamTable >= 0 && c.ParamTable < paramTables.RowCount ? paramTables.Get(c.ParamTable, "TableResRef") : "";
        object[] Rows(string table, int[] rows) => rows.Length == 1 && rows[0] < 0 ? [] : rows.Select(row => (object)new { row, name = RowName(w, table, row) }).ToArray();
        return new
        {
            type, name = TypeName(w, type), costTable = c.CostTable, paramTable = c.ParamTable,
            subs = Rows(sub, c.SubTypes), costs = Rows(cost, c.CostValues), @params = Rows(param, c.ParamValues),
        };
    }

    /// <summary>What the chosen abilities would cost the player, and what stands in the way.</summary>
    [ClientRequest("enchant-quote")]
    static void Quote(Request r)
    {
        if (!Read(r, out var item, out var added)) return;
        var w = r.World;
        var plan = ItemEnchanting.Evaluate(w, r.Player, item, added);
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = item.Id, market = (long)plan.Market, gold = plan.Quote.Gold, xp = plan.Quote.Xp, days = plan.Quote.Days,
            masterworkGold = ForkWishEnchant.Level(r.Player) > 0 ? 0 : plan.MasterworkGold, plus = plan.Plus, casterLevel = plan.CasterLevel,
            spells = plan.Spells.Select(g => g.Select(s => SpellName(w, s)).ToArray()).ToArray(),
            missing = plan.Missing.Select(g => g.Select(s => SpellName(w, s)).ToArray()).ToArray(),
            problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("enchant-start")]
    static void Start(Request r)
    {
        if (!Read(r, out var item, out var added)) return;
        bool began = ItemEnchanting.Begin(r.World, r.Player, item, added);
        if (began) r.World.Output?.Notify("enchant-started", r.Player, new { item = item.Id }, r.Player);
    }

    // ------------------------------------------------------------------ staves

    /// <summary>The spells the player could put in a staff today.</summary>
    [ClientRequest("staff-open")]
    static void StaffOpen(Request r)
    {
        var w = r.World;
        var spells = StaffMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        w.Output?.Notify("staff-open", r.Player, new { spells }, r.Player);
    }

    static List<StaffMaking.Pick> Picks(Request r)
    {
        var list = new List<StaffMaking.Pick>();
        if (r.Element("picks") is { ValueKind: System.Text.Json.JsonValueKind.Array } arr)
            foreach (var e in arr.EnumerateArray())
                if (e.GetString()?.Split(':') is { Length: 2 } f && int.TryParse(f[0], out int spell)) list.Add(new(spell, f[1] == "1"));
        return list;
    }

    [ClientRequest("staff-quote")]
    static void StaffQuote(Request r)
    {
        var w = r.World;
        var plan = StaffMaking.Evaluate(w, r.Player, Picks(r));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = StaffMaking.MasterworkGold, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("staff-start")]
    static void StaffStart(Request r)
    {
        if (StaffMaking.Begin(r.World, r.Player, Picks(r))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ scepters

    [ClientRequest("scepter-open")]
    static void ScepterOpen(Request r)
    {
        var w = r.World;
        var spells = ScepterMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        w.Output?.Notify("scepter-open", r.Player, new { spells }, r.Player);
    }

    [ClientRequest("scepter-quote")]
    static void ScepterQuote(Request r)
    {
        var w = r.World;
        var plan = ScepterMaking.Evaluate(w, r.Player, Picks(r));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("scepter-start")]
    static void ScepterStart(Request r)
    {
        if (ScepterMaking.Begin(r.World, r.Player, Picks(r))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ psionic items (power stone, dorje, tattoo)

    static PsionicItemMaking.Kind PsiKind(Request r) => r.Int("kind", 0) switch { 1 => PsionicItemMaking.Kind.Dorje, 2 => PsionicItemMaking.Kind.Tattoo, 3 => PsionicItemMaking.Kind.Seal, _ => PsionicItemMaking.Kind.Stone };

    [ClientRequest("psi-open")]
    static void PsiOpen(Request r)
    {
        var w = r.World;
        var known = PsionicItemMaking.Known(w, r.Player);
        if (PsiKind(r) == PsionicItemMaking.Kind.Seal) known.AddRange(PsionicItemMaking.SealSpells(w, r.Player).Where(s => known.All(k => k.Spell != s.Spell)).ToList());
        var powers = known
            .Select(p => new { spell = p.Spell, name = SpellName(w, p.Spell), level = p.Level, isSpell = p.IsSpell })
            .OrderBy(p => p.level).ThenBy(p => p.name).ToArray();
        var marks = PsiKind(r) == PsionicItemMaking.Kind.Seal
            ? PsionicItemMaking.SealTargets(w, r.Player).Select(o => new { id = o.Id, name = o.Name.Resolve(w.Resources.Talk) }).ToArray() : [];
        w.Output?.Notify("psi-open", r.Player, new { powers, kind = r.Int("kind", 0), marks }, r.Player);
    }

    [ClientRequest("psi-quote")]
    static void PsiQuote(Request r)
    {
        var w = r.World;
        var plan = PsionicItemMaking.Evaluate(w, r.Player, PsiKind(r), r.Int("spell", -1), r.Id("target") is var on && on != GameObject.InvalidId ? on : 0);
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.ManifesterLevel, spells = Array.Empty<string[]>(), missing = Array.Empty<string[]>(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("psi-start")]
    static void PsiStart(Request r)
    {
        if (PsionicItemMaking.Begin(r.World, r.Player, PsiKind(r), r.Int("spell", -1), r.Id("target") is var on && on != GameObject.InvalidId ? on : 0)) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ minor schemas

    [ClientRequest("schema-open")]
    static void SchemaOpen(Request r)
    {
        var w = r.World;
        var spells = MinorSchemaMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        w.Output?.Notify("schema-open", r.Player, new { spells }, r.Player);
    }

    [ClientRequest("schema-quote")]
    static void SchemaQuote(Request r)
    {
        var w = r.World;
        var plan = MinorSchemaMaking.Evaluate(w, r.Player, r.Int("spell", -1));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("schema-start")]
    static void SchemaStart(Request r)
    {
        if (MinorSchemaMaking.Begin(r.World, r.Player, r.Int("spell", -1))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ relics (Sanctify Relic)

    [ClientRequest("relic-open")]
    static void RelicOpen(Request r)
    {
        var w = r.World;
        var relics = RelicMaking.All(w)
            .Select(x => new { code = x.Code, name = x.Name, price = x.Price, resref = x.Blueprint, text = RelicMaking.Summary(w, x.Code), basic = RelicMaking.BaseLines(w, x.Blueprint).ToArray() }).OrderBy(x => x.price).ToArray();
        w.Output?.Notify("relic-open", r.Player, new { relics }, r.Player);
    }

    [ClientRequest("relic-quote")]
    static void RelicQuote(Request r)
    {
        var w = r.World;
        var plan = RelicMaking.Evaluate(w, r.Player, r.Str("relic"));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = 20, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("relic-start")]
    static void RelicStart(Request r)
    {
        if (RelicMaking.Begin(r.World, r.Player, r.Str("relic"))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ free design of a relic

    [ClientRequest("relicdesign-open")]
    static void RelicDesignOpen(Request r)
    {
        var w = r.World;
        var items = RelicDesign.Candidates(w, r.Player).Select(i => new { id = i.Id, name = i.Name.Resolve(w.Resources.Talk), resref = i.ResRef }).ToArray();
        var spells = StaffMaking.Candidates(w, r.Player).Where(c => c.Level >= 1)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level }).OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        var abilities = Enumerable.Range(RelicDesign.MinSlot, RelicDesign.MaxSlot - RelicDesign.MinSlot + 1)
            .SelectMany(slot => RelicDesign.For(w, slot).Select(a => new { slot, code = a.Code, name = RelicDesign.ThemeFits(w, r.Player.Deity, a.Theme) ? a.Name : a.Name + "（你的神祇不给这类能力）", kind = a.Kind, max = a.MaxBySlot[slot], text = a.Text })).ToArray();
        w.Output?.Notify("relicdesign-open", r.Player, new { items, spells, abilities }, r.Player);
    }

    [ClientRequest("relicdesign-quote")]
    static void RelicDesignQuote(Request r)
    {
        var w = r.World;
        var plan = RelicDesign.Evaluate(w, r.Player, (uint)r.Int("item", 0), RelicDesign.FromWire(r.Str("tiers")));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = RelicDesign.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("relicdesign-start")]
    static void RelicDesignStart(Request r)
    {
        if (RelicDesign.Begin(r.World, r.Player, (uint)r.Int("item", 0), RelicDesign.FromWire(r.Str("tiers")))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ rune circles

    [ClientRequest("rune-open")]
    static void RuneOpen(Request r)
    {
        var w = r.World;
        var rings = RuneCircleMaking.Rings(w).Select(x => new { label = x.Label, name = x.Name, price = x.Price, radius = x.Radius, appearance = x.Appearance }).OrderBy(x => x.price).ToArray();
        w.Output?.Notify("rune-open", r.Player, new { rings }, r.Player);
    }

    [ClientRequest("rune-quote")]
    static void RuneQuote(Request r)
    {
        var w = r.World;
        var plan = RuneCircleMaking.Evaluate(w, r.Player, r.Str("ring"));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("rune-start")]
    static void RuneStart(Request r)
    {
        if (RuneCircleMaking.Begin(r.World, r.Player, r.Str("ring"))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ aboleth glyphs

    [ClientRequest("glyph-open")]
    static void GlyphOpen(Request r)
    {
        var w = r.World;
        var glyphs = AbolethGlyphMaking.Choices(w, r.Player, s => SpellName(w, s)).Select(x => new { key = x.Key, name = x.Name, price = x.Price }).OrderBy(x => x.price).ToArray();
        w.Output?.Notify("glyph-open", r.Player, new { glyphs }, r.Player);
    }

    [ClientRequest("glyph-quote")]
    static void GlyphQuote(Request r)
    {
        var w = r.World;
        var plan = AbolethGlyphMaking.Evaluate(w, r.Player, r.Str("glyph"));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("glyph-start")]
    static void GlyphStart(Request r)
    {
        if (AbolethGlyphMaking.Begin(r.World, r.Player, r.Str("glyph"))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ bind elemental

    /// <summary>Burning elemental armour's command (interface 582): flames for some rounds, a few times a day.</summary>
    [ClientRequest("elem-flare")]
    static void ElemFlare(Request r)
    {
        int left = ForkElemBound.Flare(r.World, r.Player);
        r.World.Output?.SendMessage(r.Player, left < 0 ? "Your armour can't flare now." : $"Your armour bursts into flame ({left} uses left today).");
    }

    /// <summary>Whirlwind armour's command (interface 691).</summary>
    [ClientRequest("elem-whirl")]
    static void ElemWhirl(Request r)
    {
        int left = ForkElemBound.Whirl(r.World, r.Player);
        r.World.Output?.SendMessage(r.Player, left < 0 ? "Your armour can't turn you into a whirlwind now."
            : OpenWinter.Game.Combat.ForkWhirlwind.Whirling(r.Player) ? $"You become a whirlwind ({left} uses left today)." : "You are no longer a whirlwind.");
    }

    [ClientRequest("bind-open")]
    static void BindOpen(Request r)
    {
        var w = r.World;
        var items = ElementBindMaking.Candidates(w, r.Player).Select(i => new { id = i.Id, name = i.Name.Resolve(w.Resources.Talk), resref = i.ResRef }).ToArray();
        var props = ElementBindMaking.Properties(w).Select(p => new { label = p.Label, name = p.Name, armor = p.Armor, price = p.Price, vessel = p.Vessel }).OrderBy(p => p.price).ToArray();
        w.Output?.Notify("bind-open", r.Player, new { items, props }, r.Player);
    }

    [ClientRequest("bind-quote")]
    static void BindQuote(Request r)
    {
        var w = r.World;
        var plan = ElementBindMaking.Evaluate(w, r.Player, (uint)r.Int("item", 0), r.Str("prop"));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = plan.MasterworkGold, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("bind-start")]
    static void BindStart(Request r)
    {
        if (ElementBindMaking.Begin(r.World, r.Player, (uint)r.Int("item", 0), r.Str("prop"))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ contingent spells

    /// <summary>The spells the player could store, who can carry one, and the conditions.</summary>
    [ClientRequest("contingent-open")]
    static void ContingentOpen(Request r)
    {
        var w = r.World;
        var spells = StaffMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        var carriers = ContingentMaking.Carriers(w, r.Player).Select(c => new { id = c.Id, name = c == r.Player ? "" : c.Name.Resolve(w.Resources.Talk), carrying = ContingentMaking.Carrying(c), dice = c.TotalLevel }).ToArray();
        var conditions = ContingentMaking.Conditions.Select(c => new { condition = c.Condition, name = c.Name }).ToArray();
        w.Output?.Notify("contingent-open", r.Player, new { spells, carriers, conditions }, r.Player);
    }

    [ClientRequest("contingent-quote")]
    static void ContingentQuote(Request r)
    {
        var w = r.World;
        var plan = ContingentMaking.Evaluate(w, r.Player, r.Int("spell", -1), (r.Obj<Creature>("carrier")?.Id ?? 0u), r.Int("condition", 0), r.Int("value", 0));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("contingent-start")]
    static void ContingentStart(Request r)
    {
        if (ContingentMaking.Begin(r.World, r.Player, r.Int("spell", -1), (r.Obj<Creature>("carrier")?.Id ?? 0u), r.Int("condition", 0), r.Int("value", 0)))
            r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ special items by name (iceheart, azure sigil...)

    [ClientRequest("special-open")]
    static void SpecialOpen(Request r)
    {
        var w = r.World;
        var items = SpecialItemMaking.Recipes(w).Select(x => new { label = x.Label, name = x.Name, price = x.Price, resref = x.Blueprint }).OrderBy(x => x.price).ToArray();
        w.Output?.Notify("special-open", r.Player, new { items }, r.Player);
    }

    [ClientRequest("special-quote")]
    static void SpecialQuote(Request r)
    {
        var w = r.World;
        var plan = SpecialItemMaking.Evaluate(w, r.Player, r.Str("item"));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("special-start")]
    static void SpecialStart(Request r)
    {
        if (SpecialItemMaking.Begin(r.World, r.Player, r.Str("item"))) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ a temple identifies relics

    /// <summary>The page of a temple servant: the unidentified relics by their kind only, so nothing is given away.</summary>
    internal static void OpenTemple(World w, Creature pc, Creature npc)
    {
        var items = TempleIdentify.Relics(w, pc).Select(i => new { id = i.Id, name = w.Resources.Talk.Get((uint)w.Resources.TwoDA("baseitems").GetInt((int)i.BaseItem, "Name", 0)) }).ToArray();
        w.Output?.Notify("temple-open", pc, new { npc = npc.Id, fee = TempleIdentify.Fee, items }, pc);
    }

    [ClientRequest("temple-identify")]
    static void TempleIdentifyItem(Request r)
    {
        var npc = r.Obj<Creature>("npc");
        if (TempleIdentify.Identify(r.World, r.Player, npc, r.Obj<Item>("item")) && npc != null) OpenTemple(r.World, r.Player, npc);
    }

    // ------------------------------------------------------------------ lich's phylactery

    [ClientRequest("phylactery-open")]
    static void PhylacteryOpen(Request r) => r.World.Output?.Notify("phylactery-open", r.Player, new { }, r.Player);

    [ClientRequest("phylactery-quote")]
    static void PhylacteryQuote(Request r)
    {
        var plan = PhylacteryMaking.Evaluate(r.World, r.Player);
        r.World.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(), missing = Array.Empty<string[]>(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("phylactery-start")]
    static void PhylacteryStart(Request r)
    {
        if (PhylacteryMaking.Begin(r.World, r.Player)) r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ skull talismans

    [ClientRequest("skull-open")]
    static void SkullOpen(Request r)
    {
        var w = r.World;
        var spells = SkullTalismanMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        var skulls = SkullTalismanMaking.Skulls.Select(k => new { size = k.Size, name = k.Name, maxLevel = k.MaxLevel }).ToArray();
        w.Output?.Notify("skull-open", r.Player, new { spells, skulls }, r.Player);
    }

    [ClientRequest("skull-quote")]
    static void SkullQuote(Request r)
    {
        var w = r.World;
        var plan = SkullTalismanMaking.Evaluate(w, r.Player, r.Int("spell", -1), r.Int("size", 0));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Market, gold = plan.Gold, xp = plan.Xp, days = plan.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(),
            missing = plan.Missing.Select(g => g.Select(x => SpellName(w, x)).ToArray()).ToArray(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("skull-start")]
    static void SkullStart(Request r)
    {
        if (SkullTalismanMaking.Begin(r.World, r.Player, r.Int("spell", -1), r.Int("size", 0)))
            r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ potions, scrolls and wands

    static CraftKind? CharmKind(Request r) => r.Str("kind") switch { "Potion" => CraftKind.Potion, "Scroll" => CraftKind.Scroll, "Wand" => CraftKind.Wand, _ => null };

    /// <summary>The spells the player could put in a potion, scroll or wand today, and which blanks she carries.</summary>
    [ClientRequest("charm-open")]
    static void CharmOpen(Request r)
    {
        var w = r.World;
        var spells = StaffMaking.Candidates(w, r.Player)
            .Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell), level = c.Level })
            .OrderBy(c => c.level).ThenBy(c => c.name).ToArray();
        var blanks = new[] { CraftKind.Potion, CraftKind.Scroll, CraftKind.Wand }.Where(k => ItemCreation.BlankFor(w, r.Player, k) != null).Select(k => k.ToString()).ToArray();
        w.Output?.Notify("charm-open", r.Player, new { spells, blanks }, r.Player);
    }

    [ClientRequest("charm-quote")]
    static void CharmQuote(Request r)
    {
        var w = r.World;
        if (CharmKind(r) is not { } kind) return;
        var plan = ItemCreation.EvaluateChosen(w, r.Player, kind, r.Int("spell", -1));
        w.Output?.Notify("enchant-quote", r.Player, new
        {
            item = 0, market = (long)plan.Quote.Market, gold = plan.Quote.Gold, xp = plan.Quote.Xp, days = plan.Quote.Days, masterworkGold = 0, plus = 0,
            casterLevel = plan.CasterLevel, spells = Array.Empty<string[]>(), missing = Array.Empty<string[]>(), problems = plan.Problems, made = false,
        }, r.Player);
    }

    [ClientRequest("charm-start")]
    static void CharmStart(Request r)
    {
        if (CharmKind(r) is { } kind && ItemCreation.BeginChosen(r.World, r.Player, kind, r.Int("spell", -1)))
            r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ mithral

    /// <summary>Which special material the page is on ("material": mithral, adamantine, coldiron, silver; mithral when missing).</summary>
    static string Material(Request r) => ItemMaterials.Known(r.World, r.Str("material")) ? r.Str("material") : ItemMaterials.Mithral;

    /// <summary>The player's armor, shields and weapons, with the price of making each of the material or why it can't be.</summary>
    [ClientRequest("mithral-open")]
    static void MithralOpen(Request r)
    {
        var w = r.World;
        string material = Material(r);
        if (r.Bool("fresh"))
        {
            var fresh = new List<(string Name, object Row)>();
            foreach (var (baseItem, blueprint) in ItemMaterials.PlainBlueprints(w))
            {
                if (ItemMaterials.PlainItem(w, baseItem) is not { } plain) continue;
                string why = ItemMaterials.Reason(w, plain, material) ?? "";
                int total = ItemMaterials.NewGold(w, plain, material);
                if (why.Length == 0 && total < 0) why = "This item can't be made of that material.";
                if (why.Length == 0) why = ItemMaterials.CraftProblem(w, r.Player, plain, material);
                fresh.Add((ItemName(w, plain), new { baseItem, resref = blueprint, name = ItemName(w, plain), gold = total, afford = why == "" && r.Player.Gold >= total, why }));
            }
            w.Output?.Notify("mithral-open", r.Player, new { items = fresh.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Row).ToArray(), others = ItemMaterials.TableMaterials(w).Select(m => new { key = m.Key, name = m.Name }).ToArray(), material, gold = r.Player.Gold, classic = w.ClassicRules, fresh = true }, r.Player);
            return;
        }
        var items = w.Inventory.AllItems(r.Player)
            .Select(i => (item: i, why: ItemMaterials.Reason(w, i, material), gold: ItemMaterials.Gold(w, i, material)))
            .Where(x => x.why != null)
            .Select(x => (x.item, why: x.why!.Length > 0 ? x.why : ItemMaterials.CraftProblem(w, r.Player, x.item, material), x.gold))
            .Select(x => new { id = x.item.Id, resref = x.item.ResRef, name = ItemName(w, x.item), gold = x.gold, afford = x.why == "" && r.Player.Gold >= x.gold, why = x.why })
            .ToArray();
        w.Output?.Notify("mithral-open", r.Player, new { items, others = ItemMaterials.TableMaterials(w).Select(m => new { key = m.Key, name = m.Name }).ToArray(), material, gold = r.Player.Gold, classic = w.ClassicRules }, r.Player);
    }

    [ClientRequest("mithral-make")]
    static void MithralMake(Request r)
    {
        if (r.Bool("fresh"))
        {
            ItemMaterials.MakeNew(r.World, r.Player, r.Int("baseItem", -1), Material(r));
            MithralOpen(r);
            return;
        }
        if (r.Obj<Item>("item") is not { } item) return;
        ItemMaterials.Make(r.World, r.Player, item, Material(r));
        MithralOpen(r);
    }

    // ------------------------------------------------------------------ constructs

    /// <summary>Each construct the book lists, with what it would cost this maker and what stands in the way.</summary>
    [ClientRequest("construct-open")]
    static void ConstructOpen(Request r)
    {
        var w = r.World;
        var evolve = new Dictionary<string, (int Hd, bool Larger)>();
        if (r.Element("evolve") is { ValueKind: System.Text.Json.JsonValueKind.Array } arr)
            foreach (var e in arr.EnumerateArray())
                if (e.GetString()?.Split(':') is { Length: 3 } f && int.TryParse(f[1], out int hd)) evolve[f[0]] = (hd, f[2] == "1");
        var picks = Spells(r);
        var choices = ConstructMaking.GrisgolChoices(w, r.Player);
        var list = ConstructMaking.Table.Select(k =>
        {
            evolve.TryGetValue(k.Key, out var ev);
            var plan = ConstructMaking.Evaluate(w, r.Player, k, ev.Hd, ev.Larger, picks);
            return new
            {
                key = k.Key, name = k.Name, price = k.Price, picks = k.Key == "grisgol" ? picks : null, choices = k.Key == "grisgol" ? choices.Select(l => l.Select(c => new { spell = c.Spell, name = SpellName(w, c.Spell) }).ToArray()).ToArray() : null, maxExtra = k.MaxExtra, canLarger = k.LargerGold > 0, extraHd = Math.Min(ev.Hd, k.MaxExtra), larger = ev.Larger && k.LargerGold > 0, gold = plan.Gold, xp = plan.Xp, days = plan.Days, casterLevel = k.CasterLevel,
                spells = plan.Groups.Select(g => SpellName(w, g[0])).ToArray(), waived = plan.Left.Select(ConstructMaking.MissingName).ToArray(), problems = plan.Problems,
            };
        }).ToArray();
        w.Output?.Notify("construct-open", r.Player, new { constructs = list }, r.Player);
    }

    /// <summary>The spells the player picked for a grisgol (a list of spell numbers; empty when none).</summary>
    static List<int> Spells(Request r)
    {
        var list = new List<int>();
        if (r.Element("spells") is { ValueKind: System.Text.Json.JsonValueKind.Array } arr)
            foreach (var e in arr.EnumerateArray())
                if (e.ValueKind == System.Text.Json.JsonValueKind.Number && e.TryGetInt32(out int sp)) list.Add(sp);
        return list;
    }

    [ClientRequest("construct-start")]
    static void ConstructStart(Request r)
    {
        if (ConstructMaking.Find(r.Str("key")) is { } k && ConstructMaking.Begin(r.World, r.Player, k, r.Int("extraHd", 0), r.Int("larger", 0) == 1, Spells(r)))
            r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    // ------------------------------------------------------------------ rods

    [ClientRequest("rod-open")]
    static void RodOpen(Request r)
    {
        var w = r.World;
        var list = RodMaking.All(w).Select(rod =>
        {
            var plan = RodMaking.Evaluate(w, r.Player, rod);
            return new
            {
                key = rod.Row, name = rod.Name, price = rod.Price, gold = plan.Gold, xp = plan.Xp, days = plan.Days, casterLevel = rod.CasterLevel,
                spells = plan.Groups.Select(g => SpellName(w, g[0])).ToArray(), waived = Array.Empty<string>(), problems = plan.Problems,
            };
        }).ToArray();
        w.Output?.Notify("construct-open", r.Player, new { constructs = list, rods = true }, r.Player);
    }

    [ClientRequest("rod-start")]
    static void RodStart(Request r)
    {
        if (RodMaking.All(r.World).FirstOrDefault(x => x.Row == r.Int("key", -1)) is { } rod && RodMaking.Begin(r.World, r.Player, rod))
            r.World.Output?.Notify("enchant-started", r.Player, new { item = 0 }, r.Player);
    }

    static bool Read(Request r, out Item item, out List<ItemProperty> added)
    {
        added = new();
        item = null!;
        if (r.Obj<Item>("item") is not { } it || r.World.Inventory.Owner(it) != r.Player) return false;
        item = it;
        if (r.Element("props") is { ValueKind: System.Text.Json.JsonValueKind.Array } arr)
            foreach (var e in arr.EnumerateArray())
                if (e.GetString() is { } text && ItemEnchanting.Parse(text, ItemEnchanting.MakerCasterLevel(r.World, r.Player)) is { } p) added.Add(p);
        // only what the page may offer for this item
        var allowed = ItemProperties.Choices(r.World, item.BaseItem, item);
        added.RemoveAll(p => allowed.All(c => c.Type != p.Type));
        return true;
    }

    static string ItemName(World w, Item item) => item.Name.Resolve(w.Resources.Talk) is { Length: > 0 } n ? n : "?";

    internal static string TypeName(World w, int type)
    {
        var def = w.Resources.TwoDA("itempropdef");
        // the full name: GameStrRef is only the head of a description line ("Enhancement bonus vs:"), the same for several kinds
        int nameRef = def.GetInt(type, "Name", -1);
        if (nameRef < 0) nameRef = def.GetInt(type, "GameStrRef", -1);
        return nameRef >= 0 ? w.Resources.TlkString(unchecked((uint)nameRef)) : def.Get(type, "Label");
    }

    static string RowName(World w, string table, int row)
    {
        if (table.Length == 0) return row.ToString();
        var t = w.Resources.TwoDA(table.ToLowerInvariant());
        if (row < 0 || row >= t.RowCount) return row.ToString();
        int s = t.GetInt(row, "Name", -1);
        return s >= 0 && w.Resources.TlkString(unchecked((uint)s)) is { Length: > 0 } text ? text : t.Get(row, "Label");
    }

    static string SpellName(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        int s = t.GetInt(spell, "Name", -1);
        return s >= 0 ? Progression.ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)s))) : t.Get(spell, "Label");
    }
}
