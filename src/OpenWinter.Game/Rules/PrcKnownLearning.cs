using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>The PRC8 systems whose choices are learnt like powers: warlock-style invocations, truename utterances, shadow mysteries.</summary>
public enum PrcKnownSystem { Invocation, Utterance, Mystery }

/// <summary>
/// A choice of the class's file: its row, the spellbook spell stored (the SpellID column), its grade or level, and its group
/// (a truenamer's lexicon, 1-3; 0 for the others).
/// </summary>
public readonly record struct PrcKnownChoice(int Row, int Spell, int Level, int Group);

/// <summary>
/// What a class may still learn: for invocations the class's own choices, Extra Invocation's and Epic Extra Invocation's and
/// the free own slots by grade; for utterances how many per lexicon; for mysteries the class's own. And the choices.
/// </summary>
public sealed record PrcKnownOffer(PrcKnownSystem System, int Class, int Own, int Extra, int Epic, int MaxLevel,
    IReadOnlyDictionary<int, int> PerGroup, IReadOnlyList<int> GradeSlots, List<PrcKnownChoice> Choices)
{
    public int Count => System == PrcKnownSystem.Utterance ? PerGroup.Values.Sum() : Own + Extra + Epic;
}

/// <summary>
/// Learning PRC8's invocations (warlock, dragonfire adept, dragon shaman), utterances (truenamer) and mysteries (shadowcaster,
/// shadowsmith) in OpenWinter's level-up window instead of PRC8's (prc_nui_lv_inc). Counts, choices and storage follow
/// inv_inc_invknown, true_inc_truknwn and shd_inc_mystknwn: the choices go into PRC8's known arrays and their feats onto the
/// PRC8 skin, and each list's total reaches what prc_amagsys_gain counts, so PRC8 does not open its own window on load.
/// </summary>
public static class PrcKnownLearning
{
    public const int Warlock = 112, DragonfireAdept = 144, DragonShaman = 143, Truenamer = 228, Shadowcaster = 136, Shadowsmith = 98;
    /// <summary>CLASS_TYPE_INVALID: the list Extra Invocation fills (and -2 Epic Extra Invocation's).</summary>
    public const int ExtraList = 255, EpicList = -2;
    const int ExtraInvocation1 = 4474, EpicExtraInvocation1 = 7700;
    const string TotalKnown = "_TotalKnown", Modifier = "_KnownModifier";

    static readonly int[] Invokers = [Warlock, DragonfireAdept, DragonShaman];
    static readonly int[] Shadows = [Shadowcaster, Shadowsmith];

    public static PrcKnownSystem? SystemOf(int cls) => cls switch
    {
        Warlock or DragonfireAdept or DragonShaman => PrcKnownSystem.Invocation,
        Truenamer => PrcKnownSystem.Utterance,
        Shadowcaster or Shadowsmith => PrcKnownSystem.Mystery,
        _ => null,
    };

    /// <summary>The class learns through this (it is one of them and the module has its PRC8 file).</summary>
    public static bool Handles(World w, int cls) => SystemOf(cls) != null && w.Resources.TwoDA(ChoiceFile(w, cls)).RowCount > 0;

    /// <summary>
    /// Request 677 I: the invocations PRC8 has no file row for (fork_invocation rows with PrcSpell ****: Class, Grade, Spell), learnt
    /// while the native invocations are on. They need no PRC8 feat: the class's known spells hold them. A row with Pending 1 waits.
    /// </summary>
    public static List<(int Spell, int Level)> NativeRows(World w, int cls)
    {
        var list = new List<(int, int)>();
        if (SystemOf(cls) != PrcKnownSystem.Invocation || !ForkInvocations.On(w)) return list;
        var t = w.Resources.TwoDA(ForkInvocations.InvocationTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Class", -1) != cls || t.GetInt(r, "PrcSpell", -1) > 0 || t.ColumnIndex("Pending") >= 0 && t.GetInt(r, "Pending", 0) != 0) continue;
            int spell = t.GetInt(r, "Spell", -1), grade = t.GetInt(r, "Grade", -1);
            if (spell > 0 && grade is >= 1 and <= 5) list.Add((spell, grade));
        }
        return list;
    }

    static string Suffix(World w, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable").ToLowerInvariant();
        return feats.Length > 8 ? feats[8..] : "";
    }

    internal static string ChoiceFile(World w, int cls) => SystemOf(cls) switch
    {
        PrcKnownSystem.Invocation => "cls_inv" + Suffix(w, cls),
        PrcKnownSystem.Utterance => "cls_true_utter",
        PrcKnownSystem.Mystery => "cls_myst" + Suffix(w, cls),
        _ => "",
    };

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OpenWinter.Aurora.Formats.TwoDA, Dictionary<int, int>> Names = new();

    /// <summary>
    /// The name strref the class's file gives a choice, where spells.2da names it otherwise: PRC8's spells.2da has Inertial
    /// Surge (3228) under Defensive Edge's name and Deadly Shade (18596) under its description; PRC8's own window reads the
    /// class file's Name. -1 when the files agree (or the spell is none of these).
    /// </summary>
    public static int NameRef(World w, int spell)
    {
        var spells = w.Resources.TwoDA("spells");
        var map = Names.GetValue(spells, t =>
        {
            var m = new Dictionary<int, int>();
            foreach (int cls in new[] { Warlock, DragonfireAdept, DragonShaman, Truenamer, Shadowcaster, Shadowsmith })
            {
                var file = w.Resources.TwoDA(ChoiceFile(w, cls));
                for (int row = 0; row < file.RowCount; row++)
                    if (file.GetInt(row, "SpellID", -1) is var sp and > 0 && file.GetInt(row, "Name", -1) is var name and >= 0
                        && t.GetInt(sp, "Name", -1) != name)
                        m.TryAdd(sp, name);
            }
            return m;
        });
        return map.GetValueOrDefault(spell, -1);
    }

    static string KnownFile(World w, int cls) => SystemOf(cls) switch
    {
        PrcKnownSystem.Invocation => "cls_invkn" + Suffix(w, cls),
        PrcKnownSystem.Utterance => "cls_true_known",
        PrcKnownSystem.Mystery => "cls_mykn" + Suffix(w, cls),
        _ => "",
    };

    static string ListName(PrcKnownSystem system, int list) => system switch
    {
        PrcKnownSystem.Invocation => "PRC_InvocationList_" + list,
        // The lexicon follows the class with no separator: PRC_UtteranceList_2281.
        PrcKnownSystem.Utterance => "PRC_UtteranceList_" + Truenamer + list,
        _ => "PRC_MysteryList_" + list,
    };

    static string LevelArray(PrcKnownSystem system) => system switch
    {
        PrcKnownSystem.Invocation => "_InvocationsKnownLevelArray_",
        PrcKnownSystem.Utterance => "_UtterancesKnownLevelArray_",
        _ => "_MysteriesKnownLevelArray_",
    };

    static int Lvl(Creature c, int cls) => CreatureRules.ClassLevel(c, cls);

    /// <summary>The highest-levelled class of the set (the first of them on the sheet on a tie), or -1.</summary>
    static int Primary(Creature c, int[] set)
    {
        int best = -1, most = 0;
        foreach (var cc in c.Classes)
            if (set.Contains(cc.Class) && Lvl(c, cc.Class) > most) { best = cc.Class; most = Lvl(c, cc.Class); }
        return best;
    }

    /// <summary>
    /// Request 624 item 1: the classes whose levels count as invoker levels come from fork_invlevels.2da (Class, Feats, Halved), not from class
    /// numbers written into the code. A row with no Feats always counts (PRC8: Hellfire Warlock, Eldritch Disciple, Eldritch Theurge, and the new
    /// Hellfire Disciple and the like); one with Feats (feat rows, ';' between) counts only when the creature has the feat of one of them and
    /// INV_Caster is 2, the arcane prestige class chosen to advance the invoker (PRC8: the Alienist, Mystic Theurge ... by their feats; the Arcane
    /// Trickster's own FEAT_AOTS_INVOKING_WARLOCK/DFA, CAr p.18 "may choose the warlock"). Halved 1: half the class level, rounded up. The
    /// built-in rows are PRC8's own, used when the table is not there.
    /// </summary>
    public const string InvokerLevelsTable = "fork_invlevels";

    static readonly (int Cls, string Feats, bool Halved)[] DefaultInvokerLevels =
    [
        (162, "", false), (184, "", false), (185, "", false),
        (99, "18000;18015;18028", false), (68, "18001;18016", true), (44, "18002;18017", false),
        (152, "18003;18018", false), (222, "18005;18020;18029", true), (153, "18004;18019", true),
        (204, "18008;18022;18031", false), (168, "18010;18023", false), (241, "18011;18024;18032", true),
        (69, "18012;18025;18033", false), (58, "18013;18026;18034", false),
        (97, "18014;18027;18035", false),
    ];

    /// <summary>GetInvocationPRCLevels (see <see cref="InvokerLevelsTable"/>). (A Wild Mage counts its level less 3 plus 3.5 on average: PRC8 rolls a d6 each time it asks.)</summary>
    public static int InvocationPrestigeLevels(World w, Creature c)
    {
        var t = w.Resources.TwoDA(InvokerLevelsTable);
        var rows = new List<(int Cls, string Feats, bool Halved)>();
        if (t.RowCount == 0) rows.AddRange(DefaultInvokerLevels);
        else
            for (int r = 0; r < t.RowCount; r++)
                if (t.GetInt(r, "Class", -1) is >= 0 and var cls) rows.Add((cls, t.IsEmpty(r, "Feats") ? "" : t.Get(r, "Feats"), t.GetInt(r, "Halved", 0) != 0));
        bool chosen = c.Locals.Ints.GetValueOrDefault("INV_Caster") == 2;
        int n = 0;
        foreach (var (cls, feats, halved) in rows)
        {
            int level = Lvl(c, cls);
            if (level == 0) continue;
            bool counts = feats.Length == 0
                || chosen && feats.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(f => int.TryParse(f, out int feat) && CreatureRules.OwnsFeat(w, c, feat));
            if (counts) n += halved ? (level + 1) / 2 : level;
        }
        return n;
    }

    /// <summary>
    /// GetShadowMagicPRCLevels for the primary shadow class. Ollam, Talon of Tiamat and Orcus add their whole level: PRC8 writes
    /// "(L + 1/2)", and its own count (prc_amagsys_gain) must agree with ours.
    /// </summary>
    public static int ShadowPrestigeLevels(World w, Creature c)
    {
        int primary = Primary(c, Shadows);
        if (primary < 0) return 0;
        int first = primary == Shadowcaster ? 18070 : 18082;
        // In feat order: Acolyte, Alienist, Child of Night, Disciple of Asmodeus, Dragonsong Lyrist, Elemental Savant,
        // Master of Shadow, Mystic Theurge, Noctumancer, Ollam, Talon of Tiamat, Orcus.
        (int Cls, int Kind)[] table = [(68, 1), (110, 0), (137, 2), (222, 1), (114, 1), (71, 0), (138, 2), (53, 0), (139, 0), (170, 0), (241, 0), (163, 0)];
        int n = 0;
        for (int i = 0; i < table.Length; i++)
        {
            if (!CreatureRules.OwnsFeat(w, c, first + i)) continue;
            var (cls, kind) = table[i];
            n += kind switch { 1 => (Lvl(c, cls) + 1) / 2, 2 => Lvl(c, cls) - 1, _ => Lvl(c, cls) };
        }
        return n;
    }

    /// <summary>The level the class's known table is read at: its own level, and the prestige levels when it is the primary one.</summary>
    public static int Level(World w, Creature c, int cls) => SystemOf(cls) switch
    {
        PrcKnownSystem.Invocation => Lvl(c, cls) + (Primary(c, Invokers) == cls ? InvocationPrestigeLevels(w, c) : 0),
        PrcKnownSystem.Mystery => Lvl(c, cls) + (Primary(c, Shadows) == cls ? ShadowPrestigeLevels(w, c) : 0),
        _ => Lvl(c, cls),
    };

    static int Feats(World w, Creature c, int first) => Enumerable.Range(first, 10).Count(f => CreatureRules.OwnsFeat(w, c, f));

    static int Left(World w, Creature owner, PrcKnownSystem system, int list, int allowed) =>
        Math.Max(0, allowed + PrcPsionics.Read(w, owner, ListName(system, list) + Modifier) - PrcPsionics.Read(w, owner, ListName(system, list) + TotalKnown));

    /// <summary>
    /// What <paramref name="owner"/> may still learn for the class, with the levels and feats of <paramref name="state"/> (the
    /// owner, or its copy with the level being taken). Null when the class isn't one of these or has nothing at its level.
    /// </summary>
    public static PrcKnownOffer? Offer(World w, Creature owner, Creature state, int cls)
    {
        if (SystemOf(cls) is not { } system || !Handles(w, cls) || Lvl(state, cls) <= 0) return null;
        var known = w.Resources.TwoDA(KnownFile(w, cls));
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        int level = Math.Min(Level(w, state, cls), known.RowCount);
        if (level <= 0) return null;
        var feats = CreatureRules.AllFeats(w, owner).Concat(state.Feats).ToHashSet();
        var native = NativeKnown(owner, cls);
        var rows = new List<(int Row, int Spell, int Level, int Group, int Feat)>();
        for (int row = 0; row < file.RowCount; row++)
        {
            int at = file.GetInt(row, "Level", -1), feat = file.GetInt(row, "FeatID", -1), spell = file.GetInt(row, "SpellID", -1);
            if (at < 1 || feat <= 0 || spell <= 0 || file.GetInt(row, "IPFeatID", -1) <= 0) continue;
            int group = system == PrcKnownSystem.Utterance ? file.GetInt(row, "Lexicon", 0) : 0;
            if (system == PrcKnownSystem.Utterance && group is < 1 or > 3) continue;
            rows.Add((row, spell, at, group, feat));
        }
        foreach (var (spell, at) in NativeRows(w, cls)) rows.Add((-1, spell, at, 0, 0));
        // Known: in the class's own known spells (learnt here), or by PRC8's feat (learnt in PRC8's window, older saves).
        bool Has(int feat, int spell) => native.Contains(spell) || feat > 0 && feats.Contains(feat);
        var choices = new List<PrcKnownChoice>();
        switch (system)
        {
            case PrcKnownSystem.Invocation:
            {
                int most = known.GetInt(level - 1, "MaxInvocationLevel", 0);
                int own = Left(w, owner, system, cls, known.GetInt(level - 1, "InvocationKnown", 0));
                int extra = Left(w, owner, system, ExtraList, Feats(w, state, ExtraInvocation1));
                int epic = Left(w, owner, system, EpicList, Feats(w, state, EpicExtraInvocation1));
                // A dragon shaman's grades follow its own level (prc_nui_lv_inc GetRemainingInvocationChoices).
                int gradeLevel = Math.Min(cls == DragonShaman ? Lvl(state, cls) : level, known.RowCount);
                var slots = GradeSlots(known, gradeLevel, rows.Where(r => Has(r.Feat, r.Spell)).Select(r => r.Level));
                foreach (var r in rows)
                {
                    if (Has(r.Feat, r.Spell)) continue;
                    bool open = (own > 0 && SlotFor(slots, r.Level) >= 0) || (extra > 0 && r.Level <= most - 1) || epic > 0;
                    if (open) choices.Add(new PrcKnownChoice(r.Row, r.Spell, r.Level, 0));
                }
                return new PrcKnownOffer(system, cls, own, extra, epic, most, new Dictionary<int, int>(), slots, choices);
            }
            case PrcKnownSystem.Utterance:
            {
                var maxLevels = w.Resources.TwoDA("cls_true_maxlvl");
                string[] columns = ["", "EvolvingMind", "CraftedTool", "PerfectedMap"];
                var per = new Dictionary<int, int>();
                var top = new Dictionary<int, int>();
                for (int lex = 1; lex <= 3; lex++)
                {
                    per[lex] = Left(w, owner, system, lex, known.GetInt(level - 1, columns[lex], 0));
                    top[lex] = maxLevels.GetInt(Math.Min(level, maxLevels.RowCount) - 1, columns[lex], 0);
                }
                foreach (var r in rows)
                    if (!Has(r.Feat, r.Spell) && per[r.Group] > 0 && r.Level <= top[r.Group])
                        choices.Add(new PrcKnownChoice(r.Row, r.Spell, r.Level, r.Group));
                return new PrcKnownOffer(system, cls, 0, 0, 0, top.Values.Max(), per, [], choices);
            }
            default:
            {
                int own = Left(w, owner, system, cls, known.GetInt(level - 1, "Mysteries", 0));
                var owned = rows.Where(r => Has(r.Feat, r.Spell)).Select(r => r.Level).ToList();
                bool nativePaths = cls == Shadowcaster && ForkShadowcasting.On(w);
                var knownReal = nativePaths ? rows.Where(r => Has(r.Feat, r.Spell)).Select(r => RealSpell(w, cls, r.Spell)).ToList() : [];
                int most = 0;
                foreach (var r in rows)
                {
                    if (Has(r.Feat, r.Spell) || own <= 0 || r.Level > MaxMysteryLevel(cls, level, owned, r.Level)) continue;
                    // The native shadow magic (A16) adds the book's path rule and the levels table 2-2 opens (ToM p.110).
                    if (nativePaths && !ForkShadowcasting.MayLearn(w, level, RealSpell(w, cls, r.Spell), knownReal)) continue;
                    choices.Add(new PrcKnownChoice(r.Row, r.Spell, r.Level, 0));
                    most = Math.Max(most, r.Level);
                }
                return new PrcKnownOffer(system, cls, own, 0, 0, most, new Dictionary<int, int>(), [], choices);
            }
        }
    }

    /// <summary>
    /// GetMaxMysteryLevelLearnable for the tier of a mystery level (1-3 apprentice, 4-6 initiate, 7-9 master): the tier's first
    /// level, the next once two of it are known, the third once two of the second are. Initiate and master mysteries are a
    /// shadowcaster's, from its 7th and 13th level; anything else falls back to the apprentice tier.
    /// </summary>
    public static int MaxMysteryLevel(int cls, int level, IReadOnlyList<int> owned, int mysteryLevel)
    {
        int tier = (mysteryLevel - 1) / 3;
        if (tier == 2 && !(level >= 13 && cls == Shadowcaster)) tier = 0;
        if (tier == 1 && !(level >= 7 && cls == Shadowcaster)) tier = 0;
        int first = tier * 3 + 1;
        if (owned.Count(l => l == first + 1) > 1) return first + 2;
        if (owned.Count(l => l == first) > 1) return first + 1;
        return first;
    }

    /// <summary>
    /// The class's own invocation slots by grade (index 1-4) at the level, less those the known ones fill: each new invocation a
    /// level of the known table gives is a slot of that level's highest grade (prc_nui_lv_inc GetInvokerKnownListObject), and a
    /// slot takes an invocation of its grade or a lower one.
    /// </summary>
    static int[] GradeSlots(Aurora.Formats.TwoDA known, int level, IEnumerable<int> knownGrades)
    {
        var slots = new int[6];
        int before = 0;
        for (int i = 0; i < level && i < known.RowCount; i++)
        {
            int total = known.GetInt(i, "InvocationKnown", 0), grade = Math.Clamp(known.GetInt(i, "MaxInvocationLevel", 1), 1, 5);
            slots[grade] += total - before;
            before = total;
        }
        foreach (int g in knownGrades.OrderByDescending(g => g))
            if (SlotFor(slots, g) is >= 0 and var s) slots[s]--;
        return slots;
    }

    /// <summary>The lowest grade with a free slot that takes an invocation of <paramref name="grade"/>, or -1.</summary>
    static int SlotFor(IReadOnlyList<int> slots, int grade)
    {
        for (int g = Math.Max(1, grade); g < slots.Count; g++)
            if (slots[g] > 0) return g;
        return -1;
    }

    /// <summary>
    /// Which list each chosen spell is learnt into, or null when the choices don't fit. Invocations: the class's own while it
    /// has a slot of the grade (highest grades placed first), then Extra Invocation's (below the highest grade), then Epic
    /// Extra Invocation's. Utterances: the lexicon's, no more than it has left. Mysteries: the class's own.
    /// </summary>
    public static List<(PrcKnownChoice Choice, int List)>? Fit(PrcKnownOffer offer, IReadOnlyList<int> chosen)
    {
        var picks = new List<PrcKnownChoice>();
        foreach (int spell in chosen)
        {
            if (offer.Choices.FirstOrDefault(p => p.Spell == spell) is not { Spell: > 0 } p || picks.Contains(p)) return null;
            picks.Add(p);
        }
        var result = new List<(PrcKnownChoice, int)>();
        switch (offer.System)
        {
            case PrcKnownSystem.Invocation:
            {
                int own = offer.Own, extra = offer.Extra, epic = offer.Epic;
                var slots = offer.GradeSlots.ToArray();
                foreach (var p in picks.OrderByDescending(p => p.Level))
                {
                    if (own > 0 && SlotFor(slots, p.Level) is >= 0 and var s) { own--; slots[s]--; result.Add((p, offer.Class)); }
                    else if (extra > 0 && p.Level <= offer.MaxLevel - 1) { extra--; result.Add((p, ExtraList)); }
                    else if (epic > 0) { epic--; result.Add((p, EpicList)); }
                    else return null;
                }
                return result;
            }
            case PrcKnownSystem.Utterance:
                foreach (var g in picks.GroupBy(p => p.Group))
                    if (g.Count() > offer.PerGroup.GetValueOrDefault(g.Key)) return null;
                return picks.Select(p => (p, p.Group)).ToList();
            default:
                return picks.Count > offer.Own ? null : picks.Select(p => (p, offer.Class)).ToList();
        }
    }

    /// <summary>Learns the chosen spells (SpellID of the class's file) if they fit; false and nothing learnt otherwise.</summary>
    public static bool Learn(World w, Creature c, int cls, IReadOnlyList<int> chosen)
    {
        if (chosen.Count == 0) return true;
        if (Offer(w, c, c, cls) is not { } offer || Fit(offer, chosen) is not { } fit) return false;
        var skin = PrcPsionicLearning.Skin(w, c);
        if (skin == null && fit.Any(p => p.Choice.Row >= 0)) return false;   // only PRC8's rows need its skin
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        foreach (var (choice, list) in fit)
        {
            string name = ListName(offer.System, list), array = name + LevelArray(offer.System) + c.TotalLevel;
            // persistant_array_*: the array's variable holds its size plus one, the entries are strings.
            int size = Math.Max(0, PrcPsionics.Read(w, c, array) - 1);
            PrcPsionics.WriteText(w, c, array + "_" + size, choice.Spell.ToString(System.Globalization.CultureInfo.InvariantCulture));
            PrcPsionics.Write(w, c, array, size + 2);
            PrcPsionics.Write(w, c, name + TotalKnown, PrcPsionics.Read(w, c, name + TotalKnown) + 1);
            if (offer.System == PrcKnownSystem.Mystery)
            {
                // AddMysteryKnown also counts the mysteries known of each path (PRC_PathTotal_ + "_" + path).
                string path = "PRC_PathTotal__" + file.Get(choice.Row, "Path");
                PrcPsionics.Write(w, c, path, PrcPsionics.Read(w, c, path) + 1);
            }
            // The class's own known spells: what the book shows and casts.
            if (c.Classes.FirstOrDefault(x => x.Class == cls) is { } own && !own.KnownSpells[Math.Clamp(choice.Level, 0, 9)].Contains(choice.Spell))
                own.KnownSpells[Math.Clamp(choice.Level, 0, 9)].Add(choice.Spell);
            // PRC8's feat on the skin: how the choice was used before the engine cast these itself (接口需求 362, ForkAtWill).
            if (AtWill(w, cls) || choice.Row < 0) continue;
            foreach (var column in offer.System == PrcKnownSystem.Mystery ? new[] { "IPFeatID" } : ["IPFeatID", "IPFeatID2"])
                if (file.GetInt(choice.Row, column, -1) is > 0 and var ip) PrcPsionicLearning.Grant(w, skin!, ip);
        }
        return true;
    }

    /// <summary>
    /// Invocations a level may exchange (Complete Arcane; PRC8's "[Replace]" of inv_invokeconv): from the level that opens lesser
    /// invocations, each level that teaches the class a new one may also trade one known invocation for another of the same or a
    /// lower grade. The known ones by grade, and what may replace each grade (the same grade or lower, not known, not chosen now).
    /// </summary>
    public static (List<(int Spell, int Level)> Known, Dictionary<int, List<int>> Choices)? Exchange(World w, Creature owner, PrcKnownOffer offer)
    {
        if (offer.System != PrcKnownSystem.Invocation || offer.Own <= 0 || offer.MaxLevel < 2) return null;
        var file = w.Resources.TwoDA(ChoiceFile(w, offer.Class));
        var known = Known(w, owner, offer.Class).Select(k => (k.Spell, k.Level)).ToList();
        if (known.Count == 0) return null;
        var mine = known.Select(k => k.Spell).ToHashSet();
        var all = new List<(int Spell, int Level)>();
        for (int row = 0; row < file.RowCount; row++)
        {
            int at = file.GetInt(row, "Level", -1), spell = file.GetInt(row, "SpellID", -1);
            if (at < 1 || at > offer.MaxLevel || spell <= 0 || file.GetInt(row, "IPFeatID", -1) <= 0 || mine.Contains(spell)) continue;
            all.Add((spell, at));
        }
        all.AddRange(NativeRows(w, offer.Class).Where(r => r.Level <= offer.MaxLevel && !mine.Contains(r.Spell)));
        var choices = new Dictionary<int, List<int>>();
        foreach (int grade in known.Select(k => k.Level).Distinct())
            if (all.Where(a => a.Level <= grade).Select(a => a.Spell).Distinct().ToList() is { Count: > 0 } options) choices[grade] = options;
        return choices.Count == 0 ? null : (known.Where(k => choices.ContainsKey(k.Level)).ToList(), choices);
    }

    /// <summary>
    /// Trades a known invocation for another (ReplaceInvocation): in the class's known spells, in PRC8's arrays, and PRC8's feat on
    /// the skin when the class isn't cast at will. The grade of the one given up, or -1 when nothing changed.
    /// </summary>
    public static int Replace(World w, Creature c, int cls, int forget, int learn)
    {
        if (SystemOf(cls) != PrcKnownSystem.Invocation || c.Classes.FirstOrDefault(x => x.Class == cls) is not { } cc || forget == learn) return -1;
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        int oldRow = -1, newRow = -1;
        for (int row = 0; row < file.RowCount && (oldRow < 0 || newRow < 0); row++)
        {
            int spell = file.GetInt(row, "SpellID", -1);
            if (spell == forget && oldRow < 0) oldRow = row;
            if (spell == learn && newRow < 0) newRow = row;
        }
        var ours = NativeRows(w, cls);
        int oldOurs = ours.FirstOrDefault(r => r.Spell == forget).Level, newOurs = ours.FirstOrDefault(r => r.Spell == learn).Level;
        if (oldRow < 0 && oldOurs == 0 || newRow < 0 && newOurs == 0) return -1;
        int grade = oldRow < 0 ? oldOurs : file.GetInt(oldRow, "Level", 0), newGrade = newRow < 0 ? newOurs : file.GetInt(newRow, "Level", 0);
        if (newGrade < 1 || newGrade > grade) return -1;
        foreach (var l in cc.KnownSpells) l.Remove(forget);
        if (!cc.KnownSpells[Math.Clamp(newGrade, 0, 9)].Contains(learn)) cc.KnownSpells[Math.Clamp(newGrade, 0, 9)].Add(learn);
        // PRC8's arrays: the entry naming the old one names the new one (persistant_array_set_string).
        string text = forget.ToString(System.Globalization.CultureInfo.InvariantCulture), now = learn.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (int list in new[] { cls, ExtraList, EpicList })
            for (int hd = 1; hd <= Math.Max(c.TotalLevel, 1); hd++)
            {
                string array = ListName(PrcKnownSystem.Invocation, list) + LevelArray(PrcKnownSystem.Invocation) + hd;
                int size = Math.Max(0, PrcPsionics.Read(w, c, array) - 1);
                for (int i = 0; i < size; i++)
                    if (PrcPsionics.ReadText(w, c, array + "_" + i) == text) PrcPsionics.WriteText(w, c, array + "_" + i, now);
            }
        if (PrcPsionicLearning.Skin(w, c) is { } skin)
        {
            var effects = w.System<EffectSystem>();
            foreach (var column in new[] { "IPFeatID", "IPFeatID2" })
                if (oldRow >= 0 && file.GetInt(oldRow, column, -1) is > 0 and var ip)
                    foreach (var p in skin.Properties.Where(p => p.Type == NwRules.IpBonusFeat && p.SubType == ip).ToList()) effects.RemoveItemProperty(skin, p);
            if (!AtWill(w, cls) && newRow >= 0)
                foreach (var column in new[] { "IPFeatID", "IPFeatID2" })
                    if (file.GetInt(newRow, column, -1) is > 0 and var ip) PrcPsionicLearning.Grant(w, skin, ip);
        }
        return grade;
    }

    /// <summary>
    /// classes.2da ForkAtWill = 1 (接口需求 362): the engine casts the class's known spells itself, without a slot, so no PRC8
    /// feat is needed to use them.
    /// </summary>
    public static bool AtWill(World w, int cls) => Spells.ForkAtWillCasting.Is(w, cls);

    /// <summary>The real spell behind a choice of the class's file (its RealSpellID; the choice's own spell if none).</summary>
    public static int RealSpell(World w, int cls, int spell)
    {
        if (!Handles(w, cls)) return spell;
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        for (int row = 0; row < file.RowCount; row++)
            if (file.GetInt(row, "SpellID", -1) == spell)
                return file.GetInt(row, "RealSpellID", -1) is > 0 and var real ? real : spell;
        return spell;
    }

    static HashSet<int> NativeKnown(Creature c, int cls) =>
        c.Classes.FirstOrDefault(x => x.Class == cls) is { } cc ? cc.KnownSpells.SelectMany(l => l).ToHashSet() : [];

    /// <summary>
    /// Every choice of the class's file the creature knows: in its known spells or by PRC8's feat. Level is the grade (invocations),
    /// utterance level or mystery level; Spell the file's SpellID (the class's own spell, whose script uses the real one); Feat
    /// PRC8's feat casting it.
    /// </summary>
    public static List<(int Level, int Spell, int Feat)> Known(World w, Creature c, int cls)
    {
        var list = new List<(int, int, int)>();
        if (!Handles(w, cls)) return list;
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        var feats = CreatureRules.AllFeats(w, c).ToHashSet();
        var native = NativeKnown(c, cls);
        var seen = new HashSet<int>();
        for (int row = 0; row < file.RowCount; row++)
        {
            int at = file.GetInt(row, "Level", -1), feat = file.GetInt(row, "FeatID", -1), spell = file.GetInt(row, "SpellID", -1);
            if (at is < 1 or > 9 || spell <= 0 || !seen.Add(spell) || !(native.Contains(spell) || feat > 0 && feats.Contains(feat))) continue;
            list.Add((at, spell, feat));
        }
        foreach (var (spell, at) in NativeRows(w, cls))
            if (native.Contains(spell) && seen.Add(spell)) list.Add((at, spell, 0));
        return list;
    }

    /// <summary>
    /// Older saves (and choices made in PRC8's own window) know these by PRC8's feat only: put them in the class's own known spells.
    /// </summary>
    public static void MergeKnown(World w, Creature c)
    {
        foreach (var cc in c.Classes)
        {
            if (SystemOf(cc.Class) == null) continue;
            foreach (var (level, spell, _) in Known(w, c, cc.Class))
                if (!cc.KnownSpells[level].Contains(spell)) cc.KnownSpells[level].Add(spell);
        }
    }

    /// <summary>The level history field listing the invocations, utterances or mysteries a level taught (LevelApplier).</summary>
    public const string LevelField = "OwPrcKnown";

    /// <summary>
    /// A level lost (CreatureRules.RemoveLevelAt): what it taught leaves the class's known spells. PRC8's prc_onleveldown clears its
    /// own arrays of invocations and utterances (its heartbeat sees the hit dice drop) but never mysteries: those are cleared here
    /// as RemoveInvocationsKnownOnLevel does the others (the array of the level, the counts known and of each path).
    /// </summary>
    public static void LevelLost(World w, Creature c, int cls, int characterLevel, IReadOnlyList<int> spells)
    {
        if (c.Classes.FirstOrDefault(k => k.Class == cls) is { } own)
            foreach (int spell in spells)
                foreach (var list in own.KnownSpells) list.Remove(spell);
        if (SystemOf(cls) != PrcKnownSystem.Mystery || !Handles(w, cls)) return;
        var file = w.Resources.TwoDA(ChoiceFile(w, cls));
        string name = ListName(PrcKnownSystem.Mystery, cls), array = name + LevelArray(PrcKnownSystem.Mystery) + characterLevel;
        int size = Math.Max(0, PrcPsionics.Read(w, c, array) - 1);
        for (int i = 0; i < size; i++)
        {
            if (!int.TryParse(PrcPsionics.ReadText(w, c, array + "_" + i), out int spell)) continue;
            PrcPsionics.Write(w, c, name + TotalKnown, Math.Max(0, PrcPsionics.Read(w, c, name + TotalKnown) - 1));
            for (int row = 0; row < file.RowCount; row++)
                if (file.GetInt(row, "SpellID", -1) == spell)
                {
                    string path = "PRC_PathTotal__" + file.Get(row, "Path");
                    PrcPsionics.Write(w, c, path, Math.Max(0, PrcPsionics.Read(w, c, path) - 1));
                    break;
                }
        }
        if (size > 0) PrcPsionics.Write(w, c, array, 0);
    }

    /// <summary>PRC8's rite for the bonus feat of a completed path (shd_pathconv).</summary>
    public const string PathRite = "shd_pathconv";

    /// <summary>
    /// Bonus feats a shadowcaster is owed for completed paths (Tome of Magic: a path's three mysteries known gives a bonus feat):
    /// GetCompletedPaths less GetPathBonusFeats of shd_inc_mystknwn. PRC8 only offered them from its old learning conversation
    /// (shd_mystconv), which its level-up window replaced, so they are offered here instead.
    /// </summary>
    public static int PathBonusesOwed(World w, Creature c)
    {
        if (!c.Classes.Any(k => SystemOf(k.Class) == PrcKnownSystem.Mystery)) return 0;
        if (ForkShadowcasting.On(w)) return ForkShadowPaths.Owed(w, c);   // A16: by the book, half the paths begun
        int done = 0, had = 0;
        for (int i = 0; i < 24; i++) if (PrcPsionics.Read(w, c, "PRC_PathTotal__" + i) == 3) done++;
        for (int i = 1; i < 7; i++) if (PrcPsionics.Read(w, c, "PathBonus" + i) > 0) had++;
        return Math.Max(0, done - had);
    }

    /// <summary>Opens the path bonus rite when one is owed (a player in the world). True when it was opened.</summary>
    public static bool OfferPathBonus(World w, Creature c)
    {
        if (!c.IsPC || c.Area == null || PathBonusesOwed(w, c) <= 0) return false;
        if (ForkShadowcasting.On(w)) return ForkShadowPaths.Offer(w, c);
        return PrcRites.Start(w.System<Conversations.ConversationService>(), c, PathRite);
    }

    /// <summary>The words the level-up window uses for the choices: "invocation", "utterance", "mystery".</summary>
    public static string Kind(PrcKnownSystem system) => system switch
    {
        PrcKnownSystem.Invocation => "invocation",
        PrcKnownSystem.Utterance => "utterance",
        _ => "mystery",
    };
}
