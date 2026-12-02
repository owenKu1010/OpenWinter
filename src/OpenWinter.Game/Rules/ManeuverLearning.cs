using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 武术（Tome of Battle）招式的**学习**：升级时该选项多少个、能选哪些、选了怎么算。
///
/// 数据全在 PRC 的表里，所以不同职业/不同等级的名额天然不一样：
/// <list type="bullet">
/// <item><c>cls_mvkn_&lt;职业&gt;</c>：行 = 职业等级 − 1，列 <c>ManeuverKnown</c> / <c>StancesKnown</c> /
/// <c>ManeuversReadied</c> / <c>ManeuversGranted</c>（累计值，取差就是这级新增）；</item>
/// <item><c>cls_move_&lt;职业&gt;</c>：该职业能学的招式（<c>Level / FeatID / Discipline / Type / Prereqs</c>）。</item>
/// </list>
///
/// 规则照 ToB p39（PnP）：
/// <list type="number">
/// <item>已知招式的名额取表的累计值差（1 级 = 1 级整行，例如 Warblade 3 招 + 1 架势，
///   Swordsage 6 招 + 1 架势，Crusader 5 招 + 1 架势）；</item>
/// <item>能学的招式等级 ≤ ⌈武术家等级 / 2⌉（<c>(IL+1)/2</c> 整除，上限 9）；</item>
/// <item>前置：同流派已会的招式数 ≥ 表里的 <c>Prereqs</c>（1 级招式多数为 0）；</item>
/// <item>流派受职业限制（<see cref="PrcManeuvers.AllowedDisciplines"/>）；</item>
/// <item>架势（<c>Type = 1</c>）占架势名额，普通招式占招式名额，两边不能混；</item>
/// <item>已经会的不再出现。</item>
/// </list>
///
/// 「学会」= 拿到这条招式的专长（PRC 也是给专长，只是它把专长加到皮肤上）：
/// OW 原生写进角色的专长表，<see cref="PrcManeuvers.Known"/> 就是按专长认的，两者天然一致。
/// </summary>
public static class ManeuverLearning
{
    /// <summary>本职业这一级新增的招式 / 架势名额。</summary>
    public static (int Maneuvers, int Stances) Gains(World w, int cls, int classLevel)
    {
        if (classLevel <= 0 || !PrcManeuvers.Exists(w, cls)) return (0, 0);
        var now = PrcManeuvers.Budget(w, cls, classLevel);
        var before = PrcManeuvers.Budget(w, cls, classLevel - 1);
        return (Math.Max(0, now.Known - before.Known), Math.Max(0, now.Stances - before.Stances));
    }

    /// <summary>这条专长是不是本职业的招式。</summary>
    public static bool IsManeuverFeat(World w, int cls, int feat) =>
        feat >= 0 && PrcManeuvers.Catalog(w, cls).Any(m => m.Feat == feat);

    /// <summary>这条招式是不是架势。</summary>
    public static bool IsStanceFeat(World w, int cls, int feat) =>
        feat >= 0 && PrcManeuvers.Catalog(w, cls).Any(m => m.Feat == feat && m.Type == PrcManeuvers.TypeStance);

    /// <summary>
    /// 把「已知招式法术」同步成对应的招式**专长**。
    ///
    /// OW 里学会一条招式 = 职业法术书里多一个法术（术士式），但施放路径（快捷施法、动作条、
    /// 招式书的「施放」）走的都是 <c>use-feat</c>：引擎施放 feat 的 SPELLID。所以学会后要把
    /// <c>cls_move.FeatID</c> 也加进角色专长表，两边数据才是同一件事。
    /// </summary>
    public static void SyncFeats(World w, Creature c, int cls)
    {
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci < 0) return;
        var catalog = PrcManeuvers.Catalog(w, cls);
        if (catalog.Count == 0) return;
        var cc = c.Classes[ci];
        for (int lvl = 0; lvl < 10; lvl++)
            foreach (var sp in cc.KnownSpells[lvl])
                foreach (var m in catalog)
                    if (m.Spell == sp && m.Feat >= 0 && !c.Feats.Contains(m.Feat))
                        c.Feats.Add(m.Feat);
    }

    /// <summary>
    /// 升级时换招式（PnP：军道/剑圣每升一级可以用一个新招式换掉一个已知招式）。
    /// 同时把法术书、招式专长和准备名单里的条目一起换掉。
    /// </summary>
    public static void ApplySwap(World w, Creature c, int cls, int forget, int learn)
    {
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci < 0 || forget < 0 || learn < 0 || forget == learn) return;
        var cc = c.Classes[ci];
        var catalog = PrcManeuvers.Catalog(w, cls);
        var fm = catalog.FirstOrDefault(x => x.Spell == forget);
        var lm = catalog.FirstOrDefault(x => x.Spell == learn);
        // 架势不在更换之列：只能用一个普通招式换另一个普通招式。
        if (fm.Spell != forget || fm.Type == PrcManeuvers.TypeStance) return;
        if (lm.Spell != learn || lm.Type == PrcManeuvers.TypeStance) return;
        int level = -1;
        for (int l = 0; l < 10 && level < 0; l++)
            if (cc.KnownSpells[l].Contains(forget)) level = l;
        if (level < 0) return;
        cc.KnownSpells[level].Remove(forget);
        if (fm.Feat >= 0) c.Feats.Remove(fm.Feat);
        cc.KnownSpells[Math.Clamp(lm.Level, 0, 9)].Add(learn);
        if (lm.Feat >= 0 && !c.Feats.Contains(lm.Feat)) c.Feats.Add(lm.Feat);
        var readied = PrcManeuvers.Readied(w, c, cls);
        if (readied.Remove(forget)) { readied.Add(learn); PrcManeuvers.SetReadied(w, c, cls, readied); }
    }

    /// <summary>
    /// 降级退招式：按新等级的名额（cls_mvkn 的 ManeuverKnown / StancesKnown）
    /// 把多出来的已知招式从法术书与专长表里去掉（从后往前去）。
    /// </summary>
    public static void TrimKnown(World w, Creature c, int cls)
    {
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci < 0 || !PrcManeuvers.Exists(w, cls)) return;
        var (knownMax, _, stanceMax) = PrcManeuvers.Budget(w, cls, c.Classes[ci].Level);
        // Maneuvers the prestige classes added are not over the count.
        var bonus = Progression.MartialPrestige.Bonus(c, cls);
        knownMax += bonus.Maneuvers;
        stanceMax += bonus.Stances;
        var catalog = PrcManeuvers.Catalog(w, cls);
        var cc = c.Classes[ci];
        var maneuvers = new List<(int Lvl, int Spell)>();
        var stances = new List<(int Lvl, int Spell)>();
        for (int l = 0; l <= 9; l++)
            foreach (var sp in cc.KnownSpells[l])
            {
                var m = catalog.FirstOrDefault(x => x.Spell == sp);
                if (m.Spell != sp) continue;
                (m.Type == PrcManeuvers.TypeStance ? stances : maneuvers).Add((l, sp));
            }
        void Cut(List<(int Lvl, int Spell)> list, int max)
        {
            while (list.Count > max)
            {
                var (l, sp) = list[^1];
                list.RemoveAt(list.Count - 1);
                cc.KnownSpells[l].Remove(sp);
                var m = catalog.FirstOrDefault(x => x.Spell == sp);
                if (m.Spell == sp && m.Feat >= 0) c.Feats.Remove(m.Feat);
            }
        }
        Cut(maneuvers, knownMax);
        Cut(stances, stanceMax);
        PrcManeuvers.Sanitize(w, c, cls);
    }

    /// <summary>这个职业有没有招式表（Crusader / Swordsage / Warblade）。</summary>
    public static bool Applies(World w, int cls) => PrcManeuvers.Exists(w, cls);

    /// <summary>
    /// 招式在法术书里是**法术**（和 PRC 一样，每个招式对应 spells.2da 的派发行）；
    /// 这个法术 id 是不是本职业的招式。
    /// </summary>
    public static bool IsManeuverSpell(World w, int cls, int spell) =>
        spell >= 0 && PrcManeuvers.Catalog(w, cls).Any(m => m.Spell == spell);

    /// <summary>这个法术 id 是不是架势。</summary>
    public static bool IsStanceSpell(World w, int cls, int spell) =>
        spell >= 0 && PrcManeuvers.Catalog(w, cls).Any(m => m.Spell == spell && m.Type == PrcManeuvers.TypeStance);

    /// <summary>某个法术 id 对应的招式条目（不是招式则 null）。</summary>
    public static PrcManeuver? Entry(World w, int cls, int spell)
    {
        foreach (var m in PrcManeuvers.Catalog(w, cls))
            if (m.Spell == spell) return m;
        return null;
    }

    /// <summary>
    /// 这一级能选的招式/架势，按**招式等级**分组返回法术 id（给 <c>SpellPick.Choices</c> 用）。
    /// <paramref name="knownSpells"/> = 角色这个职业已经会的招式法术（含本级已选的）。
    /// </summary>
    public static Dictionary<int, List<int>> ChoicesByLevel(World w, int cls, int initiatorLevelAfter, bool stance,
        IReadOnlyCollection<int> knownSpells, int disciplines = 0)
    {
        var byLevel = new Dictionary<int, List<int>>();
        if (disciplines == 0) disciplines = PrcManeuvers.AllowedDisciplines(cls);
        int maxLevel = MaxManeuverLevel(initiatorLevelAfter);
        var counts = new Dictionary<int, int>();
        foreach (var m in PrcManeuvers.Catalog(w, cls))
            if (knownSpells.Contains(m.Spell))
                counts[m.Discipline] = counts.GetValueOrDefault(m.Discipline) + 1;
        foreach (var m in PrcManeuvers.Catalog(w, cls))
        {
            if (m.Level > maxLevel || m.Level < 0) continue;
            if ((m.Discipline & disciplines) == 0) continue;
            if ((m.Type == PrcManeuvers.TypeStance) != stance) continue;
            if (knownSpells.Contains(m.Spell) || m.Spell < 0) continue;
            if (counts.GetValueOrDefault(m.Discipline) < m.Prereq) continue;
            if (!byLevel.TryGetValue(m.Level, out var list)) byLevel[m.Level] = list = new List<int>();
            list.Add(m.Spell);
        }
        return byLevel;
    }

    /// <summary>这个招式法术的合法性（null = 可以）。<paramref name="knownSpells"/> 同上。</summary>
    public static string? WhySpell(World w, int cls, int initiatorLevelAfter, int spell, bool stance,
        IReadOnlyCollection<int> knownSpells, int disciplines = 0)
    {
        if (disciplines == 0) disciplines = PrcManeuvers.AllowedDisciplines(cls);
        if (Entry(w, cls, spell) is not { } m) return "That is not a maneuver of your class.";
        if ((m.Type == PrcManeuvers.TypeStance) != stance) return stance ? "That is not a stance." : "A stance cannot be learned as an ordinary maneuver.";
        if (m.Level > MaxManeuverLevel(initiatorLevelAfter)) return $"Your initiator level is too low to learn level {m.Level} maneuvers.";
        if ((m.Discipline & disciplines) == 0) return "Your class cannot learn this discipline.";
        if (knownSpells.Contains(spell)) return "You already know this maneuver.";
        int count = PrcManeuvers.Catalog(w, cls).Count(x => x.Discipline == m.Discipline && knownSpells.Contains(x.Spell));
        if (count < m.Prereq) return $"Prerequisite not met: you must first know {m.Prereq} maneuvers of the same discipline.";
        return null;
    }

    /// <summary>给界面用的一条候选（<see cref="LevelPlan"/> 只存 feat id，界面靠它显示名字/等级/流派）。</summary>
    public static object Describe(World w, int cls, int feat)
    {
        var m = PrcManeuvers.Catalog(w, cls).FirstOrDefault(x => x.Feat == feat);
        return new
        {
            feat,
            name = Name(w, feat),
            level = m.Feat == feat ? m.Level : 0,
            type = m.Feat == feat ? m.Type : 0,
            stance = m.Feat == feat && m.Type == PrcManeuvers.TypeStance,
            discipline = m.Feat == feat ? PrcManeuvers.DisciplineName(m.Discipline) : "",
        };
    }

    /// <summary>升级后的武术家等级（Initiator Level）：本职业 +1，其余等级算一半。</summary>
    public static int InitiatorLevelAfter(World w, Creature c, int cls) =>
        PrcManeuvers.InitiatorLevel(w, c, cls) + 1;

    /// <summary>能学的最高招式等级：ToB 的 ⌈IL/2⌉（= (IL+1)/2 整除），最高 9。</summary>
    public static int MaxManeuverLevel(int initiatorLevel) =>
        Math.Clamp((initiatorLevel + 1) / 2, 1, 9);

    /// <summary>
    /// 这一级能选的招式（<paramref name="stance"/> 为真时只返回架势）。
    /// <paramref name="picked"/> = 本级已经选中的专长（用来算同流派前置）。
    /// </summary>
    public static List<PrcManeuver> Choices(World w, Creature c, int cls, int classLevelAfter, bool stance,
        IReadOnlyCollection<int>? picked = null)
    {
        var result = new List<PrcManeuver>();
        if (!PrcManeuvers.Exists(w, cls)) return result;
        int disciplines = PrcManeuvers.AllowedDisciplines(cls);
        int maxLevel = MaxManeuverLevel(InitiatorLevelAfter(w, c, cls));
        var known = KnownWithPicks(w, c, cls, picked);
        foreach (var m in PrcManeuvers.Catalog(w, cls))
        {
            if (m.Level > maxLevel) continue;
            if ((m.Discipline & disciplines) == 0) continue;
            if ((m.Type == PrcManeuvers.TypeStance) != stance) continue;
            if (known.Contains(m.Feat)) continue;
            if (DisciplineCount(w, cls, known) is var counts && counts.GetValueOrDefault(m.Discipline) < m.Prereq) continue;
            result.Add(m);
        }
        return result;
    }

    /// <summary>合法性检查（返回原因，null = 可以选）。</summary>
    public static string? Why(World w, Creature c, int cls, int classLevelAfter, int feat, bool stance,
        IReadOnlyCollection<int>? picked = null)
    {
        var m = PrcManeuvers.Catalog(w, cls).FirstOrDefault(x => x.Feat == feat);
        if (m.Feat != feat) return "That is not a maneuver of your class.";
        if ((m.Type == PrcManeuvers.TypeStance) != stance) return stance ? "That is not a stance." : "A stance cannot be learned as an ordinary maneuver.";
        if (m.Level > MaxManeuverLevel(InitiatorLevelAfter(w, c, cls)))
            return $"Initiator level {PrcManeuvers.InitiatorLevel(w, c, cls) + 1} cannot yet learn level {m.Level} maneuvers.";
        if ((m.Discipline & PrcManeuvers.AllowedDisciplines(cls)) == 0) return "Your class cannot learn this discipline.";
        var known = KnownWithPicks(w, c, cls, picked);
        if (known.Contains(feat)) return "You already know this maneuver.";
        if (DisciplineCount(w, cls, known).GetValueOrDefault(m.Discipline) < m.Prereq)
            return $"Prerequisite not met: you must first know {m.Prereq} maneuvers of the same discipline.";
        return null;
    }

    /// <summary>已会的招式 + 本级已选项（专长 id）。</summary>
    public static HashSet<int> KnownWithPicks(World w, Creature c, int cls, IReadOnlyCollection<int>? picked)
    {
        var known = PrcManeuvers.Known(w, c, cls);
        if (picked != null)
            foreach (var f in picked) if (IsManeuverFeat(w, cls, f)) known.Add(f);
        return known;
    }

    /// <summary>各流派已会招式数（按 <c>Discipline</c> 位掩码分组）。</summary>
    static Dictionary<int, int> DisciplineCount(World w, int cls, HashSet<int> known)
    {
        var counts = new Dictionary<int, int>();
        foreach (var m in PrcManeuvers.Catalog(w, cls))
            if (known.Contains(m.Feat))
                counts[m.Discipline] = counts.GetValueOrDefault(m.Discipline) + 1;
        return counts;
    }

    /// <summary>显示用：招式名（feat.2da 的 FEAT 列）。</summary>
    public static string Name(World w, int feat)
    {
        var t = w.Resources.TwoDA("feat");
        int strref = t.GetInt(feat, "FEAT", -1);
        return strref >= 0
            ? Progression.ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref)))
            : t.Get(feat, "LABEL");
    }
}
