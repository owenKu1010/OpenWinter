using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Craft Skull Talisman (制作头骨护符; Frostburn p.112, text in 3R 霜燃之书 专长.txt and 奇物.txt): a spell that aims at a creature, put into a
/// rune-covered skull; whoever breaks the skull is the target (like drinking a potion), once. Price is spell level × caster level × 100 gp; the maker
/// pays half in gold and 1/25 in experience, plus the spell's costly components; it takes a day. The feat wants caster level 6. A small skull holds a
/// spell up to 3rd level, a medium one up to 6th, a large one up to 9th. Simplified: the book wants a real skull of a Small or larger creature in
/// hand; the game has no such item, so the maker only chooses the size. The finished item is made on the potion shell (a single use, drunk to break),
/// named Skull talisman.
/// </summary>
public static class SkullTalismanMaking
{
    public const string FeatLabel = "ZH_CraftSkullTalisman";
    public const int MinCasterLevel = 6, GoldPerLevel = 100;

    /// <summary>The sizes of skull and the highest spell level each holds.</summary>
    public static readonly (int Size, string Name, int MaxLevel)[] Skulls = [(1, "Small skull", 3), (2, "Medium skull", 6), (3, "Large skull", 9)];

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    /// <summary>The spells the maker could put in: the ones she has ready that aim at a creature.</summary>
    public static List<StaffMaking.Candidate> Candidates(World w, Creature maker) =>
        StaffMaking.Candidates(w, maker).Where(c => Combat.KensaiRules.AimsAtCreatures(w, c.Spell)).ToList();

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    public static Plan Evaluate(World w, Creature maker, int spell, int size)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (spell < 0) { why.Add("Choose the spell to store."); return new Plan(0, 0, 0, 0, 0, none, none, why); }
        var (level, minCl) = StaffMaking.LevelFor(w, maker, spell);
        if (level < 0) { why.Add("You can't cast this spell."); return new Plan(0, 0, 0, 0, 0, none, none, why); }
        int itemCl = Math.Max(1, minCl);
        decimal market = (level <= 0 ? 0.5m : level) * itemCl * GoldPerLevel;
        var (cg, cx) = ItemCreation.Components(w, spell);
        var q = ItemCrafting.Cost(market, s, cx, oneDay: true);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + cg });
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && makerCl < MinCasterLevel) why.Add($"This needs caster level {MinCasterLevel}.");
        if (!Combat.KensaiRules.AimsAtCreatures(w, spell)) why.Add("Only a spell that aims at a creature can go in a skull.");
        var skull = Skulls.FirstOrDefault(k => k.Size == size);
        if (skull.Size == 0) why.Add("Choose the size of the skull.");
        else if (level > skull.MaxLevel) why.Add($"A skull this size holds a spell of level {skull.MaxLevel} at most.");
        if (ItemCreation.SpellRow(w, spell, itemCl) < 0) why.Add("This spell can't be put into that item.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = new List<int[]> { new[] { spell } };
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(market, q.Gold, q.Xp, q.Days, itemCl, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, int spell, int size)
    {
        var plan = Evaluate(w, maker, spell, size);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.SkullTalisman, Spell = spell, SpellRow = ItemCreation.SpellRow(w, spell, plan.CasterLevel),
            CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs, Props = size.ToString(), Groups = groups,
            Resref = ItemCreation.Product(w, CraftKind.Potion),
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

    /// <summary>The skull talisman comes into the maker's pack: the potion shell with the spell as its one use, named for the skull.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
        made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = j.SpellRow, CostTable = 3, CostTableValue = ItemCreation.UseValue(CraftKind.Potion), OnItem = true });
        int size = int.TryParse(j.Props, out var n) ? n : 1;
        string skull = Skulls.FirstOrDefault(k => k.Size == size, Skulls[0]).Name;
        made.Name = new LocString($"{skull} talisman: {ItemCreation.SpellName(w, j.Spell)}");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
