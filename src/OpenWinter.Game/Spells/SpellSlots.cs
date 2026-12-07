using OpenWinter.Game.Objects;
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
    /// <summary>Request 768 (4): the other prepared spells given up with this one (level, index), and the spell they pay for.</summary>
    public List<(int Level, int Index)>? Also;
    public int SummedSpell = -1;
    /// <summary>Cast without preparing it (<see cref="Rules.ForkSongCast"/>, request 696 G).</summary>
    public bool Song;
    /// <summary>Cast at will from a class's known spells (<see cref="ForkAtWillCasting"/>): uses up nothing.</summary>
    public bool AtWill;
    /// <summary>Cast from a spontaneous caster's pseudo-domain slots (<see cref="ForkPseudoDomain"/>, request 552).</summary>
    public bool PseudoDomain;
    /// <summary>5 版风格准备：这次消耗的是同环法术位，不是某个具体准备的次数。</summary>
    public bool FiveE;
    public SpellAbility? Ability;
    public int CasterLevel;
    /// <summary>A psionic power (<see cref="SlotKind.Power"/>): the points it costs, how many of them augment it, and its script.</summary>
    public int Points, Augment;
    /// <summary>Points Midnight Augmentation took off (request 630).</summary>
    public int AugmentCut, AugmentSpell;
    /// <summary>A power's second augmentation (points), the choice it is manifested with and the amount entered for it (接口 197).</summary>
    public int Augment2, Choice, Amount;
    /// <summary>Request 197: how much of the amount is burned from each ability (Str Dex Con Int Wis Cha), "a,b,c,d,e,f"; empty when none was entered or it does not fit.</summary>
    public string Split = "";
    public string? Script;
    /// <summary>A power: the feats that ride on this manifestation (<see cref="Rules.ForkPsionics.Option"/>) and the manifester levels overchannelled.</summary>
    public int Options, Overchannel;
    /// <summary>Those of <see cref="Options"/> that cost neither points nor focus (a legacy item's).</summary>
    public int FreeOptions;
    /// <summary>A power: the wild surge forced on this manifestation (接口 240), its manifester levels.</summary>
    public int Surge;
    /// <summary>A power an OW_POWER_LENT effect lends (接口 239): the power, whose effect goes when it is manifested; -1 otherwise.</summary>
    public int LentPower = -1;
    /// <summary>A power priced against a cognizance crystal (request 650): the crystal that pays, else InvalidId (the manifester's points).</summary>
    public uint PoolItem = GameObject.InvalidId;
    /// <summary>A Spellthief pays for this spell with the energy of a stolen one instead of a slot.</summary>
    public Rules.ForkSpellthief.Stolen? Stolen;
}

/// <summary>
/// Picks and spends the slot a spell is cast from, following ActionCastSpellAtObject's rules:
/// a specific class (or the first class that has it, then spell-like abilities), METAMAGIC_ANY or an exact
/// metamagic, domain slots, and spontaneous conversion (clerics' cure/inflict). Reuses the memorisation
/// state <see cref="CreatureRules"/> keeps (CreatureSpellbook).
/// </summary>
public static partial class SpellSlots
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
        if (mult > 0 && Math.Abs(mult - 1f) > 1e-4f) cl = Math.Max(1, (int)(cl * mult));
        // classes.2da ForkCasterOthers N: adds 1/N of the creature's other casting classes' caster levels (Apostle of Peace: half).
        if (cl > 0 && w.Resources.TwoDA("classes").GetInt(cls, "ForkCasterOthers") is int div and > 0)
            cl += c.Classes.Where(k => k.Class != cls && k.Level > 0 && CreatureRules.IsSpellCaster(w, k.Class))
                .Sum(k => CreatureRules.CasterLevel(w, c, k.Class)) / div;
        cl += CreatureRules.PracticedSpellcaster(w, c, cls, cl, out _);
        cl += Combat.AntiPaladinRules.KnellCasterLevel(c);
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
    public static SpellSlot? Find(World w, Creature c, int spell, int meta, int cls, int domainLevel, bool spontaneous, bool anyMetaInClass = false) =>
        FindOwn(w, c, spell, meta, cls, domainLevel, spontaneous, anyMetaInClass)
        // Request 773: one of a spell's sub-spells is cast with its master's slot or use (the original's sub-radial).
        ?? (MasterOf(w, spell) is >= 0 and var master ? FindOwn(w, c, master, meta, cls, domainLevel, spontaneous, anyMetaInClass) : null);

    /// <summary>The spells a spell is cast as (spells.2da SubRadSpell1..5); empty when it is cast as itself.</summary>
    public static List<int> SubSpells(World w, int spell)
    {
        var subs = new List<int>();
        for (int i = 1; i <= 5; i++)
            if (int.TryParse(SpellTable.Get(w, spell, "SubRadSpell" + i), out int sub) && sub > 0 && SpellTable.Exists(w, sub)) subs.Add(sub);
        return subs;
    }

    /// <summary>The spell <paramref name="spell"/> is a sub-spell of (its Master column, and the master lists it), or -1.</summary>
    public static int MasterOf(World w, int spell) =>
        int.TryParse(SpellTable.Get(w, spell, "Master"), out int master) && master >= 0 && master != spell && SubSpells(w, master).Contains(spell) ? master : -1;

    static SpellSlot? FindOwn(World w, Creature c, int spell, int meta, int cls, int domainLevel, bool spontaneous, bool anyMetaInClass)
    {
        CreatureRules.EnsureInit(w, c);
        if (cls == NwRules.ClassInvalid) return FindAbility(c, spell);
        // A script naming a class needs a specific metamagic: with METAMAGIC_ANY the original finds no slot.
        if (cls >= 0 && meta == MetaAny && !spontaneous && !anyMetaInClass) return null;
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (cls >= 0 && cc.Class != cls) continue;
            if (ForkAtWillCasting.Find(w, c, ci, spell, meta) is { } atWill) return atWill;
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
            if (slot != null && !Rules.ForkSongCast.Banned(w, c, slot.SpellLevel))
            {
                slot.CasterLevel = Math.Max(1, ClassCasterLevel(w, c, cc.Class) + ForkLevelBoost.Caster(c));
                return slot;
            }
        }
        // A creature treated as having a manifesting class it has no levels in (gem dragons).
        if (Rules.ForkPsionics.AsClass(w, c) is int lent && lent != NwRules.ClassInvalid && (cls < 0 || cls == lent) && meta is MetaAny or NwRules.MetaNone
            && CreatureRules.ClassIndex(c, lent) < 0 && Rules.ForkPsionics.FindPowerOf(w, c, lent, spell) is { } lentPower) return lentPower;
        // Request 667: a talent's power of a creature with no manifesting class.
        if (Rules.ForkPsionics.TalentOnly(w, c) is int talent && talent != NwRules.ClassInvalid && (cls < 0 || cls == talent) && meta is MetaAny or NwRules.MetaNone
            && Rules.ForkPsionics.FindPowerOf(w, c, talent, spell) is { } talentPower) return talentPower;
        if (cls < 0 && FindAbility(c, spell) is { } ability) return ability;
        // Request 696 G: no prepared copy, but a song places it in mind.
        for (int ci = 0; ci < c.Classes.Count; ci++)
            if ((cls < 0 || c.Classes[ci].Class == cls) && Rules.ForkSongCast.Find(w, c, ci, spell, meta, domainLevel) is { } sung
                && !Rules.ForkSongCast.Banned(w, c, sung.SpellLevel))
            {
                sung.CasterLevel = Math.Max(1, ClassCasterLevel(w, c, sung.Class) + ForkLevelBoost.Caster(c));
                return sung;
            }
        return null;
    }

    /// <summary>
    /// The domain level for a cast that names none (HUD requests, talents): 0 while an ordinary slot holds
    /// the spell, else the lowest domain level with a ready domain slot for it, else 0.
    /// </summary>
    public static int InferDomainLevel(World w, Creature c, int spell, int meta, int cls, bool anyMetaInClass = false)
    {
        if (Find(w, c, spell, meta, cls, 0, false, anyMetaInClass) is { Song: false }) return 0;
        for (int level = 1; level <= 9; level++)
            if (Find(w, c, spell, meta, cls, level, false, anyMetaInClass) is { Song: false }) return level;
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
        meta == NwRules.MetaNone || (!ExaltedWithSculpt(meta) && (ForkMetaMagic.Base(meta) >= ForkMetaMagic.Persistent && ForkMetaMagic.Classic(w) ? false
            : (SpellTable.MetaMagicMask(w, spell) & ForkMetaMagic.Base(meta)) == ForkMetaMagic.Base(meta)));

    /// <summary>Consecrate and Purify Spell keep their kind in the bits Sculpt Spell keeps its shape in: not both on one spell.</summary>
    static bool ExaltedWithSculpt(int meta) => (meta & (ForkMetaMagic.Exalted | ForkMetaMagic.Sculpt)) == (ForkMetaMagic.Exalted | ForkMetaMagic.Sculpt);

    /// <summary>Tabletop rules: Quicken Spell can't be applied to a spell cast spontaneously.</summary>
    static bool MayQuickenSpontaneously(World w, int meta) => (meta & NwRules.MetaQuicken) == 0 || !w.Pnp(PnpRule.Metamagic);

    /// <summary>Tabletop rules: bard spells can't be enhanced by Silent Spell.</summary>
    public static bool BardMayNotSilence(World w, int cls) => cls == NwRules.ClassBard && w.Pnp(PnpRule.Metamagic);

    static SpellSlot? FindMemorized(World w, Creature c, int ci, int spell, int meta, int domainLevel, bool spontaneous)
    {
        var cc = c.Classes[ci];
        int level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
        if (spontaneous)
        {
            int from = -1;
            if (level < 0 || !ConvertsInto(w, c, cc, spell))
            {
                // fork_spont: a feat gives this class a conversion into the spell (a spell outside the class's list too)
                level = ForkSpont.Level(w, c, cc, spell, out from);
                if (level < 0) return null;
            }
            int m = meta == MetaAny ? NwRules.MetaNone : meta;
            if (!AllowsMeta(w, spell, m)) return null;
            if (m != NwRules.MetaNone && !ForkMetaMagic.HasFeats(w, c, m)) return null;
            if (!MayQuickenSpontaneously(w, m)) return null;
            if (ForkSpont.Total(w, c, cc, spell) is > 0 and var total) return m == NwRules.MetaNone ? FindSummed(w, c, ci, spell, level, total) : null;
            int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
            foreach (var (burntLevel, index) in Burnable(w, c, ci, slotLevel, from))
                return new SpellSlot
                {
                    Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = burntLevel, SlotIndex = index,
                    SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, Spontaneous = true, FiveE = w.FiveESpellPrep,
                };
            return null;
        }
        // The native domain argument names the spell's base level in a selected
        // domain. The stored SpellDomain marker does not authorize/restrict a cast.
        bool domain = domainLevel > 0;
        if (domain)
        {
            if (domainLevel > 9) return null;
            if (!ForkDomainSpells.Grants(w, c, cc, domainLevel, spell)) return null;
            level = domainLevel;
        }
        if (level < 0) return null;
        // 5 版风格准备：已准备的是「种类」；施放时按法术实际占用的环位扣一个法术位，
        // 不再寻找某个具体已准备/未用的格子。
        if (w.FiveESpellPrep)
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
                    if (preparedList[i].Spell == spell && preparedList[i].Ready && (domain || !c.DomainSlots.Contains((ci, lvl, i))))
                    {
                        prepared = true;
                        break;
                    }
            }
            if (!prepared) return null;
            return new SpellSlot
            {
                Kind = SlotKind.Memorized, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SlotIndex = -1,
                SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, FiveE = true, Domain = domain,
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
                if (lvl != level + CreatureRules.MetaMagicCost(w, c, m.Meta) || ForkRaceFeats.MeditationSpent(w, c, m.Meta)) continue;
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
        if (ForkPseudoDomain.Find(w, c, ci, spell, meta) is { } pseudo) return pseudo;   // request 552
        int level = CreatureRules.SpellLevelFor(w, c, cc.Class, spell);
        if (level < 0 || level > 9 || !cc.KnownSpells[level].Contains(spell)) return null;
        int m = meta == MetaAny ? NwRules.MetaNone : meta;
        if (!AllowsMeta(w, spell, m)) return null;
        if (m != NwRules.MetaNone && (!ForkMetaMagic.HasFeats(w, c, m) || ForkRaceFeats.MeditationSpent(w, c, m))) return null;
        if (!MayQuickenSpontaneously(w, m)) return null;
        if ((m & NwRules.MetaSilent) != 0 && BardMayNotSilence(w, cc.Class)) return null;
        int slotLevel = level + CreatureRules.MetaMagicCost(w, c, m);
        if (slotLevel > 9) return null;
        // 无限戏法：自发型的 0 环池用完也能继续放
        if (Rules.ForkSpellthief.KnownSpellLocked(w, c, spell)) return null;   // stolen from it within the last minute
        bool free = FreeCantrip(w, c, level, m), empty = CreatureRules.SlotsLeft(w, c, ci, slotLevel) <= 0;
        // A Spellthief may burn a stolen spell of that level or higher instead of a slot.
        var fuel = free ? null : Rules.ForkSpellthief.Fuel(w, c, cc.Class, slotLevel, empty);
        if (empty && !free && fuel == null) return null;
        return new SpellSlot { Kind = SlotKind.Known, ClassIndex = ci, Class = cc.Class, SlotLevel = slotLevel, SpellLevel = level + ForkMetaMagic.HeightenBy(m), Meta = m, Stolen = fuel };
    }

    /// <summary>Uses up a slot found by <see cref="Find"/>.</summary>
    public static void Spend(World w, Creature c, SpellSlot slot)
    {
        if (slot.AtWill || Rules.ForkCheat.NoCost(c)) return;
        // 无限戏法：0 环普通戏法不消耗（超魔戏法、法术能力照常消耗）
        if (slot.Kind != SlotKind.Ability && FreeCantrip(w, c, slot.SpellLevel, slot.Meta)) return;
        if (slot.Kind != SlotKind.Ability) ForkRaceFeats.SpendMeditation(w, c, slot.Meta);
        if (ForkRaceWords.CastFromGivenUp(w, c, slot)) return;
        switch (slot.Kind)
        {
            case SlotKind.Power:
                Rules.ForkPsiPool.Pay(w, c, slot);
                break;
            case SlotKind.Memorized:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                if (slot.FiveE && !slot.Song)
                {
                    int fiveLeft = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                    c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = Math.Max(0, fiveLeft - 1);
                }
                else
                {
                    var list = c.Classes[slot.ClassIndex].Memorized[slot.SlotLevel];
                    if (slot.SlotIndex >= 0 && slot.SlotIndex < list.Count)
                        list[slot.SlotIndex] = (list[slot.SlotIndex].Spell, list[slot.SlotIndex].Meta, false);
                }
                SetAlso(w, c, slot, ready: false);
                Rules.ForkSongCast.Spent(w, c, slot);
                break;
            case SlotKind.Known:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                if (slot.PseudoDomain) { ForkPseudoDomain.Spend(c, slot); break; }
                if (slot.Stolen != null && Rules.ForkSpellthief.Take(w, c, slot.Stolen.Id) != null) break;
                slot.Stolen = null;
                int left = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, slot.SlotLevel);
                c.SpellSlotsLeft[(slot.ClassIndex, slot.SlotLevel)] = Math.Max(0, left - 1);
                break;
            case SlotKind.Ability:
                if (slot.Ability is { AtWill: false }) { slot.Ability.Ready = false; Rules.ForkSpellLikeTable.Spent(w, c, slot.Ability); Combat.ForkCompanion.BreathSpent(w, c); }
                break;
        }
    }

    /// <summary>The rest of a payment by a sum of levels, used up or given back with the first.</summary>
    static void SetAlso(World w, Creature c, SpellSlot slot, bool ready)
    {
        if (slot.SummedSpell >= 0 && !ready && c.Locals.Strings.Remove(PickLocal + slot.SummedSpell)) c.Locals.Touch(PickLocal + slot.SummedSpell);
        if (slot.Also == null) return;
        foreach (var (level, index) in slot.Also)
        {
            if (slot.FiveE)
            {
                int left = CreatureRules.SlotsLeft(w, c, slot.ClassIndex, level);
                c.SpellSlotsLeft[(slot.ClassIndex, level)] = Math.Max(0, left + (ready ? 1 : -1));
                continue;
            }
            var list = c.Classes[slot.ClassIndex].Memorized[level];
            if (index >= 0 && index < list.Count) list[index] = (list[index].Spell, list[index].Meta, ready);
        }
    }

    /// <summary>Gives back a slot <see cref="Spend"/> used (a spell interrupted by damage keeps its preparation).</summary>
    public static void Restore(World w, Creature c, SpellSlot slot)
    {
        if (slot.AtWill) return;
        switch (slot.Kind)
        {
            case SlotKind.Power:
                Rules.ForkPsiPool.Refund(w, c, slot);
                break;
            case SlotKind.Memorized:
                if (slot.ClassIndex < 0 || slot.ClassIndex >= c.Classes.Count) return;
                if (slot.Song) { Rules.ForkSongCast.Restored(c, slot); break; }
                SetAlso(w, c, slot, ready: true);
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
                if (slot.PseudoDomain) { ForkPseudoDomain.GiveBack(c, slot); break; }
                if (slot.Stolen != null) { Rules.ForkSpellthief.GiveBack(w, c, slot.Stolen); break; }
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
                int cl = Math.Max(1, ClassCasterLevel(w, c, cc.Class) + ForkLevelBoost.Caster(c));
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
