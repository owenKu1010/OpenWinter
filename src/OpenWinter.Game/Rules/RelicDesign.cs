using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Free design of a relic (自由设计圣物; 專案資料/設計-聖物系統.md §12, the three principles of Magic Item Compendium "遗宝": the base effect is priced as an
/// ordinary item, the abilities are free, an ability is about a spell of its circle and not just one more spell of it). A relic has one or two tiers; each
/// tier has a slot of 3 to 8 (the second tier no lower than the first), and abilities of the catalog. An ability is either a spell let off a few times a
/// day (kind D: slot 5 to 8; each spell of the 1st to the slot minus one; up to three a day; the levels times the uses add up to no more than half the
/// slot squared, rounded down) or a row of the table fork_relicability (kinds A, B, C, H: a property with its largest value for each slot; the B rows share
/// a budget of one for slot 4, two for 5 and 6, three for 7 and 8). A row may name a theme (domains of the god's: fork_deitydomain; a god the table says
/// nothing of holds nothing back) and spells the maker has to be able to cast. Her item's own properties are the base effect, paid for when it was made;
/// the relic step costs half the price of the abilities as ordinary properties (the design's own figure, 12.4, to be confirmed), a day for each 1,000 gp,
/// the cost halved in gold and 1/25 in XP. Caster level is fixed at 20. Marked OW_RELIC = "Custom", OW_RELIC_DEITY the god, for the relic interface
/// (接口 568). Rows of kinds E (a fear aura), G (levels of a class ability), and H and I carry no property but an effect code (column Effect, "{0}" = the value; ForkRelicEffects, 接口 598)
/// and a price of their own for each point (column Price). Kinds H (blindsense), I (what a save or a coup de grace sets off) and F (energy resistance) are rows too. Kind J (dominate, a light grip, venom) is rows too (693). Not done: the theme data.
/// </summary>
public static class RelicDesign
{
    public const string CustomCode = "Custom", Table = "fork_relicability";
    public const int MinSlot = 3, MaxSlot = 8, MinSpellSlot = 5, MaxUses = 3, CasterLevel = 20, UsesValueBase = 7;   // iprp_chargecost row 8 = 1 use a day, 9 = 2, 10 = 3

    public sealed record Pick(int Spell, int Uses);
    public sealed record AbilityPick(string Code, int Value);
    public sealed record Tier(int Slot, List<Pick> Spells, List<AbilityPick> Abilities);

    /// <summary>A row of fork_relicability: Ability, Name, Kind (A B C H), PropType (itempropdef row), SubType (or ****), CostTable (itempropdef's when ****), Max3..Max8
    /// (the largest value at that slot, 0 = not at that slot), Budget (B only: points a value of 1 takes), Weapon (1 = weapons only), Theme (domain labels, '|'), MakeSpells (';'), Text.</summary>
    public sealed record Ability(string Code, string Name, string Kind, int PropType, int SubType, int CostTable, int[] MaxBySlot, int Budget, bool WeaponOnly, string Theme, int[] MakeSpells, string Text, string Effect = "", int Price = 0, bool Unavailable = false);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    public static int Budget(int slot) => slot * slot / 2;

    /// <summary>The most a tier's B abilities can add up to.</summary>
    public static int WeaponBudget(int slot) => slot switch { 4 => 1, 5 or 6 => 2, 7 or 8 => 3, _ => 0 };

    public static List<Ability> Catalog(World w)
    {
        var list = new List<Ability>();
        try
        {
            var t = w.Resources.TwoDA(Table);
            for (int r = 0; r < t.RowCount; r++)
            {
                string effect = Array.IndexOf(t.Columns, "Effect") >= 0 && t.Get(r, "Effect") is { } e && e != "****" ? e.Trim() : "";
                if (t.Get(r, "Ability") is not { Length: > 0 } code || (t.GetInt(r, "PropType", -1) < 0 && effect.Length == 0)) continue;
                int type = t.GetInt(r, "PropType", -1);
                int cost = t.GetInt(r, "CostTable", -1);
                if (cost < 0 && type >= 0) cost = w.Resources.TwoDA("itempropdef").GetInt(type, "CostTableResRef", 0);
                var max = new int[9];
                for (int s = MinSlot; s <= MaxSlot; s++) max[s] = t.GetInt(r, $"Max{s}", 0);
                var spells = t.Get(r, "MakeSpells").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => int.TryParse(x, out var n) ? n : w.Resources.TwoDA("spells").Find("Label", x)).ToArray();
                list.Add(new Ability(code, t.Get(r, "Name") is { Length: > 0 } n2 ? n2 : code, t.Get(r, "Kind"), type, t.GetInt(r, "SubType", 0), cost, max,
                    Math.Max(1, t.GetInt(r, "Budget", 1)), t.GetInt(r, "Weapon", 0) != 0, t.Get(r, "Theme"), spells.Where(n => n >= 0).ToArray(), t.Get(r, "Text"),
                    effect, Array.IndexOf(t.Columns, "Price") >= 0 ? t.GetInt(r, "Price", 0) : 0, spells.Any(n => n < 0)));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    /// <summary>The domains of the god the maker follows (empty = the table says nothing, any theme).</summary>
    internal static bool ThemeFits(World w, string deity, string theme)
    {
        if (string.IsNullOrWhiteSpace(theme) || theme == "****") return true;
        var held = ForkRaceDomain.OfDeity(w, deity);
        if (held.Count == 0) return true;
        var domains = w.Resources.TwoDA("domains");
        foreach (var name in theme.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(name, out var n) ? held.Contains(n) : held.Contains(domains.Find("Label", name))) return true;
        return false;
    }

    /// <summary>The abilities that go at this slot, all of them: the page lists them for everyone, and <see cref="Evaluate"/> refuses what the maker's god doesn't allow.</summary>
    public static List<Ability> For(World w, int slot) =>
        Catalog(w).Where(a => slot is >= MinSlot and <= MaxSlot && a.MaxBySlot[slot] > 0).ToList();

    /// <summary>Her own items the maker could sanctify: not already a relic, not locked.</summary>
    public static List<Item> Candidates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.IsDestroyed && !ForkItemLock.Locked(i) && ItemEnchanting.KindOf(w, i) != null
            && i.Locals.Strings.GetValueOrDefault(RelicMaking.RelicLocal) is not { Length: > 0 }).ToList();

    static ItemProperty MakeSpell(World w, Pick p) => new()
    {
        Type = ItemRules.PropCastSpell, SubType = ItemCreation.SpellRow(w, p.Spell, CasterLevel), CostTable = 3,
        CostTableValue = UsesValueBase + p.Uses, OnItem = true, CasterLevel = CasterLevel,
    };

    static ItemProperty MakeAbility(Ability a, int value) => new()
    {
        Type = a.PropType, SubType = a.SubType, CostTable = a.CostTable, CostTableValue = a.CostTable == 0 ? 0 : value,
        Param1 = ItemPropertyRules.NoParam, DurationType = ItemRules.DurationPermanent, OnItem = true, CasterLevel = CasterLevel,
    };

    // The wire form: tiers split by ';', a tier "slot|spell:uses,spell:uses|code:value,code:value".
    public static string ToWire(IEnumerable<Tier> tiers) => string.Join(';', tiers.Select(t =>
        $"{t.Slot}|{string.Join(',', t.Spells.Select(p => $"{p.Spell}:{p.Uses}"))}|{string.Join(',', t.Abilities.Select(a => $"{a.Code}:{a.Value}"))}"));

    public static List<Tier> FromWire(string text)
    {
        var list = new List<Tier>();
        foreach (var t in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = t.Split('|');
            if (f.Length < 3 || !int.TryParse(f[0], out var slot)) continue;
            var spells = f[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Where(a => a.Length == 2 && int.TryParse(a[0], out _) && int.TryParse(a[1], out _))
                .Select(a => new Pick(int.Parse(a[0]), int.Parse(a[1]))).ToList();
            var abilities = f[2].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Where(a => a.Length == 2 && int.TryParse(a[1], out _))
                .Select(a => new AbilityPick(a[0], int.Parse(a[1]))).ToList();
            list.Add(new Tier(slot, spells, abilities));
        }
        return list;
    }

    /// <summary>The properties of the tiers, each tagged with its group for the relic interface (OW_RELIC_T1, OW_RELIC_T2).</summary>
    static List<ItemProperty> PropsOf(World w, IEnumerable<Tier> tiers, List<Ability> catalog) =>
        tiers.SelectMany((t, i) => t.Spells.Select(p => MakeSpell(w, p))
            .Concat(t.Abilities.Select(a => catalog.FirstOrDefault(c => c.Code == a.Code) is { PropType: >= 0 } row ? MakeAbility(row, a.Value) : null).Where(p => p != null).Select(p => p!))
            .Select(p => { p.Tag = i == 0 ? "OW_RELIC_T1" : "OW_RELIC_T2"; return p; })).ToList();

    public static Plan Evaluate(World w, Creature maker, uint itemId, IReadOnlyList<Tier> tiers)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (w.Get<Item>(itemId) is not { } item || w.Inventory.Owner(item) != maker) { why.Add("The item has to be yours."); return new Plan(0, 0, 0, 0, none, none, why); }
        if (Candidates(w, maker).All(i => i != item)) why.Add("That item can't be made a relic.");
        if (string.IsNullOrWhiteSpace(maker.Deity)) why.Add("You have no god to make a relic for.");
        if (tiers.Count is < 1 or > 2 || tiers.Any(t => t.Spells.Count + t.Abilities.Count == 0)) { why.Add("Choose at least one ability for each tier."); return new Plan(0, 0, 0, 0, none, none, why); }
        var catalog = Catalog(w);
        var groups = new List<int[]>();
        bool weapon = ItemPricing.KindOf(w, item.BaseItem) == ItemPricing.ItemKind.Weapon;
        for (int i = 0; i < tiers.Count; i++)
        {
            var t = tiers[i];
            if (t.Slot is < MinSlot or > MaxSlot) { why.Add($"A relic's slot has to be from {MinSlot} to {MaxSlot}."); continue; }
            if (i > 0 && t.Slot < tiers[0].Slot) why.Add("The second tier can't be lower than the first.");
            if (t.Spells.Count > 0 && t.Slot < MinSpellSlot) why.Add($"Spells go in a slot of {MinSpellSlot} or more.");
            if (t.Spells.Select(p => p.Spell).Distinct().Count() != t.Spells.Count) why.Add("A spell can be chosen once.");
            int total = 0;
            foreach (var p in t.Spells)
            {
                var (level, _) = StaffMaking.LevelFor(w, maker, p.Spell);
                if (level < 0) { why.Add("You can't cast a spell you chose."); continue; }
                if (level < 1 || level > t.Slot - 1) why.Add($"A spell has to be from the 1st to the {Math.Max(1, t.Slot - 1)}th level.");
                if (p.Uses is < 1 or > MaxUses) why.Add($"A spell can be used {MaxUses} times a day at most.");
                total += Math.Max(1, level) * Math.Max(1, p.Uses);
                if (ItemCreation.SpellRow(w, p.Spell, CasterLevel) < 0) why.Add("A spell you chose can't be put into an item.");
                groups.Add([p.Spell]);
            }
            if (t.Slot is >= MinSpellSlot and <= MaxSlot && total > Budget(t.Slot)) why.Add($"The levels times the uses come to {total}; this slot allows {Budget(t.Slot)}.");
            int points = 0;
            foreach (var a in t.Abilities)
            {
                if (catalog.FirstOrDefault(c => c.Code == a.Code) is not { } row) { why.Add("An ability you chose isn't in the catalog."); continue; }
                int max = t.Slot is >= MinSlot and <= MaxSlot ? row.MaxBySlot[t.Slot] : 0;
                if (max <= 0) why.Add("An ability you chose can't go in that slot.");
                else if (a.Value < 1 || a.Value > max) why.Add($"An ability's value has to be from 1 to {max} at that slot.");
                if (row.WeaponOnly && !weapon) why.Add("An ability you chose is for weapons only.");
                if (row.Unavailable) why.Add("Something it needs isn't in the game yet.");
                if (!ThemeFits(w, maker.Deity, row.Theme)) why.Add("Your god doesn't allow an ability you chose.");
                if (row.Kind == "B") points += row.Budget * Math.Max(1, a.Value);
                foreach (var sp in row.MakeSpells) groups.Add([sp]);
            }
            if (points > WeaponBudget(t.Slot)) why.Add($"The weapon abilities come to {points}; this slot allows {WeaponBudget(t.Slot)}.");
            // the book: a relic ability is not just one more spell of the slot's own circle (one spell of the top circle used three times a day)
            if (t.Abilities.Count == 0 && t.Spells.Count == 1 && t.Slot >= MinSpellSlot && t.Spells[0].Uses >= MaxUses
                && StaffMaking.LevelFor(w, maker, t.Spells[0].Spell).Level >= t.Slot - 1)
                why.Add("That is only one more spell of that circle, not a relic's ability.");
        }

        var added = PropsOf(w, tiers, catalog);
        var now = item.Properties.Where(p => p.Valid).ToList();
        // the design's price (12.4, the user's yes): the lowest tier's abilities as ordinary properties, times one half; the second tier is free
        var lowest = added.Where(p => p.Tag == "OW_RELIC_T1").ToList();
        long programmed = tiers[0].Abilities.Sum(a => catalog.FirstOrDefault(c => c.Code == a.Code) is { } row ? (long)row.Price * Math.Max(1, a.Value) : 0);
        decimal market = (Math.Max(0, ItemPricing.Price(w, item.BaseItem, now.Concat(lowest)).Gold - ItemPricing.Price(w, item.BaseItem, now).Gold) + programmed) / 2m;
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(market, s));
        var kind = ItemEnchanting.KindOf(w, item) ?? CraftKind.Wondrous;
        if (s.NeedFeat)
        {
            if (!RelicMaking.HasSanctify(w, maker)) why.Add("You don't have the feat to make this.");
            if (!CreatureRules.HasFeat(w, maker, ItemCrafting.FeatOf(kind))) why.Add("You don't have the feat to make this kind of item.");
        }
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < ItemCrafting.FeatCasterLevel(kind))
            why.Add($"This needs caster level {ItemCrafting.FeatCasterLevel(kind)}.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        groups = groups.DistinctBy(g => g[0]).ToList();
        var jobs = w.System<ItemCreationJobs>();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(market, q.Gold, q.Xp, q.Days, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, uint itemId, IReadOnlyList<Tier> tiers)
    {
        var plan = Evaluate(w, maker, itemId, tiers);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var item = w.Get<Item>(itemId)!;
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.RelicDesign, CasterLevel = CasterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs,
            Item = item.Id, Groups = groups, Props = $"{maker.Deity}#{ToWire(tiers)}",
        };
        if (plan.Days > 0)
        {
            ForkItemLock.Set(w, item, true);
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
            w.Output?.SendMessage(maker, $"Item created: {plan.Gold} gold, {plan.Xp} experience.");
        }
        return true;
    }

    /// <summary>The abilities go on the item, which is marked as a relic of her god.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (w.Get<Item>(j.Item) is not { } item) { w.Output?.SendMessage(maker, "The item being enchanted is gone."); return; }
        var f = j.Props.Split('#', 2);
        // what the item had is the base effect (OW_RELIC_BASE); the tiers' slots and character levels (MinHD = 2 x slot - 1) are the interface's (接口 568)
        foreach (var p in item.Properties.Where(p => p.Tag.Length == 0)) p.Tag = "OW_RELIC_BASE";
        var tiers = FromWire(f.Length > 1 ? f[1] : "");
        var catalog = Catalog(w);
        foreach (var p in PropsOf(w, tiers, catalog)) item.Properties.Add(p);
        for (int i = 0; i < tiers.Count; i++)
        {
            var codes = string.Join(';', tiers[i].Abilities.Select(a => catalog.FirstOrDefault(c => c.Code == a.Code) is { Effect.Length: > 0 } row ? row.Effect.Replace("{0}", a.Value.ToString()) : "").Where(x => x.Length > 0));
            if (codes.Length == 0) continue;
            item.Locals.Strings[ForkRelicEffects.EffectLocal + (i + 1)] = codes;
            item.Locals.Touch(ForkRelicEffects.EffectLocal + (i + 1));
        }
        for (int i = 0; i < tiers.Count; i++)
        {
            item.Locals.Ints[$"OW_RELIC_SLOT{i + 1}"] = tiers[i].Slot;
            item.Locals.Ints[$"OW_RELIC_MINHD{i + 1}"] = 2 * tiers[i].Slot - 1;
            item.Locals.Touch($"OW_RELIC_SLOT{i + 1}");
            item.Locals.Touch($"OW_RELIC_MINHD{i + 1}");
        }
        item.Locals.Strings[RelicMaking.RelicLocal] = CustomCode;
        item.Locals.Touch(RelicMaking.RelicLocal);
        item.Locals.Strings[RelicMaking.DeityLocal] = f[0];
        item.Locals.Touch(RelicMaking.DeityLocal);
        ForkItemLock.Set(w, item, false);
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
