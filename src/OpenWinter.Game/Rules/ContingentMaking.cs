using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Craft Contingent Spell (制作暂效法术; Complete Arcane, the feat on p.77 and "暂效法术" p.?, see 專案資料/k2_audit/製作規則-原書條文.md):
/// a single spell the maker puts into a willing creature, to take effect on that creature when something happens to it. It costs spell level ×
/// caster level × 100 gp (the market price), the maker pays half in gold and 1/25 in experience, plus the spell's own costly components; it takes a
/// day for each 1,000 gp. The feat wants caster level 11. A creature can carry as many as it has hit dice. It is kept by the engine's
/// <see cref="ForkContingency"/> (the creature's locals), so what it does when the condition comes true is that class's. Simplified from the
/// book: the carrier has to be the maker or a follower near the maker when the work begins (the book wants them both there eight hours a day,
/// all the days); a carrier gone when it is done gets nothing and the work is stored on the maker.
/// </summary>
public static class ContingentMaking
{
    public const string FeatLabel = "ZH_CraftContingent";
    public const int MinCasterLevel = 11, GoldPerLevel = 100;
    const float CarrierRange = 10f;

    /// <summary>The conditions the book names and the engine can watch (ForkContingency's numbers), in the order the page lists them.</summary>
    public static readonly (int Condition, string Name)[] Conditions =
    [
        (ForkContingency.HitPointsBelow, "Hit points fall below a share"),
        (ForkContingency.MeleeAttacked, "Hit in melee"),
        (ForkContingency.SpellAimed, "A spell is aimed at it"),
        (ForkContingency.InCombat, "Fighting starts"),
        (ForkContingency.Down, "Knocked down, asleep or dying"),
        (ForkContingency.Grappled, "Grappled"),
        (ForkContingency.Controlled, "Charmed, confused, frightened, dominated, held, dazed or stunned"),
    ];

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    /// <summary>The maker herself and her followers near her: who can carry it.</summary>
    public static List<Creature> Carriers(World w, Creature maker)
    {
        var list = new List<Creature> { maker };
        foreach (var a in Society.AssociateService.AllAssociates(w, maker))
            if (a != maker && a.Area == maker.Area && !a.IsDead && Vector3.Distance(a.Position, maker.Position) <= CarrierRange) list.Add(a);
        return list;
    }

    public static int Carrying(Creature c) => ForkContingency.Tags(c).Count;

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    public static Plan Evaluate(World w, Creature maker, int spell, uint carrierId, int condition, int value)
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
        var q = ItemCrafting.Cost(market, s, cx);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + cg });
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && makerCl < MinCasterLevel) why.Add($"This needs caster level {MinCasterLevel}.");
        if (condition < ForkContingency.HitPointsBelow || condition > ForkContingency.Controlled) why.Add("Choose when it goes off.");
        else if (condition == ForkContingency.HitPointsBelow && value is < 1 or > 99) why.Add("The share of hit points has to be between 1 and 99.");
        if (w.Get(carrierId) is not Creature carrier || !Carriers(w, maker).Contains(carrier)) why.Add("Whoever carries it has to be you or a follower beside you.");
        else if (Carrying(carrier) >= Math.Max(1, carrier.TotalLevel)) why.Add("That creature already carries as many as it has hit dice.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = new List<int[]> { new[] { spell } };
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(market, q.Gold, q.Xp, q.Days, itemCl, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, int spell, uint carrierId, int condition, int value)
    {
        var plan = Evaluate(w, maker, spell, carrierId, condition, value);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        int cls = maker.Classes.Where(c => CreatureRules.IsSpellCaster(w, c.Class)).Select(c => c.Class)
            .FirstOrDefault(c => CreatureRules.SpellLevelForClass(w, c, spell) == StaffMaking.LevelFor(w, maker, spell).Level, -1);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Contingent, Spell = spell, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Props = $"{carrierId}|{condition}|{value}|{cls}|{StaffMaking.LevelFor(w, maker, spell).Level}", Groups = groups,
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

    /// <summary>The spell is stored on the carrier (on the maker when the carrier is gone).</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var f = j.Props.Split('|');
        uint carrierId = uint.TryParse(f[0], out var id) ? id : maker.Id;
        var carrier = w.Get(carrierId) as Creature ?? maker;
        int n = 1;
        while (ForkContingency.Get(w, carrier, $"craft{j.Spell}_{n}") != null) n++;
        var e = new ForkContingency.Entry
        {
            Tag = $"craft{j.Spell}_{n}", Spell = j.Spell, Class = int.Parse(f[3]), SpellLevel = int.Parse(f[4]), CasterLevel = j.CasterLevel,
            Condition = int.Parse(f[1]), Value = int.Parse(f[2]),
        };
        if (!ForkContingency.Store(w, carrier, e, 0f)) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
