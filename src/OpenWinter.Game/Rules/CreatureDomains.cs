using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 领域（domains）法术位。原版牧师每一环除了普通法术位之外还有一个**领域法术位**：可以从
/// 两个领域里任选一个该环的法术准备进去。这一格在存档里没有自己的编号，只靠
/// <c>MemorizedList&lt;n&gt;</c> 中那一条的 <c>SpellDomain</c> 标记认出来。
///
/// 本引擎建的牧师（建角 / 升级）从来不写这个标记，于是领域这条线一直是死的：
/// 格子数不含领域位、书里没有领域位、领域法术哪里都准备不进去。这个文件负责把领域位
/// 补出来，并在法术位数量变化（升级、+感知装备、读档、换模块）之后让它始终指向每环
/// 普通法术位之后的那一格。
/// </summary>
public static partial class CreatureRules
{
    /// <summary>这个职业选不选领域（classes.2da 的 PickDomains）。</summary>
    public static bool PicksDomains(World w, int cls) =>
        cls >= 0 && w.Resources.TwoDA("classes").GetInt(cls, "PickDomains") == 1;

    /// <summary>角色选的两个领域（-1 = 没选，会被跳过）。</summary>
    public static IEnumerable<int> DomainsOf(CreatureClass cc) =>
        new[] { cc.Domain1, cc.Domain2 }.Where(d => d >= 0);

    /// <summary>领域 <paramref name="domain"/> 在第 <paramref name="level"/> 环给的法术，没有返回 -1。</summary>
    public static int DomainSpellAt(World w, int domain, int level)
    {
        if (domain < 0 || level < 1 || level > 9) return -1;
        return w.Resources.TwoDA("domains").GetInt(domain, $"Level_{level}", -1);
    }

    /// <summary>两个领域在这一环给的法术（去重，领域 1 在前）。</summary>
    public static List<int> DomainSpellsAt(World w, CreatureClass cc, int level)
    {
        var list = new List<int>(2);
        foreach (int d in DomainsOf(cc))
            if (DomainSpellAt(w, d, level) is var spell and >= 0 && !list.Contains(spell)) list.Add(spell);
        return list;
    }

    /// <summary>这一环该不该有领域法术位：有领域可选、领域在这一环有法术、这一环本来就放得出法术。</summary>
    public static bool HasDomainSlot(World w, Creature c, int classIndex, int level)
    {
        if (level < 1 || level > 9 || classIndex < 0 || classIndex >= c.Classes.Count) return false;
        var cc = c.Classes[classIndex];
        if (!PicksDomains(w, cc.Class)) return false;
        if (DomainSpellsAt(w, cc, level).Count == 0) return false;
        return SpellSlots(w, c, cc.Class, level) > 0;
    }

    /// <summary>这一环的领域法术位在 Memorized 里的下标；没有或数据坏掉返回 -1。</summary>
    public static int DomainSlotIndex(Creature c, int classIndex, int level)
    {
        int found = -1;
        foreach (var (i, lv, slot) in c.DomainSlots)
            if (i == classIndex && lv == level && slot > found) found = slot;
        return found;
    }

    /// <summary>
    /// 把所有领域法术位对齐到「普通法术位最后一格之后再一格」，并清掉重复 / 过期的标记。
    /// 位置变了就连着已经准备好的法术一起挪（原来是领域位，挪完还是领域位）。
    /// 幂等、开销小（职业数 × 10 环），可以在每次打开法术书、准备法术、休息时调用。
    /// </summary>
    public static void EnsureDomainSlots(World w, Creature c)
    {
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (!PicksDomains(w, cc.Class)) continue;
            for (int level = 1; level <= 9; level++)
            {
                var marked = new List<int>(2);
                foreach (var (i, lv, slot) in c.DomainSlots)
                    if (i == ci && lv == level) marked.Add(slot);
                int normal = SpellSlots(w, c, cc.Class, level);
                if (!HasDomainSlot(w, c, ci, level))
                {
                    // 没有领域位了（等级掉了、领域没了）：标记清掉，格子里的法术按普通已准备法术处理
                    foreach (int slot in marked) c.DomainSlots.Remove((ci, level, slot));
                    continue;
                }
                int want = normal;
                marked.Sort();
                if (marked.Contains(want))
                {
                    foreach (int slot in marked) if (slot != want) c.DomainSlots.Remove((ci, level, slot));
                    continue;
                }
                // 先试试搬到 want；want 那一格已经有普通法术的话宁可不搬（丢掉玩家准备的法术更糟）
                var list = cc.Memorized[level];
                int from = marked.Count > 0 ? marked[0] : -1;
                bool movable = from < 0 || want >= list.Count || list[want].Spell < 0;
                foreach (int slot in marked) c.DomainSlots.Remove((ci, level, slot));
                if (!movable)
                {
                    c.DomainSlots.Add((ci, level, from));
                    continue;
                }
                if (from >= 0 && from != want)
                {
                    while (list.Count <= Math.Max(from, want)) list.Add((-1, 0, false));
                    list[want] = list[from];
                    list[from] = (-1, 0, false);
                }
                c.DomainSlots.Add((ci, level, want));
            }
        }
    }

    /// <summary>
    /// 这一环领域法术位的下标（没有领域位返回 -1）。先把领域位对齐再取，
    /// 标记丢了就退回「普通法术位之后那一格」。
    /// </summary>
    public static int DomainSlotOf(World w, Creature c, int classIndex, int level)
    {
        if (!HasDomainSlot(w, c, classIndex, level)) return -1;
        EnsureDomainSlots(w, c);
        int index = DomainSlotIndex(c, classIndex, level);
        return index >= 0 ? index : SpellSlots(w, c, c.Classes[classIndex].Class, level);
    }
}
