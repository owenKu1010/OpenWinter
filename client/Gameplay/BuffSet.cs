using OpenWinter.Client.Preferences;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// 快速增益的客户端半边：每个目标（自己 + 每个队友）各有一份方案，法术书只负责编辑，施放走
/// <c>cast-buff-set</c> 请求，由服务端逐条挑真实法术位。
///
/// 快速增益是游戏自带功能，不受便利性调整 marker 控制；便利性调整里只剩「瞬间施放」一个开关。
/// </summary>
public static class BuffSet
{
    /// <summary>「自己」那份方案的键。</summary>
    public const string Self = "";

    /// <summary>当前操控角色的名字，由 Main 接上 HUD 状态。方案按它分开存，每个角色一套。</summary>
    public static Func<string?>? OwnerSource;

    static string Owner => OwnerSource?.Invoke() ?? "";

    // ponytail: 按角色名区分，同名的两个角色会共用方案；要分开就得换成存档里稳定的角色 id。
    static BuffPlan? Find(List<BuffPlan> plans, string target)
    {
        string owner = Owner;
        return plans.Find(p => p.Owner == owner && p.Target == target);
    }

    /// <summary>某个目标的方案（没有就是个空表）。</summary>
    public static List<BuffEntry> Plan(string target) =>
        Find(Settings.Current.Convenience.BuffPlans, target)?.Spells ?? new List<BuffEntry>();

    public static bool Contains(string target, int spell, int cls) =>
        Plan(target).Exists(e => e.Spell == spell && e.Class == cls);

    /// <summary>把法术加进 / 移出某个目标的方案。</summary>
    public static void Toggle(string target, int spell, int cls, int meta) => Settings.Update(s =>
    {
        var plan = Find(s.Convenience.BuffPlans, target);
        if (plan == null)
        {
            plan = new BuffPlan { Owner = Owner, Target = target };
            s.Convenience.BuffPlans.Add(plan);
        }
        int at = plan.Spells.FindIndex(e => e.Spell == spell && e.Class == cls);
        if (at >= 0) plan.Spells.RemoveAt(at);
        else plan.Spells.Add(new BuffEntry { Spell = spell, Class = cls, Meta = meta });
    });

    /// <summary>
    /// 施放某个目标的方案。<paramref name="allyId"/> 是队友的 object id，0 表示对自己。
    /// </summary>
    public static int Cast(ClientSession session, string target, uint allyId = 0)
    {
        var list = Plan(target);
        if (list.Count == 0) return 0;
        session.Request("cast-buff-set", new
        {
            spells = list.ConvertAll(e => new { spell = e.Spell, @class = e.Class, meta = e.Meta }).ToArray(),
            target = allyId,
            instant = Settings.Current.Convenience.BuffInstant,
        });
        return list.Count;
    }
}
