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

    static string Suffix(World w, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable").ToLowerInvariant();
        return feats.Length > 8 ? feats[8..] : "";
    }

    static string ChoiceFile(World w, int cls) => SystemOf(cls) switch
    {
        PrcKnownSystem.Invocation => "cls_inv" + Suffix(w, cls),
        PrcKnownSystem.Utterance => "cls_true_utter",
        PrcKnownSystem.Mystery => "cls_myst" + Suffix(w, cls),
        _ => "",
    };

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
    /// GetInvocationPRCLevels: always Hellfire Warlock, Eldritch Disciple and Eldritch Theurge; with INV_Caster 2 the arcane
    /// prestige classes chosen to advance the invoker by their feats. (A Wild Mage counts its level less 3 plus 3.5 on
    /// average: PRC8 rolls a d6 each time it asks.)
    /// </summary>
    public static int InvocationPrestigeLevels(World w, Creature c)
    {
        int n = Lvl(c, 162) + Lvl(c, 184) + Lvl(c, 185);
        if (c.Locals.Ints.GetValueOrDefault("INV_Caster") != 2) return n;
        bool Has(int feat) => CreatureRules.OwnsFeat(w, c, feat);
        int Half(int cls) => (Lvl(c, cls) + 1) / 2;
        // Feats per prestige class: for the warlock, the dragonfire adept, the dragon shaman (-1: none).
        (int Cls, int Warlock, int Dfa, int Shaman, bool Halved)[] table =
        [
            (99, 18000, 18015, 18028, false), (68, 18001, 18016, -1, true), (44, 18002, 18017, -1, false),
            (152, 18003, 18018, -1, false), (222, 18005, 18020, 18029, true), (153, 18004, 18019, -1, true),
            (204, 18008, 18022, 18031, false), (168, 18010, 18023, -1, false), (241, 18011, 18024, 18032, true),
            (69, 18012, 18025, 18033, false), (58, 18013, 18026, 18034, false),
        ];
        foreach (var (cls, f1, f2, f3, halved) in table)
            foreach (int f in new[] { f1, f2, f3 })
                if (f > 0 && Has(f)) n += halved ? Half(cls) : Lvl(c, cls);
        foreach (int f in new[] { 18014, 18027, 18035 })
            if (Has(f) && Lvl(c, 97) > 0) n += Lvl(c, 97);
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
        var have = CreatureRules.AllFeats(w, owner).Concat(state.Feats).ToHashSet();
        var rows = new List<(int Row, int Spell, int Level, int Group, int Feat)>();
        for (int row = 0; row < file.RowCount; row++)
        {
            int at = file.GetInt(row, "Level", -1), feat = file.GetInt(row, "FeatID", -1), spell = file.GetInt(row, "SpellID", -1);
            if (at < 1 || feat <= 0 || spell <= 0 || file.GetInt(row, "IPFeatID", -1) <= 0) continue;
            int group = system == PrcKnownSystem.Utterance ? file.GetInt(row, "Lexicon", 0) : 0;
            if (system == PrcKnownSystem.Utterance && group is < 1 or > 3) continue;
            rows.Add((row, spell, at, group, feat));
        }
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
                var slots = GradeSlots(known, gradeLevel, rows.Where(r => have.Contains(r.Feat)).Select(r => r.Level));
                foreach (var r in rows)
                {
                    if (have.Contains(r.Feat)) continue;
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
                    if (!have.Contains(r.Feat) && per[r.Group] > 0 && r.Level <= top[r.Group])
                        choices.Add(new PrcKnownChoice(r.Row, r.Spell, r.Level, r.Group));
                return new PrcKnownOffer(system, cls, 0, 0, 0, top.Values.Max(), per, [], choices);
            }
            default:
            {
                int own = Left(w, owner, system, cls, known.GetInt(level - 1, "Mysteries", 0));
                var owned = rows.Where(r => have.Contains(r.Feat)).Select(r => r.Level).ToList();
                int most = 0;
                foreach (var r in rows)
                {
                    if (have.Contains(r.Feat) || own <= 0 || r.Level > MaxMysteryLevel(cls, level, owned, r.Level)) continue;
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
        if (Offer(w, c, c, cls) is not { } offer || Fit(offer, chosen) is not { } fit || PrcPsionicLearning.Skin(w, c) is not { } skin) return false;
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
            foreach (var column in offer.System == PrcKnownSystem.Mystery ? new[] { "IPFeatID" } : ["IPFeatID", "IPFeatID2"])
                if (file.GetInt(choice.Row, column, -1) is > 0 and var ip) PrcPsionicLearning.Grant(w, skin, ip);
        }
        return true;
    }

    /// <summary>The words the level-up window uses for the choices: "invocation", "utterance", "mystery".</summary>
    public static string Kind(PrcKnownSystem system) => system switch
    {
        PrcKnownSystem.Invocation => "invocation",
        PrcKnownSystem.Utterance => "utterance",
        _ => "mystery",
    };
}
