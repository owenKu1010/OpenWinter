using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC 的「九剑」（Tome of Battle）招式。三个武术职业（Crusader 234 / Swordsage 235 / Warblade 236）用
/// <c>cls_move_&lt;职业&gt;.2da</c> 做招式目录、<c>cls_mvkn_&lt;职业&gt;.2da</c> 做每个职业等级的名额曲线。
///
/// 关键事实（来自 PRC 脚本，见 `仿无冬2施法ui\OpenWinter适配\PRC武术职业招式-诊断报告.md`）：
/// - 「已学会」= 职业法术书里有没有这一行的 <c>SpellID</c>；PRC 的 <c>GetHasManeuver()</c> 查 <c>FeatID</c> 专长，
///   由 <see cref="ManeuverFeats"/> 按法术书回答；
/// - 「准备/消耗」是 PRC 脚本自己的局部变量，不需要我们管；
/// - 用一次招式 = 引擎施放 <c>feat.2da.SPELLID</c>（派发 spell）→ <c>tob_*_generic</c> → 真正的效果。
/// </summary>
public readonly record struct PrcManeuver(int Feat, int Marker, int Dispatch, int Spell, int Level, int Discipline, int Type, int Prereq, string Label);

public static class PrcManeuvers
{
    /// <summary>Crusader, swordsage and warblade.</summary>
    public static readonly int[] Classes = [234, 235, 236];

    public const int TypeStance = 1, TypeStrike = 2, TypeCounter = 3, TypeBoost = 4, TypeOther = 5;

    /// <summary>PRC 硬编码的流派限制（`tob_inc_tobfunc.nss:467-481`，位掩码）。</summary>
    public static int AllowedDisciplines(int cls) => cls switch
    {
        234 => 322,   // Crusader：虔心 2 + 石龙 64 + 白鸦 256
        235 => 245,   // Swordsage：漠风 1 + 钻魂 4 + 暮日 16 + 影手 32 + 石龙 64 + 虎爪 128
        236 => 460,   // Warblade：钻魂 4 + 铁心 8 + 石龙 64 + 虎爪 128 + 白鸦 256
        _ => 0,
    };

    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly ConditionalWeakTable<World, Dictionary<int, List<PrcManeuver>>> Cache = [];

    /// <summary>招式目录表名（小写）：classes.2da 的 FeatsTable 里把 FEAT 换成 MOVE。</summary>
    public static string TableName(World w, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable");
        if (feats.Length == 0) return "";
        var name = feats.Replace("FEAT", "MOVE", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
        return TableNameExists(w, name) ? name : "";
    }

    static bool TableNameExists(World w, string name) => w.Resources.TwoDA(name).RowCount > 0;

    public static bool Exists(World w, int cls) => Catalog(w, cls).Count > 0;

    public static List<PrcManeuver> Catalog(World w, int cls)
    {
        var perWorldCache = Cache.GetValue(w, _ => []);
        if (perWorldCache.TryGetValue(cls, out var cached)) return cached;
        var list = new List<PrcManeuver>();
        var name = TableName(w, cls);
        if (name.Length > 0)
        {
            var t = w.Resources.TwoDA(name);
            for (int row = 0; row < t.RowCount; row++)
            {
                int feat = t.GetInt(row, "FeatID", -1);
                int level = t.GetInt(row, "Level", -1);
                if (feat < 0 || level < 0) continue;
                list.Add(new PrcManeuver(
                    feat,
                    t.GetInt(row, "IPFeatID", -1),
                    t.GetInt(row, "SpellID", -1),
                    t.GetInt(row, "RealSpellID", -1),
                    level,
                    t.GetInt(row, "Discipline", 0),
                    t.GetInt(row, "Type", 0),
                    t.GetInt(row, "Prereqs", 0),
                    t.Get(row, "Label")));
            }
        }
        perWorldCache[cls] = list;
        return list;
    }

    /// <summary>该职业等级的名额：已知招式 / 可准备 / 已知架势（cls_mvkn_*, 行 = 职业等级 − 1）。</summary>
    public static (int Known, int Readied, int Stances) Budget(World w, int cls, int classLevel)
    {
        if (classLevel <= 0) return (0, 0, 0);
        var name = TableName(w, cls);
        if (name.Length == 0) return (0, 0, 0);
        var t = w.Resources.TwoDA(name.Replace("move", "mvkn", StringComparison.Ordinal));
        if (t.RowCount == 0) return (0, 0, 0);
        int row = Math.Clamp(classLevel - 1, 0, t.RowCount - 1);
        return (t.GetInt(row, "ManeuverKnown", 0), t.GetInt(row, "ManeuversReadied", 0), t.GetInt(row, "StancesKnown", 0));
    }

    /// <summary>
    /// 已学会的招式（返回**专长 id**，因为书页/准配备那边都按专长认条目）。
    ///
    /// 唯一来源是职业法术书 <c>cc.KnownSpells</c>（招式的派发法术 id，术士式「已知法术」）。
    /// 老存档里的招式专长由 <see cref="ManeuverFeats.Migrate"/> 搬进书里。
    /// </summary>
    public static HashSet<int> Known(World w, Creature c, int cls)
    {
        var catalog = Catalog(w, cls);
        var known = new HashSet<int>();
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci >= 0)
        {
            var cc = c.Classes[ci];
            for (int lvl = 0; lvl < 10; lvl++)
                foreach (var sp in cc.KnownSpells[lvl])
                    foreach (var m in catalog)
                        if (m.Spell == sp) known.Add(m.Feat);
        }
        return known;
    }

    /// <summary>
    /// 「准备招式 / 恢复招式」两个控制专长的 id：它们由职业等级 1 自动授予（`cls_feat_*` 里
    /// FeatLabel = ReadyManeuver / RecoverManeuvers、List=3、GrantedOnLevel=1），点一下就打开 PRC 的 NUI。
    /// Crusader 没有恢复专长（它的恢复是自动授予机制）。
    /// </summary>
    static readonly ConditionalWeakTable<World, Dictionary<int, (int Ready, int Recover)>> ControlCache = [];

    public static (int Ready, int Recover) Controls(World w, int cls)
    {
        var perWorldControl = ControlCache.GetValue(w, _ => []);
        if (perWorldControl.TryGetValue(cls, out var cached)) return cached;
        int ready = -1, recover = -1;
        var table = w.Resources.TwoDA("classes").Get(cls, "FeatsTable");
        if (table.Length > 0)
        {
            var t = w.Resources.TwoDA(table);
            for (int row = 0; row < t.RowCount; row++)
            {
                string label = t.Get(row, "FeatLabel");
                int feat = t.GetInt(row, "FeatIndex", -1);
                if (feat < 0) continue;
                if (ready < 0 && label.Contains("ReadyManeuver", StringComparison.OrdinalIgnoreCase)) ready = feat;
                if (recover < 0 && label.Contains("RecoverManeuver", StringComparison.OrdinalIgnoreCase)) recover = feat;
            }
        }
        perWorldControl[cls] = (ready, recover);
        return (ready, recover);
    }

    /// <summary>
    /// 武术家等级（Initiator Level，ToB p39）：本职等级 + 剑术进阶等级 + 其余等级的一半。
    /// 对应 PRC 的 <c>GetInitiatorLevel()</c>；进阶职业名单同 <c>GetBladeMagicPRCLevels()</c>。
    /// </summary>
    public static readonly int[] BladeMagicPrcClasses =
    [
        191, // Deepstone Sentinel
        192, // Jade Phoenix Mage
        193, // Bloodclaw Master
        194, // Ruby Knight Vindicator
        195, // Master of Nine
        196, // Eternal Blade
        197, // Shadow Sun Ninja
    ];

    public static int InitiatorLevel(World w, Creature c, int cls)
    {
        int classLevel = CreatureRules.ClassLevel(c, cls);
        if (classLevel <= 0) return 0;
        classLevel += BladeMagicPrcLevels(c);
        int hd = c.TotalLevel;
        return classLevel + Math.Max(0, hd - classLevel) / 2;
    }

    static int BladeMagicPrcLevels(Creature c)
    {
        int sum = 0;
        foreach (int cls in BladeMagicPrcClasses) sum += CreatureRules.ClassLevel(c, cls);
        return sum;
    }

    /// <summary>可准备数 = <c>cls_mvkn.ManeuversReadied</c> + 持久修正 + Swordsage 的额外准备专长。</summary>
    public static int ReadiedMax(World w, Creature c, int cls)
    {
        var (_, readied, _) = Budget(w, cls, CreatureRules.ClassLevel(c, cls));
        int extra = c.Locals.Ints.TryGetValue($"PRC_ManeuverList_{cls}_ReadyModifier", out int m) ? m : 0;
        // PRC8 keeps the prestige classes' readied maneuvers in a player's database, out of reach here: count them natively.
        extra = Math.Max(extra, Progression.MartialPrestige.Bonus(c, cls).Readied);
        if (cls == 235 && CreatureRules.HasFeat(w, c, 4097, ignoreUses: true)) extra += 1;   // FEAT_EXTRA_READIED_MANEUVER
        return Math.Max(0, readied + extra);
    }

    /// <summary>Crusader 的「本回合被授予」上限（cls_mvkn.ManeuversGranted + 额外授予专长）。其它职业为 0。</summary>
    public static int GrantedMax(World w, Creature c, int cls, int classLevel)
    {
        if (classLevel <= 0) return 0;
        var name = TableName(w, cls);
        if (name.Length == 0) return 0;
        var t = w.Resources.TwoDA(name.Replace("move", "mvkn", StringComparison.Ordinal));
        if (t.RowCount == 0 || t.ColumnIndex("ManeuversGranted") < 0) return 0;
        int row = Math.Clamp(classLevel - 1, 0, t.RowCount - 1);
        int max = t.GetInt(row, "ManeuversGranted", 0);
        if (c != null && CreatureRules.HasFeat(w, c, 4096, ignoreUses: true)) max += 1;   // FEAT_EXTRA_GRANTED_MANEVER
        return max;
    }

    /// <summary>
    /// Crusader 本回合被授予的招式（`ManeuverGranted&lt;i&gt;`，从 1 开始直到读到 0）。
    /// Crusader 的可用性来自「授予」，不是「准备名单」。
    /// </summary>
    public static List<int> Granted(World w, Creature c, int cls)
    {
        var list = new List<int>();
        for (int i = 1; i <= 16; i++)
        {
            int v = c.Locals.Ints.GetValueOrDefault($"ManeuverGranted{i}");
            if (v <= 0) break;
            list.Add(v);
        }
        return list;
    }

    /// <summary>战刃正在整轮恢复（`WarbladeRecoveryRound`，6 秒内不能出招）。</summary>
    public static bool Recovering(Creature c) =>
        ManeuverRecovery.Remaining(c) > 0 || c.Locals.Ints.GetValueOrDefault("WarbladeRecoveryRound") > 0;

    /// <summary>当前激活的架势（`TOBStanceOne` / `TOBStanceTwo`，值是真实效果 spell id；0 = 没开）。</summary>
    public static (int One, int Two) ActiveStances(Creature c) =>
        (c.Locals.Ints.GetValueOrDefault("TOBStanceOne"), c.Locals.Ints.GetValueOrDefault("TOBStanceTwo"));

    /// <summary>
    /// 施放了一个招式：记进「已消耗」（一场遭遇只能用一次）。
    /// 架势不消耗（随时切换）。
    /// </summary>
    public static void NoteManeuverCast(World w, Creature c, int spell)
    {
        if (spell <= 0 || ForkCheat.NoCost(c)) return;
        foreach (var cc in c.Classes)
        {
            if (!Exists(w, cc.Class)) continue;
            foreach (var m in Catalog(w, cc.Class))
            {
                if (m.Spell != spell) continue;
                if (m.Type == TypeStance) return;
                if (!Expended(w, c, cc.Class).Contains(spell)) MarkExpended(c, cc.Class, new[] { spell });
                return;
            }
        }
    }

    /// <summary>
    /// 能不能用这个招式（PnP：必须在「准备（readied）」里，十字军看「本回合授予」，
    /// 且本场遭遇没消耗过）。不是招式专长时直接放行。
    /// </summary>
    public static bool CanUse(World w, Creature c, int feat, out string why)
    {
        why = "";
        foreach (var cc in c.Classes)
        {
            if (!Exists(w, cc.Class)) continue;
            var m = Catalog(w, cc.Class).FirstOrDefault(x => x.Feat == feat);
            if (m.Feat != feat) continue;
            int cls = cc.Class;
            if (!ManeuverFeats.Known(w, c, feat)) { why = "You have not learned this maneuver."; return false; }
            if (m.Type == TypeStance) return true;                     // 架势随时可用，不消耗
            if (cls == 236 && Recovering(c)) { why = "You are recovering maneuvers this round and cannot use one."; return false; }
            if (cls == 234)
            {
                if (!Granted(w, c, cls).Contains(m.Spell)) { why = "This maneuver has not been granted yet (a crusader is granted maneuvers every turn)."; return false; }
            }
            else if (!Readied(w, c, cls).Contains(m.Spell))
            {
                why = "This maneuver is not on the prepared list: tick it on the Prepare page of the spellbook first.";
                return false;
            }
            if (Expended(w, c, cls).Contains(m.Spell)) { why = "This maneuver was already used in this encounter and needs to be recovered."; return false; }
            return true;
        }
        return true;
    }

    /// <summary>
    /// 施放了一个架势招式：写 <c>TOBStanceOne/Two</c>（和 PRC 的 <c>tob_inc_tobfunc.nss:949</c> 同一条规则：
    /// 第一格空就放第一格，否则放第二格）。这样 PRC 的架势脚本可以不用了。
    /// </summary>
    public static void NoteStanceCast(World w, Creature c, int spell)
    {
        if (spell <= 0) return;
        bool stance = false;
        foreach (var cc in c.Classes)
            if (Exists(w, cc.Class) && Catalog(w, cc.Class).Any(m => m.Spell == spell && m.Type == TypeStance))
            { stance = true; break; }
        if (!stance) return;
        if (ManeuverRecovery.Pending(c)) return;   // 恢复的这一轮不能换架势
        if (c.Locals.Ints.GetValueOrDefault("TOBStanceOne") > 0)
        {
            // PnP：同一时间只能一个架势；只有军道 20 级的 Stance Mastery
            // 或九剑宗师（195）2 级的 Dual Stance 才能同时保持两个。
            if (DualStanceAllowed(w, c)) c.Locals.Ints["TOBStanceTwo"] = spell;
            else { c.Locals.Ints["TOBStanceTwo"] = 0; c.Locals.Ints["TOBStanceOne"] = spell; }
        }
        else c.Locals.Ints["TOBStanceOne"] = spell;
    }

    /// <summary>PRC 提交准备后有 5 分钟冷却（`ReadyManeuverWar/Swd/Cru` + 300 秒）。我们记一个到期时间戳。</summary>
    public const int ReadyCooldownSeconds = 300;

    static string CooldownKey(int cls) => $"PRC_ManeuverReady_Until{cls}";

    /// <summary>还剩多少秒才能再次准备（0 = 可以）。</summary>
    public static int CooldownLeft(World w, Creature c, int cls)
    {
        int until = c.Locals.Ints.GetValueOrDefault(CooldownKey(cls));
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return until > now ? (int)(until - now) : 0;
    }

    public static void StartCooldown(Creature c, int cls, int seconds = ReadyCooldownSeconds) =>
        c.Locals.Ints[CooldownKey(cls)] = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds);

    static string ReadiedKey(int cls) => $"ManeuverReadied{cls}";
    static string ExpendedKey(int cls) => $"ManeuverExpended{cls}";

    static List<int> IdList(Creature c, string countKey)
    {
        var list = new List<int>();
        int count = c.Locals.Ints.GetValueOrDefault(countKey);
        for (int i = 1; i <= Math.Clamp(count, 0, 64); i++)
            if (c.Locals.Ints.TryGetValue(countKey + i, out int v) && v > 0) list.Add(v);
        return list;
    }

    /// <summary>已准备的招式（真实效果 spell id），顺序就是 PRC 里 <c>ManeuverReadied&lt;职业&gt;&lt;i&gt;</c> 的顺序。</summary>
    public static List<int> Readied(World w, Creature c, int cls) => IdList(c, ReadiedKey(cls));

    /// <summary>已消耗的招式（真实效果 spell id）。</summary>
    public static HashSet<int> Expended(World w, Creature c, int cls) => IdList(c, ExpendedKey(cls)).ToHashSet();

    /// <summary>
    /// 写入准备名单（等价于 PRC 的 <c>ClearReadiedManeuvers</c> + 逐个 <c>ReadyManeuver</c> +
    /// <c>RecoverExpendedManeuvers</c>）：先清空，再按顺序写 <c>ManeuverReadied&lt;职业&gt;&lt;i&gt;</c>，
    /// 最后把已消耗清零，这样刚准备的招式立刻能用。
    /// </summary>
    public static void SetReadied(World w, Creature c, int cls, IReadOnlyList<int> spells)
    {
        var known = Known(w, c, cls);
        var catalog = Catalog(w, cls);
        int max = ReadiedMax(w, c, cls);
        var clean = new List<int>();
        foreach (int spell in spells)
        {
            var m = catalog.FirstOrDefault(x => x.Spell == spell);
            if (m.Spell != spell || !known.Contains(m.Feat) || m.Type == TypeStance) continue;
            if (!clean.Contains(spell)) clean.Add(spell);
            if (clean.Count >= max) break;
        }
        ClearReadied(c, cls);
        for (int i = 0; i < clean.Count; i++) c.Locals.Ints[ReadiedKey(cls) + (i + 1)] = clean[i];
        c.Locals.Ints[ReadiedKey(cls)] = clean.Count;
        ClearExpended(c, cls);
    }

    /// <summary>
    /// A15：把一招加到准备名单末尾，不清已消耗、不看上限（永恒之刃的永恒训练借来的招式，本场遭遇额外准备）。
    /// </summary>
    public static void AddReadied(Creature c, int cls, int spell)
    {
        string key = ReadiedKey(cls);
        int count = Math.Clamp(c.Locals.Ints.GetValueOrDefault(key), 0, 63);
        for (int i = 1; i <= count; i++) if (c.Locals.Ints.GetValueOrDefault(key + i) == spell) return;
        c.Locals.Ints[key + (count + 1)] = spell;
        c.Locals.Ints[key] = count + 1;
    }

    /// <summary>A15：把一招从准备名单和已消耗名单拿掉（借来的招式在遭遇结束时忘掉）。</summary>
    public static void RemoveReadied(Creature c, int cls, int spell)
    {
        foreach (string key in new[] { ReadiedKey(cls), ExpendedKey(cls) })
        {
            int count = Math.Clamp(c.Locals.Ints.GetValueOrDefault(key), 0, 64);
            var kept = new List<int>();
            for (int i = 1; i <= count; i++)
            {
                int v = c.Locals.Ints.GetValueOrDefault(key + i);
                if (v != spell) kept.Add(v);
                c.Locals.Ints.Remove(key + i);
            }
            for (int i = 0; i < kept.Count; i++) c.Locals.Ints[key + (i + 1)] = kept[i];
            if (kept.Count > 0 || c.Locals.Ints.ContainsKey(key)) c.Locals.Ints[key] = kept.Count;
        }
    }

    /// <summary>适应风格（Adaptive Style）专长号（PRC feat.2da）。</summary>
    public const int FeatAdaptiveStyle = 24075;

    public static bool HasAdaptiveStyle(World w, Creature c) => CreatureRules.HasFeat(w, c, FeatAdaptiveStyle, ignoreUses: true);

    /// <summary>
    /// 玩家提交准备名单。平常（脱战、冷却已过）等于 <see cref="SetReadied"/> 加 5 分钟冷却。
    /// <paramref name="adaptive"/> = 借「适应风格」在战斗中或冷却中换招（ToB p28）：只是换名单，不白送恢复——
    /// 留在名单里的招式原来消耗了的仍是消耗；十字军丢掉当前授予、像刚准备好那样重新授予。
    /// </summary>
    public static void ChangeReadied(World w, Creature c, int cls, IReadOnlyList<int> spells, bool adaptive)
    {
        var expended = adaptive ? Expended(w, c, cls) : [];
        SetReadied(w, c, cls, spells);
        if (adaptive)
        {
            var still = Readied(w, c, cls).Where(expended.Contains).ToList();
            if (still.Count > 0) MarkExpended(c, cls, still);
            if (cls == CrusaderGrant.ClassCrusader && c.InCombat) CrusaderGrant.BeginEncounter(w, c, midEncounter: true);
        }
        else StartCooldown(c, cls);
    }

    static void ClearReadied(Creature c, int cls)
    {
        string key = ReadiedKey(cls);
        int count = c.Locals.Ints.GetValueOrDefault(key);
        for (int i = 1; i <= Math.Clamp(count, 0, 64); i++) c.Locals.Ints.Remove(key + i);
        c.Locals.Ints.Remove(key);
    }

    static void ClearExpended(Creature c, int cls)
    {
        string key = ExpendedKey(cls);
        int count = c.Locals.Ints.GetValueOrDefault(key);
        for (int i = 1; i <= Math.Clamp(count, 0, 64); i++) c.Locals.Ints.Remove(key + i);
        c.Locals.Ints.Remove(key);
    }

    /// <summary>
    /// 遭遇开始时（进入战斗）：所有已准备的招式都回到「未消耗」—— 九剑规则「一场遭遇开始时，你的招式
    /// 都是未耗费的」。PRC 没有做这件事，所以这里在 <c>EnterCombat</c> 里补上。
    /// </summary>
    public static void RefreshOnEncounterStart(World w, Creature c)
    {
        ManeuverFeats.Migrate(w, c);
        foreach (int cls in Classes)
        {
            if (TableName(w, cls).Length == 0) continue;
            if (CreatureRules.ClassLevel(c, cls) <= 0) continue;
            Sanitize(w, c, cls);          // 先剔掉已失效的准备/已消耗条目（老存档、降级残留）
            ClearExpended(c, cls);
        }
        // 进阶职业每遭遇一次的能力（玉凰法师、深石哨兵、永恒之刃）跟着一起恢复
        ManeuverRecovery.RecoverPrestigeAbilities(w, c);
        // 十字军：遭遇开始时洗牌发「授予」（原生，替代 PRC 的 tob_cru_* 脚本）
        CrusaderGrant.BeginEncounter(w, c);
    }

    /// <summary>每轮开始：十字军再随机授予 1 张；都发完就恢复全部并重洗。</summary>
    public static void OnRoundStart(World w, Creature c)
    {
        // 军道：上一轮点的「恢复」在这一轮开始时结算
        ManeuverRecovery.EndRound(w, c);
        CrusaderGrant.NewRound(w, c);
        if (ForkMartial.On(w)) ForkMartial.OnRoundStart(w, c);   // A15：火鸟光环、秘凤减伤、奥术之怒到期
    }

    /// <summary>
    /// 冥想结束、真正恢复那一招：贤者之剑写 <c>PRC_ManeuverRecover_Pending</c>，
    /// 再用恢复专长触发 PRC 的 <c>tob_swd_recover</c>。
    /// </summary>
    public static void BeginRecover(World w, Creature c, int cls, int spell)
    {
        // 原生恢复（见 ManeuverRecovery）：不再调 PRC 的 tob_*_recover 脚本。
        ManeuverRecovery.Apply(w, c, cls, spell);
    }

    /// <summary>清掉当前架势（休息、死亡时用；架势不会被驱散，时效一般永久，九剑宗师的第二架势另算）。</summary>
    public static void ClearStances(Creature c)
    {
        c.Locals.Ints.Remove("TOBStanceOne");
        c.Locals.Ints.Remove("TOBStanceTwo");
    }

    /// <summary>把「已准备/已消耗」里已经不在目录或已不再会的条目剔掉（老存档、降级残留）。</summary>
    public static void Sanitize(World w, Creature c, int cls)
    {
        if (!Exists(w, cls)) return;
        var known = Known(w, c, cls);
        var catalog = Catalog(w, cls);
        bool Valid(int spell) => spell > 0 && catalog.Any(m => m.Spell == spell && known.Contains(m.Feat));
        Rewrite(c, ReadiedKey(cls), IdList(c, ReadiedKey(cls)).Where(Valid).Distinct().ToList());
        // 十字军的「授予/扣着」也筛一遍（其它职业没有这些变量，无害）
        for (int i = 1; i <= 16; i++)
        {
            int g = c.Locals.Ints.GetValueOrDefault($"ManeuverGranted{i}");
            if (g > 0 && !Valid(g)) c.Locals.Ints.Remove($"ManeuverGranted{i}");
            int wd = c.Locals.Ints.GetValueOrDefault($"ManeuverWithheld{i}");
            if (wd > 0 && !Valid(wd)) c.Locals.Ints.Remove($"ManeuverWithheld{i}");
        }
        Rewrite(c, ExpendedKey(cls), IdList(c, ExpendedKey(cls)).Where(Valid).Distinct().ToList());
    }

    static void Rewrite(Creature c, string key, List<int> list)
    {
        var count = c.Locals.Ints.GetValueOrDefault(key);
        for (int i = 1; i <= Math.Clamp(count, 0, 64); i++) c.Locals.Ints.Remove(key + i);
        c.Locals.Ints.Remove(key);
        for (int i = 0; i < list.Count; i++) c.Locals.Ints[key + (i + 1)] = list[i];
        if (list.Count > 0) c.Locals.Ints[key] = list.Count;
    }

    /// <summary>把一批招式标成「已消耗」（军道恢复那一轮里所有招式都不能用）。</summary>
    public static void MarkExpended(Creature c, int cls, IReadOnlyList<int> spells)
    {
        string key = ExpendedKey(cls);
        var list = IdList(c, key);
        foreach (var sp in spells)
            if (!list.Contains(sp)) list.Add(sp);
        ClearExpended(c, cls);
        for (int i = 0; i < list.Count; i++) c.Locals.Ints[key + (i + 1)] = list[i];
        c.Locals.Ints[key] = list.Count;
    }

    /// <summary>清空某个职业的「已消耗」名单（恢复全部招式）。</summary>
    public static bool ClearExpendedOf(Creature c, int cls)
    {
        bool any = IdList(c, ExpendedKey(cls)).Count > 0;
        ClearExpended(c, cls);
        return any;
    }

    /// <summary>把一个招式从「已消耗」里去掉（只恢复这一招）。返回是否真的恢复了。</summary>
    public static bool UnExpend(Creature c, int cls, int spell)
    {
        string key = ExpendedKey(cls);
        var list = IdList(c, key);
        if (!list.Remove(spell)) return false;
        ClearExpended(c, cls);
        for (int i = 0; i < list.Count; i++) c.Locals.Ints[key + (i + 1)] = list[i];
        c.Locals.Ints[key] = list.Count;
        return true;
    }

    /// <summary>这个生物此刻是否正在「冥想恢复」（全回合动作）—— 用于挡住重复点击。</summary>
    public static bool IsMeditating(Creature c) => c.Actions.FirstOrDefault() is ManeuverMeditationAction;

    /// <summary>
    /// 冥想被打断：把正在跑的冥想动作从队列里去掉，这一次恢复作废（规则上挨打就断）。
    /// 返回是否真的打断了一个冥想。
    /// </summary>
    public static bool InterruptMeditation(Creature c)
    {
        if (c.Actions.FirstOrDefault() is not ManeuverMeditationAction) return false;
        c.Actions.RemoveAt(0);
        return true;
    }

    /// <summary>九剑流派的中文名（位掩码 → 名）。</summary>
    public static string DisciplineName(int mask)
    {
        string[] names = ["", "Desert Wind", "Devoted Spirit", "Diamond Mind", "Iron Heart", "Setting Sun", "Shadow Hand", "Stone Dragon", "Tiger Claw", "White Raven"];
        for (int i = 1; i <= 9; i++)
            if ((mask & (1 << (i - 1))) != 0) return names[i] + " discipline";
        return "";
    }

    // 招式表只有 Type（架势/打击/应对/增幅/其它），没有动作类型列；动作类型写在每一条招式的
    // wiki/原书说明里。PRC 的 Type 不足以还原九剑的动作经济，所以把「不是按 Type 推断」的条目
    // 按英文名后缀列出来（25 个整轮、2 个移动、2 个迅捷、1 个直觉、1 个标准）。
    // 键 = 去掉职业前缀、去掉非字母数字、转小写；Warblade_TimeStandsStill → timestandsstill。
    static readonly HashSet<string> FullRoundActions =
    [
        "infernoblast", "warmasterscharge", "warleaderscharge", "stalkerinthenight",
        "mountainavalanche", "boundingassault", "tornadothrow", "flashingsun",
        "timestandsstill", "doomcharge", "tideofchaos", "boulderroll", "deserttempest",
        "salamandercharge", "searingcharge", "feraldeathblow", "wolfclimbsthemountain",
        "pouncingcharge", "lawbearer", "chargingminotaur", "ringoffire", "radiantcharge",
        "battleleaderscharge", "avalancheofblades", "divinesurgegreater",
    ];

    static readonly HashSet<string> MoveActions = ["orderforgedfromchaos", "shadowstride"];
    static readonly HashSet<string> SwiftActions = ["shadowblink", "feignedopening"];
    static readonly HashSet<string> ImmediateActions = ["hydraslayingstrike"];
    static readonly HashSet<string> StandardActions = ["hamstringattack"];

    static string ActionKey(string label)
    {
        int cut = label.IndexOf('_');
        var name = cut >= 0 ? label[(cut + 1)..] : label;
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (char ch in name)
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>
    /// 这个招式消耗哪类回合动作（D&amp;D 3.5 / 九剑）。Type 只够区分架势/增幅/应对，具体动作类型
    /// （整轮、移动、迅捷、直觉、标准）按著名的例外表覆盖；其余打击默认标准动作。
    /// </summary>
    public static int TurnCost(in PrcManeuver m)
    {
        string key = ActionKey(m.Label);
        if (FullRoundActions.Contains(key)) return Combat.TurnEconomy.FullRound;
        if (MoveActions.Contains(key)) return Combat.TurnEconomy.Move;
        if (SwiftActions.Contains(key)) return Combat.TurnEconomy.Swift;
        if (ImmediateActions.Contains(key)) return Combat.TurnEconomy.Immediate;
        if (StandardActions.Contains(key)) return Combat.TurnEconomy.Standard;
        if (m.Type == TypeStance || m.Type == TypeBoost) return Combat.TurnEconomy.Swift;
        if (m.Type == TypeCounter) return Combat.TurnEconomy.Immediate;
        return Combat.TurnEconomy.Standard;
    }

    /// <summary>
    /// 九剑换招式：三个武术职业都在第 4 级及之后的每个偶数等级可以换 1 个**普通招式**
    /// （架势不能换，也不能换成架势；见战斗卷册各职业「招式」段）。
    /// </summary>
    public static bool CanSwapManeuvers(int cls, int classLevel) =>
        cls is 234 or 235 or 236 && classLevel >= 4 && classLevel % 2 == 0;


    /// <summary>
    /// 能不能同时保持两个架势：军道之剑（236）19 级只能一个，
    /// 20 级 Stance Mastery 才能两个；九剑宗师（MasterOfNine, 195）2 级 Dual Stance 同理。
    /// </summary>
    public static bool DualStanceAllowed(World w, Creature c) =>
        CreatureRules.ClassLevel(c, 236) >= 20 || CreatureRules.ClassLevel(c, 195) >= 2;

    public static string TypeName(int type) => type switch
    {
        TypeStance => "Stance", TypeStrike => "Strike", TypeCounter => "Counter", TypeBoost => "Boost", _ => "Other",
    };

    /// <summary>招式名：优先 spells.2da 里真实效果行的 Name（PRC 就是这么取名的），退回 feat 名。
    public static string Name(World w, in PrcManeuver m)
    {
        var spells = SpellTable.Table(w);
        int strref = m.Spell >= 0 ? spells.GetInt(m.Spell, "Name", -1) : -1;
        if (strref < 0) strref = w.Resources.TwoDA("feat").GetInt(m.Feat, "FEAT", -1);
        var text = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
        if (text.Length > 0) return text;
        return Progression.ProgressionRules.FeatName(w, m.Feat);
    }

    /// <summary>按「专长 id」查这个招式的动作消耗；不是招式就按标准动作。</summary>
    public static int TurnCostForFeat(World w, Creature c, int feat)
    {
        foreach (int cls in new[] { 234, 235, 236 })
        {
            if (TableName(w, cls).Length == 0) continue;
            if (CreatureRules.ClassLevel(c, cls) <= 0) continue;
            foreach (var m in Catalog(w, cls))
                if (m.Feat == feat) return TurnCost(m);
        }
        return Combat.TurnEconomy.Standard;
    }

    public static string Icon(World w, in PrcManeuver m)
    {
        var icon = w.Resources.TwoDA("feat").Get(m.Feat, "ICON");
        if (icon.Length > 0) return icon.ToLowerInvariant();
        return m.Spell >= 0 ? SpellTable.Table(w).Get(m.Spell, "IconResRef").ToLowerInvariant() : "";
    }

    /// <summary>英文招式 Label → 中文名（TLK）。第一次用时从三个职业目录建表，之后缓存。</summary>
    static Dictionary<string, string>? _labelToName;

    static Dictionary<string, string> LabelMap(World w)
    {
        if (_labelToName != null) return _labelToName;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (int cls in new[] { 234, 235, 236 })
        {
            if (TableName(w, cls).Length == 0) continue;
            foreach (var m in Catalog(w, cls))
            {
                string cn = Name(w, m);
                if (cn.Length == 0) continue;
                // PRC 脚本里的飘字用的是「英文显示名」（"Rapid Counter Miss"），
                // 目录里只有内部名（Swordsage_RapidCounter），所以去掉前缀再拆驼峰。
                string english = CamelWords(m.Label);
                if (english.Length > 0 && !string.Equals(english, cn, StringComparison.OrdinalIgnoreCase)) map[english] = cn;
                if (m.Label.Length > 0 && !string.Equals(m.Label, cn, StringComparison.OrdinalIgnoreCase)) map[m.Label] = cn;
            }
        }
        return _labelToName = map;
    }

    /// <summary>"Swordsage_RapidCounter" → "Rapid Counter"；"Crusader_AvalancheOfBlades" → "Avalanche Of Blades"。</summary>
    static string CamelWords(string internalName)
    {
        if (internalName.Length == 0) return "";
        string name = internalName;
        int cut = name.IndexOf('_');
        if (cut >= 0 && cut + 1 < name.Length) name = name[(cut + 1)..];
        var sb = new System.Text.StringBuilder(name.Length + 6);
        for (int i = 0; i < name.Length; i++)
        {
            char ch = name[i];
            if (i > 0 && char.IsUpper(ch) && !char.IsUpper(name[i - 1])) sb.Append(' ');
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>
    /// PRC 的招式脚本把飘字写死成英文（<c>"Death From Above Hit"</c> / <c>"… Miss"</c>），
    /// 这里把「英文招式名 + Hit/Miss」换成「中文名 + 命中/未命中」；其它文字原样返回。
    /// </summary>
    public static string RewriteFloating(World w, string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length < 6) return text;
        string suffix = "";
        string head = text;
        if (text.EndsWith(" Miss", StringComparison.Ordinal)) { suffix = " missed"; head = text[..^5]; }
        else if (text.EndsWith(" Hit", StringComparison.Ordinal)) { suffix = " hit"; head = text[..^4]; }
        if (suffix.Length == 0) return text;
        var map = LabelMap(w);
        return map.TryGetValue(head.Trim(), out var cn) ? cn + suffix : text;
    }
}
