using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 从卷轴把法术抄进法术书。
///
/// 谁来抄由数据决定：
/// <list type="bullet">
/// <item><b>NWN:EE 本体</b>：<c>classes.2da</c> 的 <c>LearnScroll</c> 列为 1 的职业能抄
/// （原版数据里是 法师 10 / 刺客 30 / CultistShatteredPeak 74 / Telflammar_Shadowlord 120）；</item>
/// <item><b>PRC 卷宗学者</b>（190）：<c>LearnScroll</c> 是空的，走它自己的脚本规则（<see cref="ArchvSpellbook"/>）。</item>
/// </list>
///
/// 一张卷轴可能同时能抄进好几个职业的书（经典 卷宗/法师/秘术师）：这时客户端出二级菜单让玩家选，
/// 只有一个职业能抄就直接抄。
/// </summary>
public static class ScrollScribing
{
    /// <summary>一个能学这张卷轴的职业。等级是该职业表里的环位。</summary>
    public readonly record struct Candidate(int Class, string Name, int Spell, int Level);

    /// <summary>检查结果（<see cref="Reason"/> 只在失败时给玩家看）。</summary>
    public readonly record struct CheckResult(bool Ok, string? Reason, int Spell, int Level);

    /// <summary>这张卷轴现在能抄进哪些职业的书；空 = 轮盘里不出现「学习法术」。</summary>
    public static List<Candidate> Candidates(World w, Creature c, Item item)
    {
        var list = new List<Candidate>();
        if (!ArchvSpellbook.IsScrollLike(item)) return list;

        if (ArchvSpellbook.ClassLevel(c) > 0)
        {
            var archv = ArchvSpellbook.Check(w, c, item);
            if (archv.Ok)
                list.Add(new(ArchvSpellbook.ClassArchivist,
                    ArchvSpellbook.ClassName(w, ArchvSpellbook.ClassArchivist), archv.Spell, archv.Level));
        }

        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in c.Classes)
        {
            if (cc.Class == ArchvSpellbook.ClassArchivist) continue;
            if (!LearnsScrolls(classes, cc.Class)) continue;
            var check = Check(w, c, item, cc.Class);
            if (check.Ok) list.Add(new(cc.Class, ArchvSpellbook.ClassName(w, cc.Class), check.Spell, check.Level));
        }
        return list;
    }

    /// <summary>
    /// 轮盘上「学习法术」给哪些职业：卷轴上有施法属性、生物有会抄卷轴的职业就给，学不学得会点了才判。
    /// 原版引擎就是这样——点了以后用对话表的提示说明为什么学不了（53308 已会、53309 学不到、68612 等级不够、
    /// 68613 属性不够、68614 对立学派）；以前检查不过就整个藏起来，玩家只看到「没有学习法术」，不知道原因。
    /// 能学的职业 <see cref="Candidate.Level"/> 是环位，学不了的是 −1。
    /// </summary>
    public static List<Candidate> Offers(World w, Creature c, Item item)
    {
        var list = new List<Candidate>();
        if (!ArchvSpellbook.IsScrollLike(item) || ArchvSpellbook.ScrollSpell(w, item) < 0) return list;
        if (ArchvSpellbook.ClassLevel(c) > 0)
        {
            var archv = ArchvSpellbook.Check(w, c, item);
            list.Add(new(ArchvSpellbook.ClassArchivist, ArchvSpellbook.ClassName(w, ArchvSpellbook.ClassArchivist),
                archv.Spell, archv.Ok ? archv.Level : -1));
        }
        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in c.Classes)
        {
            if (cc.Class == ArchvSpellbook.ClassArchivist || !LearnsScrolls(classes, cc.Class)) continue;
            var check = Check(w, c, item, cc.Class);
            list.Add(new(cc.Class, ArchvSpellbook.ClassName(w, cc.Class), check.Spell, check.Ok ? check.Level : -1));
        }
        return list;
    }

    /// <summary>NWN:EE 的 classes.2da.LearnScroll。</summary>
    public static bool LearnsScrolls(World w, int classId) => LearnsScrolls(w.Resources.TwoDA("classes"), classId);

    static bool LearnsScrolls(Aurora.Formats.TwoDA classes, int classId) =>
        classId >= 0 && classes.GetInt(classId, "LearnScroll", 0) == 1;

    /// <summary>
    /// 非卷宗职业的抄录检查（NWN:EE LearnScroll 职业）。不掷骰、不要钱、不消耗 Lore：
    /// 卷轴上的法术得在该职业的法术表里、环位不超过这个职业的施法者等级能给的上限、智力够（10+环）、不能重复。
    /// </summary>
    public static CheckResult Check(World w, Creature c, Item item, int classId)
    {
        var none = new CheckResult(false, null, -1, -1);
        if (c.IsDead || !c.Commandable) return none;
        int ci = c.Classes.FindIndex(x => x.Class == classId);
        if (ci < 0 || !LearnsScrolls(w, classId)) return none;
        if (w.Inventory.Owner(item) != c)
            return new(false, ArchvSpellbook.UiString(w, 53310, "You do not possess that item."), -1, -1);
        if (!ArchvSpellbook.IsScrollLike(item))
            return new(false, ArchvSpellbook.UiString(w, 53309, "You cannot learn anything from that item."), -1, -1);

        int spell = ArchvSpellbook.ScrollSpell(w, item);
        if (spell < 0) return new(false, ArchvSpellbook.UiString(w, 53309, "You cannot learn anything from that item."), -1, -1);

        int level = CreatureRules.SpellLevelFor(w, c, classId, spell);
        if (level < 0 || level > 9) return new(false, "This spell is not on your class spell list.", spell, -1);

        // A specialist cannot learn spells of its opposition school (dialog.tlk 68614): the school's fixed opposite,
        // or the schools it gave up (PnP), as for the spells it picks at level up.
        if (Opposed(w, c, c.Classes[ci], spell))
            return new(false, ArchvSpellbook.UiString(w, 68614, "You cannot learn spells from your school of opposition."), spell, level);

        // A prestige class that advances this class's casting (Mystic Theurge and the like) raises the level of
        // spells the class can scribe, so use the effective caster level, not the raw class level.
        int casterLevel = CreatureRules.CasterLevel(w, c, classId);
        if (level > ProgressionRules.MaxSpellLevel(w, classId, casterLevel))
            return new(false, ArchvSpellbook.UiString(w, 68612, "You have not achieved the required level to learn that spell."), spell, level);

        int intScore = CreatureRules.AbilityScore(w, c, NwRules.AbilityInt);
        if (level > intScore - 10)
            return new(false, ArchvSpellbook.UiString(w, 68613, "You do not have the minimum attribute required to learn this spell."), spell, level);

        if (c.Classes[ci].KnownSpells[level].Contains(spell))
            return new(false, ArchvSpellbook.UiString(w, 53308, "You already have that spell in your spellbook."), spell, level);

        return new(true, null, spell, level);
    }

    /// <summary>Whether the spell is of a school this class gave up: its specialty's fixed opposite (spellschools.2da
    /// Opposition), or under the PnP rules the schools chosen at specialisation and those barred by feats.</summary>
    static bool Opposed(World w, Creature c, CreatureClass cc, int spell)
    {
        if (!ForkSchools.MayLearn(w, c, cc.Class, spell)) return true;
        int school = Spells.SpellTable.School(w, spell);
        return school > 0 && cc.Barred.Count == 0 && cc.School > 0
            && w.Resources.TwoDA("spellschools").GetInt(cc.School, "Opposition", -1) == school;
    }

    /// <summary>真正抄录（消耗一张 → 写进该职业的原生法术书）。卷宗走自己的规则。</summary>
    public static (bool Ok, string Message) Scribe(World w, Creature c, Item item, int classId)
    {
        if (classId == ArchvSpellbook.ClassArchivist) return ArchvSpellbook.Scribe(w, c, item);

        var check = Check(w, c, item, classId);
        if (!check.Ok) return (false, check.Reason ?? "");

        int ci = c.Classes.FindIndex(x => x.Class == classId);
        if (item.StackSize > 1) item.StackSize--;
        else w.Inventory.DestroyItem(item);
        if (!c.Classes[ci].KnownSpells[check.Level].Contains(check.Spell))
            c.Classes[ci].KnownSpells[check.Level].Add(check.Spell);

        return (true, $"{SpellName(w, check.Spell)} has been scribed into the {ArchvSpellbook.ClassName(w, classId)} spellbook.");
    }

    static string SpellName(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        int strref = t.GetInt(spell, "Name", -1);
        return strref >= 0
            ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref)))
            : t.Get(spell, "Label");
    }
}
