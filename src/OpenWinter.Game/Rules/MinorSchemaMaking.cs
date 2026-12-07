using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Etch Schema (刻印法纹; Magic of Eberron p.? feat text and ch.5 "次级法纹"): a minor schema holds one spell of up to 6th level and lets whoever
/// reads it let the spell off once a day. A spell with a costly material, a costly focus or an experience component can't go in. The base price is the
/// spell's level × the schema's caster level × 400 gp; the maker pays half in gold and 1/25 in experience, and it takes a day for each 1,000 gp.
/// The feat wants caster level 10. The reading limits (the spell on the reader's class list, the Spellcraft check DC 20 + level) are the engine's (接口 585, ApiLevel 296: it works on OW_SCHEMA = the spell level, set here). Not done: the major schemas of the artificer are their own system. Made on the wand shell, one use a day.
/// </summary>
public static class MinorSchemaMaking
{
    public const string FeatLabel = "ZH_EtchSchema";
    public const int MinCasterLevel = 10, MaxSpellLevel = 6, GoldPerLevel = 400, UsesPerDayValue = 8;   // iprp_chargecost row 8 = 1 use a day

    public static List<StaffMaking.Candidate> Candidates(World w, Creature maker) =>
        StaffMaking.Candidates(w, maker).Where(c => c.Level <= MaxSpellLevel && ItemCreation.Components(w, c.Spell) == (0, 0)).ToList();

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    public static StaffMaking.Plan Evaluate(World w, Creature maker, int spell)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (spell < 0) { why.Add("Choose the spell to etch."); return new StaffMaking.Plan(0, 0, 0, 0, 0, none, none, why); }
        var (level, minCl) = StaffMaking.LevelFor(w, maker, spell);
        if (level < 0) { why.Add("You can't cast this spell."); return new StaffMaking.Plan(0, 0, 0, 0, 0, none, none, why); }
        int itemCl = Math.Max(1, minCl);
        decimal market = (level <= 0 ? 0.5m : level) * itemCl * GoldPerLevel;
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(market, s));
        int makerCl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && makerCl < MinCasterLevel) why.Add($"This needs caster level {MinCasterLevel}.");
        if (level > MaxSpellLevel) why.Add($"A schema holds a spell of level {MaxSpellLevel} at most.");
        if (ItemCreation.Components(w, spell) != (0, 0)) why.Add("A spell with a costly component can't go in a schema.");
        if (ItemCreation.SpellRow(w, spell, itemCl) < 0) why.Add("This spell can't be put into that item.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var groups = new List<int[]> { new[] { spell } };
        var missing = groups.Where(g => !w.System<ItemCreationJobs>().CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new StaffMaking.Plan(market, q.Gold, q.Xp, q.Days, itemCl, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, int spell)
    {
        var plan = Evaluate(w, maker, spell);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.MinorSchema, Spell = spell, SpellRow = ItemCreation.SpellRow(w, spell, plan.CasterLevel),
            CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs, Groups = groups,
            Resref = ItemCreation.Product(w, CraftKind.Wand),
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

    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
        made.Properties.Add(new ItemProperty
        {
            Type = ItemRules.PropCastSpell, SubType = j.SpellRow, CostTable = 3, CostTableValue = UsesPerDayValue, OnItem = true, CasterLevel = j.CasterLevel,
        });
        made.Charges = 0;
        // 接口 585 (ApiLevel 296): the engine's reading limit (a spell on her list, a Spellcraft check of DC 20 + level) works on items with OW_SCHEMA = the spell's level
        made.Locals.Ints["OW_SCHEMA"] = Math.Max(0, StaffMaking.LevelFor(w, maker, j.Spell).Level);
        made.Locals.Touch("OW_SCHEMA");
        made.Name = new OpenWinter.Aurora.Formats.LocString($"Minor schema: {ItemCreation.SpellName(w, j.Spell)}");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
