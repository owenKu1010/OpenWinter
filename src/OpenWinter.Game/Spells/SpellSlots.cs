using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>Where a cast spell comes from.</summary>
public enum SlotKind { Memorized, Known, Ability, Power }

/// <summary>A spell slot (memorised, spontaneous or spell-like ability) chosen for a cast.</summary>
public sealed class SpellSlot
{
    public SlotKind Kind;
    /// <summary>Index into Creature.Classes, or -1 for spell-like abilities.</summary>
    public int ClassIndex = -1;
    /// <summary>CLASS_TYPE_* cast as (255 for spell-like abilities).</summary>
    public int Class = NwRules.ClassInvalid;
    /// <summary>Level of the slot spent (includes metamagic adjustment).</summary>
    public int SlotLevel;
    /// <summary>Index in the memorised list (memorised slots only).</summary>
    public int SlotIndex = -1;
    /// <summary>The spell's own level as cast (GetLastSpellLevel).</summary>
    public int SpellLevel;
    public int Meta;
    public bool Spontaneous, Domain;
    /// <summary>5 版风格准备：这次消耗的是同环法术位，不是某个具体准备的次数。</summary>
    public bool FiveE;
    public SpellAbility? Ability;
    public int CasterLevel;
    /// <summary>A psionic power (<see cref="SlotKind.Power"/>): the points it costs, how many of them augment it, and its script.</summary>
    public int Points, Augment;
    public string? Script;
}

/// <summary>
/// Picks and spends the slot a spell is cast from, following ActionCastSpellAtObject's rules:
/// a specific class (or the first class that has it, then spell-like abilities), METAMAGIC_ANY or an exact
/// metamagic, domain slots, and spontaneous conversion (clerics' cure/inflict). Reuses the memorisation
/// state <see cref="CreatureRules"/> keeps (CreatureSpellbook).
/// </summary>
public static class SpellSlots
{
    public const int MetaAny = 255;

    /// <summary>FEAT_* each metamagic needs.</summary>
    public static int MetaFeat(int meta) => meta switch
    {
        NwRules.MetaEmpower => 11,
        NwRules.MetaExtend => 12,
        NwRules.MetaMaximize => 25,
        NwRules.MetaQuicken => 29,
        NwRules.MetaSilent => 33,
        NwRules.MetaStill => 37,
        _ => -1,
    };

    /// <summary>The feat a metamagic needs, including the ones a module adds (fork_metamagic.2da).</summary>
    public static int MetaFeat(World w, int meta) => MetaFeat(meta) is var f and >= 0 ? f : ForkMetaMagic.Feat(w, meta);

    static bool CanSpontaneouslyConvert(World w, int cls)
    {
        var raw = w.Resources.TwoDA("classes").Get(cls, "CanCastSpontaneously");
        return raw.Length > 0 ? raw != "0" : cls == NwRules.ClassCleric;
    }

    /// <summary>Caster level of a class including prestige progression and the class's CLMultiplier.</summary>
    public static int ClassCasterLevel(World w, Creature c, int cls)
    {
        int cl = CreatureRules.CasterLevel(w, c, cls);
        float mult = w.Resources.TwoDA("classes").GetFloat(cls, "CLMultiplier", 1f);
        // 3.5/NWN 的圣武士、巡林客是半施法者：效果 CL = 职业等级 / 2。
        // 如果数据已经把 CLMultiplier 设成 0.5，就不要重复减半。
        if (cls is NwRules.ClassPaladin or NwRules.ClassRanger && mult >= 0.999f)
            cl = Math.Max(1, cl / 2);
        if (mult > 0 && Math.Abs(mult - 1f) > 1e-4f) cl = Math.Max(1, (int)(cl * mult));
        // Script adjustments (NWNX_Creature caster level): an override replaces it, a modifier adds to it.
        if (c.Overrides is { } o)
        {
            if (o.CasterLevelOverride.TryGetValue(cls, out int over)) return over;
            cl += o.CasterLevelModifier.GetValueOrDefault(cls);
        }
        return cl;
    }

    /// <summary>
    /// The slot to cast <paramref name="spell"/> from, or null when the creature can't cast it.
    /// <paramref name="cls"/>: -1 any class then spell-like abilities, 255 spell-like abilities only, else that class.
    /// <paramref name="anyMetaInClass"/>: a player's own cast, where a class with METAMAGIC_ANY takes any of that class's slots.
    /// </summary>
    public static SpellSlot? Find(World w, Creature c, int spell, int meta, int cls, int domainLevel, bool spontaneous, bool anyMetaInClass = false)
    {
        CreatureRules.EnsureInit(w, c);
        if (cls == NwRules.ClassInvalid) return FindAbility(c, spell);
        // A script naming a class needs a specific metamagic: with METAMAGIC_ANY the original finds no slot.
        if (cls >= 0 && meta == MetaAny && !spontaneous && !anyMetaInClass) return null;
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (cls >= 0 && cc.Class != cls) continue;
            if (Rules.ForkPsionics.IsManifester(w, cc.Class))
            {
                if (meta is not (MetaAny or NwRules.MetaNone)) continue;       // metapsionics aren't metamagic
                if (Rules.ForkPsionics.FindPower(w, c, ci, spell) is { } power) return power;
                continue;
            }
            if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
            var slot = CreatureRules.MemorizesSpells(w, cc.Class)
                ? FindMemorized(w, c, ci, spell, meta, domainLevel, spontaneous)
                : FindKnown(w, c, ci, spell, meta);
            if (slot != null)
            {
                slot.CasterLevel = ClassCasterLevel(w, c, cc.Class);
                return slot;
            }
        }
        return cls < 0 ? FindAbility(c, spell) : null;
    }

    /// <summary>
    /// The domain level for a cast that names none (HUD requests, talents): 0 while an ordinary slot holds
    /// the spell, else the lowest domain level with a ready domain slot for it, else 0.
    /// </summary>
    public static int InferDomainLevel(World w, Creature c, int spell, int meta, int cls, bool anyMetaInClass = false)
    {
        if (Find(w, c, spell, meta, cls, 0, false, anyMetaInClass) != null) return 0;
        for (int level = 1; level <= 9; level++)
            if (Find(w, c, spell, meta, cls, level, false, anyMetaInClass) != null) return level;
        return 0;
    }

    static SpellSlot? FindAbility(Creature c, int spell)
    {
        var a = c.SpellAbilities.FirstOrDefault(x => x.Spell == spell && x.Ready);
        return a == null ? null : new SpellSlot { Kind = SlotKind.Ability, Ability = a, CasterLevel = a.CasterLevel, SpellLevel = -1 };
    }

    static bool MetaMatches(int wanted, int have) => wanted == MetaAny || wanted == have;

    /// <summary>
    /// 便利性调整（mod）：这次施法算不算「无限戏法」。
    /// 条件：宿主开了开关（<see cref="World.UnlimitedCantrips"/>）、施法者是 PC、法术本体 0 环、
    /// 没有超魔（超魔戏法吃更高环位，仍按原规则消耗）、不是法术能力。
    /// </summary>
    public static bool FreeCantrip(World w, Creature c, int spellLevel, int meta) =>
        w.UnlimitedCantrips && c.IsPC && spellLevel == 0 && meta == NwRules.MetaNone;

    // SetMemorizedSpell can store unsupported combinations. The original rejects them when casting.
    public static bool AllowsMeta(World w, int spell, int meta) =>
        meta == NwRules.MetaNone || (ForkMetaMagic.Base(meta) >= ForkMetaMagic.Persistent && ForkMetaMagic.Classic(w) ? false
            : (SpellTable.MetaMagicMask(w, spell) & ForkMetaMagic.Base(meta)) == ForkMetaMagic.Base(meta));

    static string SpellLabel(World w, int spell) => SpellTable.Get(w, spell, "Label");

    static bool LabelContains(World w, int spell, string text) =>
        SpellLabel(w, spell).Contains(text, StringComparison.OrdinalIgnoreCase);

    static bool LabelStarts(World w, int spell, string text) =>
        SpellLabel(w, spell).StartsWith(text, StringComparison.OrdinalIgnoreCase);

    static bool IsCure(World w, int spell) => LabelStarts(w, spell, "Cure");
    static bool IsInflict(World w, int spell) => LabelStarts(w, spell, "Cause");

    /// <summary>
    /// 3.5 自发转换的合法目标。牧师按阵营只能选治疗或造伤；德鲁伊只能选召唤自然盟友；
    /// 圣武士只有开了房规才允许治疗；其它 PRC 自发职业按 spells.2da 的 SpontaneouslyCast。
    /// </summary>
    static bool PnpSpontaneousTarget(World w, Creature c, int cls, int spell)
    {
        // 3.5 圣武士没有自发转换；即使某个 2DA 把它标成 CanCastSpontaneously 也不认。
        if (cls == NwRules.ClassPaladin) return false;
        if (cls == NwRules.ClassCleric)
        {
            bool cure = IsCure(w, spell), inflict = IsInflict(w, spell);
            if (!cure && !inflict) return false;
            int ge = c.GoodEvil;
            if (ge >= 70) return cure;
            if (ge <= 30) return inflict;
            return w.PnpNeutralClericInflict ? inflict : cure;
        }
        if (cls == NwRules.ClassDruid)
            return LabelContains(w, spell, "Summon_Nature") || LabelContains(w, spell, "SummonNature");
        return w.PnpSpontaneousCasting && CanSpontaneouslyConvert(w, cls) && SpellTable.SpontaneouslyCast(w, spell);
    }

    static bool PnpClassCanConvert(World w, int cls) =>
        w.PnpSpontaneousCasting && cls != NwRules.ClassPaladin && CanSpontaneouslyConvert(w, cls);

    /// <summary>
    /// 5 版风格准备（<see cref="World.FiveESpellPrep"/>）下的自发转换：准备的是「种类」，次数在按环的
    /// 池子里（<see cref="CreatureRules.SlotsLeft"/>）。烧掉的必须是池子里的一格，**不能**去翻某个已准备
    /// 条目的 Ready —— 那样一次转换就把那个法术从今天的准备里整个抹掉，可用次数也不跟着池子走，
    /// 等于把 5 版准备又变回逐格准备。
    /// </summary>
    /// <param name="spellLevel">GetLastSpellLevel 用的法术自身环数（含升阶）。</param>
    /// <param name="sameLevelOnly">原版口径只烧同环；3.5 是「同环或更高环」，优先烧最低的可用环。</param>
    static SpellSlot? FindFiveESpontaneous(World w, Creature c, int ci, int spell, int meta, int spellLevel, bool sameLevelOnly)
    {
        var cc = c.Classes[ci];
        int level = CreatureRules.SpellLevelForClass(w, cc.Class, spell);
        if (level < 0 || level > 9) return null;
        int m = meta == MetaAny ? NwRules.MetaNone : meta;
        if (!AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && !CreatureRules.HasFeat(w, c, MetaFeat(m), ignoreUses: true)) return null;
        int needed = level + CreatureRules.MetaMagicCost(w, c, m);
        if (needed > 9) return null;
        int last = sameLevelOnly ? needed : 9;
        for (int slotLevel = needed; slotLevel <= last; slotLevel++)
            if (CreatureRules.SlotsLeft(w, c, ci, slotLevel) > 0)
                return new SpellSlot
                {
                    Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = -1,
                    SpellLevel = spellLevel, Meta = m, Spontaneous = true, FiveE = true,
                };
        return null;
    }

    /// <summary>
    /// 5 版风格准备下的领域位施法。领域位在 5 版模型里同样是「一个种类」：法术必须真的准备在
    /// 这一环的领域位里（睡觉之后才算准备好），但**次数**从这一环的池子扣，不是「这一格放一次就没了」。
    /// 领域法术本来就不在职业表上，所以它靠这一格拿到「可准备」，靠池子拿到次数。
    /// </summary>
    static SpellSlot? FindFiveEDomain(World w, Creature c, int ci, int spell, int meta, int domainLevel)
    {
        var cc = c.Classes[ci];
        int m = meta == MetaAny ? NwRules.MetaNone : meta;
        if (!AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && !CreatureRules.HasFeat(w, c, MetaFeat(m), ignoreUses: true)) return null;
        int slotLevel = domainLevel + CreatureRules.MetaMagicCost(w, c, m);
        if (slotLevel > 9) return null;
        // 领域位里必须备着这一条（Ready = 休息过；5 版里它不代表次数）
        int index = CreatureRules.DomainSlotOf(w, c, ci, domainLevel);
        var list = cc.Memorized[domainLevel];
        if (index < 0 || index >= list.Count || list[index].Spell != spell || !list[index].Ready) return null;
        if (!FreeCantrip(w, c, domainLevel, m) && CreatureRules.SlotsLeft(w, c, ci, slotLevel) <= 0) return null;
        return new SpellSlot
        {
            Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = -1,
            SpellLevel = domainLevel, Meta = m, FiveE = true, Domain = true,
        };
    }

    /// <summary>把已准备的法术换成 3.5 同环或更低环的自发法术；返回被烧掉的准备格。</summary>
    static SpellSlot? FindPnpSpontaneous(World w, Creature c, int ci, int spell, int meta)
    {
        var cc = c.Classes[ci];
        if (!PnpSpontaneousTarget(w, c, cc.Class, spell)) return null;
        int level = CreatureRules.SpellLevelForClass(w, cc.Class, spell);
        if (level < 0 || level > 9) return null;
        // 5 版风格准备：种类留着，扣池子里的一格。
        if (w.FiveESpellPrep) return FindFiveESpontaneous(w, c, ci, spell, meta, level, sameLevelOnly: false);
        int m = meta == MetaAny ? NwRules.MetaNone : meta;
        if (!AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && !CreatureRules.HasFeat(w, c, MetaFeat(m), ignoreUses: true)) return null;
        int needed = level + CreatureRules.MetaMagicCost(w, m);
        if (needed > 9) return null;
        // 同环或更高环的任意已准备法术都可以烧；优先烧最低的可用环，省高级位。
        for (int slotLevel = needed; slotLevel < 10; slotLevel++)
        {
            var list = cc.Memorized[slotLevel];
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Spell < 0 || !list[i].Ready) continue;
                return new SpellSlot
                {
                    Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = i,
                    SpellLevel = level, Meta = m, Spontaneous = true,
                    Domain = c.DomainSlots.Contains((ci, slotLevel, i)),
                };
            }
        }
        return null;
    }

    /// <summary>书页「自发转换」区：这个职业在当前设置下能转换出的目标法术。</summary>
    public static List<(int Spell, int Level)> PnpSpontaneousCandidates(World w, Creature c, int ci)
    {
        var result = new List<(int, int)>();
        var cc = c.Classes[ci];
        if (!PnpClassCanConvert(w, cc.Class)) return result;
        for (int level = 0; level < 10; level++)
            foreach (int spell in ProgressionRules.ClassSpells(w, cc.Class, level, cc.School))
                if (PnpSpontaneousTarget(w, c, cc.Class, spell))
                    result.Add((spell, level));
        return result.Distinct().OrderBy(x => x.Item2).ThenBy(x => x.Item1).ToList();
    }
    /// <summary>Tabletop rules: Quicken Spell can't be applied to a spell cast spontaneously.</summary>
    static bool MayQuickenSpontaneously(World w, int meta) => (meta & NwRules.MetaQuicken) == 0 || !Combat.ForkClassRules.Pnp(w);

    /// <summary>Tabletop rules: bard spells can't be enhanced by Silent Spell.</summary>
    public static bool BardMayNotSilence(World w, int cls) => cls == NwRules.ClassBard && Combat.ForkClassRules.Pnp(w);

    static SpellSlot? FindMemorized(World w, Creature c, int ci, int spell, int meta, int domainLevel, bool spontaneous)
    {
        var cc = c.Classes[ci];
        int level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
        if (spontaneous)
        {
            // 3.5 圣武士没有自发转换；即使某个 2DA 把它标成能转，也不放行。
            if (cc.Class == NwRules.ClassPaladin) return null;
            // 总闸（本地分支的二级开关）：关掉就是「不转换」，不再落到上游那条原生分支上兜底。
            // 经典规则下这个属性恒为 false，等于原版 NWN 没有自发转换。
            if (!w.PnpSpontaneousCasting) return null;
            if (PnpClassCanConvert(w, cc.Class)) return FindPnpSpontaneous(w, c, ci, spell, meta);
            if (!SpellTable.SpontaneouslyCast(w, spell) || !CanSpontaneouslyConvert(w, cc.Class) || level < 0) return null;
            int m = meta == MetaAny ? NwRules.MetaNone : meta;
            if (!AllowsMeta(w, spell, m)) return null;
            if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
            if (!MayQuickenSpontaneously(w, m)) return null;
            int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
            if (slotLevel > 9) return null;
            // 5 版风格准备：同样扣池子，不再把某个已准备条目置灰；原版口径仍然只烧同环。
            if (w.FiveESpellPrep)
                return FindFiveESpontaneous(w, c, ci, spell, meta, level + ForkMetaMagic.HeightenBy(m), sameLevelOnly: true);
            var list = cc.Memorized[slotLevel];
            for (int i = 0; i < list.Count; i++)
                if (list[i].Spell >= 0 && list[i].Ready && !c.DomainSlots.Contains((ci, slotLevel, i)))
                    return new SpellSlot
                    {
                        Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = i,
                        SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, Spontaneous = true,
                    };
            return null;
        }
        // The native domain argument names the spell's base level in a selected
        // domain. The stored SpellDomain marker does not authorize/restrict a cast.
        bool domain = domainLevel > 0;
        if (domain)
        {
            if (domainLevel > 9) return null;
            var domains = w.Resources.TwoDA("domains");
            if (!new[] { cc.Domain1, cc.Domain2 }.Any(d => d >= 0
                && domains.GetInt(d, $"Level_{domainLevel}", -1) == spell)) return null;
            level = domainLevel;
        }
        if (level < 0) return null;
        // 5 版风格准备下的领域位：领域位也只是「一个种类」，次数走这一环的池子。
        // 不这样处理的话，领域法术放一次就整天没了（逐格准备的模型），和同环普通准备的法术不一致。
        if (w.FiveESpellPrep && domain) return FindFiveEDomain(w, c, ci, spell, meta, level);
        // 玩家直接点「自发转换」时 spontaneous=true 已在上面的分支处理；脚本/快捷栏
        // 用普通施法时也允许自动转换（只有目标确实是合法自发法术才会返回槽）。
        if (!spontaneous && PnpClassCanConvert(w, cc.Class))
        {
            var pnpSlot = FindPnpSpontaneous(w, c, ci, spell, meta);
            if (pnpSlot != null) return pnpSlot;
        }
        // 5 版风格准备：已准备的是「种类」；施放时按法术实际占用的环位扣一个法术位，
        // 不再寻找某个具体已准备/未用的格子。
        if (w.FiveESpellPrep && !domain)
        {
            int m = meta == MetaAny ? NwRules.MetaNone : meta;
            if (!AllowsMeta(w, spell, m)) return null;
            if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
            int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
            if (slotLevel > 9) return null;
            bool free = FreeCantrip(w, c, level, m);
            if (!free && CreatureRules.SlotsLeft(w, c, ci, slotLevel) <= 0) return null;
            bool prepared = false;
            for (int lvl = 0; lvl < 10 && !prepared; lvl++)
            {
                var preparedList = cc.Memorized[lvl];
                for (int i = 0; i < preparedList.Count; i++)
                    if (preparedList[i].Spell == spell && preparedList[i].Ready && !c.DomainSlots.Contains((ci, lvl, i)))
                    {
                        prepared = true;
                        break;
                    }
            }
            if (!prepared) return null;
            return new SpellSlot
            {
                Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = -1,
                SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, FiveE = true,
            };
        }
        // 无限戏法：0 环普通戏法即使这个位已经用过也能再放（准备型仍要先记忆过这一条）
        bool freeCantrip = FreeCantrip(w, c, level, NwRules.MetaNone) && !domain;
        for (int lvl = 0; lvl < 10; lvl++)
        {
            var list = cc.Memorized[lvl];
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                if (m.Spell != spell || !MetaMatches(meta, m.Meta) || !AllowsMeta(w, spell, m.Meta)) continue;
                if (!m.Ready && !(freeCantrip && m.Meta == NwRules.MetaNone)) continue;
                if (lvl != level + CreatureRules.MetaMagicCost(w, c, m.Meta)) continue;
                return new SpellSlot
                {
                    Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = lvl, SlotIndex = i,
                    SpellLevel = level + ForkMetaMagic.HeightenBy(m.Meta), Meta = m.Meta, Domain = domain,
                };
            }
        }
        return null;
    }

    static SpellSlot? FindKnown(World w, Creature c, int ci, int spell, int meta)
    {
        var cc = c.Classes[ci];
        int level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
        if (level < 0 || level > 9 || !cc.KnownSpells[level].Contains(spell)) return null;
        int m = meta == MetaAny ? NwRules.MetaNone : meta;
        if (!AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
        if (!MayQuickenSpontaneously(w, m)) return null;
        if ((m & NwRules.MetaSilent) != 0 && BardMayNotSilence(w, cc.Class)) return null;
        int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
        if (slotLevel > 9) return null;
        // 无限戏法：自发型的 0 环池用完也能继续放
        if (CreatureRules.SlotsLeft(w, c, ci, slotLevel) <= 0 && !FreeCantrip(w, c, level, m)) return null;
        return new SpellSlot { Kind = SlotKind.Known, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m };
    }

    /// <summary>Uses up a slot found by <see cref="Find"/>.</summary>
    public static void Spend(World w, Creature c, SpellSlot slot)
    {
        // 无限戏法：0 环普通戏法不消耗（超魔戏法、法术能力照常消耗）
        if (slot.Kind != SlotKind.Ability && FreeCantrip(w, c, slot.SpellLevel, slot.Meta)) return;
        switch (slot.Kind)
        {
            case SlotKind.Power:
                Rules.ForkPsionics.Spend(w, c, slot.Points);
                break;
            case SlotKind.Memorized:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                if (slot.FiveE)
                {
                    int fiveLeft = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                    c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = Math.Max(0, fiveLeft - 1);
                    break;
                }
                var list = c.Classes[slot.ClassIndex].Memorized[slot.SlotLevel];
                if (slot.SlotIndex >= 0 && slot.SlotIndex < list.Count)
                    list[slot.SlotIndex] = (list[slot.SlotIndex].Spell, list[slot.SlotIndex].Meta, false);
                break;
            case SlotKind.Known:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                int left = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = Math.Max(0, left - 1);
                break;
            case SlotKind.Ability:
                if (slot.Ability != null) { slot.Ability.Ready = false; Combat.ForkCompanion.BreathSpent(w, c); }
                break;
        }
    }

    /// <summary>Gives back a slot <see cref="Spend"/> used (a spell interrupted by damage keeps its preparation).</summary>
    public static void Restore(World w, Creature c, SpellSlot slot)
    {
        switch (slot.Kind)
        {
            case SlotKind.Power:
                Rules.ForkPsionics.GiveBack(c, slot.Points);
                break;
            case SlotKind.Memorized:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                if (slot.FiveE)
                {
                    int fiveLeft = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                    c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = fiveLeft + 1;
                    break;
                }
                var list = c.Classes[slot.ClassIndex].Memorized[slot.SlotLevel];
                if (slot.SlotIndex >= 0 && slot.SlotIndex < list.Count)
                    list[slot.SlotIndex] = (list[slot.SlotIndex].Spell, list[slot.SlotIndex].Meta, true);
                break;
            case SlotKind.Known:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                int left = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = left + 1;
                break;
            case SlotKind.Ability:
                if (slot.Ability != null) slot.Ability.Ready = true;
                break;
        }
    }

    /// <summary>
    /// Caster level for a cast without a slot (bCheat, placeables): the best caster level among the
    /// creature's classes that have the spell, else any casting class, else the minimum level that can cast
    /// the spell's innate level.
    /// </summary>
    public static int CheatCasterLevel(World w, GameObject caster, int spell)
    {
        if (caster is Creature c && c.Classes.Count > 0)
        {
            int best = 0, any = 0;
            foreach (var cc in c.Classes)
            {
                if (!CreatureRules.IsSpellCaster(w, cc.Class)) continue;
                int cl = ClassCasterLevel(w, c, cc.Class);
                any = Math.Max(any, cl);
                if (CreatureRules.SpellLevelFor(w, c, cc.Class, spell) >= 0) best = Math.Max(best, cl);
            }
            if (best > 0) return best;
            if (any > 0) return any;
        }
        return MinimumCasterLevel(w, spell);
    }

    /// <summary>Lowest caster level that can cast a spell of its innate level (cantrips 1, then 2 x level - 1).</summary>
    public static int MinimumCasterLevel(World w, int spell)
    {
        int innate = SpellTable.Innate(w, spell);
        return innate <= 0 ? 1 : innate * 2 - 1;
    }
}
