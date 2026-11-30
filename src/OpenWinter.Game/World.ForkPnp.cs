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
    bool _pnpSpontaneousCasting, _pnpNeutralClericInflict, _pnpDivinePower;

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

/// <summary>
/// 桌面规则下的神力术（Divine Power 按 3.5 结算）。总开关为经典时恒为 false。</summary>
    public bool PnpDivinePower
    {
        get => !ClassicRules && _pnpDivinePower;
        set => _pnpDivinePower = value;
    }

    // ---- 2026-11-30 主人拍板的细项（默认开 = PnP 行为；总开关选经典时一律关闭）----
    // 关掉某一项 = 这一项退回经典/原版行为，其余细项不受影响。

    bool _pnpTumbleAc = true, _pnpSpellcraftSave = true, _pnpVision = true, _pnpFiveFootStep = true,
        _pnpWaterDependency = true, _pnpLanguages = true,
        _pnpGrapple = true, _pnpQuickened = true;

    /// <summary>翻滚按 3.5：不再给 AC（关 = 每 5 基础级 +1，即经典规则）。</summary>
    public bool PnpTumbleAc
    {
        get => !ClassicRules && _pnpTumbleAc;
        set => _pnpTumbleAc = value;
    }

    /// <summary>法术辨识按 3.5：不再给对法术的豁免（关 = 每 5 基础级 +1，即经典规则）。</summary>
    public bool PnpSpellcraftSave
    {
        get => !ClassicRules && _pnpSpellcraftSave;
        set => _pnpSpellcraftSave = value;
    }

    /// <summary>黑暗视觉/盲感按种族距离（关 = 不限距离，即经典规则）。</summary>
    public bool PnpVision
    {
        get => !ClassicRules && _pnpVision;
        set => _pnpVision = value;
    }

    /// <summary>5 尺快步（关 = 没有通用 5 尺快步，即经典规则）。</summary>
    public bool PnpFiveFootStep
    {
        get => !ClassicRules && _pnpFiveFootStep;
        set => _pnpFiveFootStep = value;
    }

    /// <summary>水分依赖（关 = 没有，即经典规则）。</summary>
    public bool PnpWaterDependency
    {
        get => !ClassicRules && _pnpWaterDependency;
        set => _pnpWaterDependency = value;
    }

    /// <summary>语言系统（关 = 没有，即经典规则）。</summary>
    public bool PnpLanguages
    {
        get => !ClassicRules && _pnpLanguages;
        set => _pnpLanguages = value;
    }

    /// <summary>擒抱/绳技按 3.5（关 = 尾缠一轮、不能绑人，即经典规则）。</summary>
    public bool PnpGrapple
    {
        get => !ClassicRules && _pnpGrapple;
        set => _pnpGrapple = value;
    }

    /// <summary>瞬发与自发超魔按原书（关 = 原版施法，即经典规则）。</summary>
    public bool PnpQuickened
    {
        get => !ClassicRules && _pnpQuickened;
        set => _pnpQuickened = value;
    }
}
