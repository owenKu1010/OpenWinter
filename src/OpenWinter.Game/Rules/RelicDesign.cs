using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Free design of a relic (自由设计圣物; 專案資料/設計-聖物系統.md §12, Magic Item Compendium "遗宝" p.? principles): the maker sanctifies one of her own
/// items with abilities of her god. First slice: the ability kind D of the catalog, spells let off a few times a day (the other kinds wait for the data
/// and for 接口 598). The relic's slot is 5 to 8; each spell has a level of at most the slot minus one and is used up to three times a day, and the
/// levels times the uses add up to no more than half the slot squared, rounded down (5: 12, 6: 18, 7: 24, 8: 32). The spells are cast at caster level 20,
/// each one has to be a spell the maker can cast, and she has to worship a god. The abilities are free; the market price is half of what the book's
/// price of the properties would be (the design's own figure, 12.4, to be confirmed). The maker pays half in gold, 1/25 in XP, and a day for each
/// 1,000 gp. Marked with OW_RELIC = "Custom" and her god in OW_RELIC_DEITY for the relic interface (接口 568). Not done: the base effect, the kinds
/// A, B, C and H, the theme check against the god's domains.
/// </summary>
public static class RelicDesign
{
    public const string CustomCode = "Custom";
    public const int MinSlot = 5, MaxSlot = 8, MaxUses = 3, CasterLevel = 20, UsesValueBase = 7;   // iprp_chargecost row 8 = 1 use a day, 9 = 2, 10 = 3

    public sealed record Pick(int Spell, int Uses);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    /// <summary>The most the levels times the uses of a relic's spells can come to.</summary>
    public static int Budget(int slot) => slot * slot / 2;

    /// <summary>Her own items the maker could sanctify: not already a relic, not locked.</summary>
    public static List<Item> Candidates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.IsDestroyed && !ForkItemLock.Locked(i)
            && i.Locals.Strings.GetValueOrDefault(RelicMaking.RelicLocal) is not { Length: > 0 }).ToList();

    static ItemProperty Make(World w, Pick p) => new()
    {
        Type = ItemRules.PropCastSpell, SubType = ItemCreation.SpellRow(w, p.Spell, CasterLevel), CostTable = 3,
        CostTableValue = UsesValueBase + p.Uses, OnItem = true, CasterLevel = CasterLevel,
    };

    public static Plan Evaluate(World w, Creature maker, uint itemId, int slot, IReadOnlyList<Pick> picks)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (w.Get<Item>(itemId) is not { } item || w.Inventory.Owner(item) != maker) { why.Add("The item has to be yours."); return new Plan(0, 0, 0, 0, none, none, why); }
        if (Candidates(w, maker).All(i => i != item)) why.Add("That item can't be made a relic.");
        if (string.IsNullOrWhiteSpace(maker.Deity)) why.Add("You have no god to make a relic for.");
        if (slot is < MinSlot or > MaxSlot) why.Add($"A relic's slot has to be from {MinSlot} to {MaxSlot}.");
        if (picks.Count == 0) { why.Add("Choose at least one spell."); return new Plan(0, 0, 0, 0, none, none, why); }
        if (picks.Select(p => p.Spell).Distinct().Count() != picks.Count) why.Add("A spell can be chosen once.");
        int total = 0;
        foreach (var p in picks)
        {
            var (level, _) = StaffMaking.LevelFor(w, maker, p.Spell);
            if (level < 0) { why.Add("You can't cast a spell you chose."); continue; }
            if (level < 1 || level > slot - 1) why.Add($"A spell has to be from the 1st to the {Math.Max(1, slot - 1)}th level.");
            if (p.Uses is < 1 or > MaxUses) why.Add($"A spell can be used {MaxUses} times a day at most.");
            total += Math.Max(1, level) * Math.Max(1, p.Uses);
            if (ItemCreation.SpellRow(w, p.Spell, CasterLevel) < 0) why.Add("A spell you chose can't be put into an item.");
        }
        if (slot is >= MinSlot and <= MaxSlot && total > Budget(slot)) why.Add($"The levels times the uses come to {total}; this slot allows {Budget(slot)}.");

        var props = picks.Select(p => Make(w, p)).ToList();
        decimal market = Math.Max(0, ItemPricing.Price(w, item.BaseItem, item.Properties.Where(p => p.Valid).Concat(props)).Gold
            - ItemPricing.Price(w, item.BaseItem, item.Properties.Where(p => p.Valid)).Gold) / 2m;
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(market, s));
        if (s.NeedFeat)
        {
            if (!RelicMaking.HasSanctify(w, maker)) why.Add("You don't have the feat to make this.");
            if (!CreatureRules.HasFeat(w, maker, ItemCrafting.FeatOf(CraftKind.Wondrous))) why.Add("You don't have the feat to make this kind of item.");
        }
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < ItemCrafting.FeatCasterLevel(CraftKind.Wondrous))
            why.Add($"This needs caster level {ItemCrafting.FeatCasterLevel(CraftKind.Wondrous)}.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = picks.Select(p => new[] { p.Spell }).ToList();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(market, q.Gold, q.Xp, q.Days, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, uint itemId, int slot, IReadOnlyList<Pick> picks)
    {
        var plan = Evaluate(w, maker, itemId, slot, picks);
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
            Item = item.Id, Groups = groups, Props = $"{maker.Deity}|{slot}|" + string.Join(',', picks.Select(p => $"{p.Spell}:{p.Uses}")),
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

    /// <summary>The spells go on the item, which is marked as a relic of her god.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (w.Get<Item>(j.Item) is not { } item) { w.Output?.SendMessage(maker, "The item being enchanted is gone."); return; }
        var f = j.Props.Split('|', 3);
        foreach (var t in f[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var a = t.Split(':');
            item.Properties.Add(Make(w, new Pick(int.Parse(a[0]), int.Parse(a[1]))));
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
