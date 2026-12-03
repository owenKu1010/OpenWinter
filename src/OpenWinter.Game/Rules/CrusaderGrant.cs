using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 十字军（Crusader）的「授予」（granted）机制，原生实现，不再借 PRC 的 <c>tob_cru_*</c> 脚本。
///
/// PnP（ToB p40）：
/// <list type="number">
/// <item>遭遇开始时把**已准备**的招式洗牌，前 <c>ManeuversGranted</c> 个成为「授予」，
///   其余进「扣着」（withheld）名单；</item>
/// <item>之后每轮开始再随机授予 1 个扣着的招式；</item>
/// <item>所有已准备招式都已被授予时，改为**恢复全部已消耗**招式并重新洗牌授予。</item>
/// </list>
/// 存储沿用 PRC 的变量名（<c>ManeuverGranted&lt;i&gt;</c> / <c>ManeuverWithheld&lt;i&gt;</c>），
/// 这样界面上现成的「已授予」读取逻辑不用改。
/// </summary>
public static class CrusaderGrant
{
    public const int ClassCrusader = 234;

    static readonly Random Rng = new();

    static string GrantedKey(int i) => $"ManeuverGranted{i}";
    static string WithheldKey(int i) => $"ManeuverWithheld{i}";

    /// <summary>本职业这一级「每次授予几个」（cls_mvkn.ManeuversGranted + 额外授予专长）。</summary>
    /// <summary>本职业这一级「每次授予几个」——统一走 <see cref="PrcManeuvers.GrantedMax"/>（含「额外授予」专长）。</summary>
    public static int GrantedMax(World w, Creature c, int cls) =>
        PrcManeuvers.GrantedMax(w, c, cls, CreatureRules.ClassLevel(c, cls));

    /// <summary>遭遇开始：洗牌 → 授予前 N 个，其余扣着。</summary>
    /// <param name="midEncounter">
    /// true = 本次是「所有招式都已授予」后的重洗，不是遭遇开场：下一轮开始就要照常再开 1 个，
    /// 不能像开场那样跳过第一轮。
    /// </param>
    public static void BeginEncounter(World w, Creature c, bool midEncounter = false)
    {
        if (CreatureRules.ClassLevel(c, ClassCrusader) <= 0) return;
        ClearGrants(c);
        c.Locals.Ints["CrusEncounterRound"] = midEncounter ? 1 : 0;
        var readied = PrcManeuvers.Readied(w, c, ClassCrusader);
        if (readied.Count == 0) return;
        var deck = readied.OrderBy(_ => Rng.Next()).ToList();
        int granted = Math.Clamp(GrantedMax(w, c, ClassCrusader), 0, deck.Count);
        for (int i = 0; i < deck.Count; i++)
            c.Locals.Ints[i < granted ? GrantedKey(i + 1) : WithheldKey(i - granted + 1)] = deck[i];
    }

    /// <summary>每轮开始：扣着的还有就随机授予 1 个；都授予完了就恢复全部并重洗。</summary>
    public static void NewRound(World w, Creature c)
    {
        if (CreatureRules.ClassLevel(c, ClassCrusader) <= 0) return;
        if (!c.InCombat) return;
        // PnP：遭遇第一轮只有开场给的 2 个；从第一个回合**结束**起每轮再开 1 个。
        // 这里在「自己回合开始」时结算上一回合结束的开放，第一轮跳过。
        int round = c.Locals.Ints.GetValueOrDefault("CrusEncounterRound");
        c.Locals.Ints["CrusEncounterRound"] = round + 1;
        if (round == 0) return;
        var readied = PrcManeuvers.Readied(w, c, ClassCrusader);
        if (readied.Count == 0) return;

        var withheld = new List<int>();
        for (int i = 1; i <= 16; i++)
        {
            int v = c.Locals.Ints.GetValueOrDefault(WithheldKey(i));
            if (v <= 0) break;
            withheld.Add(v);
        }
        if (withheld.Count == 0)
        {
            // 全在手上：恢复全部已消耗，然后重新洗牌授予（PnP 的「再洗一轮」）
            if (PrcManeuvers.ClearExpendedOf(c, ClassCrusader)) ManeuverRecovery.VitalRecovery(w, c);
            BeginEncounter(w, c, midEncounter: true);
            return;
        }
        // 从扣着的里面随机发一张
        int pick = Rng.Next(withheld.Count);
        int spell = withheld[pick];
        withheld.RemoveAt(pick);
        // 重排扣着名单
        for (int i = 1; i <= 16; i++) c.Locals.Ints.Remove(WithheldKey(i));
        for (int i = 0; i < withheld.Count; i++) c.Locals.Ints[WithheldKey(i + 1)] = withheld[i];
        // 放到授予名单末尾
        int slot = 1;
        while (slot <= 16 && c.Locals.Ints.GetValueOrDefault(GrantedKey(slot)) > 0) slot++;
        if (slot <= 16) c.Locals.Ints[GrantedKey(slot)] = spell;
        w.Output?.FloatingText(c, $"{CrusaderManeuverName(w, c, spell)} is granted", false);
    }

    static void ClearGrants(Creature c)
    {
        for (int i = 1; i <= 16; i++)
        {
            c.Locals.Ints.Remove(GrantedKey(i));
            c.Locals.Ints.Remove(WithheldKey(i));
        }
    }

    static string CrusaderManeuverName(World w, Creature c, int spell)
    {
        foreach (var m in PrcManeuvers.Catalog(w, ClassCrusader))
            if (m.Spell == spell) return PrcManeuvers.Name(w, m);
        return "";
    }
}
