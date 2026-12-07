using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the book shows above an invoker's, truenamer's or shadowcaster's page in place of PRC8's spellbook window rows and
/// toggle feats: the metautterance, metashadow and pact switches, and the warlock's eldritch blast with its shapes and the
/// essences on it. Nothing of PRC8's effects is replaced: a switch is still PRC8's feat (or spell) flipping its variable,
/// an essence is still cast to put it on the blast (inv_blastessence) and a shape still cast at the target.
/// </summary>
public static class PrcKnownControls
{
    /// <summary>The switches each system shows: PRC8's feat and the variable its script turns on and off.</summary>
    public static readonly (PrcKnownSystem System, int Feat, string Variable)[] Switches =
    [
        (PrcKnownSystem.Utterance, 2172, "PRC_TrueMeta_Empower"), (PrcKnownSystem.Utterance, 2173, "PRC_TrueMeta_Extend"),
        (PrcKnownSystem.Utterance, 2174, "PRC_TrueMeta_Quicken"), (PrcKnownSystem.Utterance, 2176, "PRC_True_IgnoreSR"),
        (PrcKnownSystem.Utterance, 2180, "PRC_True_SpeakMass"),
        // a metashadow stays armed until a mystery that takes it is used (shd_inc_metashd clears it)
        (PrcKnownSystem.Mystery, 23794, "PRC_ShadMeta_Empower"), (PrcKnownSystem.Mystery, 23795, "PRC_ShadMeta_Extend"),
        (PrcKnownSystem.Mystery, 23796, "PRC_ShadMeta_Maximize"), (PrcKnownSystem.Mystery, 23797, "PRC_ShadMeta_Quicken"),
        (PrcKnownSystem.Mystery, 23798, "PRC_ShadMeta_Still"),
        (PrcKnownSystem.Invocation, 23529, "INV_SPELLWEAVE"), (PrcKnownSystem.Invocation, 4459, "UsingImbueItem"),
        (PrcKnownSystem.Invocation, 4984, "AdeptShapedBreath"), (PrcKnownSystem.Invocation, 4987, "AdeptCloudBreath"),
        (PrcKnownSystem.Invocation, 4988, "AdeptEnduringBreath"),
    ];

    /// <summary>PRC8's Imbue Item switch (UsingImbueItem).</summary>
    public const int ImbueFeat = 4459;
    public const int BlastFeat = 4460, BlastSpell = 2083, LordFeat = 4470, LordSpell = 3758, HellfireFirst = 17282, HellfireLast = 17289;
    public const string Essence1 = "BlastEssence", Essence2 = "BlastEssence2", SecondLocal = "UsingSecondEssence";
    const int EpicBlast1 = 7710, EpicBlast2 = 7711;

    static readonly string[] ShapeScripts = ["inv_eldtch_shape", "inv_eldtch_blast", "inv_eldtch_chain", "inv_eldrtch_glv", "inv_hideous_blow"];

    /// <summary>The page's controls, or null when the class shows none.</summary>
    public static object? State(World w, Creature c, int cls, ICollection<int>? shown = null)
    {
        shown ??= new List<int>();
        if (PrcKnownLearning.SystemOf(cls) is not { } system) return null;
        var feats = CreatureRules.AllFeats(w, c).ToHashSet();
        var known = PrcKnownLearning.Known(w, c, cls);
        var spells = w.Resources.TwoDA("spells");
        var featRows = w.Resources.TwoDA("feat");
        bool atWill = PrcKnownLearning.AtWill(w, cls);
        int Local(string name) => c.Locals.Ints.GetValueOrDefault(name);
        string Script(int spell) => spell > 0 && spell < spells.RowCount ? spells.Get(spell, "ImpactScript").ToLowerInvariant() : "";
        // a known choice by its real spell: the wrapper to cast and PRC8's feat (0 when it is cast as a known spell)
        var byReal = new Dictionary<int, (int Spell, int Feat)>();
        foreach (var (_, spell, feat) in known)
            byReal.TryAdd(PrcKnownLearning.RealSpell(w, cls, spell), (spell, atWill ? 0 : Math.Max(0, feat)));

        var switches = new List<object>();
        // With the native invocations on, Imbue Item is the crafting window's own (fork_craftskill, request 625): PRC8's switch and its
        // conversation (inv_imbueitemcon) are not offered.
        bool nativeImbue = system == PrcKnownSystem.Invocation && ForkInvocations.On(w) && ForkRaceGaps.Tabletop(w);
        foreach (var s in Switches.Where(s => s.System == system && !(nativeImbue && s.Feat == ImbueFeat)))
        {
            int spell = featRows.GetInt(s.Feat, "SPELLID", -1);
            int useFeat = feats.Contains(s.Feat) ? s.Feat : 0, cast = 0;
            if (useFeat == 0 && byReal.TryGetValue(spell, out var k)) { cast = k.Spell; useFeat = k.Feat; }
            if (useFeat == 0 && cast == 0) continue;
            switches.Add(new
            {
                feat = useFeat, spell = cast, name = Tlk(w, featRows.GetInt(s.Feat, "FEAT", 0)),
                icon = featRows.Get(s.Feat, "ICON").ToLowerInvariant(), on = Local(s.Variable) != 0,
                once = system == PrcKnownSystem.Mystery,
            });
        }

        object? blast = null;
        if (system == PrcKnownSystem.Invocation && (feats.Contains(BlastFeat) || byReal.ContainsKey(BlastSpell)))
        {
            var attacks = new List<object> { new { spell = BlastSpell, feat = feats.Contains(BlastFeat) ? BlastFeat : 0, cast = 0, hellfire = false } };
            shown.Add(BlastSpell);
            var essences = new List<object>();
            int one = Local(Essence1), two = Local(Essence2);
            foreach (var (real, (spell, feat)) in byReal)
            {
                string script = Script(real);
                if ((script == "inv_blastessence" || OwnEssence(w, cls, real)) && real != LordSpell)
                {
                    essences.Add(new { spell, real, feat, slot = real == one ? 1 : real == two ? 2 : 0 });
                    shown.Add(spell);
                    shown.Add(real);
                }
                else if (ShapeScripts.Contains(script) && real != BlastSpell)
                {
                    attacks.Add(new { spell = real, feat, cast = spell, hellfire = false });
                    shown.Add(real);
                    shown.Add(spell);
                }
            }
            for (int h = HellfireFirst; h <= HellfireLast && h < spells.RowCount; h++)
                if (spells.GetInt(h, "FeatID", -1) is > 0 and var hf && feats.Contains(hf))
                {
                    attacks.Add(new { spell = h, feat = hf, cast = 0, hellfire = true });
                    shown.Add(h);
                }
            bool lord = feats.Contains(LordFeat);
            blast = new
            {
                dice = BlastDice(w, c, PrcKnownLearning.Level(w, c, cls), feats),
                attacks, essences,
                one, two, second = lord && Local(SecondLocal) != 0,
                lordFeat = lord ? LordFeat : 0,
                meta = SlaMeta(w, c, feats, featRows, one),
            };
        }
        var dragon = system == PrcKnownSystem.Invocation ? Dragon(w, c, feats, spells, featRows, shown) : null;
        var abilities = new List<object>();
        foreach (var (first, last) in AbilityFeats[system])
            for (int f = first; f <= last; f++)
                if (feats.Contains(f) && !Switches.Any(x => x.Feat == f) && f != BlastFeat && !(f >= 23530 && f <= 23540 && system == PrcKnownSystem.Invocation))
                    Castings(spells, featRows, f, abilities, shown);
        return switches.Count == 0 && blast == null && dragon == null && abilities.Count == 0 ? null : new { switches, blast, dragon, abilities };
    }

    /// <summary>Request 677 I: an essence of ours that PRC8 does not have (fork_invocation Kind 1, no PrcSpell).</summary>
    static bool OwnEssence(World w, int cls, int spell)
    {
        if (PrcKnownLearning.NativeRows(w, cls).All(r => r.Spell != spell)) return false;
        var t = w.Resources.TwoDA(ForkInvocations.InvocationTable);
        return Enumerable.Range(0, t.RowCount).Any(r => t.GetInt(r, "Spell", -1) == spell && t.GetInt(r, "Kind", 0) == (int)ForkInvocations.Kind.Essence);
    }

    /// <summary>The eldritch blast or one of its shapes thrown by the native handler (ForkInvocationsCast): what a metamagic feat chosen for the blast may throw.</summary>
    public static bool IsNativeBlast(int realSpell) => realSpell is BlastSpell or ForkInvocationsCast.Spear or ForkInvocationsCast.Chain
        or ForkInvocationsCast.Cone or ForkInvocationsCast.Line or ForkInvocationsCast.Doom;

    /// <summary>
    /// Request 628 on the blast card (tabletop rules with the native invocations on): the spell-like ability metamagic feats the
    /// creature has (fork_slameta) that are for the eldritch blast or not chosen yet (the first use chooses the blast), with the uses
    /// left today and whether the blast as now set (its essence) is low enough a level for the feat at the invoker level.
    /// </summary>
    static List<object> SlaMeta(World w, Creature c, HashSet<int> feats, Aurora.Formats.TwoDA featRows, int essence)
    {
        var list = new List<object>();
        if (!ForkInvocations.On(w) || !ForkRaceGaps.Tabletop(w)) return list;
        var t = w.Resources.TwoDA(ForkSlaMeta.Table);
        int level = PrcKnownLearning.Level(w, c, ForkInvocationsClass.Warlock);
        int spellLevel = ForkInvocationsCast.PlanFor(w, c, essence, BlastSpell)?.SpellLevel ?? 1;
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1);
            if (feat < 0 || !feats.Contains(feat)) continue;
            int slot = ForkSlaMeta.SlotOf(w, c, feat, IsNativeBlast);
            if (slot == 0) slot = ForkSlaMeta.EmptySlot(w, c, feat);
            if (slot == 0) continue;
            int meta = ForkSlaMeta.MetaOf(t.Get(r, "Meta"));
            list.Add(new
            {
                feat, name = Tlk(w, featRows.GetInt(feat, "FEAT", 0)), icon = featRows.Get(feat, "ICON").ToLowerInvariant(),
                left = ForkSlaMeta.Left(w, c, feat, slot), perDay = t.GetInt(r, "PerDay", 3),
                quick = (meta & NwRules.MetaQuicken) != 0,
                ok = spellLevel <= level / 2 - t.GetInt(r, "LevelCut", 2),
            });
        }
        return list;
    }

    /// <summary>
    /// The feats of each system's classes used from the radial (the truenamer's Crafted Tool, See the Named and Say My Name; the
    /// brimstone speaker's, nameless one's and acolyte of the ego's; the child of night's, master of shadows' and noctumancer's,
    /// the shadowsmith's Shadow Craft; the hellfire warlock's infusion and shield, the eldritch disciple's and theurge's).
    /// </summary>
    static readonly Dictionary<PrcKnownSystem, (int First, int Last)[]> AbilityFeats = new()
    {
        [PrcKnownSystem.Utterance] = [(2177, 2181), (2184, 2194), (1853, 1862), (2167, 2171)],
        [PrcKnownSystem.Mystery] = [(23665, 23672), (23801, 23816), (23833, 23834)],   // the shadowcaster's fundamentals (shd_fund_*), then the prestige classes'
        [PrcKnownSystem.Invocation] = [(23519, 23528), (23541, 23542)],
    };

    /// <summary>What a feat casts: its spell, or each sub-radial choice of it.</summary>
    static void Castings(Aurora.Formats.TwoDA spells, Aurora.Formats.TwoDA featRows, int feat, List<object> into, ICollection<int> shown)
    {
        int spell = featRows.GetInt(feat, "SPELLID", -1);
        if (spell <= 0 || spell >= spells.RowCount) return;
        var subs = Enumerable.Range(1, 5).Select(i => spells.GetInt(spell, "SubRadSpell" + i, 0)).Where(x => x > 0 && x < spells.RowCount).ToList();
        if (subs.Count == 0) { into.Add(new { spell, feat, sub = 0 }); shown.Add(spell); }
        else foreach (int sub in subs) { into.Add(new { spell = sub, feat, sub }); shown.Add(sub); }
    }

    /// <summary>The breath feats of a Dragonfire Adept (its breath effects, less the three that only change the breath).</summary>
    public const int AdeptBreathFirst = 4979, AdeptBreathLast = 4994, ShamanBreath = 3967;
    static readonly int[] AdeptToggles = [4984, 4987, 4988];
    /// <summary>A dragon shaman's auras (prc_dracaura_tgl) and its Touch of Vitality.</summary>
    static readonly int[] AuraFeats = [3953, 3954, 3955, 3956, 3957, 3958, 3959, 1837, 1838, 1895, 1896, 1897, 1898];
    static readonly int[] TouchFeats = [3961, 3962];

    /// <summary>
    /// A Dragonfire Adept's and a dragon shaman's breath (each breath effect owned, a radial one as its choices), the shaman's
    /// auras with the ones in force (prc_dracaura_tgl keeps them as objects DraconicAura1/2, each with its SpellID) and its
    /// Touch of Vitality; null with none of them.
    /// </summary>
    static object? Dragon(World w, Creature c, HashSet<int> feats, Aurora.Formats.TwoDA spells, Aurora.Formats.TwoDA featRows, ICollection<int> shown)
    {
        var breaths = new List<object>();
        void Castings(int feat, List<object> into) => PrcKnownControls.Castings(spells, featRows, feat, into, shown);
        for (int f = AdeptBreathFirst; f <= AdeptBreathLast; f++)
            if (feats.Contains(f) && !AdeptToggles.Contains(f)) Castings(f, breaths);
        if (feats.Contains(ShamanBreath)) Castings(ShamanBreath, breaths);
        var touch = new List<object>();
        foreach (int f in TouchFeats) if (feats.Contains(f)) Castings(f, touch);
        int AuraSpell(string slot) => c.Locals.Objects.TryGetValue("DraconicAura" + slot, out var id) && w.Get(id) is { } aura
            ? aura.Locals.Ints.GetValueOrDefault("SpellID") : 0;
        int one = AuraSpell("1"), two = AuraSpell("2");
        var auras = AuraFeats.Where(feats.Contains).Select(f =>
        {
            int spell = featRows.GetInt(f, "SPELLID", -1);
            return (object)new
            {
                feat = f, spell, name = Tlk(w, featRows.GetInt(f, "FEAT", 0)), icon = featRows.Get(f, "ICON").ToLowerInvariant(),
                on = spell > 0 && (spell == one || spell == two),
            };
        }).ToList();
        if (breaths.Count == 0 && auras.Count == 0 && touch.Count == 0) return null;
        return new { breaths, auras, touch, doubleAura = feats.Contains(DoubleAuraFeat) };
    }

    const int DoubleAuraFeat = 1883;   // FEAT_DOUBLE_DRACONIC_AURA: two auras at once

    /// <summary>GetBlastDamageDices (inv_inc_blast): the eldritch blast's d6 at this invoker level with the epic feats.</summary>
    public static int BlastDice(World w, Creature c, int level, HashSet<int>? feats = null)
    {
        feats ??= CreatureRules.AllFeats(w, c).ToHashSet();
        int dice = level < 13 ? (level + 1) / 2 : level < 20 ? (level + 7) / 3 : 9 + (level - 20) / 2;
        if (feats.Contains(EpicBlast1))
        {
            int extra = 0;
            while (extra < 9 && feats.Contains(EpicBlast2 + extra)) extra++;
            dice += extra;
        }
        return Math.Max(dice, 1);
    }

    /// <summary>
    /// What a spellbook card of the native truename or shadow magic shows (A16, for C): Resist, an utterance's Law of Resistance
    /// successes today (its DC is that many times +2 higher); Uses and UsesMax, a mystery's uses spent today and allowed
    /// (-1: at will); Mode, how the mystery is used (1 arcane, 2 spell-like, 3 supernatural). Nulls while PRC8's version is played.
    /// </summary>
    public sealed record NativeCard(int? Resist, int? Uses, int? UsesMax, int? Mode);

    public static NativeCard CardOf(World w, Creature c, int cls, int spell, int level)
    {
        var system = PrcKnownLearning.SystemOf(cls);
        int real = PrcKnownLearning.RealSpell(w, cls, spell);
        if (real <= 0) real = spell;
        if (system == PrcKnownSystem.Utterance && ForkTruenames.On(w))
        {
            int normal = ForkShadowcastingCast.Master(w, real);
            return new(c.Locals.Ints.GetValueOrDefault(ForkTruenamesCast.ResistanceLocal + normal), null, null, null);
        }
        if (system == PrcKnownSystem.Mystery && ForkShadowcasting.On(w))
        {
            int sl = Math.Max(1, PrcKnownLearning.Level(w, c, cls));
            int mlevel = ForkShadowcastingCast.RowOf(w, real)?.Level ?? level;
            int max = ForkShadowcastingCast.UsesPerDay(sl, mlevel);
            int used = c.Locals.Ints.GetValueOrDefault(ForkShadowcastingCast.UsesLocal + ForkShadowcastingCast.Master(w, real));
            return new(null, used, max == int.MaxValue ? -1 : max, (int)ForkShadowcasting.ModeOf(sl, mlevel));
        }
        return new(null, null, null, null);
    }

    public const string SequenceLocal = "PRC_LawOfSequence";

    /// <summary>
    /// Whether a truenamer's utterance (a choice of its file) is held by the Law of Sequence: PRC_LawOfSequence + its normal
    /// spell (the real spell's Master, else itself) is set while the utterance lasts.
    /// </summary>
    public static bool InSequence(World w, Creature c, int cls, int spell)
    {
        if (PrcKnownLearning.SystemOf(cls) != PrcKnownSystem.Utterance) return false;
        var spells = w.Resources.TwoDA("spells");
        bool Held(int s)
        {
            int real = PrcKnownLearning.RealSpell(w, cls, s);
            int normal = real > 0 && real < spells.RowCount && spells.GetInt(real, "Master", -1) is > 0 and var m ? m : real;
            return c.Locals.Ints.GetValueOrDefault(SequenceLocal + normal) != 0;
        }
        // The book lists the utterance's own row (3225 Defensive Edge), which has no real spell: PRC8 marks the real spell of
        // its normal form (3526), reached through the row's radial (3226 → 3526).
        if (Held(spell)) return true;
        for (int i = 1; i <= 5; i++)
            if (spell >= 0 && spell < spells.RowCount && spells.GetInt(spell, "SubRadSpell" + i, 0) is > 0 and var sub && Held(sub)) return true;
        return false;
    }

    /// <summary>Appends the variables the controls show, so the book is sent again when a switch or an essence changes.</summary>
    public static void Sign(Creature c, System.Text.StringBuilder sb)
    {
        sb.Append("known:");
        foreach (var (name, value) in c.Locals.Ints)
            if (value != 0 && name.StartsWith(SequenceLocal, StringComparison.Ordinal)) sb.Append(name, SequenceLocal.Length, name.Length - SequenceLocal.Length).Append('.');
        foreach (var s in Switches) sb.Append(c.Locals.Ints.GetValueOrDefault(s.Variable)).Append(',');
        sb.Append(c.Locals.Ints.GetValueOrDefault(Essence1)).Append('/').Append(c.Locals.Ints.GetValueOrDefault(Essence2))
            .Append('/').Append(c.Locals.Ints.GetValueOrDefault(SecondLocal))
            .Append('/').Append(c.Locals.Objects.GetValueOrDefault("DraconicAura1")).Append('/').Append(c.Locals.Objects.GetValueOrDefault("DraconicAura2")).Append(';');
    }

    static string Tlk(World w, int strref) => ProgressionRules.StripColors(w.Resources.TlkString((uint)strref));
}
