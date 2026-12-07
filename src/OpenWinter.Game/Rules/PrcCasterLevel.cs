using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC 脚本（<c>PRCGetCasterLevel</c>）在引擎算的施法者等级之上还会加的那些值，
/// 只用来在法术书的「施法者等级」提示里列出来，不参与真正的施法（施法时 PRC 脚本自己算）。
/// 分两类：无条件加的（对所有法术都加，计入总数）、只对部分法术加的（只写一行备注，不计入）。
/// </summary>
public static class PrcCasterLevel
{
    public readonly record struct Line(string Kind, string Name, int Amount);

    const int FeatSpellPowerI = 3007, FeatSpellPowerV = 3011, FeatDraconicPower = 3895;
    const int ClassUltimateMagus = 188, ClassNentyarHunter = 246, ClassBlighter = 247, ClassUnseenSeer = 69, ClassJadePhoenix = 192;
    const int ClassDruid = 3, ClassCleric = 2, ClassRanger = 7;
    public const string JadePhoenixMysticLocal = "ToB_JPM_MystP";

    /// <summary>每个施法职业对应的「熟练施法者」专长（PRC 的 FEAT_PRACTICED_SPELLCASTER_*）。</summary>
    static readonly Dictionary<int, int> Practiced = new()
    {
        [1] = 3121, [2] = 3122, [3] = 3123, [9] = 3124, [10] = 3125, [104] = 3312,
        [6] = 24086, [7] = 24087, [30] = 24088, [31] = 24089, [51] = 24090, [61] = 24091, [62] = 24092,
        [64] = 24093, [83] = 24094, [246] = 24095, [89] = 24096, [42] = 24097, [118] = 24098, [120] = 24099,
        [157] = 24100, [167] = 24101, [207] = 24102, [221] = 24103, [224] = 24104, [225] = 24105, [233] = 24106,
        [237] = 24107, [187] = 24155, [73] = 24160, [74] = 24255, [190] = 24256, [79] = 24257, [247] = 24258, [28] = 24259,
    };

    /// <summary>
    /// 条件性的加值：名称 → 专长；只在对应法术才生效，所以只在备注行里点名（持有才列）。
    /// </summary>
    static readonly (int Feat, string Name)[] Conditional =
    [
        (2960, "Shadow Weave"), (4001, "Fire Adept"), (24044, "Bloodline of Fire"), (5432, "Fire Mephling"),
        (5430, "Air Mephling"), (5433, "Water Mephling"), (5431, "Earth Mephling"), (5181, "Drift Magic"),
        (4058, "Gnome Domain Power"), (4053, "Illusion Domain Power"), (25138, "Chaos Domain Power"), (25139, "Law Domain Power"),
        (4182, "Storm Magic"), (5238, "Frozen Magic"), (24042, "Cormanthyran Moon Magic"), (3262, "Shield Dwarf Warder"),
        (24738, "Acidic Splatter"), (24739, "Fiery Burst"), (24740, "Storm Bolt"), (24741, "Winter's Blast"), (24742, "Clap of Thunder"),
    ];

    /// <summary>
    /// 无条件加值。<paramref name="engineLevel"/> 是引擎已经算好的施法者等级（熟练施法者要用它来算「还差多少到总等级」）。
    /// </summary>
    public static List<Line> Always(World w, Creature c, int cls, int engineLevel)
    {
        var list = new List<Line>();
        if (CreatureRules.ClassLevel(c, cls) <= 0) return list;
        bool Has(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

        // 熟练施法者：补到总等级，最多 +4（PracticedSpellcasting）。引擎已经算进施法者等级的（CreatureRules.PracticedSpellcaster
        // 认得的职业，如萨满）不再加第二次——F 12-07：萨满 3＋神拳使 8 的法术书标成 3＋4＋4＝11。
        CreatureRules.PracticedSpellcaster(w, c, cls, 0, out int engineFeat);
        if (engineFeat < 0 && Practiced.TryGetValue(cls, out int pf) && Has(pf))
        {
            int add = Math.Clamp(c.TotalLevel - engineLevel, 0, 4);
            if (add > 0) list.Add(new Line("practiced", "", add));
        }
        bool arcane = Progression.ForkVariantEffects.IsArcane(w, c, cls);
        if (arcane)
        {
            for (int f = FeatSpellPowerV; f >= FeatSpellPowerI; f--)
                if (Has(f)) { list.Add(new Line("spellpower", "", f - FeatSpellPowerI + 1)); break; }
            if (Has(FeatDraconicPower)) list.Add(new Line("draconic", "", 1));
            int um = CreatureRules.ClassLevel(c, ClassUltimateMagus);
            if (um > 0) list.Add(new Line("class", ProgressionRules.ClassName(w, ClassUltimateMagus), (um + 2) / 3));
            if (CreatureRules.ClassLevel(c, ClassJadePhoenix) > 0 && c.Locals.Ints.GetValueOrDefault(JadePhoenixMysticLocal) > 0)
                list.Add(new Line("mysticphoenix", "", c.Locals.Ints[JadePhoenixMysticLocal]));
        }
        else
        {
            if (cls == ClassNentyarHunter)
            {
                int n = CreatureRules.ClassLevel(c, ClassDruid) + CreatureRules.ClassLevel(c, ClassCleric) + CreatureRules.ClassLevel(c, ClassRanger) / 2;
                if (n > 0) list.Add(new Line("nentyar", "", n));
            }
            if (cls == ClassBlighter && CreatureRules.ClassLevel(c, ClassDruid) is > 0 and var d) list.Add(new Line("blighter", "", d));
        }
        return list;
    }

    /// <summary>只对部分法术生效的加值：返回持有的那些专长名（给界面写一行备注），不计入总数。</summary>
    public static List<string> Conditionals(World w, Creature c, int cls)
    {
        var names = new List<string>();
        if (CreatureRules.ClassLevel(c, cls) <= 0) return names;
        foreach (var (feat, name) in Conditional)
            if (CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) names.Add(name);
        if (CreatureRules.ClassLevel(c, ClassUnseenSeer) > 0) names.Add("Divination Power");
        return names;
    }
}
