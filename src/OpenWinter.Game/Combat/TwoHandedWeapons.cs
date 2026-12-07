using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// 哪些近战武器要两只手。正常由 baseitems.2da 决定：<c>WeaponWield</c> 4/8，或者 <c>WeaponSize</c> 大于体型。
/// PRC8 的 baseitems.2da 为了绕开一个握剑动画的 bug，把巨剑 / 巨斧 / 重连枷 / 三叉戟的 <c>WeaponSize</c>
/// 拍平成 3（和中型体型一样大）、<c>WeaponWield</c> 又留空，表里就看不出它们和长剑的区别。这几件原版基物
/// 在表里没写 <c>WeaponWield</c> 时按原版行为兜底；表里明确写了 <c>WeaponWield</c> 的仍然以表为准。
/// 猴爪（Monkey Grip，照 PRC8 的做法）：有这专长的角色能把这类「太大才双手」的武器单手持用。副手拿着东西时
/// 才真的算单手——没有 1.5 倍力量与猛力 +2N，攻击 -2；副手空着就照常双手持用。长杆、双头武器、弓弩不在此列。
/// </summary>
public static class TwoHandedWeapons
{
    /// <summary>原版里因为比中型体型大而双手的四件：巨剑、巨斧、重连枷、三叉戟。</summary>
    public static readonly IReadOnlySet<int> Oversized = new HashSet<int> { 13, 18, 35, 95 };

    /// <summary>
    /// 接口 680 (PHB p.113): light for a wielder of this size (the weapon is smaller than they are), or one-handed (their own
    /// size, an ordinary grip: baseitems.2da leaves WeaponWield blank for these).
    /// </summary>
    public static bool Light(TwoDA baseItems, int baseItem, int creatureSize) =>
        baseItem >= 0 && baseItem < baseItems.RowCount
        && WeaponSize(baseItems, baseItem, baseItems.GetInt(baseItem, "WeaponWield", 0)) is > 0 and var size && size < creatureSize;

    public static bool OneHanded(TwoDA baseItems, int baseItem, int creatureSize) =>
        baseItem >= 0 && baseItem < baseItems.RowCount && baseItems.GetInt(baseItem, "WeaponWield", 0) == 0
        && WeaponSize(baseItems, baseItem, 0) == creatureSize;

    /// <summary>
    /// 这一行要不要两只手（弓、弩、双头武器也算；盾、火把、生物武器、投掷武器不算）。
    /// <paramref name="monkeyGrip"/> 为真（角色有猴爪）时，因为「比体型大」才双手的那类可以单手持用。
    /// </summary>
    public static bool NeedsBothHands(TwoDA baseItems, int baseItem, int creatureSize, bool monkeyGrip = false, int larger = 0)
    {
        if (baseItem < 0 || baseItem >= baseItems.RowCount) return false;
        int wield = baseItems.GetInt(baseItem, "WeaponWield", 0);
        if (wield is 7 or 9 or 10 or 11) return false;           // 盾 / 生物武器 / 投石索 / 投掷武器
        if (wield is 4 or 5 or 6 or 8) return true;              // 长杆、弓、弩、双头
        if (Math.Max(WeaponSize(baseItems, baseItem, wield), larger > 0 ? 4 : 0) <= Math.Max(1, creatureSize)) return false;
        // 猴爪（PnP）：两只手改用一只手，随之失去 1.5 倍力量与猛力 +2N，攻击 -2（见 FeatAttackBonus）
        return !(monkeyGrip && MonkeyGripMakesItOneHanded(baseItems, baseItem, creatureSize, larger));
    }

    /// <summary>
    /// The same under the rules in force: with the tabletop rules, a weapon marked TwoHand in fork_weaponuse.2da (the
    /// spiked chain, which the tables hold as a small one-handed weapon) counts as a large one, two-handed for a medium
    /// creature and one-handed for a large one. Classic rules: as the table.
    /// </summary>
    public static bool NeedsBothHands(World w, int baseItem, int creatureSize, bool monkeyGrip = false) =>
        NeedsBothHands(w.Resources.TwoDA("baseitems"), baseItem, creatureSize, monkeyGrip, Larger(w, baseItem));

    /// <summary>
    /// A character saved under other rules may hold something beside a weapon that now takes both hands (see
    /// <see cref="Larger"/>): the off hand's item goes to the backpack as the character loads, and again when its round of attacks begins
    /// (the rules may have been switched since).
    /// </summary>
    public static void FreeOffHand(World w, Creature c)
    {
        if (c.Equipment.GetValueOrDefault(EquipSlot.RightHand) is not { } main || Larger(w, main.BaseItem) == 0
            || c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) is not { } off
            || !NeedsBothHands(w, main.BaseItem, c.Size, HasMonkeyGrip(w, c))) return;
        if (w.Inventory.Unequip(c, off, force: true) && c.IsPC) w.Output?.SendMessage(c, "Your weapon takes both hands: the other hand's item is put away.");
    }

    /// <summary>1 for a weapon the tabletop rules hold in two hands though its table row doesn't say so, else 0.</summary>
    public static int Larger(World w, int baseItem)
    {
        if (baseItem < 0 || !ForkManeuvers.On(w)) return 0;
        var t = w.Resources.TwoDA("fork_weaponuse");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == baseItem) return t.GetInt(i, "TwoHand", 0) == 1 ? 1 : 0;
        return 0;
    }

    /// <summary>
    /// 猴爪（Monkey Grip）只把「因为太大才要双手」的那一类改成单手；长杆 / 双头 / 弓弩不在其列。
    /// </summary>
    public static bool MonkeyGripMakesItOneHanded(TwoDA baseItems, int baseItem, int creatureSize, int larger = 0)
    {
        if (baseItem < 0 || baseItem >= baseItems.RowCount) return false;
        int wield = baseItems.GetInt(baseItem, "WeaponWield", 0);
        if (wield is 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11) return false;
        return Math.Max(WeaponSize(baseItems, baseItem, wield), larger > 0 ? 4 : 0) > Math.Max(1, creatureSize);
    }

    /// <summary>
    /// 武器体型。PRC 表把那四件拍平且没写 WeaponWield 时按原版的 4（大型）算：
    /// 3.5 里巨剑是中型生物的双手武器，大型生物拿就是单手（与原版 WeaponSize 4 对体型 4 的结果一致）。
    /// </summary>
    static int WeaponSize(TwoDA baseItems, int baseItem, int wield)
    {
        int size = baseItems.GetInt(baseItem, "WeaponSize", 0);
        return wield == 0 && Oversized.Contains(baseItem) ? Math.Max(size, 4) : size;
    }

    /// <summary>
    /// feat.2da 里 <c>LABEL</c> 为 MonkeyGrip 的**行号**——脚本里的 FEAT_* 常量就是行号（PRC8 的
    /// <c>prc_feat_const.nss</c> 写的是 <c>FEAT_MONKEY_GRIP = 5197</c>，对应表里第 5197 行；<c>FEAT</c> 列是另一个 id，别用）。
    /// 没有这张表 / 没有这个专长就是 -1。
    /// </summary>
    public static int MonkeyGripFeat(World world)
    {
        var feat = world.Resources.TwoDA("feat");
        return FeatCache.GetValue(feat, static table => new[] { FindMonkeyGrip(table) })[0];
    }

    static int FindMonkeyGrip(TwoDA table)
    {
        for (int r = 0; r < table.RowCount; r++)
        {
            var label = table.Get(r, "LABEL");
            if (label.Length == 0) continue;
            if (!string.Equals(label.Replace(" ", "").Replace("_", ""), "MonkeyGrip", StringComparison.OrdinalIgnoreCase)) continue;
            return r;
        }
        return -1;
    }

    static readonly ConditionalWeakTable<TwoDA, int[]> FeatCache = new();

    /// <summary>该角色有没有猴爪（PRC8 的 Monkey Grip）。装备规则用这个：有猴爪才准副手同时拿东西。</summary>
    public static bool HasMonkeyGrip(World world, Creature c)
    {
        int feat = MonkeyGripFeat(world);
        return feat > 0 && CreatureRules.HasFeat(world, c, feat, ignoreUses: true);
    }

    /// <summary>此刻是否用猴爪单手持用：有猴爪，而且副手拿着东西（武器、盾、火把都算）。伤害、命中、姿态用这个。</summary>
    public static bool UsesMonkeyGrip(World world, Creature c) =>
        c.Equipment.ContainsKey(EquipSlot.LeftHand) && HasMonkeyGrip(world, c);
}
