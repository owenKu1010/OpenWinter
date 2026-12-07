// 回合动作与进度条：D&D 3.5 / 九剑的动作经济。
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// 一轮里的动作消耗（D&amp;D 3.5 / 九剑）：标准 / 整轮 / 迅捷（每轮 1 次）/ 立即（每轮 1 次）/
/// 自由（不限）；另有不算动作的借机攻击和五尺快步。
///
/// **刷新按「轮边界」**：轮开始、轮结束、以及不攻击时的防御轮，三处都清一次。
/// 这样「在一轮最后一秒施法」会用到下一轮的标准动作，而第三次施法必须等再下一轮——
/// 短时间可能连着放两次，但整体节奏仍是一轮一次，综合是公平的（主人指定按这个口径）。
///
/// 规则模式（选项「回合动作规则」）：
///   NWN 经典 = 只统计/显示，不拦；
///   PnP      = 按规则拦：一轮一个标准/迅捷/立即动作，且全力攻击途中不能再做标准动作。
/// </summary>
public static class TurnEconomy
{
    public const int None = 0, Standard = 1, Move = 2, Swift = 3, Immediate = 4, Free = 5, FullRound = 6;

    /// <summary>PnP 规则模式（客户端选项同步过来）。轮边界重置借机攻击次数要用。</summary>
    public static bool PnpMode;

    /// <summary>PRC 自己的迅捷/移动标记（它用 DelayCommand(6.0) 清，轮边界我们也清一次）。</summary>
    static readonly string[] PrcMarkers = ["PRC_SwiftActionUsed", "PRC_MoveActionUsed"];

    static string Key(int cost) => cost switch
    {
        Standard => "OW_StandardActionUsed",
        Move => "OW_MoveActionUsed",
        Swift => "OW_SwiftActionUsed",
        Immediate => "OW_ImmediateActionUsed",
        FullRound => "OW_FullRoundActionUsed",
        _ => "",
    };

    /// <summary>记一次动作消耗（只写标记；清除统一由轮边界做）。整轮动作同时占掉标准 + 移动。</summary>
    public static void Note(World w, Creature c, int cost)
    {
        if (cost == FullRound)
        {
            c.Locals.Ints["OW_StandardActionUsed"] = 1;
            c.Locals.Ints["OW_MoveActionUsed"] = 1;
        }
        string key = Key(cost);
        if (key.Length == 0) return;
        // A second action of the kind in the round is the extra one a script gave (request 76 swift; request 563 item 4 move and standard).
        if (ExtraKey(cost) is { Length: > 0 } extra && Used(c, cost) && c.Locals.Ints.GetValueOrDefault(extra) > 0)
        {
            if (--c.Locals.Ints[extra] <= 0) c.Locals.Ints.Remove(extra);
            c.Locals.Ints[cost == Swift ? ExtraSwiftUsed : cost == Move ? ExtraMoveUsed : ExtraStandardUsed] = 1;   // only a swift marks the extra swift used (599 reads it); move and standard have their own
            return;
        }
        c.Locals.Ints[key] = 1;
    }

    /// <summary>
    /// Set by a script: this many more swift actions this round (request 76). The round's end clears it. When one
    /// is used <see cref="ExtraSwiftUsed"/> is 1 until the round ends, for the script that must know.
    /// </summary>
    public const string ExtraSwift = "OW_EXTRA_SWIFT", ExtraSwiftUsed = "OW_EXTRA_SWIFT_USED";

    /// <summary>
    /// Request 563 item 4 (psionic haste: one more move action this round): the same for a move or a standard action, creature local ints
    /// <see cref="ExtraMove"/> and <see cref="ExtraStandard"/> (how many more this round). The round's end clears them. A script sets them (SetLocalInt).
    /// </summary>
    public const string ExtraMove = "OW_EXTRA_MOVE", ExtraStandard = "OW_EXTRA_STANDARD", ExtraMoveUsed = "OW_EXTRA_MOVE_USED", ExtraStandardUsed = "OW_EXTRA_STANDARD_USED";

    static string ExtraKey(int cost) => cost switch { Swift => ExtraSwift, Move => ExtraMove, Standard => ExtraStandard, _ => "" };

    /// <summary>本轮是否已经用过这类动作。</summary>
    public static bool Used(Creature c, int cost) =>
        Key(cost) is { Length: > 0 } k && c.Locals.Ints.GetValueOrDefault(k) != 0;

    /// <summary>轮边界：所有动作刷新（标准/迅捷/立即，以及 PRC 的迅捷/移动标记）。</summary>
    public static void NewRound(Creature c)
    {
        foreach (int cost in new[] { Standard, Move, Swift, Immediate, FullRound })
            if (Key(cost) is { Length: > 0 } k) c.Locals.Ints.Remove(k);
        foreach (string m in PrcMarkers) c.Locals.Ints.Remove(m);
        // 接口 217: the feats used at once this round (fork_feataction PerRound).
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(Rules.ForkFeatActions.RoundPrefix, StringComparison.Ordinal)).ToList())
            c.Locals.Ints.Remove(key);
        c.Locals.Ints.Remove(ForkQuickDraw.DrawnLocal);   // request 776
        c.Locals.Ints.Remove(ExtraSwift);
        c.Locals.Ints.Remove(ExtraMove);
        c.Locals.Ints.Remove(ExtraStandard);
        c.Locals.Ints.Remove(ExtraSwiftUsed);
        c.Locals.Ints.Remove(ExtraMoveUsed);
        c.Locals.Ints.Remove(ExtraStandardUsed);
        c.Locals.Ints.Remove(Rules.ForkPsionics.BonusManifest);             // 接口 282: this round's only
        c.Locals.Ints.Remove(Rules.ForkPsionics.ManifestedThisRound);
        c.Locals.Ints.Remove(Rules.ForkPsionics.SchismUsed);                // request 668
        c.Locals.Ints.Remove(Rules.ForkPsionics.ExtraManifested);           // request 599
        c.Locals.Ints.Remove(Rules.ForkPsionics.NormalManifested);
        Rules.ForkBeholder.NewRound(c);
        SoulknifeRules.RoundBegins(c);   // a Defending mind blade's choice for the round (DMG p.225)
    }

    /// <summary>
    /// A script makes a creature pay an action (request 299; ow_inc OW_SpendAction): false, with the reason told to
    /// its player, when this round has none of that kind left. A standard or full-round action also takes what is left
    /// of the round's attacks. Outside combat and in the classic game it is always there.
    /// </summary>
    public static bool Spend(World w, Creature c, int cost)
    {
        if (cost is < Standard or > FullRound || c.IsDead) return false;
        if (Check(w, c, cost, PnpMode && !w.ClassicRules) is { } refusal)
        {
            ForkManeuvers.Tell(w, c, refusal);
            return false;
        }
        if (cost == Free) return true;
        if (c.InCombat && cost is Standard or FullRound) w.System<CombatSystem>().SpendRoundOf(c);
        Note(w, c, cost);
        return true;
    }

    /// <summary>遭遇开始：等同一次完整的动作刷新。</summary>
    public static void ResetForEncounter(Creature c) => NewRound(c);

    /// <summary>
    /// PnP 模式的闸门：返回 null = 允许；否则返回拒绝理由（调用方发给玩家）。
    /// <paramref name="pnp"/> 由客户端按选项带上来；NWN 经典模式下永远返回 null。
    /// </summary>
    public static string? Check(World w, Creature c, int cost, bool pnp)
    {
        if (!pnp) return null;
        // Request 647: nauseated (PHB): the only action is a single move action a turn.
        if (cost is Standard or FullRound or Swift or Immediate && OpenWinter.Game.Rules.ForkConditions.Has(c, OpenWinter.Game.Rules.ForkConditions.Nauseated))
            return "You are nauseated: you can only take a move action.";
        // 战斗外没有「轮」这回事：不限制、也不排队（脱战状态下标准/迅捷/立即随便用）
        if (!c.InCombat) return null;
        // Request 485: a living construct at 0 hit points is disabled (MM3, ECS): a move or a standard action each round, never both, no full-round action.
        if (OpenWinter.Game.Rules.ForkConstruct.Disabled(w, c))
        {
            if (cost == FullRound) return "You are disabled and cannot take a full-round action.";
            if (cost is Standard or Move && (Used(c, Standard) || Used(c, Move))) return "You are disabled: one move or standard action a round.";
        }
        // Request 533a: a zombie's single actions only (MM, zombie): one move or one standard action a round, never both; a charge (full-round) still lets it do both.
        if (OpenWinter.Game.Rules.ForkTemplates.SingleAction(c) && cost is Standard or Move && (Used(c, Standard) || Used(c, Move)))
            return "Single actions only: one move or one attack a round.";
        var s = w.System<CombatSystem>().TryState(c);
        // 本轮已经开始全力攻击：整轮动作被占掉，余下的攻击没打完之前不能再做标准动作
        if (cost == Standard && s is { RoundStart: >= 0 } && s.NextAttack < s.Plan.Count)
            return "You are making a full attack this round (a full-round action) and cannot take another standard action.";
        // 整轮动作：本轮的标准 + 移动都要空着；已经在全力攻击中也不能再插一个整轮动作。
        if (cost == FullRound)
        {
            if (Used(c, FullRound)) return "The full-round action of this round is already used.";
            if (s is { RoundStart: >= 0 } && s.NextAttack < s.Plan.Count)
                return "You are making a full attack this round (a full-round action) and cannot take another full-round action.";
            if (Used(c, Standard) || Used(c, Move))
                return "A full-round action needs both the standard and the move action of the round to be unused.";
            return null;
        }
        if (ExtraKey(cost) is { Length: > 0 } extra && Used(c, cost) && c.Locals.Ints.GetValueOrDefault(extra) > 0) return null;
        if (Used(c, cost)) return cost switch
        {
            Standard => "This round's standard action is already used.",
            Move => "This round's move action is already used.",
            Swift => "This round's swift action is already used.",
            Immediate => "This round's immediate action is already used.",
            _ => "This round's action of this kind is already used.",
        };
        return null;
    }
}
