using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Sanctify Relic (致崇圣物; Complete Divine and Magic Item Compendium "遗宝", see 專案資料/設計-聖物系统.md §5): a maker who worships a god
/// makes one of that god's relics from fork_relic.2da (the Relic, Name, Deity, Blueprint, Price, MakeSpells, MakeFeat and MaxCount columns). A relic is
/// made at caster level 20 whatever the maker's is; the price is what the book gives for the relic's base effect (the relic's own powers are free);
/// the maker pays half in gold and 1/25 in experience, and it takes a day for each 1,000 gp (the book's "制造花费": 4,500 gp is 2,250 gp, 180 XP, 5 days).
/// Wanted: the feat Sanctify Relic (ZH_SanctifyRelic) and the feat of the relic's kind (MakeFeat: Wondrous, ArmsArmor, Rod, Ring, Staff), the maker's
/// caster level for that feat, the spells the relic is made with (each one at hand), and the god the relic belongs to as her own. The made item is the
/// relic's blueprint, marked with the local OW_RELIC (the relic's code) for the relic interface (接口 568, ApiLevel 289/290). A relic can't be improved for now (ItemEnchanting refuses it; the book's theme check is a later phase).
/// Not done yet: the free design of a relic of one's own.
/// </summary>
public static class RelicMaking
{
    public const string FeatLabel = "ZH_SanctifyRelic", Table = "fork_relic", RelicLocal = "OW_RELIC", DeityLocal = "OW_RELIC_DEITY";

    public sealed record Relic(int Row, string Code, string Name, string Deity, string Blueprint, int Price, int[] Spells, CraftKind Kind, int MaxCount = 5, bool Unavailable = false);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    /// <summary>The relics of the table (none while there is no table).</summary>
    public static List<Relic> All(World w)
    {
        var list = new List<Relic>();
        try { Read(w, list); } catch (Exception) { list.Clear(); }
        return list;
    }

    static void Read(World w, List<Relic> list)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Relic") is not { Length: > 0 } code || t.GetInt(r, "Price", 0) <= 0) continue;
            var spells = t.Get(r, "MakeSpells").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => int.TryParse(x, out var n) ? n : w.Resources.TwoDA("spells").Find("Label", x)).ToArray();
            var kind = Enum.TryParse<CraftKind>(t.Get(r, "MakeFeat"), true, out var k) ? k : CraftKind.Wondrous;
            list.Add(new Relic(r, code, t.Get(r, "Name") is { Length: > 0 } n2 ? n2 : code, t.Get(r, "Deity"), t.Get(r, "Blueprint"), t.GetInt(r, "Price", 0), spells.Where(n => n >= 0).ToArray(), kind, t.GetInt(r, "MaxCount", 5) is > 0 and var mc ? mc : 5, spells.Any(n => n < 0)));
        }
    }

    /// <summary>Does the creature's deity (as the character carries it) match the table's cell (names separated by '|', case and edges ignored)?</summary>
    public static bool Worships(Creature c, string cell) =>
        !string.IsNullOrWhiteSpace(c.Deity) && cell.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(n => string.Equals(n, c.Deity.Trim(), StringComparison.OrdinalIgnoreCase));

    internal static bool HasSanctify(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    /// <summary>What the relic does, in a line or two: the text of its first tier in fork_relicpower (empty when the table or row is missing).</summary>
    public static string Summary(World w, string code)
    {
        try
        {
            var t = w.Resources.TwoDA("fork_relicpower");
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Relic") == code && t.GetInt(r, "Tier", 1) == 1) return t.Get(r, "Text");
        }
        catch (Exception) { }
        return "";
    }

    /// <summary>The base effect line by line: the properties of the relic's blueprint, as the item would show them.</summary>
    public static List<string> BaseLines(World w, string blueprint)
    {
        var list = new List<string>();
        try
        {
            if (w.Items.FromBlueprint(blueprint) is { } item)
                foreach (var p in item.Properties.Where(p => p.Valid))
                    if (Requests.Examine.PropertyText(w, p) is { Length: > 0 } line) list.Add(line);
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    /// <summary>How many of the relic there are in the world: made ones lying about or carried, and ones still being made.</summary>
    public static int InWorld(World w, string code) =>
        w.AllObjects.OfType<Item>().Count(i => !i.IsDestroyed && i.Locals.Strings.GetValueOrDefault(RelicLocal) == code)
        + w.System<ItemCreationJobs>().Jobs.Count(j => j.Kind == (int)CraftKind.Relic && j.Props.Split('|')[0] == code);

    public static Plan Evaluate(World w, Creature maker, string code)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (All(w).FirstOrDefault(r => r.Code == code) is not { } relic) { why.Add("Choose the relic to make."); return new Plan(0, 0, 0, 0, none, none, why); }
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(relic.Price, s));
        if (relic.Unavailable) why.Add("Something it needs isn't in the game yet.");
        if (InWorld(w, code) >= relic.MaxCount) why.Add("There are already as many of this relic as there can be.");
        if (!Worships(maker, relic.Deity)) why.Add("The relic belongs to a god you don't worship.");
        if (s.NeedFeat)
        {
            if (!HasSanctify(w, maker)) why.Add("You don't have the feat to make this.");
            if (!CreatureRules.HasFeat(w, maker, ItemCrafting.FeatOf(relic.Kind))) why.Add("You don't have the feat to make this kind of item.");
        }
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < ItemCrafting.FeatCasterLevel(relic.Kind))
            why.Add($"This needs caster level {ItemCrafting.FeatCasterLevel(relic.Kind)}.");
        if (!w.Resources.Contains(relic.Blueprint, OpenWinter.Aurora.Resources.ResType.Uti)) why.Add("This relic can't be made yet.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = relic.Spells.Select(sp => new[] { sp }).ToList();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(relic.Price, q.Gold, q.Xp, q.Days, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, string code)
    {
        var plan = Evaluate(w, maker, code);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var relic = All(w).First(r => r.Code == code);
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (plan.Groups.Count > 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Relic, CasterLevel = 20, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs,
            Resref = relic.Blueprint, Props = $"{relic.Code}|{relic.Deity}", Groups = plan.Groups.Count > 0 ? groups : "",
        };
        if (plan.Days > 0)
        {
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

    /// <summary>The relic comes into the maker's pack: its blueprint, marked as the relic (and its god) for the relic interface.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        var f = j.Props.Split('|', 2);
        // what the blueprint carries is the relic's base effect (OW_RELIC_BASE, works for those of her god's alignment); the tiers' powers come from fork_relicpower
        foreach (var p in made.Properties.Where(p => p.Tag.Length == 0)) p.Tag = "OW_RELIC_BASE";
        made.Locals.Strings[RelicLocal] = f[0];
        made.Locals.Touch(RelicLocal);
        if (f.Length > 1) { made.Locals.Strings[DeityLocal] = f[1]; made.Locals.Touch(DeityLocal); }
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
