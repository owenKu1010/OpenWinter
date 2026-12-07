using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>A castable spell as the spellbook and quickbar know it.</summary>
/// <param name="Subs">The sub-spells it is cast as (request 773); null or empty for none.</param>
/// <param name="Master">The spell this is a sub-spell of, whose slots and uses it spends; -1 for none.</param>
public sealed record SpellInfo(int Spell, string Name, string Icon, int TargetType, bool Hostile, int[]? Subs = null, int Master = -1);

/// <summary>
/// Casting from the client: self-only spells go off at once; others enter targeting mode and the
/// next click picks a creature/object or a point on the ground.
/// </summary>
public sealed class SpellCasting
{
    public required ClientSession Session;
    public required Interaction Interaction;
    public readonly Dictionary<int, SpellInfo> Info = new();

    /// <summary>Shows the spell's ground area (if it has one); the spellbook, quickbar and radial reuse this.</summary>
    public void ShowAoeFor(int spell, int meta = 0)
    {
        if (AoeShape(spell) is not { } aoe) return;
        var (mode, length, width, atSelf) = OpenWinter.Game.Rules.ForkMetaMagic.AimArea(meta, aoe.Mode, aoe.Length, aoe.Width, aoe.AtSelf);   // Widen and Sculpt Spell
        Interaction.ShowAoe(mode, length, width, atSelf, TintFor(spell), SuppressOnCreature(spell));
    }

    int TargetFlags(int spell) =>
        Session.Content is { } c ? c.Resources.TwoDA("spells").GetInt(spell, "TargetFlags", 0) : 0;

    /// <summary>
    /// 圈的颜色按 spells.2da 的 TargetFlags 来：会误伤队友 = 红，只伤敌 = 蓝，帮队友 = 绿，没标注 = 白。
    /// （原版也按这几个位着色，具体色板略有出入，这里按"对玩家意味着什么"取色。）
    /// </summary>
    Color TintFor(int spell)
    {
        Color tint = AreaTints.For(TargetFlags(spell)) switch
        {
            AreaTint.HarmsEveryone => new Color("ff5f4d"),
            AreaTint.HarmsEnemies => new Color("5aa8ff"),
            AreaTint.HelpsAllies => new Color("57d564"),
            _ => new Color("c8d8ff"),
        };
        tint.A = 0.9f;
        return tint;
    }

    /// <summary>TargetFlags bit32（SUPPRESS_WITH_TARGET）：光标悬停在生物身上时原版不画圈。</summary>
    bool SuppressOnCreature(int spell) => (TargetFlags(spell) & 32) != 0;

    readonly record struct AoeInfo(int Mode, float Length, float Width, bool AtSelf = false);

    /// <summary>
    /// 该法术瞄准时是否要画范围模板。原版对「有作用范围的法术」都会画，跟是否点地面无关
    /// （锥形/直线是从施法者朝鼠标方向伸出的）；只对自己生效的法术不画。
    /// </summary>
    public bool ShowsAoeCursor(int spell)
    {
        if (AoeShape(spell) is null) return false;
        if (Session.Content is not { } content) return true;
        int targetType = content.Resources.TwoDA("spells").GetInt(spell, "TargetType", 0);
        return (targetType & (2 | 4)) != 0;   // 目标里含生物(2) 或地面(4)
    }

    /// <summary>
    /// 法术的作用范围。顺序：PRC 脚本挖出来的真值（AoeScriptShapes）→ spells.2da 通用规则。
    /// spells.2da 的口径对齐 NWN:EE 的瞄准圈（spells.2da 的 TargetShape/TargetSizeX/Y/TargetFlags 就是给它用的）：
    ///   sphere  → X = 半径
    ///   hsphere → 圆环，X = 内半径、Y = 外半径
    ///   cone    → X = 轴向长度，全角恒 60°，顶点在施法者
    ///   rectangle → X 沿「施法者→落点」方向、Y 横向；
    ///               TargetFlags 含 16(ORIGIN_ON_SELF) 时从施法者向前伸出，否则以落点为中心
    /// </summary>
    AoeInfo? AoeShape(int spell)
    {
        if (Session.Content is not { } content) return null;
        var t = content.Resources.TwoDA("spells");
        if (AoeScriptShapes.Table.TryGetValue(spell, out var scripted))
            return new AoeInfo(scripted.Mode, scripted.Length, scripted.Width, scripted.AtSelf);
        string shape = t.Get(spell, "TargetShape").ToLowerInvariant();
        float x = t.GetFloat(spell, "TargetSizeX", 0f), y = t.GetFloat(spell, "TargetSizeY", 0f);
        int flags = t.GetInt(spell, "TargetFlags", 0);
        bool originOnSelf = (flags & 16) != 0;
        return shape switch
        {
            // flags 含 ORIGIN_ON_SELF 的球形/环形法术（反魔场、驱散亡灵、各种灵气）原点在施法者脚下
            "sphere" when x > 0 => new AoeInfo(0, x, x, originOnSelf),
            "hsphere" when x > 0 && y > x => new AoeInfo(6, x, y, originOnSelf),   // 内半径 X、外半径 Y
            "cone" when x > 0 => new AoeInfo(1, x, 0),
            // 从施法者向前的直线/走廊：沿向 = X，横向 = Y（闪电束 30×3）
            "rectangle" when x > 0 && originOnSelf => new AoeInfo(2, x, y > 0 ? y : 3f),
            // 落点居中的墙：横向 = Y（墙的长边）、沿向 = X（墙的厚度），火墙术 2×10
            "rectangle" when x > 0 => new AoeInfo(4, y > 0 ? y : x, x),
            _ => null,
        };
    }

    public void Cast(int spell, int cls = -1, int meta = 255, bool spontaneous = false)
    {
        Info.TryGetValue(spell, out var info);
        // TargetType bits: 1 self, 2 creature, 4 ground, 8 item, 16 door, 32 placeable, 64 trigger.
        if (info == null || info.TargetType is 0 or 1)
        {
            Session.Request("cast-spell", new { spell, @class = cls, meta, spontaneous, pnp = Settings.Current.Interface.TurnRules == 1 });
            return;
        }
        // 范围法术：在地上画作用范围（形状/尺寸见 AoeShape）
        if (ShowsAoeCursor(spell)) ShowAoeFor(spell, meta);
        Interaction.Targeting = (target, ground) =>
        {
            Interaction.Targeting = null;
            if (target != null)
            {
                uint first = target.ObjectId;
                PickRays(spell, cls, first, more => Session.Request("cast-spell", more == null
                    ? new { spell, @class = cls, meta, spontaneous, pnp = Settings.Current.Interface.TurnRules == 1, target = first, targets = (uint[]?)null }
                    : new { spell, @class = cls, meta, spontaneous, pnp = Settings.Current.Interface.TurnRules == 1, target = first, targets = more }));
            }
            else if (ground is { } g && (info.TargetType & 4) != 0) Session.Request("cast-spell", new { spell, @class = cls, meta, spontaneous, pnp = Settings.Current.Interface.TurnRules == 1, pos = new[] { g.X, g.Y, g.Z } });
        };
        if ((info.TargetType & 8) != 0)
            Interaction.ItemTargeting = item => Session.Request("cast-spell", new { spell, @class = cls, meta, spontaneous, target = item });
    }

    /// <summary>Each class's caster level as the quick-cast panel last heard it (class id → level).</summary>
    public readonly Dictionary<int, int> ClassCasterLevels = new();

    /// <summary>
    /// Request 129: a ray spell's rays go to targets the caster picks (PHB 3.5 p.274, scorching ray). How many more than the
    /// first the spell fires at this caster level, from the module's fork_rays.2da as the server reckons it (one ray, one more
    /// every Every levels past From, Max at most, Count caps it); 0 for any other spell and under the classic rules.
    /// </summary>
    public int ExtraRays(int spell, int cls)
    {
        if (Session.Content is not { } content || Settings.Current.Gameplay.ClassicRules) return 0;   // the server keeps no list under the classic rules
        var t = content.Resources.TwoDA("fork_rays");
        int level = cls >= 0 && ClassCasterLevels.TryGetValue(cls, out int l) ? l : _casterLevel;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell) continue;
            int every = t.GetInt(r, "Every", 0), max = Math.Max(1, t.GetInt(r, "Max", 1));
            int count = every <= 0 ? max : Math.Clamp(1 + (level - t.GetInt(r, "From", 1)) / every, 1, max);
            if (t.GetInt(r, "Count", 0) is > 0 and var chosen) count = Math.Min(count, chosen);
            return Math.Min(count - 1, 15);
        }
        return 0;
    }

    /// <summary>
    /// After the first target of a ray spell: the player clicks a creature for each further ray (the same one again is
    /// allowed), and a right click sends the rest at the first (the server reads a short list that way). <paramref name="send"/>
    /// gets the list, or null at once when the spell has no more rays.
    /// </summary>
    public void PickRays(int spell, int cls, uint first, Action<uint[]?> send)
    {
        int extra = ExtraRays(spell, cls);
        if (extra <= 0) { send(null); return; }
        var picked = new List<uint>();
        string name = Info.GetValueOrDefault(spell)?.Name ?? "";
        if (name.Length == 0 && Session.Content?.Resources is { } res)
            name = uint.TryParse(res.TwoDA("spells").Get(spell, "Name"), out uint strref) && res.TlkString(strref) is { Length: > 0 } said ? said : "";
        var hint = RayHint.Show(Interaction, name, extra);
        void Done() { Interaction.Targeting = null; hint.Close(); send(picked.ToArray()); }
        Interaction.Targeting = (target, ground) =>
        {
            if (target == null && ground == null) { Done(); return; }   // right click: the rest hit the first
            if (target is not Views.CreatureView || target.ObjectId == Session.ControlledId) return;
            picked.Add(target.ObjectId);
            hint.Set(extra - picked.Count);
            if (picked.Count >= extra) Done();
        };
    }

    /// <summary>最近一次施法的施法者等级（快捷施法用它判断这一环还能不能放）。</summary>
    int _casterLevel = 1;
    public int CasterLevel => _casterLevel;
    public void SetCasterLevel(int level) => _casterLevel = Math.Max(1, level);

    /// <summary>
    /// 用一次「招式」（feat）：走和法术一样的瞄准流程，然后把 use-feat 发给服务端。
    /// 服务端会施放 feat.2da.SPELLID 指向的派发 spell，PRC 的 tob_* 脚本接着管准备/消耗。
    /// 自身为目标（架势、增幅、应对这类 TARGETSELF=1）不进入选目标，直接对自己放。
    /// </summary>
    public void UseFeat(int feat, int turnCost = 0)
    {
        if (feat < 0) return;
        // PnP 猛力攻击：点专长弹挡位窗，不发 use-feat
        if (UI.PowerAttackWindow.Intercept(Session, feat)) return;
        bool pnp = Settings.Current.Interface.TurnRules == 1;
        if (FeatTargetsSelf(feat)) { Session.Request("use-feat", new { feat, turnCost, pnp }); return; }
        if (ShowsAoeCursor(feat)) ShowAoeFor(feat);
        Interaction.Targeting = (target, ground) =>
        {
            Interaction.Targeting = null;
            if (target != null) Session.Request("use-feat", new { feat, turnCost, pnp, target = target.ObjectId });
            else if (ground is { } g) Session.Request("use-feat", new { feat, turnCost, pnp, pos = new[] { g.X, g.Y, g.Z } });
            else Session.Request("use-feat", new { feat, turnCost, pnp });
        };
    }

    /// <summary>
    /// Casts a spell that a feat casts (a stolen spell, a PRC8 psionic power): the feat with the spell's sub, aimed as the
    /// spell itself is (its TargetType), so a ray picks a creature and a fireball the ground.
    /// </summary>
    public void CastByFeat(int feat, int sub, int spell)
    {
        if (feat < 0) return;
        bool pnp = Settings.Current.Interface.TurnRules == 1;
        Info.TryGetValue(spell, out var info);
        if (info == null || info.TargetType is 0 or 1) { Session.Request("use-feat", new { feat, sub, pnp }); return; }
        if (ShowsAoeCursor(spell)) ShowAoeFor(spell);
        Interaction.Targeting = (target, ground) =>
        {
            Interaction.Targeting = null;
            if (target != null)
            {
                uint first = target.ObjectId;
                PickRays(spell, -1, first, more =>   // request 781 (4)
                {
                    if (more == null) Session.Request("use-feat", new { feat, sub, pnp, target = first });
                    else Session.Request("use-feat", new { feat, sub, pnp, target = first, targets = more });
                });
            }
            else if (ground is { } g && (info.TargetType & 4) != 0) Session.Request("use-feat", new { feat, sub, pnp, pos = new[] { g.X, g.Y, g.Z } });
        };
    }

    /// <summary>feat.2da TARGETSELF = 1：这个专长只对自己（架势等），不需要选目标。</summary>
    public bool FeatTargetsSelf(int feat)
    {
        if (Session.Content is not { } content || feat < 0) return false;
        return content.Resources.TwoDA("feat").GetInt(feat, "TARGETSELF", 0) == 1;
    }
}
