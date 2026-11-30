namespace OpenWinter.Game;

/// <summary>
/// 本地分支的 PnP 细项开关（上游 v0.2.0-zh.6 之后的口径）。
///
/// 上游把「PnP 还是经典」合并成选人界面的一个总开关：<see cref="ClassicChoice"/> /
/// <see cref="ClassicRules"/>（模块变量 <c>OW_RULES_CLASSIC</c>，默认走 PnP，随存档与战役传递）。
/// 我们的三个细项开关保留为**二级开关**：总开关选了「经典」时三项一律关闭且不受设置影响；
/// 选了 PnP 时仍可由玩家单独关掉某一项。
///
/// 用计算属性实现，调用点（<c>w.PnpSpontaneousCasting</c> 之类）一行都不用改。
/// </summary>
public sealed partial class World
{
    bool _pnpSpontaneousCasting = true, _pnpNeutralClericInflict = true, _pnpDivinePower = true;

    /// <summary>桌面规则下的自发转换（牧师把准备法术换成治疗/伤害法术）。总开关为经典时恒为 false。</summary>
    public bool PnpSpontaneousCasting
    {
        get => !ClassicRules && _pnpSpontaneousCasting;
        set => _pnpSpontaneousCasting = value;
    }

    /// <summary>桌面规则下的中立牧师：能把准备的治疗法术自发转成伤害法术。总开关为经典时恒为 false。</summary>
    public bool PnpNeutralClericInflict
    {
        get => !ClassicRules && _pnpNeutralClericInflict;
        set => _pnpNeutralClericInflict = value;
    }

    /// <summary>桌面规则下的神力术（Divine Power 按 3.5 结算）。总开关为经典时恒为 false。</summary>
    public bool PnpDivinePower
    {
        get => !ClassicRules && _pnpDivinePower;
        set => _pnpDivinePower = value;
    }
}
