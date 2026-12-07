using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 武术招式的**恢复**（ToB p40），原生实现，不再借 PRC 的 <c>tob_*_recover</c> 脚本：
///
/// <list type="bullet">
/// <item><b>Warblade</b>：PnP 模式走「迅捷动作（须跟在本轮一次近战攻击后）或标准动作（本轮不做别的）」
/// 恢复**全部**已消耗的招式，恢复期间不能出招/换架势；经典规则下仍是 6 秒整轮等待。</item>
/// <item><b>Swordsage</b>：战斗中花一个全回合动作（6 秒）快速冥想，恢复**一个**已消耗的招式；
/// 脱战/未指定招式时走同一条 6 秒冥想，但不会凭空恢复全部。</item>
/// <item><b>Crusader</b>：没有「恢复」，它靠「本回合授予」机制。</item>
/// </list>
/// </summary>
public static class ManeuverRecovery
{
    /// <summary>Warblade 战斗中的整轮恢复时间（秒）。</summary>
    public const float RoundSeconds = 6f;

    /// <summary>脱战恢复需要的时间（秒）。</summary>
    public const float DelayedSeconds = 60f;

    /// <summary>Warblade 正在整轮恢复的到期时间（unix 秒）。</summary>
    public const string WarbladeUntilKey = "WarbladeRecoveryUntil";
    /// <summary>本轮正在恢复（招式灰掉，轮末结算）。</summary>
    public const string PendingKey = "WarbladeRecoverPending";

    static int Now() => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Warblade 整轮恢复还剩几秒（0 = 没有在恢复）。</summary>
    public static int Remaining(Creature c)
    {
        int until = c.Locals.Ints.GetValueOrDefault(WarbladeUntilKey);
        if (until <= Now()) return 0;
        return until - Now();
    }

    /// <summary>开始整轮恢复（Warblade）：设一个 6 秒的窗口，窗口内不能出招。</summary>
    public static void BeginRoundRecovery(Creature c) => c.Locals.Ints[WarbladeUntilKey] = Now() + (int)RoundSeconds;

    /// <summary>
    /// 军道之剑（PnP 回合规则下）：本轮内所有招式都灰掉，**本轮结束时**恢复全部。
    /// <list type="bullet">
    /// <item>还有迅捷动作：花掉迅捷，可以继续攻击；</item>
    /// <item>没有迅捷动作：改用标准动作（这轮停下来什么都不做）；</item>
    /// </list>
    /// 两条路线本轮都不能再用招式（把已准备的全部记成「已消耗」= 界面灰掉），
    /// 也不能换架势（见 <see cref="PrcManeuvers.NoteStanceCast"/>）。
    /// </summary>
    public static void BeginWarblade(World w, Creature c)
    {
        const int cls = 236;
        // PnP：迅捷动作那条路线必须「跟随同一轮的一次近战攻击」；没有攻击过就只能花标准动作。
        bool hasSwift = Combat.TurnEconomy.Check(w, c, Combat.TurnEconomy.Swift, true) is null;
        bool attacked = AttackedThisRound(w, c) || Combat.RulesToggles.LooseManeuverRecovery;
        bool swift = hasSwift && attacked;
        Combat.TurnEconomy.Note(w, c, swift ? Combat.TurnEconomy.Swift : Combat.TurnEconomy.Standard);
        if (!swift) StopAttacks(w, c);                 // 标准动作路线：这轮停下来，别再打
        var readied = PrcManeuvers.Readied(w, c, cls);
        // 恢复活力只算「真的有招式被消耗过」：先记下，下面把全部标灰后就分不出来了
        bool hadExpended = PrcManeuvers.Expended(w, c, cls).Count > 0;
        PrcManeuvers.MarkExpended(c, cls, readied);
        c.Locals.Ints[PendingKey] = hadExpended ? 2 : 1;
        w.Output?.FloatingText(c, swift ? "Recovery begins: no maneuvers this round (swift action)." : "Recovery begins: you stop this round and cannot use maneuvers (standard action).", false);
    }

    /// <summary>本轮是否已经进行过一次攻击（军道迅捷恢复的前置）。</summary>
    static bool AttackedThisRound(World w, Creature c)
    {
        if (w.System<Combat.CombatSystem>().TryState(c) is not { } st) return false;
        // NextAttack 是本轮攻击序列的下标：0 = 还没挥出任何一击；>0 = 已经攻击过。
        return st.NextAttack > 0;
    }

    /// <summary>标准动作路线：把这轮剩下的攻击停掉。</summary>
    static void StopAttacks(World w, Creature c) => w.System<Combat.CombatSystem>().EndAttackRound(c);

    /// <summary>本轮结束（下一轮开始）时结算：把「恢复中」的招式全部恢复。</summary>
    public static void EndRound(World w, Creature c)
    {
        int pending = c.Locals.Ints.GetValueOrDefault(PendingKey);
        if (pending <= 0) return;
        c.Locals.Ints.Remove(PendingKey);
        PrcManeuvers.ClearExpendedOf(c, 236);
        w.Output?.FloatingText(c, "Maneuvers recovered.", false);
        if (pending == 2) VitalRecovery(w, c);
    }

    /// <summary>恢复活力（Vital Recovery）专长号（PRC feat.2da）。</summary>
    public const int FeatVitalRecovery = 3636;
    /// <summary>恢复活力下次能生效的时间（unix 秒）。</summary>
    public const string VitalRecoveryKey = "VitalRecoveryUntil";

    /// <summary>
    /// 恢复活力（ToB p32；PRC <c>tob_inc_recovery</c> 的 <c>VitalRecovery</c>）：恢复一个或多个已消耗的招式时，
    /// 治疗 3＋角色等级点生命，每分钟一次。原生恢复不走 PRC 的 <c>RecoverExpendedManeuvers</c>，所以要在这里补上。
    /// </summary>
    public static void VitalRecovery(World w, Creature c)
    {
        if (!CreatureRules.HasFeat(w, c, FeatVitalRecovery, ignoreUses: true)) return;
        if (c.Locals.Ints.GetValueOrDefault(VitalRecoveryKey) > Now()) return;
        c.Locals.Ints[VitalRecoveryKey] = Now() + 60;
        int level = c.Classes.Sum(x => x.Level);
        HitPoints.Heal(w, c, level + 3);
    }

    /// <summary>
    /// 进阶职业「每遭遇一次」的能力跟着招式一起恢复（PRC <c>tob_inc_recovery</c> 的 <c>RecoverPrCAbilities</c>）：
    /// 玉凰法师的强化打击/瞬发打击、深石哨兵的唤醒石龙、永恒之刃的永恒训练与时之孤岛。
    /// PRC 只在它的脱战 60 秒恢复、休息、升级、进游戏时做；原生改成遭遇开始清空已消耗，那条脱战恢复不再走，
    /// 所以这些能力在两次休息之间只能用一次。这里在同样的时机补上。
    /// </summary>
    public static void RecoverPrestigeAbilities(World w, Creature c)
    {
        var ints = c.Locals.Ints;
        if (CreatureRules.ClassLevel(c, ClassJadePhoenixMage) > 0)
        {
            ints.Remove("JPM_Empowering_Strike_Expended");
            ints.Remove("JPM_Quickening_Strike_Expended");
        }
        if (CreatureRules.ClassLevel(c, ClassDeepstoneSentinel) > 0)
            ints.Remove("DPST_Awaken_Stone_Dragon_Expended");
        if (CreatureRules.ClassLevel(c, ClassEternalBlade) > 0)
        {
            ints.Remove("ETBL_Eternal_Training_Expended");
            ints.Remove("ETBL_Island_In_Time_Expended");
            // 永恒训练给的对某族加值同时拿掉（PRC：PRCRemoveEffectsFromSpell(ETBL_RACIAL_TYPE)）
            w.System<EffectSystem>().RemoveWhere(c, e => e.SpellId == SpellEternalTrainingRace);
            ForkMartial.ForgetLent(w, c);   // A15：永恒训练借来的招式到这场遭遇为止
        }
    }

    public const int ClassDeepstoneSentinel = 191, ClassJadePhoenixMage = 192, ClassEternalBlade = 196;
    /// <summary>PRC tob_move_const 的 ETBL_RACIAL_TYPE。</summary>
    public const int SpellEternalTrainingRace = 19315;

    /// <summary>本轮正在恢复（招式不可用、不能换架势）。</summary>
    public static bool Pending(Creature c) => c.Locals.Ints.GetValueOrDefault(PendingKey) > 0;

    /// <summary>
    /// 军道的「迅捷动作」恢复：这轮还有迅捷动作就立刻恢复全部，不占整轮。
    /// PnP 要求这个迅捷动作跟在一次近战攻击之后；这里按简化实现（不校验是否刚攻击过）。
    /// </summary>
    public static bool TrySwiftRecover(World w, Creature c, int cls)
    {
        if (Combat.TurnEconomy.Check(w, c, Combat.TurnEconomy.Swift, Combat.TurnEconomy.PnpMode) is not null) return false;
        Combat.TurnEconomy.Note(w, c, Combat.TurnEconomy.Swift);
        if (RecoverAll(w, c, cls)) VitalRecovery(w, c);
        w.Output?.FloatingText(c, "Maneuvers recovered (swift action).", false);
        return true;
    }

    /// <summary>清掉某个职业的「已消耗」名单（= 恢复全部）。</summary>
    public static bool RecoverAll(World w, Creature c, int cls) => PrcManeuvers.ClearExpendedOf(c, cls);

    /// <summary>只恢复一个招式（Swordsage 可选）。</summary>
    public static bool RecoverOne(World w, Creature c, int cls, int spell) => PrcManeuvers.UnExpend(c, cls, spell);

    /// <summary>三个职业的已消耗全部清空（脱战静养 1 分钟 / 遭遇结束时用）。</summary>
    public static void RecoverEverything(World w, Creature c)
    {
        bool any = false;
        foreach (int cls in new[] { 234, 235, 236 })
            if (PrcManeuvers.Exists(w, cls) && CreatureRules.ClassLevel(c, cls) > 0)
                any |= PrcManeuvers.ClearExpendedOf(c, cls);
        RecoverPrestigeAbilities(w, c);
        if (any) VitalRecovery(w, c);
    }

    /// <summary>
    /// 冥想结束、真正结算这一次恢复。按 PnP（ToB p40）：
    /// <list type="bullet">
    /// <item>军道（Warblade）：**一个整轮动作**恢复全部——战内战外都一样，没有「脱战 1 分钟」这回事
    ///   （那是 PRC 的实现取舍，不是 PnP）；</item>
    /// <item>剑圣（Swordsage）：**冥想 1 分钟**恢复全部；</item>
    /// <item>十字军（Crusader）：不恢复，靠每回合「授予」。</item>
    /// </list>
    /// </summary>
    public static void Apply(World w, Creature c, int cls, int spell)
    {
        if (cls == 236)
        {
            // 军道：迅捷动作（跟随一次近战攻击）或一整轮不动 → 恢复**全部**已消耗；这一轮不能再出招/换架势
            BeginRoundRecovery(c);
            bool any = RecoverAll(w, c, cls);
            w.Output?.FloatingText(c, "Maneuvers recovered.", false);
            if (any) VitalRecovery(w, c);
            return;
        }
        if (cls == 234) return;                       // 十字军没有恢复（靠每回合的授予）
        // 贤者之剑：一个全回合动作的快速冥想，**只恢复一个**已消耗的招式
        if (spell > 0)
        {
            bool one = RecoverOne(w, c, cls, spell);
            w.Output?.FloatingText(c, "1 maneuver recovered.", false);
            if (one) VitalRecovery(w, c);
        }
        else w.Output?.SendMessage(c, "A swordsage recovers one maneuver at a time: click recover on that maneuver in the spellbook.");
    }
}
