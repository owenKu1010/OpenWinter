using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A lich's phylactery (命匣; Monster Manual, Lich; Libris Mortis): a magic item the maker makes with Craft Wondrous Item at caster level 11 or more.
/// The book gives the cost outright: 120,000 gp and 4,800 XP (the gold is the whole cost, not half of a price). The phylactery's caster level is the
/// maker's. Tiny, 40 hit points, hardness 20, break DC 40 (the item's own blueprint; here only the local is set). The finished item carries
/// <c>OW_PHYLACTERY</c> (ConstructMaking.PhylacteryLocal) so the grisgol maker and the lich rules read it. Time: a day for each 1,000 gp of the gold. Made on the wand shell
/// (no spell) when the module has no zh_phylactery blueprint, named Lich's phylactery.
/// </summary>
public static class PhylacteryMaking
{
    public const int MinCasterLevel = 11, GoldCost = 120000, XpCost = 4800;
    /// <summary>Q's blueprint: the phylactery's own look, 40 hit points, hardness 20; the wand shell stands in when the module has none.</summary>
    public const string Blueprint = "zh_phylactery";
    public const string CasterLevelLocal = "OW_PHYLACTERY_CL";

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<string> Problems);

    public static Plan Evaluate(World w, Creature maker)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var q = ItemCrafting.ForMaker(w, maker, new ItemCrafting.Quote(GoldCost, GoldCost, s.SpendXp ? XpCost : 0, s.TakesTime ? GoldCost / 1000 : 0));
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !CreatureRules.HasFeat(w, maker, ItemCrafting.FeatWondrous)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && makerCl < MinCasterLevel) why.Add($"This needs caster level {MinCasterLevel}.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        return new Plan(GoldCost, q.Gold, q.Xp, q.Days, Math.Max(1, makerCl), why);
    }

    public static bool Begin(World w, Creature maker)
    {
        var plan = Evaluate(w, maker);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Phylactery, Spell = -1, SpellRow = -1, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Groups = "", Resref = w.Resources.Contains(Blueprint, OpenWinter.Aurora.Resources.ResType.Uti) ? Blueprint : ItemCreation.Product(w, CraftKind.Wand),
        };
        var jobs = w.System<ItemCreationJobs>();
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

    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        if (j.Resref != Blueprint) made.Properties.Clear();
        made.Charges = 0;
        made.Locals.Ints[ConstructMaking.PhylacteryLocal] = 1;
        made.Locals.Touch(ConstructMaking.PhylacteryLocal);
        made.Locals.Ints[CasterLevelLocal] = j.CasterLevel;
        made.Locals.Touch(CasterLevelLocal);
        made.Name = new LocString("Lich's phylactery");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
