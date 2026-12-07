using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Craft Scepter (制造仪杖; Lost Empires of Faerûn, text in 3R LEoF 专长.txt and 仪杖.txt): a scepter holds one or two spells of up to 7th level
/// with the caster level its maker sets (at least 6), 50 charges at the start; a spell of 1st–4th level takes one charge a use, 5th–7th level two.
/// The price is the dearest spell's level × caster level × 750 gp, and, for a second spell, its level × caster level × 375 gp more; the maker pays
/// half in gold and 1/25 in experience, and the spells' costly components ×50 (divided by the charges a use takes); it takes a day for each 1,000 gp.
/// The feat wants caster level 9 and 4 ranks of Knowledge (history), asked where the module has that skill. Built on the
/// staff blank of <see cref="StaffMaking"/>.
/// </summary>
public static class ScepterMaking
{
    public const string FeatLabel = "ZH_CraftScepter";
    public const int MinFeatCasterLevel = 9, MinScepterCasterLevel = 6, MaxSpellLevel = 7, MaxSpells = 2, Charges = 50;
    const int ChargeOne = 6, ChargeTwo = 5;   // iprp_chargecost rows: 1 charge per use, 2 charges per use

    public static int ChargesPerUse(int level) => level >= 5 ? 2 : 1;

    /// <summary>The spells the maker could put in today: up to 7th level.</summary>
    public static List<StaffMaking.Candidate> Candidates(World w, Creature maker) =>
        StaffMaking.Candidates(w, maker).Where(c => c.Level <= MaxSpellLevel).ToList();

    /// <summary>The dearest spell at level × CL × 750, the other at level × CL × 375 (a level 0 spell counts as a half).</summary>
    public static decimal Market(IEnumerable<int> levels, int casterLevel)
    {
        var l = levels.Select(x => x <= 0 ? 0.5m : x).OrderByDescending(x => x).ToList();
        decimal total = 0;
        for (int i = 0; i < l.Count; i++) total += l[i] * Math.Max(1, casterLevel) * (i == 0 ? 750m : 375m);
        return total;
    }

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    public static StaffMaking.Plan Evaluate(World w, Creature maker, IReadOnlyList<StaffMaking.Pick> picks)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (picks.Count == 0) { why.Add("Choose at least one spell to put in the scepter."); return new StaffMaking.Plan(0, 0, 0, 0, 0, none, none, why); }
        if (picks.Count > MaxSpells) why.Add("A scepter holds two spells at most.");
        if (picks.Select(p => p.Spell).Distinct().Count() != picks.Count) why.Add("A spell can go in a scepter only once.");
        var info = picks.Select(p => (p, L: StaffMaking.LevelFor(w, maker, p.Spell))).ToList();
        if (info.Any(i => i.L.Level < 0)) why.Add("You can't cast one of these spells.");
        if (info.Any(i => i.L.Level > MaxSpellLevel)) why.Add($"A scepter holds spells of level {MaxSpellLevel} at most.");
        int itemCl = Math.Max(MinScepterCasterLevel, info.Max(i => i.L.MinCl));
        decimal market = Market(info.Select(i => Math.Max(0, i.L.Level)), itemCl);
        int compGold = 0, compXp = 0;
        foreach (var (p, l) in info)
        {
            var (g, x) = ItemCreation.Components(w, p.Spell);
            int perUse = ChargesPerUse(l.Level);
            compGold += g * Charges / perUse; compXp += x * Charges / perUse;
        }
        var q = ItemCrafting.Cost(market, s, compXp);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + compGold });
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        int history = w.Resources.TwoDA("skills").Find("Label", "KnowHistory");
        if (s.NeedFeat && history >= 0 && CreatureRules.SkillRankBase(maker, history) < 4) why.Add("This needs 4 ranks of Knowledge (history).");
        if (s.NeedCasterLevel)
        {
            if (makerCl < MinFeatCasterLevel) why.Add($"This needs caster level {MinFeatCasterLevel}.");
            if (makerCl < itemCl) why.Add($"The scepter would need caster level {itemCl}.");
        }
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = picks.Select(p => new[] { p.Spell }).ToList();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell the scepter needs isn't at hand.");
        return new StaffMaking.Plan(market, q.Gold, q.Xp, q.Days, itemCl, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, IReadOnlyList<StaffMaking.Pick> picks)
    {
        var plan = Evaluate(w, maker, picks);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the scepter needs isn't at hand."); return false; }
        var props = string.Join(';', picks.Select(p =>
            $"{ItemCreation.SpellRow(w, p.Spell, plan.CasterLevel)}:{(ChargesPerUse(StaffMaking.LevelFor(w, maker, p.Spell).Level) == 2 ? ChargeTwo : ChargeOne)}"));
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Scepter, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Resref = StaffMaking.Blueprint, Props = props, Groups = groups,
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

    /// <summary>The scepter appears in the maker's pack with its spells and 50 charges (the staff blank, named Scepter).</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.Clear();
        made.Name = new OpenWinter.Aurora.Formats.LocString("Scepter");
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
