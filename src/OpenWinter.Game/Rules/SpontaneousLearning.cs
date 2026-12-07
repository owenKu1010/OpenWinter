using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 自发施法职业（术士、吟游诗人、天佑者、战法师、魅惑师……凡是有「已知法术表」又不准备法术的）
/// 学法术的规则：建角、升级都在 OW 自己的界面选，<b>不弹 PRC 的 NUI</b>（<c>prcLevelUpNui</c>）。
/// <list type="bullet">
/// <item>会全表的（战法师、魅惑师、恐惧死灵师、哈泼）：新开放的环自动学会整环（PRC <c>bKnowsAllClassSpells</c>），
/// 外加「高阶学习」（Advanced Learning）从 AL 池选 1 个。</item>
/// <item>其它的按已知法术表逐环选；进阶职业推高施法者等级时也要选（学进本职）。</item>
/// <item>换法术：经典规则照 PRC（有新法术的那一级可换 1 个同环的）；PnP 照原书（各职业的等级表、
/// 被换的要比能施放的最高环低 2 环以上，新旧同环）。</item>
/// </list>
/// 学会的法术直接写进引擎的 <see cref="CreatureClass.KnownSpells"/>；PRC 自己的数组/专长只用来补旧存档，
/// 换掉的法术记在 <see cref="ForgottenPrefix"/> 本地变量里，免得刷新法术书时又从 PRC 的数据合并回来。
/// </summary>
public static class SpontaneousLearning
{
    /// <summary>换掉（忘记）的法术：<c>OW_SPK_F_&lt;职业&gt;_&lt;法术&gt;</c> = 1，跟着角色存档。</summary>
    public const string ForgottenPrefix = "OW_SPK_F_";

    public const int ClassBard = 1, ClassSorcerer = 9, ClassHarper = 28, ClassHexblade = 61, ClassDuskblade = 62,
        ClassCelebrant = 73, ClassBeguiler = 79, ClassSublimeChord = 93, ClassKnightWeave = 104, ClassJusticeWW = 157,
        ClassDreadNecromancer = 187, ClassSuel = 224, ClassFavouredSoul = 225, ClassWarmage = 237;

    /// <summary>
    /// PRC <c>bKnowsAllClassSpells</c>（inc_newspellbook.nss）对这些返回 TRUE：会整张职业表。
    /// 其余有已知表的（术士、诗人、天佑者、剑舞者、咒剑士……）都按表选。
    /// </summary>
    static readonly HashSet<int> KnowsAllClasses = [ClassHarper, ClassBeguiler, ClassDreadNecromancer, ClassWarmage];

    /// <summary>
    /// PnP 换法术（原书）：从哪一职业等级开始、每几级一次、最高到几级（0 = 不封顶）。
    /// 术士 PH p.51、诗人 PH、天佑者 CD p.6：4 级起每偶数级 / 5 级起每 3 级；
    /// 剑舞者 PH2 p.19：5 级起每奇数级；咒剑士 CW p.5：12、15、18；
    /// 苏尔秘法师 CA p.63、高雅和弦 CA p.60：「同术士」；莎瑞丝欢庆者 PGtF p.178：6、8、10。
    /// 公正之森（CoR）、魔网骑士（CoV）、哈泼没有写换法术。
    /// </summary>
    static readonly Dictionary<int, (int Start, int Step, int Last)> PnpSwaps = new()
    {
        [ClassSorcerer] = (4, 2, 0),
        [ClassBard] = (5, 3, 0),
        [ClassFavouredSoul] = (4, 2, 0),
        [ClassDuskblade] = (5, 2, 0),
        [ClassHexblade] = (12, 3, 18),
        [ClassSuel] = (4, 2, 0),
        [ClassSublimeChord] = (4, 2, 0),
        [ClassCelebrant] = (6, 2, 10),
    };

    /// <summary>PnP 换法术的等级规则（给介绍文字用）；这个职业原书没写换法术就是 null。</summary>
    public static (int Start, int Step, int Last)? PnpSwapRule(int cls) => PnpSwaps.TryGetValue(cls, out var r) ? r : null;

    /// <summary>
    /// 两种规则都照原书换法术的职业（新职业，经典侧没有 PRC 的做法可照，所以经典也用原书的等级）：
    /// 盗法者 CA p.15：12、15、18 级，被换的比能施放的最高环低 2 环以上、新旧同环。行号不固定，按 classes.2da 的 Label 找。
    /// </summary>
    static readonly (string Label, (int Start, int Step, int Last) Rule)[] BookSwaps = [("Spellthief", (12, 3, 18))];

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, Dictionary<int, (int, int, int)>> _bookSwapRows = new();

    static (int Start, int Step, int Last)? BookSwapRule(World w, int cls)
    {
        if (cls < 0) return null;
        var rows = _bookSwapRows.GetValue(w.Resources.TwoDA("classes"), t =>
        {
            var d = new Dictionary<int, (int, int, int)>();
            for (int i = 0; i < t.RowCount; i++)
                foreach (var (label, rule) in BookSwaps)
                    if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) d[i] = rule;
            return d;
        });
        return rows.TryGetValue(cls, out var r) ? r : null;
    }

    /// <summary>这个职业经典规则下也照原书的等级换法术（不照 PRC 的「有新法术就能换」）。</summary>
    public static bool SwapsByBookUnderBothRules(World w, int cls) => BookSwapRule(w, cls) != null;

    /// <summary>换法术的等级规则（给介绍文字用）：原书没写换法术就是 null。</summary>
    public static (int Start, int Step, int Last)? PnpSwapRule(World w, int cls) => BookSwapRule(w, cls) ?? PnpSwapRule(cls);

    /// <summary>OW 自己的界面管这个职业学法术：施法职业、有已知法术表、不准备法术，且不是武术/灵能。</summary>
    public static bool Handles(World w, int cls) =>
        cls >= 0 && CreatureRules.IsSpellCaster(w, cls) && ProgressionRules.HasKnownTable(w, cls)
        && !CreatureRules.MemorizesSpells(w, cls) && !ManeuverLearning.Applies(w, cls) && !ForkPsionics.IsManifester(w, cls);

    /// <summary>会整张职业表（每开放一环自动学会整环）。</summary>
    public static bool KnowsAll(World w, int cls) => KnowsAllClasses.Contains(cls) && Handles(w, cls) && PrcSpellLists.Exists(w, cls);

    /// <summary>
    /// 高阶学习（Advanced Learning）到这一职业等级为止共有几次。数字照 PRC（prc_amagsys_gain.nss），也与原书一致：
    /// 魅惑师 3/7/11/15/19（PH2 p.6），恐惧死灵师 4/8/12/16/20（HoH p.84），战法师 3/6/11/16（CA p.10，PRC 再加 24/28/32/36/40）。
    /// </summary>
    public static int AdvancedLearningCount(int cls, int classLevel)
    {
        if (classLevel <= 0) return 0;
        return cls switch
        {
            ClassBeguiler => (classLevel + 1) / 4,
            ClassDreadNecromancer => classLevel / 4,
            ClassWarmage => classLevel >= 40 ? 9 : classLevel >= 36 ? 8 : classLevel >= 32 ? 7 : classLevel >= 28 ? 6
                : classLevel >= 24 ? 5 : classLevel >= 16 ? 4 : classLevel >= 11 ? 3 : classLevel >= 6 ? 2 : classLevel >= 3 ? 1 : 0,
            _ => 0,
        };
    }

    /// <summary>某施法者等级下这个职业已知法术表里有名额的最高环（-1：一环都没有）。</summary>
    public static int HighestKnownLevel(World w, int cls, int casterLevel)
    {
        for (int lvl = 9; lvl >= 0; lvl--)
            if (ProgressionRules.KnownCount(w, cls, casterLevel, lvl) > 0) return lvl;
        return -1;
    }

    /// <summary>
    /// 这一级能不能换一个已知法术，以及可被换掉的最高环（新旧同环）。
    /// <paramref name="classLevel"/> 是升到的职业等级（原书按职业等级）；<paramref name="casterLevel"/> 是升级后的施法者等级；
    /// <paramref name="learnsNew"/>：这一级这个职业有没有学新法术（经典规则下只有学新法术的那一级能换，同 PRC）。
    /// </summary>
    public static (bool Can, int MaxLevel) Swap(World w, int cls, int classLevel, int casterLevel, bool learnsNew)
    {
        if (!Handles(w, cls) || KnowsAll(w, cls)) return (false, -1);
        var book = BookSwapRule(w, cls);
        if (book == null && !w.Pnp(PnpRule.SpellSwap)) return learnsNew ? (true, 9) : (false, -1);
        if ((book ?? PnpSwapRule(cls)) is not { } r) return (false, -1);
        if (classLevel < r.Start || (classLevel - r.Start) % r.Step != 0 || (r.Last > 0 && classLevel > r.Last)) return (false, -1);
        // 「比能施放的最高环低至少 2 环」
        int max = ProgressionRules.MaxSpellLevel(w, cls, casterLevel) - 2;
        return max >= 0 ? (true, max) : (false, -1);
    }

    public static string ForgottenLocal(int cls, int spell) => $"{ForgottenPrefix}{cls}_{spell}";

    public static bool IsForgotten(Creature c, int cls, int spell) => c.Locals.Ints.GetValueOrDefault(ForgottenLocal(cls, spell)) != 0;

    /// <summary>又学会了：把「忘记」的标记拿掉。</summary>
    public static void ClearForgotten(Creature c, int cls, int spell)
    {
        if (c.Locals.Ints.Remove(ForgottenLocal(cls, spell))) c.Locals.Touch(ForgottenLocal(cls, spell));
    }

    /// <summary>换法术：忘掉 <paramref name="forget"/>、学会同环的 <paramref name="learn"/>。返回环位，-1 表示没换（不认识/不同环）。</summary>
    public static int ApplySwap(World w, Creature c, int cls, int forget, int learn)
    {
        var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
        if (cc == null || forget < 0 || learn < 0 || forget == learn) return -1;
        int level = -1;
        for (int l = 0; l < 10 && level < 0; l++) if (cc.KnownSpells[l].Contains(forget)) level = l;
        if (level < 0 || cc.KnownSpells[level].Contains(learn)) return -1;
        cc.KnownSpells[level].Remove(forget);
        cc.KnownSpells[level].Add(learn);
        c.Locals.Ints[ForgottenLocal(cls, forget)] = 1;
        c.Locals.Touch(ForgottenLocal(cls, forget));
        ClearForgotten(c, cls, learn);
        return level;
    }

    /// <summary>降级撤销换法术：学会的拿掉、忘掉的放回原环。</summary>
    public static void UndoSwap(Creature c, int cls, int level, int forgot, int learnt)
    {
        var cc = c.Classes.FirstOrDefault(k => k.Class == cls);
        if (cc == null || level is < 0 or > 9) return;
        foreach (var known in cc.KnownSpells) known.Remove(learnt);   // an invocation taken in exchange may be of a lower grade
        if (forgot >= 0 && !cc.KnownSpells[level].Contains(forgot)) cc.KnownSpells[level].Add(forgot);
        ClearForgotten(c, cls, forgot);
    }

    /// <summary>
    /// 会全表的职业：把当前施法者等级已开放各环的整环补齐（旧角色、或表更新后自愈）。返回补了几个。
    /// </summary>
    public static int FillKnowsAll(World w, Creature c, CreatureClass cc)
    {
        if (!KnowsAll(w, cc.Class)) return 0;
        int caster = w.ClassicRules ? cc.Level : Math.Max(ForkExtraCasterLevels.OwnLevels(w, c, cc.Class), CreatureRules.CasterLevel(w, c, cc.Class));
        int added = 0;
        for (int lvl = 0; lvl < 10; lvl++)
        {
            if (ProgressionRules.KnownCount(w, cc.Class, caster, lvl, c) <= 0) continue;
            foreach (int sp in ProgressionRules.ClassSpells(w, cc.Class, lvl))
                if (!cc.KnownSpells[lvl].Contains(sp) && !IsForgotten(c, cc.Class, sp)) { cc.KnownSpells[lvl].Add(sp); added++; }
        }
        return added;
    }

    /// <summary>高阶学习可选的法术：AL 池里、环位不超过已知的最高环、还没学会的。按环分组。</summary>
    public static Dictionary<int, List<int>> AdvancedLearningPool(World w, int cls, int maxLevel, CreatureClass cc)
    {
        var known = cc.KnownSpells.SelectMany(l => l).ToHashSet();
        return PrcSpellLists.AdvancedLearningSpells(w, cls)
            .Where(e => e.Level <= maxLevel && !known.Contains(e.Spell))
            .GroupBy(e => e.Level).ToDictionary(g => g.Key, g => g.Select(e => e.Spell).ToList());
    }
}
