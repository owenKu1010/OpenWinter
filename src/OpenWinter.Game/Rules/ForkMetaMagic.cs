using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Metamagic the original game has no room for (a fork addition). The six original ones are METAMAGIC bits 1–32; a module adds
/// more with fork_metamagic.2da (Meta: the bit, 64 and up; Feat: the feat that lets a caster prepare it; Cost: how many spell
/// levels higher the slot is; Name) and cheaper slots for some casters with fork_metacut.2da (Feat, Meta, Cut: the
/// levels the feat takes off that metamagic's cost; a slot never costs less than one level more). The module local
/// OW_RULES_CLASSIC switches the cuts off. What a metamagic does when cast is the caster's business: the engine itself makes
/// <see cref="Persistent"/> spells last a day (see SpellSystem.PersistEffects); the others are read by spell scripts through
/// GetMetaMagicFeat.
/// </summary>
public static partial class ForkMetaMagic
{
    /// <summary>METAMAGIC_PERSISTENT: the spell lasts 24 hours. The slot is six levels higher.</summary>
    public const int Persistent = 64;
    public const float PersistentSeconds = 24 * 3600f;

    /// <summary>
    /// 3.5 rules metamagic. Enlarge: range doubled. Widen: area doubled. Heighten: the spell counts as a higher level (its slot level, up to 9),
    /// so its save DC is higher; its slot cost isn't fixed. These bits don't fit the byte a creature file stores a prepared spell's metamagic in,
    /// so the file keeps them as a word.
    /// </summary>
    public const int Enlarge = 128, Widen = 256, Heighten = 512;

    /// <summary>
    /// Heighten Spell raises a spell by a number of levels the caster picks (1–9), so its metamagic value carries that number above bit 10:
    /// <see cref="HeightenMeta"/>(3) is Heighten Spell +3. Everything that works out a slot level from the metamagic then needs no special case.
    /// </summary>
    public const int HeightenShift = 10;

    /// <summary>
    /// Complete Arcane metamagic (bits above the 3.5 core ones). Chain: the spell arcs to more targets. Twin: it takes effect twice. Repeat: it goes off
    /// again next round. Split Ray: a ray spell fires one more ray. Delay: it takes effect 1–5 rounds later (the number sits above bit 18, see
    /// <see cref="DelayBy"/>). EnergySub: a damage spell deals another kind of energy (acid, cold, electricity, fire or sonic: the type sits above bit 22,
    /// see <see cref="EnergyOf"/>).
    /// </summary>
    public const int Chain = 1 << 14, Twin = 1 << 15, Repeat = 1 << 16, SplitRay = 1 << 17, Delay = 1 << 18, EnergySub = 1 << 22;
    public const int DelayShift = 19, EnergyShift = 23;
    /// <summary>Sculpt Spell: bit 26, the shape (1–5) above it (see <see cref="SculptMeta"/>).</summary>
    public const int Sculpt = 1 << 26, SculptShift = 27;
    /// <summary>The bits that carry a number or a choice instead of saying which metamagic it is.</summary>
    const int ArgMask = (0xF << HeightenShift) | (7 << DelayShift) | (7 << EnergyShift) | (7 << SculptShift);

    public static int Base(int meta) => meta & ~ArgMask;
    public static int DelayMeta(int rounds) => Delay | (rounds << DelayShift);
    public static int DelayBy(int meta) => (meta & Delay) != 0 ? (meta >> DelayShift) & 7 : 0;
    public static int EnergyMeta(int type) => EnergySub | (type << EnergyShift);
    /// <summary>1 acid, 2 cold, 3 electricity, 4 fire, 5 sonic (0 when it isn't Energy Substitution).</summary>
    public static int EnergyOf(int meta) => (meta & EnergySub) != 0 ? (meta >> EnergyShift) & 7 : 0;
    static readonly int[] EnergyDamage = { 0, Combat.CombatK.DamageAcid, Combat.CombatK.DamageCold, Combat.CombatK.DamageElectrical, Combat.CombatK.DamageFire, Combat.CombatK.DamageSonic };
    public static int EnergyDamageType(int energy) => EnergyDamage[energy];
    // PRC8's DESCRIPTOR_ACID, COLD, ELECTRICITY, FIRE and SONIC, in the same order.
    static readonly int[] EnergyDescriptor = { 0, 0x1, 0x8, 0x80, 0x400, 0x20000 };
    /// <summary>A spell's descriptors while Energy Substitution makes its damage <paramref name="damageType"/> (0: unchanged).</summary>
    public static int SubstituteDescriptor(int descriptors, int damageType)
    {
        int to = Array.IndexOf(EnergyDamage, damageType);
        int energies = EnergyDescriptor.Aggregate(0, (all, bit) => all | bit);
        return to >= 1 && (descriptors & energies) != 0 ? (descriptors & ~energies) | EnergyDescriptor[to] : descriptors;
    }
    public static bool IsEnergyDamage(int damageType) => Array.IndexOf(EnergyDamage, damageType, 1) >= 1;
    /// <summary>The metamagic that changes what a cast does beyond a slot level (the engine runs the impact in its own way).</summary>
    public static bool IsStaged(int meta) => (Base(meta) & (Chain | Twin | Repeat | SplitRay | Delay | EnergySub)) != 0;

    // ---- several metamagic on one spell: the value is all their bits together (and each one's number or choice), as in the tabletop rules ----

    static readonly int[] Original = { 1, 2, 4, 8, 16, 32 };
    static readonly int[] OriginalFeat = { 11, 12, 25, 29, 33, 37 };
    static readonly int[] OriginalCost = { 2, 1, 3, 4, 1, 1 };

    /// <summary>The metamagic that make up a value, each with its own number or choice (Heighten +2, Delay 3 rounds, Energy Substitution (fire)).</summary>
    public static IEnumerable<int> Components(int meta)
    {
        int flags = Base(meta);
        for (int bit = 1; bit != 0 && bit <= flags; bit <<= 1)
        {
            if ((flags & bit) == 0) continue;
            yield return bit switch
            {
                Heighten => Heighten | (meta & (0xF << HeightenShift)),
                Delay => Delay | (meta & (7 << DelayShift)),
                EnergySub => EnergySub | (meta & (7 << EnergyShift)),
                Sculpt => Sculpt | (meta & (7 << SculptShift)),
                Exalted => Exalted | (meta & (7 << ExaltedShift)),
                _ => bit,
            };
        }
    }

    /// <summary>The slot levels a value adds: its metamagic's costs together; a metamagic never costs less than one level more after a caster's cuts (unless it is free).</summary>
    public static int TotalCost(World w, Creature? c, int meta)
    {
        int total = 0;
        foreach (int comp in Components(meta))
        {
            int i = Array.IndexOf(Original, comp);
            int cost = i >= 0 ? Ruleset.Int(w, i switch { 0 => "SPELL_METAMAGIC_EMPOWER_COST", 1 => "SPELL_METAMAGIC_EXTEND_COST", 2 => "SPELL_METAMAGIC_MAXIMIZE_COST", 3 => "SPELL_METAMAGIC_QUICKEN_COST", 4 => "SPELL_METAMAGIC_SILENT_COST", _ => "SPELL_METAMAGIC_STILL_COST" }, OriginalCost[i])
                : Cost(w, comp);
            if (cost > 0 && c != null) cost = ForkIncantatrix.Improve(w, c, Math.Max(1, cost - Cut(w, c, Base(comp))));
            total += cost;
        }
        return total;
    }

    /// <summary>The feat each of a value's metamagic needs (-1 where a module's metamagic has none in the table).</summary>
    public static IEnumerable<int> FeatsOf(World w, int meta)
    {
        foreach (int comp in Components(meta))
        {
            int i = Array.IndexOf(Original, comp);
            yield return i >= 0 ? OriginalFeat[i] : Feat(w, comp);
        }
    }

    /// <summary>Whether a prepared spell's value includes an original metamagic whose feat the creature lacks (a module's own metamagic can't be told without the tables, so they are left alone).</summary>
    public static bool OriginalFeatsMissing(int meta, IReadOnlyCollection<int> feats)
    {
        for (int i = 0; i < Original.Length; i++)
            if ((meta & Original[i]) != 0 && !feats.Contains(OriginalFeat[i])) return true;
        return false;
    }

    /// <summary>The creature has the feat of every metamagic in the value.</summary>
    public static bool HasFeats(World w, Creature c, int meta) => FeatsOf(w, meta).All(f => f >= 0 && CreatureRules.HasFeat(w, c, f, ignoreUses: true));

    /// <summary>The metamagic the spell's own script is shown (GetMetaMagicFeat): scripts compare it for equality with one of the original three that change numbers, so a value with several of them shows the strongest and the engine does the rest (<see cref="EngineExtends"/>, <see cref="EngineEmpowers"/>).</summary>
    public static int ScriptMeta(int meta)
    {
        int numbers = meta & 7;                                  // Empower, Extend, Maximize
        if (numbers == 0) return meta & (8 | 16 | 32);          // only Quicken, Silent or Still (or none): shown as it always was
        if ((numbers & (numbers - 1)) == 0) return numbers;     // just one of the three: the script handles it as it always did, whatever else is on the spell
        return (numbers & 4) != 0 ? 4 : 1;                      // several: the script sees Maximize (else Empower)
    }
    public static bool EngineExtends(int meta) => (meta & 2) != 0 && (ScriptMeta(meta) & 2) == 0;
    public static bool EngineEmpowers(int meta) => (meta & 1) != 0 && (ScriptMeta(meta) & 1) == 0;
    public static bool IsHeighten(int meta) => Base(meta) == Heighten;
    public static int HeightenBy(int meta) => (Base(meta) & Heighten) != 0 ? (meta >> HeightenShift) & 15 : 0;
    public static int HeightenMeta(int levels) => Heighten | (levels << HeightenShift);

    /// <summary>The size of a visual effect put on the ground while a Widen Spell's impact script runs: twice as big (0 stands for the default size).</summary>
    public static float VisualScale(World w, float scale) =>
        (w.System<Spells.SpellSystem>().ImpactMeta & Widen) != 0 ? (scale > 0 ? scale : 1f) * 2f : scale;

    /// <summary>
    /// PRC8's scripts don't ask GetMetaMagicFeat about a spell from an item: they read the item's own properties and this
    /// local on the caster. The metamagic the engine puts on an item cast (a wand's or staff's trigger, an infusion) is
    /// added to it while the impact script runs, and the local is put back after.
    /// </summary>
    public const string PrcAdjustmentLocal = "PRC_METAMAGIC_ADJUSTMENT";

    internal static IDisposable? ShowItemMeta(GameObject caster, SpellCastInfo info)
    {
        int bits = info.MetaMagic & 63;   // what the script is shown: the six original ones
        if (bits == 0 || info.CastItem == GameObject.InvalidId || caster is not Creature c) return null;
        return new ItemMeta(c, bits);
    }

    sealed class ItemMeta : IDisposable
    {
        readonly Creature _c;
        readonly bool _had;
        readonly int _old;

        public ItemMeta(Creature c, int bits)
        {
            _c = c;
            _had = c.Locals.Ints.TryGetValue(PrcAdjustmentLocal, out _old);
            Set(_old | bits);
        }

        void Set(int value) { _c.Locals.Ints[PrcAdjustmentLocal] = value; _c.Locals.Touch(PrcAdjustmentLocal); }

        public void Dispose()
        {
            if (_had) Set(_old);
            else { _c.Locals.Ints.Remove(PrcAdjustmentLocal); _c.Locals.Touch(PrcAdjustmentLocal); }
        }
    }

    /// <summary>The module local OW_RULES_CLASSIC (1): the original game's metamagic only.</summary>
    public static bool Classic(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0;

    public static IEnumerable<(int Meta, int Feat, int Cost, string Name)> Extra(World w)
    {
        if (Classic(w)) yield break;
        var t = w.Resources.TwoDA("fork_metamagic");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Meta", 0) is > 32 and var meta && t.GetInt(r, "Feat", -1) is >= 0 and var feat)
                yield return (meta, feat, t.GetInt(r, "Cost", 1), t.Get(r, "Name"));
    }

    public static int Feat(World w, int meta) =>
        (Extra(w).FirstOrDefault(m => m.Meta == meta) is { Meta: > 0 } x ? x : Extra(w).FirstOrDefault(m => m.Meta == Base(meta))) is { Meta: > 0 } e ? e.Feat : -1;

    public static int Cost(World w, int meta) => IsHeighten(meta) ? (Classic(w) ? 0 : HeightenBy(meta))
        : (Extra(w).FirstOrDefault(m => m.Meta == meta) is { Meta: > 0 } x ? x : Extra(w).FirstOrDefault(m => m.Meta == Base(meta))) is { Meta: > 0 } e ? e.Cost : 0;

    /// <summary>The metamagic a feat lets a caster prepare, as the spellbook lists it (Heighten Spell once for each number of levels, Delay Spell for each number of rounds); the name is what follows the feat's own name.</summary>
    public static IEnumerable<(int Meta, int Feat, string Name)> Listed(World w)
    {
        foreach (var m in Extra(w))
            if (m.Meta == Heighten)
                for (int n = 1; n <= 9; n++) yield return (HeightenMeta(n), m.Feat, $" +{n}");
            else if (m.Meta == Sculpt)
                for (int n = 1; n <= 5; n++) yield return (SculptMeta(n), m.Feat, SculptNames[n]);
            else if (m.Meta == Delay)
                for (int n = 1; n <= 5; n++) yield return (DelayMeta(n), m.Feat, $" {n}轮");
            else yield return (m.Meta, m.Feat, "");
    }

    /// <summary>feat.2da's Automatic Quicken, Silent and Still Spell I to III (the first of each three): spells of level 3, 6 and 9 and lower.</summary>
    static readonly (int First, int Meta)[] EpicAutomatic = [(857, NwRules.MetaQuicken), (860, NwRules.MetaSilent), (863, NwRules.MetaStill)];

    /// <summary>
    /// The metamagic a spell of this level gets for free (the Automatic Quicken, Silent and Still Spell feats): fork_autometa.2da
    /// (Feat, Meta, MaxLevel: spells up to this level get it without a higher slot; a better feat of the same metamagic replaces a lesser one),
    /// off with OW_RULES_CLASSIC; and the original's own epic feats, in any rules. Returns METAMAGIC bits.
    /// </summary>
    public static int AutoMeta(World w, Creature c, int spellLevel)
    {
        int bits = 0;
        foreach (var (first, meta) in EpicAutomatic)
            for (int rank = 0; rank < 3; rank++)
                if (spellLevel <= 3 * (rank + 1) && CreatureRules.HasFeat(w, c, first + rank, ignoreUses: true)) bits |= meta;
        if (w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return bits;
        var t = w.Resources.TwoDA("fork_autometa");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "MaxLevel", -1) >= spellLevel && t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                bits |= t.GetInt(r, "Meta", 0);
        return bits;
    }

    /// <summary>
    /// The metamagic a spontaneous caster adds without taking the full round (PHB p.88; Book of Exalted Deeds exalted
    /// arcanist Quick Consecrate and Quick Purify): fork_metaquick.2da (Feat, Meta, optional Uses: 1 = each such cast spends a daily use of the feat, none left = the row doesn't cover it). Tabletop rules only. Returns METAMAGIC bits.
    /// </summary>
    public static int QuickSpontaneous(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_metaquick");
        int bits = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)
                && (t.GetInt(r, "Uses", 0) <= 0 || CreatureRules.RemainingFeatUses(w, c, feat) > 0))   // request 456, 8: Uses 1 = each cast it covers spends a daily use of the feat
                bits |= t.GetInt(r, "Meta", 0);
        return bits;
    }

    /// <summary>A spontaneous cast with <paramref name="meta"/> went off quickly: each fork_metaquick row with Uses that covered some of its metamagic spends one daily use of its feat.</summary>
    public static void SpendQuick(World w, Creature c, int meta)
    {
        var t = w.Resources.TwoDA("fork_metaquick");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Uses", 0) > 0 && t.GetInt(r, "Feat", -1) is >= 0 and var feat && (t.GetInt(r, "Meta", 0) & meta) != 0
                && CreatureRules.HasFeat(w, c, feat, ignoreUses: true) && CreatureRules.RemainingFeatUses(w, c, feat) > 0)
                CreatureRules.AdjustFeatUses(w, c, feat, -1);
    }

    /// <summary>
    /// The creature local the Sudden ... abilities (Complete Arcane) set: METAMAGIC bits, each one bit, that the next spell cast from a slot
    /// gets for free.
    /// </summary>
    public const string SuddenLocal = "OW_SUDDEN_META";

    /// <summary>
    /// The pending Sudden metamagic a cast of this spell would get: the bits the spell can take and its slot doesn't have already
    /// (a Sudden feat works on any spell, so it adds to the slot's own metamagic).
    /// </summary>
    public static int PendingSudden(World w, Creature c, int spell, int slotMeta, int level = -1)
    {
        if (Classic(w)) return 0;
        return Sudden(w, c, spell, slotMeta) | ForkRods.Pending(w, c, spell, slotMeta | Sudden(w, c, spell, slotMeta), level);
    }

    static int Sudden(World w, Creature c, int spell, int slotMeta)
    {
        if (!c.Locals.Ints.TryGetValue(SuddenLocal, out int pending) || pending == 0) return 0;
        if (c.Locals.Strings.GetValueOrDefault(SuddenSchoolLocal) is { Length: > 0 } schools
            && (spell < 0 || Spells.SpellTable.Get(w, spell, "School") is not { Length: > 0 } school || !schools.Contains(school, StringComparison.OrdinalIgnoreCase))) return 0;
        int got = pending & Spells.SpellTable.MetaMagicMask(w, spell) & ~slotMeta;
        if ((got & EnergySub) != 0) got |= pending & (7 << EnergyShift);   // request 733: a free Energy Substitution brings its energy
        return got;
    }

    /// <summary>
    /// Request 733 (Metamagic Specialist, PHB2): fork_metafast.2da (Feat, Uses: an amount, "3+INT"): so many times a day a
    /// spontaneously cast spell with metamagic takes no longer than the spell itself. The slot it takes is the same.
    /// </summary>
    public const string FastTable = "fork_metafast", FastUsedLocal = "OW_META_FAST_USED";

    public static bool TakeFast(World w, Creature c)
    {
        var t = w.Resources.TwoDA(FastTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Feat", -1) is not (>= 0 and var feat) || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            int uses = Math.Max(1, ForkReq.Amount(w, c, t.Get(r, "Uses")) ?? 1), used = c.Locals.Ints.GetValueOrDefault(FastUsedLocal);
            if (used >= uses) continue;
            c.Locals.Ints[FastUsedLocal] = used + 1;
            c.Locals.Touch(FastUsedLocal);
            return true;
        }
        return false;
    }

    public static void RestedFast(Creature c)
    {
        if (c.Locals.Ints.Remove(FastUsedLocal)) c.Locals.Touch(FastUsedLocal);
    }

    /// <summary>
    /// Request 768 (1), Evoker Overcome Resistance (UA): the creature int a script sets, the points of energy resistance the
    /// next spell cast from a slot ignores; and the creature string that keeps <see cref="SuddenLocal"/> for spells of those
    /// schools (spells.2da School letters) only, request 768 (2).
    /// </summary>
    public const string NextIgnoreResistLocal = "OW_NEXT_IGNORERESIST", SuddenSchoolLocal = "OW_SUDDEN_SCHOOL";

    /// <summary>The points the cast that starts now takes with it; the local is used up.</summary>
    public static int TakeIgnoreResist(World w, Creature c)
    {
        if (Classic(w) || !c.Locals.Ints.TryGetValue(NextIgnoreResistLocal, out int points) || points <= 0) return 0;
        c.Locals.Ints.Remove(NextIgnoreResistLocal);
        c.Locals.Touch(NextIgnoreResistLocal);
        return points;
    }

    /// <summary><see cref="PendingSudden"/>, using up what it gives; the rest waits for a spell that can take it.</summary>
    public static int TakeSudden(World w, Creature c, int spell, int slotMeta, int level = -1)
    {
        int taken = PendingSudden(w, c, spell, slotMeta, level);
        if (taken == 0) return 0;
        int sudden = Sudden(w, c, spell, slotMeta);
        if (ForkRods.Pending(w, c, spell, slotMeta | sudden, level) != 0) ForkRods.Spend(c);   // a metamagic rod's, used up by this spell
        if (sudden != 0)
        {
            int left = c.Locals.Ints.GetValueOrDefault(SuddenLocal) & ~sudden;
            if (left != 0) c.Locals.Ints[SuddenLocal] = left;
            else c.Locals.Ints.Remove(SuddenLocal);
            c.Locals.Touch(SuddenLocal);
            if (left == 0 && c.Locals.Strings.Remove(SuddenSchoolLocal)) c.Locals.Touch(SuddenSchoolLocal);
            ForkIncarnum.MetaSpent(w, c, sudden);   // request 630: Midnight Metamagic
        }
        return taken;
    }

    /// <summary>Spell levels the creature's feats take off a metamagic's cost.</summary>
    public static int Cut(World w, Creature c, int meta)
    {
        if (meta == 0 || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return 0;
        var t = w.Resources.TwoDA("fork_metacut");
        int best = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Meta", 0) == meta && t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                best = Math.Max(best, t.GetInt(r, "Cut", 0));   // improved versions replace the lesser ones
        return best;
    }
}
