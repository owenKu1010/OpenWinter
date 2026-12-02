using OpenWinter.Game.Objects;
using CastSlots = OpenWinter.Game.Spells.SpellSlots;

namespace OpenWinter.Game.Rules;

/// <summary>Spells known, memorised slots, spontaneous slots and spell-like abilities.</summary>
public static partial class CreatureRules
{
    /// <summary>Index into Creature.Classes of a class, or -1.</summary>
    public static int ClassIndex(Creature c, int cls) => c.Classes.FindIndex(x => x.Class == cls);

    public static bool MemorizesSpells(World w, int cls)
    {
        var raw = w.Resources.TwoDA("classes").Get(cls, "MemorizesSpells");
        if (raw.Length > 0) return raw != "0";
        // PRC 部分职业没填这一列：有 PRC 法术表且没有已知表 → 准备型（卷宗）；有已知表 → 自发型。
        if (PrcSpellLists.Exists(w, cls)) return !Progression.ProgressionRules.HasKnownTable(w, cls);
        return cls is NwRules.ClassCleric or NwRules.ClassDruid or NwRules.ClassPaladin or NwRules.ClassRanger or NwRules.ClassWizard;
    }

    /// <summary>
    /// A class casts spells when classes.2da says so — but PRC classes often leave SpellCaster at 0 and
    /// carry only the spell tables, so a non-empty SpellGainTable / SpellKnownTable also counts.
    /// </summary>
    public static bool IsSpellCaster(World w, int cls)
    {
        var t = w.Resources.TwoDA("classes");
        if (t.GetInt(cls, "SpellCaster") != 0) return true;
        return t.Get(cls, "SpellGainTable").Length > 0 || t.Get(cls, "SpellKnownTable").Length > 0;
    }

    /// <summary>spells.2da column holding a class's spell levels (classes.2da SpellTableColumn, or the classic names).</summary>
    public static string SpellColumn(World w, int cls)
    {
        var col = w.Resources.TwoDA("classes").Get(cls, "SpellTableColumn");
        if (col.Length > 0) return col;
        return cls switch
        {
            NwRules.ClassBard => "Bard",
            NwRules.ClassCleric => "Cleric",
            NwRules.ClassDruid => "Druid",
            NwRules.ClassPaladin => "Paladin",
            NwRules.ClassRanger => "Ranger",
            NwRules.ClassWizard or NwRules.ClassSorcerer => "Wiz_Sorc",
            _ => "",
        };
    }

    /// <summary>GetSpellLevelByClass: the level a class casts a spell at, or -1.</summary>
    public static int SpellLevelForClass(World w, int cls, int spell)
    {
        var col = SpellColumn(w, cls);
        // PRC classes often have no spells.2da column at all (or one that doesn't list the spell);
        // either way the class's own table is the authority.
        if (col.Length > 0)
        {
            var v = w.Resources.TwoDA("spells").Get(spell, col);
            if (int.TryParse(v, out int lvl)) return lvl;
        }
        return PrcSpellLists.BaseLevel(w, cls, spell);
    }

    /// <summary>
    /// Levels a class adds to spell progression. ArcCastProg / DivCastProg ("0"/"1" per class level, one char each)
    /// handle progressions the two-number columns cannot: no gain at level 1, even levels only, irregular levels.
    /// When the string is empty the classic ArcSpellLvlMod / DivSpellLvlMod arithmetic applies.
    /// </summary>
    static int CastLevels(World w, int cls, int level, bool arcane)
    {
        var classes = w.Resources.TwoDA("classes");
        var prog = classes.Get(cls, arcane ? "ArcCastProg" : "DivCastProg");
        if (prog.Length > 0)
        {
            int n = 0;
            for (int i = 0; i < level && i < prog.Length; i++) if (prog[i] == '1') n++;
            return n;
        }
        int mod = classes.GetInt(cls, arcane ? "ArcSpellLvlMod" : "DivSpellLvlMod");
        return mod > 0 ? (level + mod - 1) / mod : 0;
    }

    /// <summary>
    /// PRC's Practiced Spellcaster feats (prc_inc_castlvl.nss <c>PracticedSpellcasting</c>): one feat per class,
    /// keyed here by the class's classes.2da Constant; the feat ids are PRC's.
    /// </summary>
    static readonly Dictionary<string, int> PracticedSpellcasterFeats = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CLASS_TYPE_BARD"] = 3121, ["CLASS_TYPE_SORCERER"] = 3124, ["CLASS_TYPE_WIZARD"] = 3125, ["CLASS_TYPE_CLERIC"] = 3122,
        ["CLASS_TYPE_DRUID"] = 3123, ["CLASS_TYPE_PALADIN"] = 24086, ["CLASS_TYPE_RANGER"] = 24087, ["CLASS_TYPE_ASSASSIN"] = 24088,
        ["CLASS_TYPE_BLACKGUARD"] = 24089, ["CLASS_TYPE_KNIGHT_WEAVE"] = 3312, ["CLASS_TYPE_OCULAR"] = 24090,
        ["CLASS_TYPE_HEXBLADE"] = 24091, ["CLASS_TYPE_DUSKBLADE"] = 24092, ["CLASS_TYPE_HEALER"] = 24093,
        ["CLASS_TYPE_KNIGHT_CHALICE"] = 24094, ["CLASS_TYPE_NENTYAR_HUNTER"] = 24095, ["CLASS_TYPE_VASSAL"] = 24096,
        ["CLASS_TYPE_UR_PRIEST"] = 24097, ["CLASS_TYPE_SOLDIER_OF_LIGHT"] = 24098, ["CLASS_TYPE_SHADOWLORD"] = 24099,
        ["CLASS_TYPE_JUSTICEWW"] = 24100, ["CLASS_TYPE_KNIGHT_MIDDLECIRCLE"] = 24101, ["CLASS_TYPE_SHAMAN"] = 24102,
        ["CLASS_TYPE_SLAYER_OF_DOMIEL"] = 24103, ["CLASS_TYPE_SUEL_ARCHANAMACH"] = 24104, ["CLASS_TYPE_FAVOURED_SOUL"] = 24105,
        ["CLASS_TYPE_SOHEI"] = 24106, ["CLASS_TYPE_CELEBRANT_SHARESS"] = 24160, ["CLASS_TYPE_WARMAGE"] = 24107,
        ["CLASS_TYPE_DREAD_NECROMANCER"] = 24155, ["CLASS_TYPE_CULTIST"] = 24255, ["CLASS_TYPE_CULTIST_SHATTERED_PEAK"] = 24255,
        ["CLASS_TYPE_ARCHIVIST"] = 24256, ["CLASS_TYPE_BEGUILER"] = 24257, ["CLASS_TYPE_BLIGHTER"] = 24258, ["CLASS_TYPE_HARPER"] = 24259,
    };

    /// <summary>
    /// What Practiced Spellcaster adds to <paramref name="casterLevel"/> of <paramref name="cls"/>: up to 4, never past
    /// the character's level (PRC: hit dice less the caster level, 0..4, when the creature has that class's feat).
    /// It raises the caster level only, not spells known or spell levels. <paramref name="feat"/>: the feat (-1: none).
    /// </summary>
    public static int PracticedSpellcaster(World w, Creature c, int cls, int casterLevel, out int feat)
    {
        feat = -1;
        if (!PracticedSpellcasterFeats.TryGetValue(w.Resources.TwoDA("classes").Get(cls, "Constant"), out int f)) return 0;
        if (!HasFeat(w, c, f, ignoreUses: true)) return 0;
        feat = f;
        return Math.Clamp(c.TotalLevel - casterLevel, 0, 4);
    }

    /// <summary>Caster level of a class for spell progression: class level plus prestige class levels that advance it.</summary>
    public static int CasterLevel(World w, Creature c, int cls)
    {
        int lvl = ClassLevel(c, cls);
        if (lvl <= 0) return 0;
        var classes = w.Resources.TwoDA("classes");
        // A prestige class that made the player pick which class it advances (PRC's ..._SPELLCASTING_... feats)
        // advances that one; without such a feat its levels go to the first spellcasting class of the matching kind.
        bool arcane = classes.GetInt(cls, "Arcane") != 0;
        bool first = IsFirstCasterOfKind(w, c, cls);
        foreach (var other in c.Classes)
        {
            if (other.Class == cls) continue;
            var (chose, picked) = SpellcastingChoice(w, c, other.Class, cls);
            if (picked)
            {
                // The feat decides, whichever kind of progression the table gives.
                int matching = CastLevels(w, other.Class, other.Level, arcane);
                lvl += matching > 0 ? matching : CastLevels(w, other.Class, other.Level, !arcane);
            }
            else if (!chose && first) lvl += CastLevels(w, other.Class, other.Level, arcane);
        }
        return lvl;
    }

    /// <summary>classes.2da rows from here exist only in this engine (the original stops at 255), so no module script knows them.</summary>
    const int FirstNewClassRow = 256;

    /// <summary>The part of <see cref="CasterLevel"/> for a class that comes from classes past row 255.</summary>
    public static int NewClassCasterLevels(World w, Creature c, int cls)
    {
        if (ClassIndex(c, cls) < 0 || !IsSpellCaster(w, cls)) return 0;
        var classes = w.Resources.TwoDA("classes");
        bool arcane = classes.GetInt(cls, "Arcane") != 0;
        var first = c.Classes.FirstOrDefault(x => IsSpellCaster(w, x.Class) && (classes.GetInt(x.Class, "Arcane") != 0) == arcane);
        if (first == null || first.Class != cls) return 0;
        int lvl = 0;
        foreach (var other in c.Classes.Where(x => x.Class >= FirstNewClassRow))
            lvl += CastLevels(w, other.Class, other.Level, arcane);
        return lvl;
    }

    /// <summary>
    /// PRC works out caster levels from class lists written into its scripts, which can't name a class past row 255.
    /// While a spell cast as <paramref name="cls"/> runs its script, the levels such classes add go into the local
    /// PRC leaves to builders (PRC_CASTERLEVEL_ADJUSTMENT), on top of the module's own value; disposing takes them out.
    /// ponytail: only the impact script itself sees it; later reads (delayed commands, area heartbeats) would need the
    /// value kept with the spell.
    /// </summary>
    public static IDisposable? PrcCasterLevelAdjustment(World w, GameObject caster, int cls)
    {
        if (caster is not Creature c) return null;
        int extra = NewClassCasterLevels(w, c, cls);
        return extra > 0 ? new LocalAddition(c, "PRC_CASTERLEVEL_ADJUSTMENT", extra) : null;
    }

    sealed class LocalAddition : IDisposable
    {
        readonly Creature _c; readonly string _name; readonly int _amount; readonly bool _had;
        public LocalAddition(Creature c, string name, int amount)
        {
            (_c, _name, _amount) = (c, name, amount);
            _had = c.Locals.Ints.TryGetValue(name, out int now);
            c.Locals.Ints[name] = now + amount;
        }
        public void Dispose()
        {
            int left = _c.Locals.Ints.GetValueOrDefault(_name) - _amount;
            if (_had || left != 0) _c.Locals.Ints[_name] = left; else _c.Locals.Ints.Remove(_name);
        }
    }

    /// <summary>
    /// What a prestige class's spellcasting feat says about <paramref name="target"/>. PRC makes the player pick a
    /// feat named <c>FEAT_&lt;prestige&gt;_SPELLCASTING_&lt;target&gt;</c> (e.g. ABCHAMP_SPELLCASTING_KNIGHT_WEAVE),
    /// listed in the prestige class's own feat table. The target is written as in classes.2da's Constant
    /// (CLASS_TYPE_KNIGHT_WEAVE), not its Label. Chose: the creature holds such a feat; Picked: it names the target.
    /// </summary>
    static (bool Chose, bool Picked) SpellcastingChoice(World w, Creature c, int provider, int target)
    {
        var targetToken = ClassToken(w, target);
        if (targetToken.Length == 0) return (false, false);
        var feats = w.Resources.TwoDA("feat");
        var offered = ProviderFeats(w, provider);
        bool chose = false;
        foreach (int feat in c.Feats)
        {
            if (!offered.Contains(feat)) continue;
            string part = SpellcastingTarget(feats.Get(feat, "LABEL"));
            if (part.Length == 0) continue;
            chose = true;
            if (part == targetToken) return (true, true);
            // PRC sometimes shortens the name: Suel_Archanamach's feats say ..._ARCHANAMACH.
            if (part.Length >= 6 && targetToken.EndsWith(part, StringComparison.Ordinal)) return (true, true);
        }
        return (chose, false);
    }

    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, Dictionary<int, HashSet<int>>> ClassFeatTables = [];

    /// <summary>职业自己的专长表（classes.2da 的 FeatsTable / BonusFeatsTable）里的专长 id。</summary>
    static HashSet<int> ProviderFeats(World w, int cls)
    {
        var perWorld = ClassFeatTables.GetValue(w, _ => []);
        if (perWorld.TryGetValue(cls, out var cached)) return cached;
        var set = new HashSet<int>();
        var classes = w.Resources.TwoDA("classes");
        foreach (var column in new[] { "FeatsTable", "BonusFeatsTable" })
        {
            var table = classes.Get(cls, column);
            if (table.Length == 0) continue;
            var t = w.Resources.TwoDA(table);
            string key = t.ColumnIndex("FeatIndex") >= 0 ? "FeatIndex" : "Feat";
            if (t.ColumnIndex(key) < 0) continue;
            for (int row = 0; row < t.RowCount; row++)
            {
                int feat = t.GetInt(row, key, -1);
                if (feat >= 0) set.Add(feat);
            }
        }
        perWorld[cls] = set;
        return set;
    }

    const string SpellcastingTag = "_SPELLCASTING_";

    /// <summary>专长名 <c>…_SPELLCASTING_&lt;目标职业&gt;</c> 里的目标缩写（归一化）；不是这类专长返回空。</summary>
    static string SpellcastingTarget(string label)
    {
        int at = label.IndexOf(SpellcastingTag, StringComparison.OrdinalIgnoreCase);
        return at < 0 ? "" : Normalize(label[(at + SpellcastingTag.Length)..]);
    }

    /// <summary>职业在专长名里的缩写：classes.2da 的 Constant（CLASS_TYPE_*）归一化，取不到再用 Label。</summary>
    static string ClassToken(World w, int cls)
    {
        var classes = w.Resources.TwoDA("classes");
        foreach (var column in new[] { "Constant", "Label" })
        {
            var raw = classes.Get(cls, column);
            if (raw.Length == 0) continue;
            if (raw.StartsWith("CLASS_TYPE_", StringComparison.OrdinalIgnoreCase)) raw = raw[11..];
            var token = Normalize(raw);
            if (token.Length > 0) return token;
        }
        return "";
    }

    /// <summary>上游规则：进阶职业的等级只加给第一个同类（同为奥术/神术）的施法职业。</summary>
    static bool IsFirstCasterOfKind(World w, Creature c, int cls)
    {
        var classes = w.Resources.TwoDA("classes");
        bool arcane = classes.GetInt(cls, "Arcane") != 0;
        var first = c.Classes.FirstOrDefault(x => IsSpellCaster(w, x.Class) && (classes.GetInt(x.Class, "Arcane") != 0) == arcane);
        return first != null && first.Class == cls;
    }

    /// <summary>只留字母数字并转大写，用于比对 PRC 的内部名（KNIGHT_WEAVE 与 KnightoftheWeave 不相等，见上）。</summary>
    static string Normalize(string s)
    {
        if (s.Length == 0) return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s)
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
        return sb.ToString();
    }

    /// <summary>Spell slots per day at a spell level: spell gain table + bonus spells from the casting ability + item bonus slots.</summary>
    public static int SpellSlots(World w, Creature c, int cls, int level)
    {
        if (level < 0 || level > 9 || ClassIndex(c, cls) < 0) return 0;
        var table = ClassTable(w, cls, "SpellGainTable");
        if (table.RowCount == 0) return 0;
        int cl = Math.Min(CasterLevel(w, c, cls), table.RowCount);
        if (cl <= 0) return 0;
        var raw = table.Get(cl - 1, $"SpellLevel{level}");
        if (raw.Length == 0 || !int.TryParse(raw, out int slots)) return 0;
        int ability = NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(cls, "SpellcastingAbil"));
        // PRC 职业的 classes.2da 没填施法属性：按 PRC 的分组补上（卷宗按感知，见 PrcCastingAbility）
        if (ability < 0) ability = PrcCastingAbility.ForBonusSlots(cls);
        if (ability >= 0)
        {
            int score = AbilityScore(w, c, ability);
            if (score < 10 + level) return 0;
            int mod = Modifier(score);
            if (level > 0 && mod >= level) slots += (mod - level) / 4 + 1;
        }
        slots += ForkSchools.SpecialistSlots(w, c, cls);
        foreach (var (_, _, p) in EquippedProperties(c))
            if (p.Type == NwRules.IpBonusSpellSlot && p.SubType == cls && p.CostTableValue == level) slots++;
        if (c.Overrides is { } o) slots += o.BonusSpells.GetValueOrDefault((ClassIndex(c, cls), level));
        return slots;
    }

    /// <summary>Spontaneous caster's uses left at a spell level.</summary>
    public static int SlotsLeft(World w, Creature c, int classIndex, int level)
    {
        EnsureInit(w, c);
        int max = SpellSlots(w, c, c.Classes[classIndex].Class, level);
        return c.SpellSlotsLeft.TryGetValue((classIndex, level), out int left) ? Math.Clamp(left, 0, max) : max;
    }

    static void SetSlotsLeft(World w, Creature c, int classIndex, int level, int value)
    {
        int max = SpellSlots(w, c, c.Classes[classIndex].Class, level);
        c.SpellSlotsLeft[(classIndex, level)] = Math.Clamp(value, 0, max);
    }

    /// <summary>Number of memorisation slots at a level (at least the slots already in the list).</summary>
    public static int MemorizedSlotCount(World w, Creature c, int cls, int level)
    {
        int ci = ClassIndex(c, cls);
        if (ci < 0 || level < 0 || level > 9 || !MemorizesSpells(w, cls)) return 0;
        return Math.Max(SpellSlots(w, c, cls, level), c.Classes[ci].Memorized[level].Count);
    }

    /// <summary>Grows a memorised list so a slot index exists.</summary>
    public static bool EnsureSlot(World w, Creature c, int cls, int level, int index)
    {
        int ci = ClassIndex(c, cls);
        if (ci < 0 || level < 0 || level > 9 || index < 0 || index >= MemorizedSlotCount(w, c, cls, level)) return false;
        var list = c.Classes[ci].Memorized[level];
        while (list.Count <= index) list.Add((-1, 0, false));
        return true;
    }

    /// <summary>Spell level adjustment of a metamagic feat (ruleset.2da SPELL_METAMAGIC_*_COST).</summary>
    public static int MetaMagicCost(World w, int meta) => ForkMetaMagic.TotalCost(w, null, meta);

    /// <summary>The cost for this caster: what its feats take off (Improved Maximize Spell of the Arcane Scholar).</summary>
    public static int MetaMagicCost(World w, Creature c, int meta) =>
        ForkMetaMagic.TotalCost(w, c, meta);

    /// <summary>Uses left of a spell for one class (GetSpellUsesLeft).</summary>
    public static int SpellUsesLeft(World w, Creature c, int cls, int spell, int meta = NwRules.MetaNone, int domainLevel = 0)
    {
        EnsureInit(w, c);
        int ci = ClassIndex(c, cls);
        if (ci < 0) return 0;
        var cc = c.Classes[ci];
        if (MemorizesSpells(w, cls))
        {
            int baseLevel = SpellLevelFor(w, c, cls, spell);
            if (domainLevel > 0)
            {
                if (domainLevel > 9) return 0;
                var domains = w.Resources.TwoDA("domains");
                if (!new[] { cc.Domain1, cc.Domain2 }.Any(d => d >= 0
                    && domains.GetInt(d, $"Level_{domainLevel}", -1) == spell)) return 0;
                baseLevel = domainLevel;
            }
            if (baseLevel < 0 || baseLevel > 9) return 0;
            // This reporting API checks the requested metamagic feat and slot level,
            // but not the stored metamagic/SpellDomain marker or the spell's mask.
            // Actual casting remains stricter in SpellSlots.FindMemorized.
            int requestedMeta = meta == CastSlots.MetaAny ? NwRules.MetaNone : meta;
            if (requestedMeta != NwRules.MetaNone
                && !ForkMetaMagic.HasFeats(w, c, requestedMeta)) return 0;
            int preparedLevel = baseLevel + MetaMagicCost(w, c, requestedMeta);
            if (preparedLevel > 9) return 0;
            if (w.FiveESpellPrep && domainLevel == 0)
            {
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
                return prepared ? SlotsLeft(w, c, ci, preparedLevel) : 0;
            }
            return cc.Memorized[preparedLevel].Count(m => m.Spell == spell && m.Ready);
        }
        int level = SpellLevelFor(w, c, cls, spell);
        if (level < 0 || level > 9 || !cc.KnownSpells[level].Contains(spell)) return 0;
        int slotLevel = level + MetaMagicCost(w, c, meta);
        return slotLevel > 9 ? 0 : SlotsLeft(w, c, ci, slotLevel);
    }

    /// <summary>Legacy GetHasSpell aggregate; this is not a cast-authorization check.</summary>
    public static int SpellCount(World w, Creature c, int spell)
    {
        EnsureInit(w, c);
        int n = 0;
        // A sub-radial spell counts its master's slots (nwserver ai_talent_ties: Protection from Evil with
        // Protection from Alignment memorised).
        int master = w.Resources.TwoDA("spells").GetInt(spell, "Master", -1);
        if (master >= 0 && master != spell) n += SpellCount(w, c, master);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (MemorizesSpells(w, cc.Class))
            {
                n += PreparedSpellCount(w, c, ci, spell);
            }
            else
            {
                int level = SpellLevelFor(w, c, cc.Class, spell);
                if (level >= 0 && level <= 9 && cc.KnownSpells[level].Contains(spell)) n += SlotsLeft(w, c, ci, level);
            }
        }
        // Special abilities count once however many uses are left (parity suite hasspell_abilities: the imp's three
        // Invisibility entries read 1 until the last is spent; a wizard with two memorised Mage Armors and three as
        // abilities reads 3, then 2, then 1 until all are gone).
        if (c.SpellAbilities.Any(a => a.Spell == spell && a.Ready)) n++;
        return n;
    }

    /// <summary>DecrementRemainingSpellUses: spends one use from a memorised slot, spontaneous slot or spell-like ability.</summary>
    public static void SpendSpell(World w, Creature c, int spell)
    {
        EnsureInit(w, c);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (MemorizesSpells(w, cc.Class))
            {
                if (w.FiveESpellPrep)
                {
                    int prepared = SpellLevelFor(w, c, cc.Class, spell);
                    if (prepared is >= 0 and <= 9)
                    {
                        bool known = false;
                        for (int lvl = 0; lvl < 10 && !known; lvl++)
                        {
                            var preparedList = cc.Memorized[lvl];
                            for (int i = 0; i < preparedList.Count; i++)
                                if (preparedList[i].Spell == spell && preparedList[i].Ready && !c.DomainSlots.Contains((ci, lvl, i)))
                                {
                                    known = true;
                                    break;
                                }
                        }
                        if (known && SlotsLeft(w, c, ci, prepared) > 0)
                        {
                            SetSlotsLeft(w, c, ci, prepared, SlotsLeft(w, c, ci, prepared) - 1);
                            return;
                        }
                    }
                }
                for (int lvl = 0; lvl < 10; lvl++)
                {
                    var list = cc.Memorized[lvl];
                    int i = list.FindIndex(m => m.Spell == spell && m.Ready);
                    if (i >= 0) { list[i] = (list[i].Spell, list[i].Meta, false); return; }
                }
            }
            else
            {
                int level = SpellLevelFor(w, c, cc.Class, spell);
                if (level >= 0 && level <= 9 && cc.KnownSpells[level].Contains(spell) && SlotsLeft(w, c, ci, level) > 0)
                {
                    SetSlotsLeft(w, c, ci, level, SlotsLeft(w, c, ci, level) - 1);
                    return;
                }
            }
        }
        var ability = c.SpellAbilities.FirstOrDefault(a => a.Spell == spell && a.Ready);
        if (ability != null) { ability.Ready = false; Combat.ForkCompanion.BreathSpent(w, c); }
    }

    /// <summary>ReadySpellLevel: 255 readies everything, 0 clears, positive readies that many more, negative un-readies.</summary>
    public static void ReadySpellLevel(World w, Creature c, int level, int cls, int count)
    {
        EnsureInit(w, c);
        if (level < 0 || level > 9) return;
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (cls != NwRules.ClassInvalid && cc.Class != cls) continue;
            if (!IsSpellCaster(w, cc.Class)) continue;
            if (MemorizesSpells(w, cc.Class))
            {
                var list = cc.Memorized[level];
                if (count == 255) { for (int i = 0; i < list.Count; i++) if (list[i].Spell >= 0) list[i] = (list[i].Spell, list[i].Meta, true); }
                else if (count == 0) { for (int i = 0; i < list.Count; i++) list[i] = (list[i].Spell, list[i].Meta, false); }
                else if (count > 0)
                {
                    for (int i = 0, n = count; i < list.Count && n > 0; i++)
                        if (list[i].Spell >= 0 && !list[i].Ready) { list[i] = (list[i].Spell, list[i].Meta, true); n--; }
                }
                else
                {
                    for (int i = list.Count - 1, n = -count; i >= 0 && n > 0; i--)
                        if (list[i].Ready) { list[i] = (list[i].Spell, list[i].Meta, false); n--; }
                }
            }
            else
            {
                int left = SlotsLeft(w, c, ci, level);
                SetSlotsLeft(w, c, ci, level, count == 255 ? int.MaxValue : count == 0 ? 0 : left + count);
            }
        }
    }

    /// <summary>Readies every spell slot, spontaneous use and spell-like ability (resting).</summary>
    public static void RestoreSpells(World w, Creature c)
    {
        EnsureInit(w, c);
        for (int lvl = 0; lvl < 10; lvl++) ReadySpellLevel(w, c, lvl, NwRules.ClassInvalid, 255);
        c.SpellSlotsLeft.Clear();
        ForkPsionics.Rest(c);
        foreach (var a in c.SpellAbilities) a.Ready = true;
    }
}
