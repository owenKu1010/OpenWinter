using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making a construct (Craft Construct; MM 3.5 pp.318-326 golems): a golem is made like a magic item: its trade price sets
/// the days (1 per 1000 gp), the maker pays the cost the book lists (gold, and XP of the price less the body's materials) and
/// needs the caster level and the spells the golem lists (each cast on each day, like the other items). The body is put
/// together with a skill check (take 10 counts). The made golem takes the maker's orders as a henchman. The book's table is
/// <see cref="Table"/>; a spell the game doesn't have is left out of the prerequisites and said so in the plan.
/// </summary>
public static class ConstructMaking
{
    /// <summary>One construct: price, gold and XP the maker pays (the book's own figures), caster level, spells by name, the skill (-1: none in this game) and its DC.</summary>
    public sealed record Kind(string Key, string Name, string Blueprint, int Price, int Gold, int Xp, int CasterLevel, string[] Spells, int[] Skills, int SkillDc, int Appearance = -1, int Hp = 0);

    // CraftArmor 25, CraftWeapon 26, Heal 4; clay and stone golems want Craft (sculpting 61, pottery 62, stonemasonry 63: skills.2da rows B added, request 398; the best one counts; before a 507 with those rows nobody can make them).
    public static readonly Kind[] Table =
    [
        new("flesh", "Flesh golem", "nw_golflesh", 20000, 10500, 780, 8, ["animatedead", "bullsstrength", "geas", "limitedwish"], [4], 13),
        new("clay", "Clay golem", "nw_golclay", 40000, 21500, 1540, 11, ["animateobject", "commune", "resurrection"], [62, 61], 15),
        new("stone", "Stone golem", "nw_golstone", 90000, 50000, 3400, 14, ["antimagic", "geas", "slow", "symbolofstuning"], [63, 61], 17),
        // MM 3.5 (3R book): the shield guardian and the greater stone golem are made on their own blueprints (the stone golem's when the module lacks them) with their own
        // look and hit points. Discern Location and Shield Other are the book's "感知位置" and "护卫他人".
        new("shield", "Shield guardian", "zh_shieldguard", 120000, 65000, 4600, 15, ["limitedwish", "discernlocation", "shieldother"], [25, 26], 16, 90, 112),
        new("greaterstone", "Greater stone golem", "prc_con_ston_40", 196000, 105000, 7640, 14, ["antimagic", "geas", "slow", "symbolofstuning"], [63, 61], 17, -1, 271),
        new("iron", "Iron golem", "nw_goliron", 150000, 80000, 5600, 16, ["cloudkill", "geas", "limitedwish", "polymorphany"], [25, 26], 20),
    ];

    public static Kind? Find(string key) => Table.FirstOrDefault(k => k.Key == key);

    static readonly Dictionary<string, int> Fixed = new() { ["geas"] = 20236, ["commune"] = 20237, ["polymorphany"] = 20238 };

    /// <summary>The game's spell for a book name: the first spells.2da row whose label (lower case, no punctuation) starts with it, or -1.</summary>
    public static int SpellNamed(World w, string name)
    {
        var t = w.Resources.TwoDA("spells");
        // rows P gave for the spells the 507 gets (request 398); used when the table has them
        if (Fixed.TryGetValue(name, out int fixedRow) && fixedRow < t.RowCount && !t.IsEmpty(fixedRow, "Name")) return fixedRow;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.IsEmpty(r, "Name")) continue;
            string label = new string(t.Get(r, "Label").Where(char.IsLetter).ToArray()).ToLowerInvariant();
            if (label.StartsWith(name)) return r;
        }
        return -1;
    }

    public sealed record Plan(Kind Kind, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Left, List<string> Problems);

    public static Plan Evaluate(World w, Creature maker, Kind k)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        int gold = k.Gold * s.GoldPercent / 50, xp = s.SpendXp ? k.Xp : 0, days = s.TakesTime ? Math.Max(1, k.Price / 1000) : 0;
        var left = new List<string>();
        var groups = new List<int[]>();
        foreach (var name in k.Spells)
        {
            int sp = SpellNamed(w, name);
            if (sp < 0) left.Add(name); else groups.Add([sp]);
        }
        var jobs = w.System<ItemCreationJobs>();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (s.NeedFeat)
        {
            bool feat = CreatureRules.HasFeat(w, maker, ItemCrafting.FeatCraftConstruct)
                && CreatureRules.HasFeat(w, maker, ItemCrafting.FeatArmsArmor) && CreatureRules.HasFeat(w, maker, ItemCrafting.FeatWondrous);
            if (!feat) why.Add("Craft Construct needs Craft Magic Arms and Armor and Craft Wondrous Item.");
        }
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < k.CasterLevel) why.Add($"This needs caster level {k.CasterLevel}.");
        if (k.Skills.Length > 0 && k.Skills.Max(sk => CreatureRules.SkillRank(w, maker, sk)) + 10 < k.SkillDc)
            why.Add($"Putting the body together needs a skill check of {k.SkillDc} (taking ten counts).");
        if (maker.Gold < gold) why.Add($"You need {gold} gold.");
        if (xp > 0 && maker.Experience - xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {xp} XP.");
        if (missing.Count > 0) why.Add("A spell the construct needs isn't at hand.");
        return new Plan(k, gold, xp, days, groups, missing, left, why);
    }

    public static bool Begin(World w, Creature maker, Kind k)
    {
        var plan = Evaluate(w, maker, k);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        string groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the construct needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Construct, CasterLevel = k.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Resref = k.Blueprint, Groups = groups, Props = k.Key,
        };
        if (plan.Days > 0)
        {
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
        }
        return true;
    }

    public const string AmuletBlueprint = "nw_it_mneck001", GolemLocal = "OW_SG_GOLEM", AmuletLocal = "OW_SG_AMULET";

    /// <summary>
    /// The shield guardian is made together with its amulet (MM 3.5): whoever wears it is the guardian's master. The amulet and the golem
    /// point at each other (local ints <see cref="GolemLocal"/> on the amulet, <see cref="AmuletLocal"/> on the golem); the engine side
    /// (find the master, guard, shield other, spell storing) is request 431.
    /// </summary>
    static void BindAmulet(World w, Creature maker, Creature golem)
    {
        var amulet = w.Inventory.CreateOn(AmuletBlueprint, maker, 1, "");
        if (amulet == null) { w.Output?.SendMessage(maker, "The amulet could not be made."); return; }
        amulet.Properties.Clear();
        amulet.Name = new OpenWinter.Aurora.Formats.LocString("Shield guardian amulet");
        amulet.Locals.Ints[GolemLocal] = (int)golem.Id;
        amulet.Locals.Touch(GolemLocal);
        golem.Locals.Ints[AmuletLocal] = (int)amulet.Id;
        golem.Locals.Touch(AmuletLocal);
    }

    /// <summary>The golem stands beside its maker and takes her orders (a henchman, when she has room for one).</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (maker.Area is not { } area) { w.Output?.SendMessage(maker, "The construct is ready, but you have to be in an area to wake it."); return; }
        var pos = maker.Position + new System.Numerics.Vector3(1.5f, 0, 0);
        // the kind's own blueprint, or the stone golem's when the module doesn't have it
        var spawned = Scripting.Functions.ObjectFunctions.Spawn(w, 1, j.Resref, area, pos, 0f)
            ?? Scripting.Functions.ObjectFunctions.Spawn(w, 1, "nw_golstone", area, pos, 0f);
        if (spawned is not Creature golem)
        {
            w.Output?.SendMessage(maker, "The item could not be finished.");
            return;
        }
        if (Find(j.Props) is { } kind)
        {
            if (kind.Appearance >= 0) { golem.AppearanceType = kind.Appearance; golem.Size = CreatureRules.AppearanceSize(w, kind.Appearance) + golem.SizeShift; }
            if (kind.Hp > 0) golem.MaxHitPoints = golem.CurrentHitPoints = kind.Hp;
        }
        if (j.Props == "shield") BindAmulet(w, maker, golem);
        if (AssociateService.Count(w, maker, AssociateService.Henchman) < SocietyService.Of(w).MaxHenchmen)
            AssociateService.Add(w, maker, golem, AssociateService.Henchman);
        else w.Output?.SendMessage(maker, "You have no room for another henchman: the construct stands free.");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
