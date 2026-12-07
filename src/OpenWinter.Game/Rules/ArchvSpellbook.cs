using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 卷宗学者（Archivist, class 190）的法术书。
///
/// PRC 把「学法术」放在它自制的 NUI 里（升级界面 + 一个「学习法术」能力指向卷轴），
/// 已学法术存在角色的持久数组 <c>Spellbook_Known_190_&lt;环&gt;</c> 里，
/// 而那张数组对 OW 来说只能在存档里读到——学完必须存读档才看得见。
///
/// 这里把这套行为搬进引擎自己的模型：已学法术就是 <see cref="CreatureClass.KnownSpells"/>
/// （跟角色一起存盘，法术书 / 环位 / 施法全部直接读它）。学习入口有两个：
///
/// 1. 升级：走 <see cref="LevelPlanner"/> 的 spellbook 分支（任何等级 2 个，
///    上限由 <c>CLS_SPGN_ARCHV</c> 的 NumSpellLevels 决定）；
/// 2. 抄录卷轴：本类的 <see cref="Scribe"/>，规则逐条对应 PRC 的 <c>prc_archv_lspell.nss</c>。
///
/// 可学目录来自 <c>cls_spell_archv</c>（2721 行，含超魔变体），每行有
/// <c>Level / SpellID / RealSpellID / ReqFeat / AL</c>。**这张表并不等于「卷宗的普通法术表」**：
/// <list type="bullet">
/// <item><c>AL=0</c>（319 个法术）才是普通表，升级时能选；</item>
/// <item><c>AL=1</c>（184 个法术）是 Advanced Learning 池，PRC 升级界面用
/// <c>Get2DACache(sFile, "AL", ...)</c> 把它排除在普通选择之外；</item>
/// <item>池里混着纯奥术（彩喷、酸雨暴等 85 个），而抄录规则要求「只能学神术」，所以目录还要按
/// <c>spells.2da</c> 的 Cleric/Druid/Ranger/Paladin 列再筛掉纯奥术（PRC 的
/// <c>GetIsDivineSpell</c> 定义）。</item>
/// </list>
/// 本类按<b>真实法术 id</b>（RealSpellID）建索引，超魔变体塌缩到本体（同一法术取最低环，
/// 普通表优先于 Advanced Learning 池）。
/// </summary>
public static class ArchvSpellbook
{
    public const int ClassArchivist = 190;

    /// <summary>PRC 升级窗口的 id（`prc_nui_consts.nss` 的 `NUI_LEVEL_UP_WINDOW_ID`）。</summary>
    public const string PrcLevelUpWindowId = "prcLevelUpNui";

    /// <summary>PRC 升级窗口要开给哪个职业（`NUI_LEVEL_UP_SELECTED_CLASS_VAR`）。</summary>
    public const string NuiLevelUpClassVar = "NUILevelUpSelectedClass";

    /// <summary>PRC 卷宗准备法术窗口的 id（`PRC_ARCHIVIST_PREP_NUI_WINDOW_ID`）。</summary>
    public const string PrcPrepWindowId = "prc_archivist_prep";

    /// <summary>PRC 招式准备窗口的 id（`PRC_MANEUVER_READY_NUI_WINDOW_ID`）。</summary>
    public const string PrcManeuverReadyWindowId = "prc_maneuver_ready";

    /// <summary>
    /// 卷宗的选择/准备已经由 OW 自己的界面接管，所以这些 **PRC 自制 NUI 不再弹出**：
    /// <list type="bullet">
    /// <item><c>prcLevelUpNui</c>：升级选法术/招式；</item>
    /// <item><c>prc_archivist_prep</c>：卷宗「准备法术」窗口（进游戏时会自己弹出来）。</item>
    /// </list>
    /// 其它职业不受影响。
    /// </summary>
    public static bool SuppressesNui(World w, Creature c, string windowId)
    {
        if (windowId.Length == 0) return false;
        bool levelUp = string.Equals(windowId, PrcLevelUpWindowId, StringComparison.OrdinalIgnoreCase);
        bool maneuverReady = string.Equals(windowId, PrcManeuverReadyWindowId, StringComparison.OrdinalIgnoreCase);
        // 武术（ToB）职业：招式学习已进原生升级界面；准配备在法书面板里做，PRC 的招式准备窗口也不再弹。
        if ((levelUp || maneuverReady) && HasManeuverClass(w, c)) return true;
        // 自发施法职业（术士、天佑者、战法师……）：学法术、换法术、高阶学习都在 OW 的升级界面里做（SpontaneousLearning）。
        // PRC 开窗前把职业写进 NUILevelUpSelectedClass（prc_nui_lv_inc.nss OpenNUILevelUpWindow）。
        if (levelUp && SpontaneousLearning.Handles(w, c.Locals.Ints.GetValueOrDefault(NuiLevelUpClassVar, -1))) return true;
        // PRC8 原版灵能：异能在 OW 的升级界面和「灵能」界面里学（PrcPsionicLearning）。
        if (levelUp && PrcPsionics.Active(w, c.Locals.Ints.GetValueOrDefault(NuiLevelUpClassVar, -1))) return true;
        // PRC8 的祈唤、真名、暗影奥秘：升级时在 OW 的升级界面里学（PrcKnownLearning），没学满的（新角色第 1 级等）在 OW 法术书里补学，
        // PRC 的窗口一律不弹（使用者 12-04「操作模式要现代化」）。
        if (levelUp && PrcKnownLearning.Handles(w, c.Locals.Ints.GetValueOrDefault(NuiLevelUpClassVar, -1))) return true;
        if (ClassIndex(c) < 0) return false;
        return levelUp || string.Equals(windowId, PrcPrepWindowId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>身上有没有带招式表的职业（Crusader / Swordsage / Warblade）。</summary>
    static bool HasManeuverClass(World w, Creature c)
    {
        foreach (var cc in c.Classes)
            if (PrcManeuvers.Exists(w, cc.Class)) return true;
        return false;
    }

    /// <summary>一个可学条目。<see cref="AdvancedLearning"/> 对应 cls_spell_archv 的 AL 列。</summary>
    public readonly record struct Learnable(int Row, int Spell, int Level, int RequiredFeat, bool AdvancedLearning);

    /// <summary>
    /// 目录体检数据：普通表 / Advanced Learning 池各多少。<see cref="Rows"/> 是
    /// <see cref="PrcSpellLists.ReadTable"/> 读出的有效行（Level 0-9，已剔除 <c>****</c> 行）。
    /// <see cref="DroppedArcane"/> 是被筛掉的纯奥术**行**数（含超魔变体），
    /// <see cref="DroppedArcaneSpells"/> 是其中不同法术的个数。
    /// </summary>
    public readonly record struct CatalogStats(
        int Rows, int Spells, int Normal, int Advanced, int DroppedArcane, int DroppedArcaneSpells);

    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly ConditionalWeakTable<World, Dictionary<int, Learnable>> Catalogs = [];
    static readonly ConditionalWeakTable<World, StrongBox<CatalogStats>> CatalogStatsByWorld = [];
    static readonly ConditionalWeakTable<World, Dictionary<int, Learnable>> LevelUpCatalogs = [];

    /// <summary>可学目录：真实法术 id → 条目（超魔变体塌缩到最低环；纯奥术不进来）。</summary>
    public static Dictionary<int, Learnable> Catalog(World w)
    {
        if (Catalogs.TryGetValue(w, out var cached)) return cached;
        var name = PrcSpellLists.TableName(w, ClassArchivist);
        var (map, stats) = name.Length > 0
            ? BuildCatalog(w.Resources.TwoDA(name), w.Resources.TwoDA("spells"))
            : (new Dictionary<int, Learnable>(), new CatalogStats(0, 0, 0, 0, 0, 0));
        Catalogs.AddOrUpdate(w, map);
        CatalogStatsByWorld.AddOrUpdate(w, new StrongBox<CatalogStats>(stats));
        return map;
    }

    /// <summary>
    /// 升级候选目录。默认与 <see cref="Catalog"/> 相同（AL=0 普通表）；打开便利性 mod
    /// 「卷宗：全表选法术」后，改用整张 cls_spell_archv（含 AL=1 与纯奥术）。
    /// 抄录仍走 <see cref="Catalog"/>，所以 mod 不会让卷轴抄录绕过「只能学神术」。
    /// </summary>
    public static Dictionary<int, Learnable> LevelUpCatalog(World w)
    {
        if (!w.ArchvAllSpells) return Catalog(w);
        if (LevelUpCatalogs.TryGetValue(w, out var cached)) return cached;
        var name = PrcSpellLists.TableName(w, ClassArchivist);
        var map = name.Length > 0
            ? BuildCatalog(w.Resources.TwoDA(name), w.Resources.TwoDA("spells"), includeArcane: true).Map
            : [];
        LevelUpCatalogs.AddOrUpdate(w, map);
        return map;
    }

    public static Learnable? LevelUpFind(World w, int spell) =>
        LevelUpCatalog(w).TryGetValue(spell, out var entry) ? entry : null;

    /// <summary>
    /// 纯数据层：cls_spell_archv + spells.2da → 目录。测试不依赖游戏安装，直接用两张 2DA 调它。
    ///
    /// 过滤规则：
    /// <list type="bullet">
    /// <item>纯奥术（在 Bard/Wiz_Sorc 有环，且在四个神术列都没有环）一律不进目录——这正是
    /// 彩喷、酸雨暴混进来的入口；</item>
    /// <item>两边都没有列（PRC 自造、只存在于脚本里的法术）保留，避免把合法神术误伤；</item>
    /// <item>AL=1 的条目保留在目录里（抄卷轴仍可学，PRC 也允许），但升级候选会把它排除。</item>
    /// </list>
    /// </summary>
    public static (Dictionary<int, Learnable> Map, CatalogStats Stats) BuildCatalog(TwoDA archv, TwoDA spells, bool includeArcane = false)
    {
        var map = new Dictionary<int, Learnable>();
        var rows = PrcSpellLists.ReadTable(archv);
        int droppedArcane = 0;
        var droppedArcaneSpells = new HashSet<int>();
        foreach (var row in rows.Values)
        {
            bool arcane = PrcSpellLists.IsArcaneSpell(spells, row.Spell);
            bool divine = PrcSpellLists.IsDivineSpell(spells, row.Spell);
            if (!includeArcane && arcane && !divine)
            {
                droppedArcane++;
                droppedArcaneSpells.Add(row.Spell);
                continue;
            }
            var entry = new Learnable(row.Row, row.Spell, row.Level, row.RequiredFeat, row.AdvancedLearning);
            // 同一法术有本体 + 超魔变体：普通表优先，然后取低环，再优先不需要前置专长的那条。
            if (!map.TryGetValue(row.Spell, out var old) || Better(entry, old))
                map[row.Spell] = entry;
        }
        var stats = new CatalogStats(rows.Count, map.Count,
            map.Values.Count(e => !e.AdvancedLearning),
            map.Values.Count(e => e.AdvancedLearning), droppedArcane, droppedArcaneSpells.Count);
        return (map, stats);
    }

    static bool Better(Learnable a, Learnable b)
    {
        if (a.AdvancedLearning != b.AdvancedLearning) return !a.AdvancedLearning;
        if (a.Level != b.Level) return a.Level < b.Level;
        if ((a.RequiredFeat >= 0) != (b.RequiredFeat >= 0)) return a.RequiredFeat < 0;
        return a.Row < b.Row;
    }

    /// <summary>升级候选：只取普通表（AL=0）。PRC 的升级界面同样把 AL=1 排除在普通选择之外。</summary>
    public static IEnumerable<int> NormalSpellsOfLevel(World w, int level) => NormalSpellsOfLevel(Catalog(w), level);

    /// <summary>同上，纯数据层重载。</summary>
    public static IEnumerable<int> NormalSpellsOfLevel(Dictionary<int, Learnable> catalog, int level) =>
        catalog.Values.Where(e => !e.AdvancedLearning && e.Level == level)
            .OrderBy(e => e.Row).Select(e => e.Spell);

    /// <summary>
    /// 升级候选：默认只取 AL=0 的普通表；打开「卷宗：全表选法术」后取整张表（含 AL=1 与纯奥术）。
    /// </summary>
    public static IEnumerable<int> LevelUpSpellsOfLevel(World w, int level)
    {
        bool all = w.ArchvAllSpells;
        return LevelUpCatalog(w).Values
            .Where(e => (all || !e.AdvancedLearning) && e.Level == level)
            .OrderBy(e => e.Row).Select(e => e.Spell);
    }

    /// <summary>目录体检数据（第一次调用时构建目录）。</summary>
    public static CatalogStats Statistics(World w)
    {
        Catalog(w);
        return CatalogStatsByWorld.TryGetValue(w, out var box) ? box.Value : default!;
    }

    public static bool Exists(World w) => Catalog(w).Count > 0;

    public static Learnable? Find(World w, int spell) =>
        Catalog(w).TryGetValue(spell, out var entry) ? entry : null;

    /// <summary>
    /// 卷宗学者能学到这个法术的根本前提：它在筛过纯奥术的目录里。
    /// 注意这不再是「只要在 cls_spell_archv 里就算」——那张表里也有纯奥术的 Advanced Learning 条目。
    /// </summary>
    public static bool IsDivineForArchivist(World w, int spell) => Find(w, spell) is not null;

    /// <summary>
    /// 能学的最高环：PRC 用的是 <c>GetMaxSpellLevelForCasterLevel(ARCHIVIST, casterLevel)</c>，
    /// 也就是按「施法者等级」（秘术师等进阶会推高），不是职业等级。
    /// </summary>
    public static int MaxSpellLevel(World w, int classLevel) =>
        classLevel <= 0 ? 0 : ProgressionRules.MaxSpellLevel(w, ClassArchivist, classLevel);

    /// <summary>同上，但用角色真正的施法者等级（含进阶职业提供的部分）。</summary>
    public static int MaxSpellLevelFor(World w, Creature c) =>
        ProgressionRules.MaxSpellLevel(w, ClassArchivist, CreatureRules.CasterLevel(w, c, ClassArchivist));

    static int ClassIndex(Creature c) => c.Classes.FindIndex(x => x.Class == ClassArchivist);

    public static int ClassLevel(Creature c) =>
        ClassIndex(c) is var i && i >= 0 ? c.Classes[i].Level : 0;

    /// <summary>原生法术书里有没有这个法术（任一环的列表）。</summary>
    public static bool Knows(Creature c, int spell)
    {
        int ci = ClassIndex(c);
        if (ci < 0) return false;
        var cc = c.Classes[ci];
        for (int lvl = 0; lvl < 10; lvl++)
            if (cc.KnownSpells[lvl].Contains(spell)) return true;
        return false;
    }

    /// <summary>
    /// 把法术加进原生法术书，环位取目录里的环（PRC 也是按目录环存进对应数组）。
    /// false 表示没有卷宗职业、法术不在目录里、或已经会了。
    /// </summary>
    public static bool Learn(World w, Creature c, int spell)
    {
        int ci = ClassIndex(c);
        if (ci < 0) return false;
        if (Find(w, spell) is not { } entry) return false;
        if (Knows(c, spell)) return false;
        c.Classes[ci].KnownSpells[Math.Clamp(entry.Level, 0, 9)].Add(spell);
        return true;
    }

    /// <summary>
    /// 抄录的 Lore 检定难度：<c>DC = 15 + spells.2da 的 Cleric 环</c>；Cleric 列为空或是 0 时改用
    /// <c>Innate</c>（<c>prc_archv_lspell.nss:101-107</c>）。
    /// 不是 cls_spell_archv 的环——领域法术在两张表里往往不同，用错了 DC 会偏。
    /// </summary>
    public static int LoreDc(World w, int spell)
    {
        var spells = w.Resources.TwoDA("spells");
        int level = Spells.ForkSpellLevels.ColumnLevel(w, spell, "Cleric");
        if (level <= 0) level = spells.GetInt(spell, "Innate", 0);
        return 15 + Math.Max(0, level);
    }

    /// <summary>The skill that copies a prayer: Spellcraft by the book (PH p.179, request 738), PRC's Lore under the classic rules.</summary>
    static (int Skill, string Name) ScribeSkill(World w) =>
        Combat.ForkClassRules.Pnp(w) ? (SkillIds.Spellcraft, "Spellcraft") : (SkillIds.Lore, "Lore");

    static string FailVar(int spell) => $"PRC_Archivist_Fail_{spell}";

    /// <summary>抄录检查的结论；<see cref="Reason"/> 是给玩家看的失败原因（成功时为 null）。</summary>
    public readonly record struct ScribeCheck(bool Ok, string? Reason, int Spell, int Level, bool NeedsLoreCheck);

    /// <summary>
    /// 逐条对应 PRC 的 <c>prc_archv_lspell.nss</c>：
    /// 是卷轴 → 找出它施放的法术 → 在卷宗目录里（= 神术）→ 环不超过这个施法者等级的上限
    /// → 环不超过 智力−10 → 有前置专长的要满足 → 不能重复
    /// → 之前 Lore 失败过且 Lore 没长进就不给再试。Lore 检定本身在 <see cref="Scribe"/> 里掷。
    /// </summary>
    public static ScribeCheck Check(World w, Creature c, Item item) => Check(w, c, item, ClassArchivist);

    /// <summary>同上，但指定「学进哪个职业的法术书」——将来加别的抄录职业时用它区分。</summary>
    public static ScribeCheck Check(World w, Creature c, Item item, int classId)
    {
        var none = new ScribeCheck(false, null, -1, -1, false);
        if (c.IsDead || !c.Commandable) return none;
        int ci = c.Classes.FindIndex(x => x.Class == classId);
        if (ci < 0 || classId != ClassArchivist) return none;
        if (w.Inventory.Owner(item) != c || !IsScrollLike(item))
            return new(false, UiString(w, 53309, "You cannot learn anything from that item."), -1, -1, false);

        int spell = ScrollSpell(w, item);
        if (spell < 0)
            return new(false, UiString(w, 53309, "You cannot learn anything from that item."), -1, -1, false);

        if (Find(w, spell) is not { } entry)
            return new(false, UiString(w, 16789885, "You can only learn Divine spells."), spell, -1, false);

        if (entry.Level > MaxSpellLevelFor(w, c))
            return new(false, UiString(w, 68612, "You have not achieved the required level to learn that spell."), spell, entry.Level, false);

        int intScore = CreatureRules.AbilityScore(w, c, NwRules.AbilityInt);
        if (entry.Level > intScore - 10)
            return new(false, UiString(w, 68613, "You do not have the minimum attribute required to learn this spell."), spell, entry.Level, false);

        if (entry.RequiredFeat >= 0 && !CreatureRules.HasFeat(w, c, entry.RequiredFeat, ignoreUses: true))
            return new(false, null, spell, entry.Level, false);

        if (Knows(c, spell))
            return new(false, UiString(w, 53308, "You already have that spell in your spellbook."), spell, entry.Level, false);

        // 之前失败过、之后 Lore 没提升：不许再试（PRC 的行为）
        int failedAt = c.Locals.Ints.GetValueOrDefault(FailVar(spell));
        var (skill, skillName) = ScribeSkill(w);
        if (failedAt > 0 && CreatureRules.SkillRank(w, c, skill) <= failedAt)
            return new(false, $"You must improve your {skillName} skill before you can try again.", spell, entry.Level, false);

        return new(true, null, spell, entry.Level, true);
    }

    /// <summary>真正抄录：Lore 检定 → 消耗一张 → 记进原生法术书。返回 (成功, 给玩家的提示)。</summary>
    public static (bool Ok, string Message) Scribe(World w, Creature c, Item item) => Scribe(w, c, item, ClassArchivist);

    /// <summary>同上，指定抄进哪个职业的书。</summary>
    public static (bool Ok, string Message) Scribe(World w, Creature c, Item item, int classId)
    {
        var check = Check(w, c, item, classId);
        if (!check.Ok) return (false, check.Reason ?? "");

        int spell = check.Spell;
        var (skill, skillName) = ScribeSkill(w);
        int rank = CreatureRules.SkillRank(w, c, skill);
        int dc = LoreDc(w, spell);
        if (!CreatureRules.SkillCheck(w, c, skill, dc))
        {
            c.Locals.Ints[FailVar(spell)] = rank;   // 记住失败时的技能等级
            return (false, $"{skillName} check failed (DC {dc}); you cannot learn this spell yet.");
        }

        ConsumeOne(w, item);
        c.Locals.Ints.Remove(FailVar(spell));
        Learn(w, c, spell);
        return (true, $"{SpellName(w, spell)} has been scribed into the {ClassName(w, classId)} spellbook.");
    }

    /// <summary>
    /// 这张卷轴现在能抄进哪些职业的书：≥2 个职业时客户端出二级菜单让你选，
    /// 只有 1 个就直接抄（对应「只有卷宗或只有法师时不显示二级菜单」）。
    /// 今天只有卷宗有抄录规则（PRC 的 <c>prc_archv_lspell.nss</c>；NWN1 从未实现法师抄卷）。
    /// </summary>
    public static List<(int Class, string Name)> Candidates(World w, Creature c, Item item)
    {
        var list = new List<(int, string)>();
        if (Check(w, c, item, ClassArchivist).Ok) list.Add((ClassArchivist, ClassName(w, ClassArchivist)));
        return list;
    }

    /// <summary>classes.2da 里的职业名（本地化后）。</summary>
    public static string ClassName(World w, int classId)
    {
        var classes = w.Resources.TwoDA("classes");
        int strref = classes.GetInt(classId, "Name", -1);
        return strref >= 0
            ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref)))
            : classes.Get(classId, "Label");
    }

    /// <summary>卷轴类物品：base item 是卷轴（75）或造物卷轴（105）。</summary>
    public static bool IsScrollLike(Item item) =>
        ItemRules.SpellStyle(item.BaseItem) is ItemRules.SpellItemStyle.Scroll or ItemRules.SpellItemStyle.CraftedScroll;

    /// <summary>卷轴施放的法术（第一个 Cast Spell 属性 → iprp_spells.SpellIndex），没有就是 −1。</summary>
    public static int ScrollSpell(World w, Item item)
    {
        var ipSpells = w.Resources.TwoDA("iprp_spells");
        foreach (var p in item.Properties)
            if (p.Valid && p.Type == ItemRules.PropCastSpell)
                return ipSpells.GetInt(p.SubType, "SpellIndex", -1);
        return -1;
    }

    static void ConsumeOne(World w, Item item)
    {
        if (item.StackSize > 1) item.StackSize--;
        else w.Inventory.DestroyItem(item);
    }

    static string SpellName(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        int strref = t.GetInt(spell, "Name", -1);
        return strref >= 0
            ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref)))
            : t.Get(spell, "Label");
    }

    /// <summary>TLK 里的提示串（PRC 用的那几个 strref），取不到就用英文兜底。</summary>
    internal static string UiString(World w, uint strref, string fallback)
    {
        var text = w.Resources.TlkString(strref);
        return string.IsNullOrWhiteSpace(text) ? fallback : ProgressionRules.StripColors(text);
    }
}
