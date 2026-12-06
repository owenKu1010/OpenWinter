using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making a staff (法杖, Craft Staff; DMG 3.5 p.287 and the "制造法杖" text): a magic staff holds any number of spells of any
/// level; its price is 375 × spell level × caster level for the dearest, 75% of that for the next, half for the others; its
/// caster level is the same for all and at least 8. A spell can be put in at half cost (every use then takes 2 of the 50
/// charges). The maker pays half the price in gold (plus 300 gp for the masterwork staff itself), 1/25 of it in XP, and the
/// spells' own costly components ×50 divided by the charges a use takes. Every spell must be prepared (known, for a
/// spontaneous caster) and is spent on each day of the work like the other items' prerequisites. See 設計-W005-打造.md.
/// </summary>
public static class StaffMaking
{
    public const int StaffBase = 45, MinStaffCasterLevel = 8, MasterworkGold = 300, Charges = 50;
    /// <summary>The blank staff the made one is built on (its own spell properties are taken off).</summary>
    public const string Blueprint = "nw_wmgst002";
    const int ChargeOne = 6, ChargeTwo = 5;   // iprp_chargecost rows: 1 charge per use, 2 charges per use

    public readonly record struct Pick(int Spell, bool Half);

    /// <summary>A spell the maker can put in today (prepared, or known by a spontaneous caster), with its level for her and the lowest caster level that casts it.</summary>
    public sealed record Candidate(int Spell, int Level, int MinCasterLevel);

    public static List<Candidate> Candidates(World w, Creature maker)
    {
        var jobs = w.System<ItemCreationJobs>();
        var spells = w.Resources.TwoDA("spells");
        var list = new List<Candidate>();
        for (int s = 0; s < spells.RowCount; s++)
        {
            if (spells.IsEmpty(s, "Name") || !jobs.CanCast(maker, s)) continue;
            var (level, minCl) = LevelFor(w, maker, s);
            if (level < 0) continue;
            list.Add(new Candidate(s, level, minCl));
        }
        return list;
    }

    /// <summary>The spell's level and lowest caster level for the maker's own classes (the best of them), or -1.</summary>
    public static (int Level, int MinCl) LevelFor(World w, Creature maker, int spell)
    {
        int best = -1, minCl = int.MaxValue;
        foreach (var c in maker.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, c.Class)) continue;
            int level = CreatureRules.SpellLevelForClass(w, c.Class, spell);
            if (level < 0) continue;
            if (best < 0 || level < best) best = level;
            minCl = Math.Min(minCl, ItemCrafting.MinCasterLevel(w, c.Class, level));
        }
        return (best, minCl == int.MaxValue ? 1 : minCl);
    }

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    /// <summary>Market price of a staff: the dearest spell in full, the next at 75%, the others at half; a spell at half cost is paid at half.</summary>
    public static decimal Market(IEnumerable<(int Level, bool Half)> spells, int casterLevel)
    {
        var costs = spells.Select(s => 375m * (s.Level <= 0 ? 0.5m : s.Level) * Math.Max(1, casterLevel) * (s.Half ? 0.5m : 1m)).OrderByDescending(x => x).ToList();
        decimal total = 0;
        for (int i = 0; i < costs.Count; i++) total += costs[i] * (i == 0 ? 1m : i == 1 ? 0.75m : 0.5m);
        return total;
    }

    public static Plan Evaluate(World w, Creature maker, IReadOnlyList<Pick> picks)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (picks.Count == 0) { why.Add("Choose at least one spell to put in the staff."); return new Plan(0, 0, 0, 0, 0, none, none, why); }
        if (picks.Select(p => p.Spell).Distinct().Count() != picks.Count) why.Add("A spell can go in a staff only once.");
        var info = picks.Select(p => (p, LevelFor(w, maker, p.Spell))).ToList();
        if (info.Any(i => i.Item2.Level < 0)) why.Add("You can't cast one of these spells.");
        int itemCl = Math.Max(MinStaffCasterLevel, info.Count == 0 ? 0 : info.Max(i => i.Item2.MinCl));
        decimal market = Market(info.Select(i => (Math.Max(0, i.Item2.Level), i.p.Half)), itemCl);
        int compGold = 0, compXp = 0;
        foreach (var (p, _) in info)
        {
            var (g, x) = ItemCreation.Components(w, p.Spell);
            int perUse = p.Half ? 2 : 1;
            compGold += g * 50 / perUse; compXp += x * 50 / perUse;
        }
        var q = ItemCrafting.Cost(market, s, compXp);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + MasterworkGold + compGold });
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !CreatureRules.HasFeat(w, maker, ItemCrafting.FeatStaff)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel)
        {
            if (makerCl < ItemCrafting.FeatCasterLevel(CraftKind.Staff)) why.Add($"This needs caster level {ItemCrafting.FeatCasterLevel(CraftKind.Staff)}.");
            if (makerCl < itemCl) why.Add($"The staff would need caster level {itemCl}.");
        }
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = picks.Select(p => new[] { p.Spell }).ToList();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell the staff needs isn't at hand.");
        return new Plan(market, q.Gold, q.Xp, q.Days, itemCl, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, IReadOnlyList<Pick> picks)
    {
        var plan = Evaluate(w, maker, picks);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the staff needs isn't at hand."); return false; }
        var props = string.Join(';', picks.Select(p => $"{ItemCreation.SpellRow(w, p.Spell, plan.CasterLevel)}:{(p.Half ? ChargeTwo : ChargeOne)}"));
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Staff, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Resref = Blueprint, Props = props, Groups = groups,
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

    /// <summary>The staff appears in the maker's pack with its spells and 50 charges.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.Clear();   // the blank staff's own powers (it is a staff of something) are not part of this one
        var baseName = w.Resources.TwoDA("baseitems").GetInt(StaffBase, "Name", -1);
        if (baseName >= 0) made.Name = new OpenWinter.Aurora.Formats.LocString(w.Resources.TlkString(unchecked((uint)baseName)));
        foreach (var part in j.Props.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(':');
            made.Properties.Add(new ItemProperty
            {
                Type = ItemRules.PropCastSpell, SubType = int.Parse(f[0]), CostTable = 3, CostTableValue = int.Parse(f[1]),
                OnItem = true, CasterLevel = j.CasterLevel,
            });
        }
        made.Charges = Charges;
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
