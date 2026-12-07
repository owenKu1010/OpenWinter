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
    // skills.2da rows added by B (skill_port): Craft (alchemy, basketweaving, weaving, bookbinding), Knowledge (the planes), Use Rope.
    public const int SkillAlchemy = 64, SkillBasketweaving = 65, SkillWeaving = 66, SkillBookbinding = 67, SkillPlanes = 58, SkillUseRope = 43;

    public sealed record Kind(string Key, string Name, string Blueprint, int Price, int Gold, int Xp, int CasterLevel, string[] Spells, int[] Skills, int SkillDc, int Appearance = -1, int Hp = 0, int ExtraGold = 2500, int ExtraXp = 200, int LargerGold = 25000, int LargerXp = 2000, int MaxExtra = 20, bool NeedsBlueprint = false, int Align = 0, string Plane = "", int Count = 1, bool Psionic = false);

    public const string PsionicFeatLabel = "ZH_CraftPsionicConstruct";

    // CraftArmor 25, CraftWeapon 26, Heal 4; clay and stone golems want Craft (sculpting 61, pottery 62, stonemasonry 63: skills.2da rows B added, request 398; the best one counts; before a 507 with those rows nobody can make them).
    public static readonly Kind[] Table =
    [
        new("flesh", "Flesh golem", "nw_golflesh", 20000, 10500, 780, 8, ["animatedead", "bullsstrength", "geas", "limitedwish"], [4], 13),
        new("clay", "Clay golem", "nw_golclay", 40000, 21500, 1540, 11, ["animateobject", "commune", "resurrection"], [62, 61], 15),
        new("stone", "Stone golem", "nw_golstone", 90000, 50000, 3400, 14, ["antimagic", "geas", "slow", "symbolofstuning"], [63, 61], 17),
        // MM 3.5 (3R book): the shield guardian and the greater stone golem are made on their own blueprints (the stone golem's when the module lacks them) with their own
        // look and hit points. Discern Location and Shield Other are the book's "感知位置" and "护卫他人".
        new("shield", "Shield guardian", "zh_shieldguard", 120000, 65000, 4600, 15, ["limitedwish", "discernlocation", "shield", "shieldother"], [25, 26], 16, 90, 112),
        new("greaterstone", "Greater stone golem", "prc_con_ston_40", 196000, 105000, 7640, 14, ["antimagic", "geas", "slow", "symbolofstuning"], [63, 61], 17, -1, 271),
        // The homunculus (魔造仆役, MM p.153-ish; the "construct servant"): an evolved one has 3-6 HD, each HD over the second costs 2,000 gp more
        // and no XP, and it can't be made larger. Its blueprint comes from Q (zh_homunculus); without it the work is refused.
        new("homunculus", "Homunculus", "zh_homunculus", 2000, 1050, 78, 4, ["arcaneeye", "mirrorimage", "mending"], [61, 62], 12, -1, 11, 2000, 0, 0, 0, 4, true),
        // MM3 (3R book) golems, each made on a blueprint of its own (from Q, zh_golem_*); without it the work is refused. Evil (gloom) and good (prismatic) makers and the plane of shadow are
        // asked for; the Craft skills the game doesn't have (alchemy, basketweaving, weaving, bookbinding) and Knowledge (the planes) wait for rows in skills.2da (B).
        new("alchemical", "Alchemical golem", "zh_golem_alchem", 70000, 36000, 2720, 14, ["geas", "limitedwish", "poison", "polymorphany"], [SkillAlchemy], 20, -1, 0, 2500, 200, 25000, 2000, 20, true),
        new("gloom", "Gloom golem", "zh_golem_gloom", 40000, 25000, 1200, 11, ["crushingdespair", "limitedwish", "planarbinding", "polymorphany"], [SkillPlanes], 21, -1, 0, 2500, 200, 25000, 2000, 20, true, -1),
        new("mud", "Mud golem", "zh_golem_mud", 65000, 33000, 2560, 14, ["geas", "limitedwish", "polymorphany", "transmuterocktomud"], [62, 61], 15, -1, 0, 2500, 200, 25000, 2000, 20, true),
        new("hangman", "Hangman golem", "zh_golem_hangman", 144000, 72625, 5710, 16, ["animaterope", "geas", "limitedwish", "polymorphany"], [SkillBasketweaving], 20, -1, 0, 2500, 200, 25000, 2000, 20, true),
        new("prismatic", "Prismatic golem", "zh_golem_prismat", 250000, 150000, 8000, 17, ["greaterplanarbinding", "polymorphany", "prismaticsphere", "wish"], [SkillPlanes], 22, -1, 0, 2500, 200, 25000, 2000, 20, true, 1),
        new("shadestell", "Shadestell golem", "zh_golem_shadest", 130000, 70000, 4800, 17, ["energydrain", "geas", "limitedwish", "polymorphany", "shadowevocation"], [25], 30, -1, 0, 2500, 200, 25000, 2000, 20, true, 0, "shadow"),
        new("web", "Web golem", "zh_golem_web", 65000, 33000, 2560, 14, ["geas", "limitedwish", "poison", "polymorphany", "spiderclimb", "web"], [SkillWeaving], 20, -1, 0, 2500, 200, 25000, 2000, 20, true),
        // The grisgol (MM3, lich-powered; the book's "卷匣魔像"): carries ten spells, one of each level 0-9, chosen by its maker; each is a prerequisite cast every day of
        // the work, and a costly spell is paid fifty times over. It needs a lich's phylactery (an item with the local OW_PHYLACTERY = 1; spent). Skill: bookbinding (waits for B).
        new("grisgol", "Grisgol", "zh_golem_grisgol", 210000, 110000, 8000, 19, ["controlundead", "geas", "illusoryscript", "insanity", "limitedwish", "mending", "polymorphany"], [SkillBookbinding], 25, -1, 0, 2500, 200, 0, 0, 0, true),
        new("iron", "Iron golem", "nw_goliron", 150000, 80000, 5600, 16, ["cloudkill", "geas", "limitedwish", "polymorphany"], [25, 26], 20),
        .. BookConstructs,
    ];

    // The constructs of the other books of the 3R set (MM3, MM4, MM5, City of Splendors, Libris Mortis, Book of Dragons, Eberron...), each made on a blueprint of its own
    // from Q ("zh_con_*"; none, no work). Figures are the books' own (see 專案資料/k2_audit/構裝-*.md). A spell the module lacks keeps the work listed but refused, as for the others; Craft skills the
    // game has no row for (woodworking, leatherworking, blacksmithing...) are not asked. Skills: 61 sculpting, 62 pottery, 63 stonemasonry, 25 Craft Armor, 26 Craft Weapon, 4 Heal.
    static Kind B(string key, string name, string blueprint, int price, int gold, int xp, int cl, string[] spells, int[] skills, int dc, int extraGold = 0, int maxExtra = 0, int count = 1)
        => new(key, name, blueprint, price, gold, xp, cl, spells, skills, dc, -1, 0, extraGold, 0, 0, 0, maxExtra, true, 0, "", count);

    static Kind[] BookConstructs =>
    [
        B("topiary_m", "Topiary guardian (medium)", "zh_con_topiary_m", 20000, 10800, 800, 13, ["awaken", "geas", "limitedwish"], [], 25),
        B("topiary_l", "Topiary guardian (large)", "zh_con_topiary_l", 60000, 32400, 2400, 13, ["awaken", "geas", "limitedwish"], [], 25),
        B("topiary_h", "Topiary guardian (huge)", "zh_con_topiary_h", 115000, 62100, 4600, 13, ["awaken", "geas", "limitedwish"], [], 25),
        B("clocksteed", "Clockwork steed", "zh_con_cl_steed", 2150, 1150, 80, 4, ["animateobject", "mount"], [25, 26], 18),
        B("clockpony", "Clockwork pony", "zh_con_cl_pony", 2150, 1150, 80, 4, ["animateobject", "mount"], [25, 26], 18),
        B("clocktinker", "Clockwork tinker", "zh_con_clocktink", 2500, 1250, 68, 5, ["mending", "repairlightdamage"], [25, 26], 15, 2000, 3),
        B("clockroach", "Clockwork roach", "zh_con_cl_roach", 2150, 1075, 80, 4, ["arcaneeye", "melfsacidarrow", "sending"], [25, 26], 14, 2000, 3),
        B("magmacore", "Magmacore golem", "zh_con_magmacore", 35000, 19650, 1400, 9, ["animateobject", "commune", "lesserplanarbinding"], [61], 10),
        B("soulbreaker", "Soulbreaker (a set of three)", "zh_con_soulbreak", 70000, 41000, 2800, 9, ["animateobject", "lesserplanarbinding", "shatter"], [25], 15, 0, 0, 3),
        B("scouringpillar", "Scouring pillar", "zh_con_scourpil", 105000, 52500, 3000, 18, ["creepingdoom", "animateplants"], [], 25, 250, 10),
        B("siege", "Siege golem", "zh_con_siege", 100000, 56000, 4000, 14, ["fabricate", "geas", "limitedwish"], [], 15),
        B("gravedirt", "Grave dirt golem", "zh_con_gravedirt", 36500, 18250, 1400, 11, ["animateobject", "commune", "resurrection"], [61], 15),
        B("cadaver", "Cadaver golem", "zh_con_cadaver", 30000, 15750, 1170, 12, ["bullsstrength", "animatedead", "geas", "limitedwish"], [4], 16),
        B("serpentflesh", "Serpentflesh golem", "zh_con_serpflesh", 20000, 10500, 780, 8, ["animatedead", "bullsstrength", "geas", "limitedwish"], [4], 13),
        B("dragonbone", "Dragonbone golem", "zh_con_dragbone", 115000, 60000, 4400, 13, ["animatedead", "scare", "geas"], [4], 20),
        B("drakestone", "Drakestone golem", "zh_con_drakestn", 175000, 95000, 6400, 16, ["animateobject", "antimagic", "fleshtostone", "geas"], [63, 61], 25),
        B("ironwyrm", "Ironwyrm golem", "zh_con_ironwyrm", 225000, 125000, 8000, 18, ["animateobject", "antimagic", "geas", "incendiarycloud", "limitedwish"], [25, 26], 30),
        B("coral", "Coral golem", "zh_con_coral", 124000, 78000, 4960, 14, ["geas", "regenerate", "symbolofstuning"], [61], 24),
        B("crawlingclaw", "Crawling claw swarm", "zh_con_crawlclw", 18000, 9250, 710, 7, ["animatedead", "catsgrace", "lessergeas"], [], 0),
        B("alchbeetle", "Alchemy beetle", "zh_con_alchbeet", 7000, 4000, 240, 5, ["fireball"], [], 15),
        B("shadowspy", "Shadow spy", "zh_con_shadowspy", 22000, 11000, 840, 7, ["shadowconjuration", "speakwithdead"], [SkillAlchemy], 15),
        B("sparkguard", "Spark guardian", "zh_con_sparkgrd", 10000, 7000, 400, 7, ["lightningbolt", "locatecreature", "minorcreation"], [], 16),
        B("gauntletguard", "Gauntlet guardian", "zh_con_gauntgrd", 20000, 11500, 800, 9, ["fabricate", "locatecreature", "stoneshape"], [], 16),
        B("bladeguard", "Blade guardian", "zh_con_bladegrd", 30000, 18000, 1200, 11, ["fabricate", "locatecreature", "tenserstransformation"], [], 16),
        B("wright", "Dedicated wright", "zh_con_wright", 4200, 2100, 160, 7, ["arcaneeye", "fabricate"], [62], 14, 2000, 4),
        B("messenger", "Expeditious messenger", "zh_con_messngr", 3300, 1650, 126, 7, ["arcaneeye", "sending"], [61], 16, 2000, 4),
        B("filcher", "Furtive filcher", "zh_con_filcher", 3100, 1550, 118, 7, ["arcaneeye", "shadowconjuration"], [61, 62], 12, 2000, 4),
        B("ironguard", "Iron defender", "zh_con_ironguard", 2500, 1250, 93, 4, ["arcaneeye", "keenedge", "mirrorimage"], [25, 26], 14, 2000, 4),
        B("arbalester", "Arbalester", "zh_con_arbalest", 2500, 1250, 93, 7, ["arcaneeye", "mending"], [61], 14, 2000, 4),
        B("harrier", "Persistent harrier", "zh_con_harrier", 2500, 1250, 93, 7, ["arcaneeye", "mending"], [61], 14, 2000, 4),
        B("chest", "Treasure chest", "zh_con_chest", 2520, 1260, 93, 7, ["arcaneeye", "arcanelock", "mending"], [61], 14, 2000, 4),
        // A spell written "a|b" is either of the two, as the book has it ("or"). One the game has none of keeps the work listed and refused.
        B("ice", "Ice golem", "zh_con_ice", 60000, 32000, 2320, 10, ["iceshape", "wallofice", "animatesnow|coneofcold"], [61], 15),
        B("tombstone", "Tombstone golem", "zh_con_tombstone", 135000, 70000, 5200, 14, ["antimagic", "geas", "slayliving", "symbolofstuning"], [63, 61], 17),
        B("guardgoyle", "Guardgoyle", "zh_con_guardgoyl", 4000, 2500, 120, 7, ["alarm", "fly", "shout", "stoneshape"], [61, 63], 20),
        B("helmedhorror", "Helmed horror", "zh_con_helmedhor", 75000, 39150, 3000, 15, ["airwalk|fly", "limitedwish", "spellturning"], [25], 0, 5000 / 2, 7),
        B("battlehorror", "Battle horror", "zh_con_battlehor", 150000, 76650, 6000, 18, ["airwalk|fly", "blink", "dimensiondoor", "limitedwish", "magicmissile", "spellturning"], [25], 0, 8000 / 2, 7),
        B("ballista", "Arcane ballista", "zh_con_ballista", 75000, 37000, 2960, 12, ["flameblade", "flamestrike|fireball"], [26], 18),
        B("forcegolem", "Force golem", "zh_con_forcegolm", 50000, 29250, 2000, 12, ["animateobject", "contactotherplane", "lesserplanarbinding"], [25], 20),
        // The third batch (Q, 專案資料/q_monsters/K2-構裝第三批-製作欄位.tsv). Extra hit dice only where the book says what they cost. Not checked: the willing treant,
        // the celestial blood, the silver flame pyromancer's rite. The psion killer is a psionic construct: Craft Psionic Construct, manifester level, powers known.
        B("psionkiller", "Psion killer", "zh_con_psionkill", 150000, 79000, 5680, 16, ["zhpsibendreality", "dispelpsionics", "zhpsifabricate", "mindseed"], [61, 63], 20) with { Psionic = true },
        B("scouringslinger", "Scouring slinger", "zh_con_scourslg", 117000, 58500, 3000, 18, ["creepingdoom", "shambler"], [], 0, 250, 18),
        B("hellfireengine", "Hellfire engine", "zh_con_hellfire", 320000, 200000, 9600, 25, ["hellfirestorm", "geas", "limitedwish", "polymorphany"], [25, 26], 20) with { Align = -2 },
        B("walkingstatue", "Walking statue of Waterdeep", "zh_con_walkstat", 250000, 150000, 8000, 18, ["zhetherealjaunt", "mordenkainensdisjunction", "seeinvisibility"], [61, 63], 25),
        B("silvereye", "Silver eye marauder", "zh_con_silvereye", 120000, 65000, 4600, 15, ["limitedwish", "zhmajorcreation", "permanency"], [26], 20, 2500, 7),
        B("effigylion", "Effigy dire lion", "zh_con_efflion", 21000, 13000, 640, 8, [], [], 15),
        B("eidolonsquid", "Eidolon (deep squid)", "zh_con_eidosquid", 145000, 85000, 4800, 20, [], [61, 63], 25),
    ];

    public static Kind? Find(string key) => Table.FirstOrDefault(k => k.Key == key);

    static readonly Dictionary<string, int> Fixed = new() { ["geas"] = 20236, ["commune"] = 20237, ["polymorphany"] = 20238, ["animaterope"] = 20343 };

    /// <summary>The game's spell for a book name: the first spells.2da row whose label (lower case, no punctuation) starts with it, or -1.</summary>
    /// <summary>Whether the label's first <paramref name="letters"/> letters end a word: nothing, a mark or a capital follows.</summary>
    static bool WordEndsAt(string label, int letters)
    {
        for (int i = 0, seen = 0; i < label.Length; i++)
            if (char.IsLetter(label[i]) && ++seen == letters) return i + 1 >= label.Length || !char.IsLower(label[i + 1]);
        return false;
    }

    public static int SpellNamed(World w, string name)
    {
        var t = w.Resources.TwoDA("spells");
        name = new string(name.Where(char.IsLetter).ToArray()).ToLowerInvariant();   // "Hold_Person" is looked for as its label is, letters only
        // rows P gave for the spells the 507 gets (request 398); used when the table has them
        if (Fixed.TryGetValue(name, out int fixedRow) && fixedRow < t.RowCount && !t.IsEmpty(fixedRow, "Name")) return fixedRow;
        static string Letters(string s) => new string(s.Where(char.IsLetter).ToArray()).ToLowerInvariant();
        int First(Func<string, bool> fits)
        {
            for (int r = 0; r < t.RowCount; r++)
                if (!t.IsEmpty(r, "Name") && fits(t.Get(r, "Label"))) return r;
            return -1;
        }
        // the label that is just the name ("Shield" and not "Shield_of_Law")
        if (First(l => Letters(l) == name) is >= 0 and var exact) return exact;
        // then the fork's and PRC8's own rows, which put a prefix before the book's name (ZH_Fly, SPELL_LIMITED_WISH): the whole rest has to match
        if (First(l => (l.StartsWith("ZH_", StringComparison.OrdinalIgnoreCase) ? 3 : l.StartsWith("SPELL_", StringComparison.OrdinalIgnoreCase) ? 6 : 0) is > 0 and var cut
                       && Letters(l[cut..]) == name) is >= 0 and var own) return own;
        // last a label that begins with it and goes on with another word ("Antimagic_Field"): never in the middle of one ("Flying_Debris" is not Fly)
        if (First(l => Letters(l).StartsWith(name) && WordEndsAt(l, name.Length)) is >= 0 and var longer) return longer;
        return -1;
    }

    /// <summary>The names of the spells some construct asks for and the game hasn't got, as the player reads them.</summary>
    static readonly Dictionary<string, string> MissingNames = new()
    {
        ["mending"] = "修复术", ["wish"] = "祈愿术", ["spiderclimb"] = "蛛行术", ["illusoryscript"] = "迷幻手稿", ["arcanelock"] = "秘法锁",
        ["alarm"] = "警报术", ["flameblade"] = "焰刃术", ["mindseed"] = "心智魔种", ["shambler"] = "蹒跚丘召唤术", ["permanency"] = "永久术",
        ["iceshape"] = "塑冰术", ["animatesnow"] = "活化冰雪", ["contactotherplane"] = "异界探知", ["repairlightdamage"] = "修复轻伤", ["shield"] = "护盾术", ["blink"] = "闪现术", ["mount"] = "坐骑术",
    };

    public static string MissingName(string name) => MissingNames.GetValueOrDefault(name, name);

    public sealed record Plan(Kind Kind, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Left, List<string> Problems);

    public const string PhylacteryLocal = "OW_PHYLACTERY", GrisgolSpellsLocal = "OW_GRISGOL_SPELLS";

    public static Item? Phylactery(World w, Creature maker) =>
        w.Inventory.AllItems(maker).FirstOrDefault(i => i.Locals.Ints.GetValueOrDefault(PhylacteryLocal) != 0);

    /// <summary>The spells a grisgol of this maker could carry, by spell level 0-9: the ones she can cast today.</summary>
    public static List<StaffMaking.Candidate>[] GrisgolChoices(World w, Creature maker)
    {
        var byLevel = new List<StaffMaking.Candidate>[10];
        for (int i = 0; i < 10; i++) byLevel[i] = new();
        foreach (var c in StaffMaking.Candidates(w, maker)) if (c.Level is >= 0 and <= 9) byLevel[c.Level].Add(c);
        return byLevel;
    }

    public static Plan Evaluate(World w, Creature maker, Kind k, int extraHd = 0, bool larger = false, IReadOnlyList<int>? picks = null)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        extraHd = Math.Clamp(extraHd, 0, k.MaxExtra);
        if (k.LargerGold == 0) larger = false;   // that one can't be made larger
        int baseGold = k.Gold + extraHd * k.ExtraGold + (larger ? k.LargerGold : 0);
        int baseXp = k.Xp + extraHd * k.ExtraXp + (larger ? k.LargerXp : 0);
        int price = k.Price + extraHd * k.ExtraGold * 2 + (larger ? k.LargerGold * 2 : 0);   // an evolved golem's price rises 5,000 a hit die, 50,000 for a size
        var q = ItemCrafting.ForMaker(w, maker, new ItemCrafting.Quote(price, baseGold * s.GoldPercent / 50, s.SpendXp ? baseXp : 0, s.TakesTime ? Math.Max(1, price / 1000) : 0));
        int gold = q.Gold, xp = q.Xp, days = q.Days;
        var left = new List<string>();
        var groups = new List<int[]>();
        foreach (var name in k.Spells)
        {
            var any = name.Split('|').Select(x => SpellNamed(w, x)).Where(x => x >= 0).ToArray();
            if (any.Length == 0) left.Add(name.Split('|')[0]); else groups.Add(any);
        }
        if (left.Count > 0) why.Add("Something it needs isn't in the game yet.");
        if (k.Key == "grisgol")
        {
            picks ??= [];
            var levels = picks.Select(sp => StaffMaking.LevelFor(w, maker, sp).Level).ToList();
            if (picks.Count != 10 || !Enumerable.Range(0, 10).All(l => levels.Count(x => x == l) == 1)) why.Add("Choose one spell of each level, 0 to 9, for it to carry.");
            else
            {
                foreach (var sp in picks)
                {
                    var (cg, cx) = ItemCreation.Components(w, sp);   // a costly spell is paid for fifty times over
                    gold += cg * 50; if (s.SpendXp) xp += cx * 50;
                    groups.Add([sp]);
                }
            }
            if (Phylactery(w, maker) == null) why.Add("You need a lich's phylactery.");
        }
        var jobs = w.System<ItemCreationJobs>();
        // a psionic construct asks for powers the maker knows (like the psionic items), and each day of the work takes their power points
        var known = k.Psionic ? PsionicItemMaking.Known(w, maker).Select(p => p.Spell).ToHashSet() : [];
        var missing = groups.Where(g => !g.Any(sp => k.Psionic ? known.Contains(sp) : jobs.CanCast(maker, sp))).ToList();
        if (s.NeedFeat && k.Psionic)
        {
            if (w.Resources.TwoDA("feat").Find("LABEL", PsionicFeatLabel) is not (>= 0 and var row) || !CreatureRules.HasFeat(w, maker, row))
                why.Add("You don't have the feat to make this.");
        }
        else if (s.NeedFeat)
        {
            bool feat = CreatureRules.HasFeat(w, maker, ItemCrafting.FeatCraftConstruct)
                && CreatureRules.HasFeat(w, maker, ItemCrafting.FeatArmsArmor) && CreatureRules.HasFeat(w, maker, ItemCrafting.FeatWondrous);
            if (!feat) why.Add("Craft Construct needs Craft Magic Arms and Armor and Craft Wondrous Item.");
        }
        int level = k.Psionic ? ItemEnchanting.MakerManifesterLevel(w, maker) : ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedCasterLevel && level < k.CasterLevel) why.Add($"This needs caster level {k.CasterLevel}.");
        // A module whose skills.2da lacks these rows (before the rebuild) has no such skill to check; Use Rope with 5 ranks adds 2 to a hangman golem's body.
        int skillRows = w.Resources.TwoDA("skills").RowCount;
        var skills = k.Skills.Where(sk => sk < skillRows).ToArray();
        int bonus = k.Key == "hangman" && SkillUseRope < skillRows && CreatureRules.SkillRank(w, maker, SkillUseRope) >= 5 ? 2 : 0;
        if (skills.Length > 0 && skills.Max(sk => CreatureRules.SkillRank(w, maker, sk)) + 10 + bonus < k.SkillDc)
            why.Add($"Putting the body together needs a skill check of {k.SkillDc} (taking ten counts).");
        if (k.Align == -1 && maker.GoodEvil > 30) why.Add("Only an evil maker can make this.");
        if (k.Align == -2 && (CreatureRules.GoodEvil(maker.GoodEvil) != NwRules.AlignEvil || CreatureRules.LawChaos(maker.LawfulChaotic) != NwRules.AlignLawful))
            why.Add("Only a lawful evil maker can make this.");
        if (k.Align == 1 && maker.GoodEvil < 70) why.Add("Only a good maker can make this.");
        if (k.Plane.Length > 0 && ForkPlanes.Of(w, maker) != k.Plane) why.Add("This has to be made on the plane of shadow.");
        if (maker.Gold < gold) why.Add($"You need {gold} gold.");
        if (xp > 0 && maker.Experience - xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {xp} XP.");
        if (missing.Count > 0) why.Add(k.Psionic ? "A power the construct needs isn't one you know." : "A spell the construct needs isn't at hand.");
        else if (k.Psionic && ItemCreationJobs.PowerCost(w, maker, groups) is > 0 and var points && ForkPsionics.PointsLeft(w, maker) < points) why.Add($"You need {points} power points today.");
        if (k.NeedsBlueprint && !w.Resources.Contains(k.Blueprint, OpenWinter.Aurora.Resources.ResType.Utc)) why.Add("This construct can't be made in this module yet.");
        return new Plan(k, gold, xp, days, groups, missing, left, why);
    }

    public static bool Begin(World w, Creature maker, Kind k, int extraHd = 0, bool larger = false, IReadOnlyList<int>? picks = null)
    {
        var plan = Evaluate(w, maker, k, extraHd, larger, picks);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        string groups = k.Psionic ? ItemCreationJobs.PowerGroups(plan.Groups) : string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the construct needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        if (k.Key == "grisgol" && Phylactery(w, maker) is { } phylactery) w.Inventory.DestroyItem(phylactery);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Construct, CasterLevel = k.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Resref = k.Blueprint, Groups = groups, Props = $"{k.Key}:{Math.Clamp(extraHd, 0, k.MaxExtra)}:{(larger && k.LargerGold > 0 ? 1 : 0)}:{(k.Key == "grisgol" && picks != null ? string.Join(',', picks) : "")}",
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
        var parts = j.Props.Split(':');
        // the kind's own blueprint, or the stone golem's when the module doesn't have it
        var spawned = Scripting.Functions.ObjectFunctions.Spawn(w, 1, j.Resref, area, pos, 0f)
            ?? (Find(parts[0]) is { NeedsBlueprint: true } ? null : Scripting.Functions.ObjectFunctions.Spawn(w, 1, "nw_golstone", area, pos, 0f));
        if (spawned is not Creature golem)
        {
            w.Output?.SendMessage(maker, "The item could not be finished.");
            return;
        }
        if (Find(parts[0]) is { } kind)
        {
            if (kind.Appearance >= 0) { golem.AppearanceType = kind.Appearance; golem.Size = CreatureRules.AppearanceSize(w, kind.Appearance) + golem.SizeShift; }
            int extra = parts.Length > 1 && int.TryParse(parts[1], out int e) ? e : 0;
            if (kind.Hp > 0 || extra > 0) golem.MaxHitPoints = golem.CurrentHitPoints = (kind.Hp > 0 ? kind.Hp : golem.MaxHitPoints) + extra * 5;   // each extra d10 hit die: 5 on average (rounded down)
            if (parts.Length > 2 && parts[2] == "1") golem.Size++;   // evolved to the next size
        }
        for (int more = 1; Find(parts[0]) is { } set && more < set.Count; more++)   // a set (the soulbreakers come three together)
            if (Scripting.Functions.ObjectFunctions.Spawn(w, 1, j.Resref, area, pos + new System.Numerics.Vector3(0, 1.5f * more, 0), 0f) is Creature mate
                && AssociateService.Count(w, maker, AssociateService.Henchman) < SocietyService.Of(w).MaxHenchmen)
                AssociateService.Add(w, maker, mate, AssociateService.Henchman);
        if (parts[0] == "shield") BindAmulet(w, maker, golem);
        if (parts[0] == "grisgol" && parts.Length > 3 && parts[3].Length > 0) { golem.Locals.Strings[GrisgolSpellsLocal] = parts[3]; golem.Locals.Touch(GrisgolSpellsLocal); }
        ForkImprint.Take(w, golem, maker, parts[0] == "prismatic");     // the prismatic golem takes its maker's morality (request 440)
        golem.Locals.Ints[ForkCarryAssociates.Flag] = 1;     // request 454: it follows its maker to the next module
        if (AssociateService.Count(w, maker, AssociateService.Henchman) < SocietyService.Of(w).MaxHenchmen)
            AssociateService.Add(w, maker, golem, AssociateService.Henchman);
        else w.Output?.SendMessage(maker, "You have no room for another henchman: the construct stands free.");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
