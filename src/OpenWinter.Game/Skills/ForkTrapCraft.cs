using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Skills;

/// <summary>
/// Making trap kits with the Craft Trap skill (request 500): the 40 kits of the original's trap-making conversation
/// (<c>x0_skill_ctrap</c>, script <c>x0_inc_skills</c>) as a list a window can show, and the making itself without the conversation.
/// <para>
/// What the original does, kept as it is: ten trap types, each made in four strengths (minor, average, strong, deadly) from 1, 3, 5 or 7
/// of a component item (found by its tag, stacks added up); the check is GetIsSkillSuccessful on Craft Trap (22) against the kit's DC; success
/// gives the kit and takes the components; a failure keeps the components nine times in ten and loses them the tenth time.
/// The kits, components, counts and DCs are the table <see cref="Table"/> (<c>fork_trapcraft.2da</c>; the module's own replaces the built-in one),
/// not code. A kit the module does not have is listed with <c>why</c> "no-kit".
/// </para>
/// </summary>
public static class ForkTrapCraft
{
    public const string Table = "fork_trapcraft";

    /// <summary>Why a trap cannot be made now: no Craft Trap skill.</summary>
    public const string NoSkill = "no-skill";
    /// <summary>Why a trap cannot be made now: the components are short.</summary>
    public const string Components = "components";
    /// <summary>Why a trap cannot be made now: the module has no such trap kit item.</summary>
    public const string NoKit = "no-kit";

    // Type, component tag, the DC of the four strengths (minor, average, strong, deadly) and the first of the four kit blueprints
    // (NW_IT_TRAP0nn, in a row). Counts are 1, 3, 5 and 7 (x0_inc_skills, "modified February 17 2003 to make more expensive").
    static readonly (string Type, string Component, int[] Dc, int Kit)[] Original =
    {
        ("fire", "X1_WMGRENADE002", new[] { 20, 25, 30, 35 }, 17),
        ("electrical", "NW_IT_MSMLMISC11", new[] { 20, 25, 30, 35 }, 21),
        ("tangle", "X1_WMGRENADE006", new[] { 15, 20, 25, 30 }, 9),
        ("spike", "X1_WMGRENADE003", new[] { 5, 20, 25, 35 }, 1),
        ("holy", "X1_WMGRENADE005", new[] { 15, 20, 25, 30 }, 5),
        ("gas", "X1_WMGRENADE004", new[] { 30, 35, 40, 45 }, 25),
        ("frost", "X1_IT_MSMLMISC01", new[] { 15, 20, 25, 30 }, 29),
        ("negative", "NW_IT_MSMLMISC13", new[] { 15, 20, 25, 30 }, 41),
        ("sonic", "X1_WMGRENADE007", new[] { 15, 20, 25, 30 }, 37),
        ("acid", "X1_WMGRENADE001", new[] { 15, 25, 30, 35 }, 33),
    };

    /// <summary>The d100 (0-99) of the lost-components roll; a test sets it.</summary>
    public static Func<int> Percent = () => Random.Shared.Next(100);

    static readonly string[] Powers = { "minor", "average", "strong", "deadly" };
    static readonly int[] Counts = { 1, 3, 5, 7 };

    static string BuiltInText()
    {
        var sb = new StringBuilder("2DA V2.0\n\n   Label Type Power Component Count Dc Kit Loss\n");
        int row = 0;
        foreach (var (type, component, dc, kit) in Original)
            for (int i = 0; i < 4; i++)
                sb.Append(row++).Append(' ').Append(type).Append('_').Append(Powers[i]).Append(' ').Append(type).Append(' ').Append(Powers[i]).Append(' ')
                    .Append(component).Append(' ').Append(Counts[i]).Append(' ').Append(dc[i]).Append(" nw_it_trap").Append((kit + i).ToString("000")).Append(" 10\n");
        return sb.ToString();
    }

    static readonly TwoDA BuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(BuiltInText()));

    /// <summary>One kind of trap kit as the table gives it.</summary>
    public sealed record Entry(string Id, string Type, string Power, string Component, int Count, int Dc, string Kit, int Loss);

    /// <summary>The table's rows (rows with no kit or component are skipped). The row's Label is the trap's id (the built-in one's is "fire_minor").</summary>
    public static List<Entry> Entries(World w)
    {
        var t = w.Resources.TwoDA(Table) is { RowCount: > 0 } own ? own : BuiltIn;
        var list = new List<Entry>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = t.Get(r, "Label"), kit = t.Get(r, "Kit"), component = t.Get(r, "Component");
            if (label.Length == 0 || kit.Length == 0 || component.Length == 0) continue;
            list.Add(new Entry(label, t.Get(r, "Type"), t.Get(r, "Power"), component, Math.Max(1, t.GetInt(r, "Count", 1)), t.GetInt(r, "Dc", 20), kit,
                Math.Clamp(t.GetInt(r, "Loss", 10), 0, 100)));
        }
        return list;
    }

    /// <summary>How many of a component the creature carries (every stack with the tag, in the backpack and its bags, as the original counts them).</summary>
    public static int Have(World w, Creature c, string tag) =>
        w.Inventory.Items(c).Where(i => i.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)).Sum(i => Math.Max(1, i.StackSize));

    /// <summary>The item blueprint's own name (from the module's talk table), or the resref when the module does not have it.</summary>
    public static string BlueprintName(World w, string resref) =>
        w.Items.FromBlueprint(resref.ToLowerInvariant()) is { } item && item.DisplayName(w.Resources.Talk) is { Length: > 0 } name ? name : resref;

    /// <summary>The modifier a Craft Trap check adds before the die (ranks, ability, feats, items), without what only the roll itself brings.</summary>
    public static int Modifier(World w, Creature c)
    {
        var skills = w.System<SkillSystem>();
        return skills.Bonus(c, SkillIds.CraftTrap) + ForkSkillSub.Bonus(w, skills, c, SkillIds.CraftTrap);
    }

    /// <summary>The percent chance the check passes: d20 + modifier at least the DC, 100 when taking 10 already does it.</summary>
    public static int Chance(World w, Creature c, int dc)
    {
        var skills = w.System<SkillSystem>();
        int mod = Modifier(w, c);
        if (10 + mod >= dc && skills.TakesTen(c, SkillIds.CraftTrap)) return 100;
        return Math.Clamp((mod + 21 - dc) * 5, 0, 100);
    }

    /// <summary>
    /// Whether the creature has the skill for the window: ranks in it (or a granted "Trained:" on it, <see cref="Rules.ForkBonuses"/>). The original lets anyone try
    /// (Craft Trap is an untrained skill, and an untrained check is just d20 + Intelligence); the window greys the trap out for a creature with no rank and
    /// the making refuses it, so what the list says is what happens.
    /// </summary>
    public static bool Trained(World w, Creature c) =>
        w.System<SkillSystem>().CanUse(c, SkillIds.CraftTrap) && (SkillSystem.Ranks(c, SkillIds.CraftTrap) > 0 || Rules.ForkBonuses.Trained(w, c, SkillIds.CraftTrap));

    /// <summary>Why this trap cannot be made now, or "" if it can.</summary>
    public static string Why(World w, Creature c, Entry e, int have)
    {
        if (!Trained(w, c)) return NoSkill;
        if (!w.Resources.Contains(e.Kit.ToLowerInvariant(), OpenWinter.Aurora.Resources.ResType.Uti)) return NoKit;
        return have < e.Count ? Components : "";
    }

    /// <summary>The list as the window shows it: <c>skill</c>, <c>ranks</c> and the traps with what each needs, what the creature has and the odds.</summary>
    public static object Listing(World w, Creature c, object? result = null)
    {
        var skills = w.System<SkillSystem>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Name(string resref) => names.TryGetValue(resref, out var n) ? n : names[resref] = BlueprintName(w, resref);
        var traps = new List<object>();
        foreach (var e in Entries(w))
        {
            int have = Have(w, c, e.Component), chance = Chance(w, c, e.Dc);
            string why = Why(w, c, e, have);
            traps.Add(new
            {
                id = e.Id, type = e.Type, name = Name(e.Kit), power = e.Power, dc = e.Dc, chance, critFail = (100 - chance) * e.Loss / 100,
                kit = e.Kit.ToLowerInvariant(),
                components = new[] { new { resref = e.Component.ToLowerInvariant(), tag = e.Component, name = Name(e.Component), need = e.Count, have } },
                can = why.Length == 0, why,
            });
        }
        return new
        {
            skill = SkillIds.CraftTrap, skillName = skills.SkillName(SkillIds.CraftTrap), ranks = SkillSystem.Ranks(c, SkillIds.CraftTrap),
            modifier = Modifier(w, c), usable = Trained(w, c), traps, result,
        };
    }

    /// <summary>What <see cref="Make"/> came to.</summary>
    public sealed record Made(string Id, bool Ok, bool CritFail, string Item, string Why);

    /// <summary>
    /// Makes the trap kit: the roll, then the kit and the components (success), the components lost one time in ten (a failure), as the original
    /// does. Nothing happens, and <see cref="Made.Why"/> says what is wrong, when the trap is not in the table or cannot be made now.
    /// </summary>
    public static Made Make(World w, Creature c, string id)
    {
        var e = Entries(w).FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (e == null) return new Made(id, false, false, "", "no-such-trap");
        string why = Why(w, c, e, Have(w, c, e.Component));
        if (why.Length > 0) return new Made(e.Id, false, false, "", why);
        var skills = w.System<SkillSystem>();
        bool ok = skills.Check(c, SkillIds.CraftTrap, e.Dc).Success;
        bool lost = false;
        if (ok)
        {
            w.Inventory.CreateOn(e.Kit.ToLowerInvariant(), c, 1, "");
            Say(w, c, 2700, "Craft Trap skill success.");
        }
        else if (Percent() < 100 - e.Loss)
        {
            Say(w, c, 2701, "Craft Trap skill failed.");
            return new Made(e.Id, false, false, "", "");
        }
        else
        {
            lost = true;
            Say(w, c, 2702, "Craft Trap skill failed. Components lost.");
        }
        Take(w, c, e.Component, e.Count);
        return new Made(e.Id, ok, lost, ok ? e.Kit.ToLowerInvariant() : "", "");
    }

    static void Say(World w, Creature c, uint strref, string fallback)
    {
        string text = w.Resources.TlkString(strref);
        w.Output?.FloatingText(c, text.Length > 0 ? text : fallback, false);
    }

    /// <summary>DestroyNumItems of the original: takes the count from the stacks with the tag, one stack after another.</summary>
    static void Take(World w, Creature c, string tag, int count)
    {
        var inv = w.Inventory;
        foreach (var item in inv.Items(c).Where(i => i.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            int size = Math.Max(1, item.StackSize);
            if (size > count) { item.StackSize = size - count; inv.Changed(item); return; }
            inv.DestroyItem(item);
            count -= size;
            if (count == 0) return;
        }
    }
}
