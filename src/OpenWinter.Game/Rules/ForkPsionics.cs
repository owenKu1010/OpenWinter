using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The fork's own psionics (Expanded Psionics Handbook), used under the tabletop rules; under the classic rules a
/// module's own psionics scripts are left alone. This stage: power points, manifester level, the prestige classes that
/// raise it (classes.2da PsiCastProg, a '1' for each class level that does) and powers known.
/// fork_psionics.2da names the manifesting classes: Class, Book (per class level: PowersKnown, MaxPowerLevel,
/// PowerPoints), Powers (the class's power list: Level, FeatID, RealSpellID) and Ability (INT, WIS or CHA).
/// A creature keeps the powers it knows with that class's known spells, and the points it has spent in a local.
/// fork_powers.2da: Spell, Script, Augment, and optionally Augment2 (a second kind of augmentation, points per step),
/// Choices (a table of Label and Value the manifester picks one of) and Action (Swift or Immediate).
/// </summary>
public static class ForkPsionics
{
    const string LocalSpent = "OW_PSI_SPENT";
    /// <summary>Which base class a prestige class raises: OW_PSI_ADV_&lt;prestige&gt; = the base class + 1.</summary>
    public const string LocalAdvance = "OW_PSI_ADV_";

    /// <summary>The fork's psionics are played: tabletop rules and the new version chosen (<see cref="ForkSystems"/>).</summary>
    public static bool On(World w) => ForkSystems.On(w, ForkSystems.Psionics);

    /// <summary>Late: the class levels before it manifests at all (fork_psionics.2da Late; a divine mind's 4).</summary>
    public readonly record struct Book(int Class, string Table, string Powers, int Ability, int Late = 0);

    public static Book? BookOf(World w, int cls)
    {
        if (!On(w)) return null;
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls)
                return new Book(cls, t.Get(row, "Book"), t.Get(row, "Powers"), NwRules.AbilityFromLabel(t.Get(row, "Ability")),
                    Math.Max(0, t.GetInt(row, "Late", 0)));
        return null;
    }

    public static bool IsManifester(World w, int cls) => cls >= 0 && BookOf(w, cls) != null;

    /// <summary>
    /// The feats that are a class's disciplines (fork_psionics.2da Disciplines names a table with a Feat column); none
    /// for a class without them and under the classic rules. A psion takes exactly one, with its first level.
    /// </summary>
    public static List<int> Disciplines(World w, int cls)
    {
        var list = new List<int>();
        if (!IsManifester(w, cls)) return list;
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls && t.Get(row, "Disciplines") is { Length: > 0 } name)
            {
                var d = w.Resources.TwoDA(name);
                for (int i = 0; i < d.RowCount; i++)
                    if (d.GetInt(i, "Feat", -1) is >= 0 and var feat) list.Add(feat);
            }
        return list;
    }

    /// <summary>Whether a feat may be picked with a level of this class: a discipline only by its class, and only the first.</summary>
    public static bool DisciplineAllowed(World w, int cls, int feat, ICollection<int> have)
    {
        if (!On(w)) return true;
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) is >= 0 and var owner && Disciplines(w, owner) is var list && list.Contains(feat))
                return owner == cls && !list.Any(have.Contains);
        return true;
    }

    /// <summary>Whether this level of a class raises a manifesting class.</summary>
    static bool Raises(World w, int cls, int classLevel)
    {
        var prog = w.Resources.TwoDA("classes").Get(cls, "PsiCastProg");
        return classLevel >= 1 && classLevel <= prog.Length && prog[classLevel - 1] == '1';
    }

    /// <summary>The base class a prestige class raises: the chosen one, else the creature's highest manifesting class.</summary>
    public static int AdvanceTarget(World w, Creature c, int prestige)
    {
        int chosen = c.Locals.Ints.GetValueOrDefault(LocalAdvance + prestige) - 1;
        if (chosen >= 0 && IsManifester(w, chosen) && c.Classes.Any(k => k.Class == chosen && k.Level > 0)) return chosen;
        return c.Classes.Where(k => k.Level > 0 && IsManifester(w, k.Class)).OrderByDescending(k => k.Level).Select(k => k.Class)
            .DefaultIfEmpty(NwRules.ClassInvalid).First();
    }

    public static void ChooseAdvance(Creature c, int prestige, int baseClass)
    {
        c.Locals.Ints[LocalAdvance + prestige] = baseClass + 1;
        c.Locals.Touch(LocalAdvance + prestige);
    }

    /// <summary>The class's own levels plus those of the prestige classes raising it; 0 without the class.</summary>
    public static int ManifesterLevel(World w, Creature c, int cls)
    {
        if (ForkFallen.Is(w, c, cls)) return 0;    // request 420: a fallen class manifests nothing
        int level = CreatureRules.ClassLevel(c, cls), lent = AsClass(w, c) == cls ? c.Locals.Ints.GetValueOrDefault(LocalAsLevel) : 0;
        if (level <= 0 && lent <= 0 && TalentOnly(w, c) == cls) return 1;   // request 667: a talent is manifested at 1st level
        if (level <= 0 && lent <= 0 || BookOf(w, cls) is not { } book) return 0;
        if (level > 0) level = Math.Max(0, level - book.Late);    // a late manifester counts from its first manifesting level
        if (level > 0)
            foreach (var k in c.Classes)
                if (k.Class != cls && !IsManifester(w, k.Class) && !ForkFallen.Is(w, c, k.Class) && AdvanceTarget(w, c, k.Class) == cls)
                    for (int l = 1; l <= k.Level; l++)
                        if (Raises(w, k.Class, l)) level++;
        int raw = Math.Max(level, lent);
        // Practiced Manifester (XPH): +4 manifester levels in its class, never past the character's Hit Dice. PRC adds it in
        // psi_inc_core PracticedManifesting; the engine's own psionics left it out (player report 12-07: psion 6 / ectopic adept 5
        // / fighter 1 manifested at 10, not 12).
        if (level > 0) raw += PracticedManifester(w, c, cls, raw);
        // request 452: a pact paid takes levels off, but a manifester stays one
        if (raw > 0 && ForkRaceGaps.Tabletop(w)) raw = Math.Max(1, raw - ForkRacePact.ManifesterPenalty(w, c));
        if (raw > 0) raw = Math.Max(1, raw - ForkLegacyCost.ManifesterLevel(c));   // 697
        // request 668 (XPH Schism): the second mind manifests six levels lower
        return c.Locals.Ints.GetValueOrDefault(SchismMind) != 0 ? Math.Max(0, raw - 6) : raw;
    }

    /// <summary>PRC's Practiced Manifester feats (prc_feat_const.nss) by class row; both psionics use PRC's class rows.</summary>
    static readonly Dictionary<int, int> PracticedManifesterFeats = new()
    {
        [PrcPsionics.Psion] = 24250, [PrcPsionics.Psywar] = 24251, [PrcPsionics.Wilder] = 24252,
        [PrcPsionics.Warmind] = 24253, [PrcPsionics.FistOfZuoken] = 24254, [PrcPsionics.PsychicRogue] = 24264,
    };

    /// <summary>What Practiced Manifester adds to <paramref name="level"/> of <paramref name="cls"/>: the Hit Dice less that level, 0 to 4, with the class's feat.</summary>
    public static int PracticedManifester(World w, Creature c, int cls, int level) =>
        PracticedManifesterFeats.TryGetValue(cls, out int feat) && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)
            ? Math.Clamp(c.TotalLevel - level, 0, 4) : 0;

    /// <summary>
    /// Request 668, XPH Schism: while the creature int <see cref="Schism"/> is 1 a second mind manifests one more
    /// standard-action power each round. <see cref="SchismMind"/> is set while it does; <see cref="SchismUsed"/> until the round ends.
    /// </summary>
    public const string Schism = "OW_SCHISM", SchismMind = "OW_SCHISM_MIND", SchismUsed = "OW_SCHISM_USED";

    /// <summary>The second mind takes the power: the creature has no standard action left for it (<paramref name="cost"/>: what ActionOf gave).</summary>
    public static bool SecondMindTakes(World w, Creature c, int spell, int cls, int cost) =>
        c.Locals.Ints.GetValueOrDefault(Schism) > 0 && c.Locals.Ints.GetValueOrDefault(SchismUsed) == 0
        && cost == TurnEconomy.None && !TakesRound(w, spell, c, cls)
        && TurnEconomy.Check(w, c, TurnEconomy.Standard, pnp: ForkClassRules.Pnp(w)) != null;

    /// <summary>
    /// A creature that manifests "as a psion of level N" without the class levels (MM2 gem dragons): the creature
    /// locals OW_PSI_AS_CLASS (the classes.2da row + 1) and OW_PSI_AS_LEVEL. It gets that class's manifester level,
    /// power points and power levels; with levels of the class too, the higher of the two counts. The powers it knows
    /// this way are the local string OW_PSI_AS_POWERS: spells.2da rows separated by commas, each optionally followed
    /// by ':' and its power level (else the level on the class's list).
    /// </summary>
    public const string LocalAsClass = "OW_PSI_AS_CLASS", LocalAsLevel = "OW_PSI_AS_LEVEL", LocalAsPowers = "OW_PSI_AS_POWERS";
    /// <summary>fork_psigrant.2da: Class, Level, Spell, PowerLevel: powers a class gives at a class level beyond the powers known (XPH p.143 Elocater's Capable Teleporter).</summary>
    public const string GrantTable = "fork_psigrant";

    /// <summary>Request 667 (XPH Hidden Talent): powers known without a class level in them: "spell:level,...".</summary>
    public const string LocalTalent = "OW_PSI_TALENT";

    static IEnumerable<(int Spell, int Level)> Talents(Creature c)
    {
        foreach (var part in c.Locals.Strings.GetValueOrDefault(LocalTalent, "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Split(':') is var bits && int.TryParse(bits[0], out int spell) && spell >= 0)
                yield return (spell, bits.Length > 1 && int.TryParse(bits[1], out int level) && level > 0 ? level : 1);
    }

    static void KeepTalents(Creature c, List<(int Spell, int Level)> list)
    {
        if (list.Count == 0) c.Locals.Strings.Remove(LocalTalent); else c.Locals.Strings[LocalTalent] = string.Join(',', list.Select(p => p.Spell + ":" + p.Level));
        c.Locals.Touch(LocalTalent);
    }

    public static void AddTalent(Creature c, int spell, int level) => KeepTalents(c, Talents(c).Where(p => p.Spell != spell).Append((spell, level)).ToList());
    public static void RemoveTalent(Creature c, int spell) => KeepTalents(c, Talents(c).Where(p => p.Spell != spell).ToList());

    /// <summary>
    /// The class a creature with talents but no manifesting class manifests them with: a Charisma manifester's (XPH: Charisma decides), as a 1st-level manifester, with none of that class's power points.
    /// ClassInvalid for one without talents, or with a manifesting class of its own (its talents go with the best of those).
    /// </summary>
    public static int TalentOnly(World w, Creature c)
    {
        if (!c.Locals.Strings.ContainsKey(LocalTalent) || !On(w) || AsClass(w, c) != NwRules.ClassInvalid
            || c.Classes.Any(k => k.Level > 0 && IsManifester(w, k.Class) && !ForkFallen.Is(w, c, k.Class))) return NwRules.ClassInvalid;
        var t = w.Resources.TwoDA("fork_psionics");
        int first = NwRules.ClassInvalid;
        for (int row = 0; row < t.RowCount; row++)
        {
            int cls = t.GetInt(row, "Class", -1);
            if (cls < 0) continue;
            if (first == NwRules.ClassInvalid) first = cls;
            if (t.Get(row, "Ability").Trim().Equals("CHA", StringComparison.OrdinalIgnoreCase)) return cls;
        }
        return first;
    }

    public static int AsClass(World w, Creature c)
    {
        int cls = c.Locals.Ints.GetValueOrDefault(LocalAsClass) - 1;
        return cls >= 0 && c.Locals.Ints.GetValueOrDefault(LocalAsLevel) > 0 && IsManifester(w, cls) ? cls : NwRules.ClassInvalid;
    }

    /// <summary>The manifesting classes the creature manifests with: those it has levels in, and the one it is treated as having.</summary>
    public static IEnumerable<int> ClassesOf(World w, Creature c)
    {
        int lent = AsClass(w, c);
        if (ForkFallen.Is(w, c, lent)) lent = NwRules.ClassInvalid;
        foreach (var k in c.Classes)
            if (k.Level > 0 && IsManifester(w, k.Class) && !ForkFallen.Is(w, c, k.Class)) { if (k.Class == lent) lent = NwRules.ClassInvalid; yield return k.Class; }
        if (lent != NwRules.ClassInvalid) yield return lent;
        if (TalentOnly(w, c) is var talent && talent != NwRules.ClassInvalid) yield return talent;   // request 667
    }

    static int ListLevel(World w, int cls, int spell) =>
        PowerList(w, cls).Where(p => p.Spell == spell).Select(p => p.Level).DefaultIfEmpty(Math.Max(1, w.Resources.TwoDA("spells").GetInt(spell, "Innate", 1))).First();

    /// <summary>
    /// Powers the creature has with a manifesting class beyond those it learnt: the ones a class gives outright
    /// (fork_psigrant.2da, counted with the manifesting class the giving class raises, at the level the table states)
    /// and the list of a creature treated as having the class.
    /// </summary>
    public static IEnumerable<(int Spell, int Level)> ExtraPowers(World w, Creature c, int cls)
    {
        var had = new HashSet<int>();
        foreach (var p in GivenPowers(w, c, cls)) { had.Add(p.Spell); yield return p; }
        foreach (var p in Borrowed(w, c, cls))
            if (!Learnt(c, cls, p.Spell) && had.Add(p.Spell)) yield return (p.Spell, p.Level);
    }

    /// <summary>The creature knows the power for good, learnt or given by a class (not lent for a while).</summary>
    public static bool KnowsPower(World w, Creature c, int spell) =>
        c.Classes.Any(k => Learnt(c, k.Class, spell) || GivenPowers(w, c, k.Class).Any(p => p.Spell == spell));

    static bool Learnt(Creature c, int cls, int spell) =>
        c.Classes.FirstOrDefault(k => k.Class == cls) is { } own && own.KnownSpells.Any(l => l.Contains(spell));

    /// <summary>The manifesting class the creature manifests borrowed powers with: the one of its highest manifester level.</summary>
    public static int BestClass(World w, Creature c) =>
        ClassesOf(w, c).OrderByDescending(k => ManifesterLevel(w, c, k)).DefaultIfEmpty(NwRules.ClassInvalid).First();

    /// <summary>
    /// Powers the creature has for a while with its best class (接口 239, 244): those an OW_POWER_LENT effect lends
    /// it (once each) and those of the members of the metaconcert it conducts. They aren't held to the highest power
    /// level the class can manifest; the cost is still held to the manifester level.
    /// </summary>
    static IEnumerable<(int Spell, int Level, bool Lent)> Borrowed(World w, Creature c, int cls)
    {
        if (c.Effects.Count == 0 && !c.Locals.Strings.ContainsKey(ForkMetaconcert.MembersLocal) || BestClass(w, c) != cls) yield break;
        foreach (var p in ForkPowerTheft.Lent(c)) yield return (p.Spell, p.Level > 0 ? p.Level : ListLevel(w, cls, p.Spell), true);
        foreach (var p in ForkMetaconcert.Shared(w, c)) yield return (p.Spell, p.Level, false);
    }

    /// <summary>Whether the creature has the power with the class only for a while; <paramref name="lent"/>: by an OW_POWER_LENT effect.</summary>
    public static bool IsBorrowed(World w, Creature c, int cls, int spell, out bool lent)
    {
        lent = false;
        if (Learnt(c, cls, spell) || GivenPowers(w, c, cls).Any(p => p.Spell == spell)) return false;
        foreach (var p in Borrowed(w, c, cls))
            if (p.Spell == spell) { lent = p.Lent; return true; }
        return false;
    }

    static IEnumerable<(int Spell, int Level)> GivenPowers(World w, Creature c, int cls)
    {
        if (!IsManifester(w, cls)) yield break;
        var known = c.Classes.FirstOrDefault(k => k.Class == cls)?.KnownSpells.SelectMany(l => l).ToHashSet() ?? new HashSet<int>();
        var t = w.Resources.TwoDA(GrantTable);
        for (int row = 0; row < t.RowCount; row++)
        {
            int from = t.GetInt(row, "Class", -1), spell = t.GetInt(row, "Spell", -1);
            if (from < 0 || spell < 0 || CreatureRules.ClassLevel(c, from) < Math.Max(1, t.GetInt(row, "Level", 1))) continue;
            if ((IsManifester(w, from) ? from : AdvanceTarget(w, c, from)) != cls || !known.Add(spell)) continue;
            yield return (spell, t.GetInt(row, "PowerLevel", 0) is int stated and > 0 ? stated : ListLevel(w, cls, spell));
        }
        if (c.Locals.Strings.ContainsKey(LocalTalent) && (TalentOnly(w, c) is var only && only != NwRules.ClassInvalid ? only == cls : BestClass(w, c) == cls))
            foreach (var p in Talents(c))
                if (known.Add(p.Spell)) yield return p;   // request 667
        if (AsClass(w, c) != cls) yield break;
        foreach (string part in c.Locals.Strings.GetValueOrDefault(LocalAsPowers, "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] bits = part.Split(':');
            if (!int.TryParse(bits[0], out int spell) || spell < 0 || !known.Add(spell)) continue;
            yield return (spell, bits.Length > 1 && int.TryParse(bits[1], out int stated) && stated > 0 ? stated : ListLevel(w, cls, spell));
        }
    }

    /// <summary>The given and lent powers the creature can manifest now (what its AI may pick from).</summary>
    public static IEnumerable<int> UsableExtraPowers(World w, Creature c)
    {
        if (!On(w) || c.Locals.Ints.GetValueOrDefault(LocalAsClass) == 0 && w.Resources.TwoDA(GrantTable).RowCount == 0 && !c.Locals.Strings.ContainsKey(LocalTalent)
            && !c.Locals.Strings.ContainsKey(ForkMetaconcert.MembersLocal) && !ForkPowerTheft.Lent(c).Any()) yield break;
        foreach (int cls in ClassesOf(w, c).ToList())
            foreach (var p in ExtraPowers(w, c, cls).ToList())
                if (FindPowerOf(w, c, cls, p.Spell) != null) yield return p.Spell;
    }

    /// <summary>The level at which the creature has a power with a class (learnt, given or lent); -1 when it hasn't.</summary>
    public static int PowerLevel(World w, Creature c, int cls, int spell)
    {
        if (c.Classes.FirstOrDefault(k => k.Class == cls) is { } own && Array.FindIndex(own.KnownSpells, l => l.Contains(spell)) is int level and >= 0) return level;
        foreach (var p in ExtraPowers(w, c, cls))
            if (p.Spell == spell) return p.Level;
        return -1;
    }

    /// <summary>A column of the class's table at a manifester level (the last row beyond the table).</summary>
    static int Row(World w, Book book, int manifesterLevel, string column)
    {
        var t = w.Resources.TwoDA(book.Table);
        return manifesterLevel <= 0 || t.RowCount == 0 ? 0 : t.GetInt(Math.Min(manifesterLevel, t.RowCount) - 1, column);
    }

    static int Score(World w, Creature c, Book book) => book.Ability < 0 ? 10 : CreatureRules.AbilityScore(w, c, book.Ability);

    /// <summary>Power points a day: each manifesting class's table, plus half its ability modifier per manifester level.</summary>
    public static int MaxPoints(World w, Creature c)
    {
        if (ForkTemplates.NoPsiPool(c)) return 0;   // request 780
        int total = 0;
        foreach (int cls in ClassesOf(w, c))
        {
            if (BookOf(w, cls) is not { } book || TalentOnly(w, c) == cls) continue;   // request 667: a talent brings no class points
            int ml = ManifesterLevel(w, c, cls);
            total += Row(w, book, ml, "PowerPoints") + Math.Max(0, CreatureRules.Modifier(Score(w, c, book) + (book.Ability < 0 ? 0 : ForkBonuses.PowerPointAbility(w, c)))) * ml / 2;   // request 451: Mental Power
        }
        total += InnatePoints(w, c) + (WildTalent(w, c) ? 2 : 0) + TalentPoints(w, c) + ClassBonusPoints(w, c);
        foreach (var lost in LostPowers(w, c)) total -= BaseCost(w, lost.Spell, lost.Level);
        if (total > 0) total += ForkBonuses.Extra(w, c, "PowerPoints");   // request 630: Azure Talent, only on a reserve there already is
        total -= ForkLegacyCost.PowerPoints(c);   // 697
        return Math.Max(0, total);
    }

    // ------------------------------------------------------------------ feats that ride on a manifestation
    // Tabletop rules. The feats are the module's (PRC8's rows); its own toggles leave the manifester's choice in the
    // locals named here, and what follows reads them when one of the fork's powers is manifested.
    public const int FeatPsionicTalent1 = 4835, FeatPsionicTalent10 = 4844, FeatOverchannel = 4826, FeatTalented = 4829,
        FeatEndowment = 4802, FeatGreaterEndowment = 4801, FeatPenetration = 4807, FeatGreaterPenetration = 4806,
        FeatSpecialization = 4805, FeatGreaterSpecialization = 4804,
        FeatEmpower = 4938, FeatExtend = 4939, FeatMaximize = 4940, FeatTwin = 4942, FeatEpicFocus1 = 4857, FeatEpicFocus10 = 4866,
        FeatChain = 4937, FeatSplitRay = 4941, FeatWiden = 4943, FeatQuicken = 4944,
        FeatExpandedKnowledge1 = 4867, FeatExpandedKnowledge10 = 4876;
    /// <summary>Enlarge Power has no row of its own in the module: the feat.2da row labelled so, once the data has one.</summary>
    public const string EnlargeFeatLabel = "Enlarge_Power";
    public const string LocalOverchannel = "PRC_Overchannel_Level";

    [Flags]
    public enum Option
    {
        None = 0, Empower = 1, Maximize = 2, Extend = 4, Twin = 8, Endow = 16, Penetrate = 32, Specialize = 64, Talented = 128,
        Quicken = 256, Widen = 512, Chain = 1024, Split = 2048, Enlarge = 4096,
    }
    const Option Metapsionic = Option.Empower | Option.Maximize | Option.Extend | Option.Twin
        | Option.Quicken | Option.Widen | Option.Chain | Option.Split | Option.Enlarge;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Aurora.Formats.TwoDA, System.Runtime.CompilerServices.StrongBox<int>> EnlargeRows = new();

    public static int FeatEnlarge(World w) => EnlargeRows.GetValue(w.Resources.TwoDA("feat"), t =>
    {
        for (int row = 0; row < t.RowCount; row++)
            if (t.Get(row, "LABEL").Equals(EnlargeFeatLabel, StringComparison.OrdinalIgnoreCase)) return new(row);
        return new(-1);
    }).Value;

    /// <summary>
    /// Whether a metapsionic feat can apply to a power. fork_powers.2da Meta, when filled, lists the ones it can
    /// (Q quicken, W widen, C chain, S split ray, E enlarge; '-' none). Otherwise: quicken a power that isn't already
    /// quicker than a standard action, widen any, chain and enlarge a power with a range (chain not a touch one), and
    /// split ray none (only a ray can be split, and nothing else says which power is one).
    /// </summary>
    static bool Takes(World w, int spell, Option option)
    {
        if (spell < 0) return true;
        if (option == Option.Quicken && ActionOf(w, spell) is TurnEconomy.Swift or TurnEconomy.Immediate or TurnEconomy.Free) return false;
        int row = PowerRow(w, spell);
        string listed = row < 0 ? "" : w.Resources.TwoDA("fork_powers").Get(row, "Meta").Trim();
        if (listed.Length > 0 && listed != "****")
            return listed.Contains(option switch { Option.Quicken => 'Q', Option.Widen => 'W', Option.Chain => 'C', Option.Split => 'S', _ => 'E' }, StringComparison.OrdinalIgnoreCase);
        string range = Spells.SpellTable.Get(w, spell, "Range").Trim().ToUpperInvariant();
        return option switch
        {
            Option.Chain => range is "S" or "M" or "L",
            Option.Enlarge => range is "S" or "M" or "L",
            Option.Split => false,
            _ => true,
        };
    }

    /// <summary>The metamagic bits the engine runs a power's script with: widened shapes, chained and split targets.</summary>
    public static int MetaWord(int options) =>
        ((options & (int)Option.Widen) != 0 ? ForkMetaMagic.Widen : 0) | ((options & (int)Option.Chain) != 0 ? ForkMetaMagic.Chain : 0)
        | ((options & (int)Option.Split) != 0 ? ForkMetaMagic.SplitRay : 0);

    /// <summary>How far the manifestation reaches, as a multiple of the power's range (Enlarge Power: twice).</summary>
    public static float RangeFactor(int options) => (options & (int)Option.Enlarge) != 0 ? 2f : 1f;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>Psionic Talent: 2 points the first time, one more each time after (2, 3, 4...).</summary>
    public static int TalentPoints(World w, Creature c)
    {
        if (!On(w)) return 0;
        int points = 0;
        for (int feat = FeatPsionicTalent1; feat <= FeatPsionicTalent10 && Has(w, c, feat); feat++) points += 2 + feat - FeatPsionicTalent1;
        return points;
    }

    /// <summary>Overchannel: the manifester levels asked for, as far as the level allows (1, 2 from 8th, 3 from 15th).</summary>
    public static int Overchannel(World w, Creature c, int manifesterLevel) =>
        Has(w, c, FeatOverchannel)
            ? Math.Clamp(c.Locals.Ints.GetValueOrDefault(LocalOverchannel), 0, manifesterLevel >= 15 ? 3 : manifesterLevel >= 8 ? 2 : 1)
            : 0;

    /// <summary>
    /// The feats switched on that this manifestation can pay for, and the points they add. Each expends the psionic
    /// focus, so a manifester has as many as it has foci (one, and one more for each Epic Psionic Focus), taken in
    /// this order: Empower (+2), Maximize (+4), Extend (+2), Twin (+6), Quicken (+6), Widen (+4), Chain (+6), Split Psionic Ray (+2), Enlarge (+0),
    /// Psionic Endowment, Power Penetration, Power
    /// Specialization's ability bonus, Talented (a power of 3rd level or lower, overchannelled).
    /// </summary>
    public static (Option Options, int Extra) Chosen(World w, Creature c, int level, int overchannel, int spell = -1)
    {
        int foci = OwnFoci(w, c);
        if (ForkPsicrystal.FocusFor(w, c) != null) foci++;      // Psicrystal Containment: the crystal's focus besides
        Option options = Option.None;
        int extra = 0;
        void Try(Option option, int feat, string local, int cost)
        {
            if (foci <= 0 || c.Locals.Ints.GetValueOrDefault(local) == 0 || !Has(w, c, feat)) return;
            options |= option; extra += cost; foci--;
        }
        Try(Option.Empower, FeatEmpower, "PRC_PsiMeta_Empower", 2);
        Try(Option.Maximize, FeatMaximize, "PRC_PsiMeta_Maximize", 4);
        Try(Option.Extend, FeatExtend, "PRC_PsiMeta_Extend", 2);
        Try(Option.Twin, FeatTwin, "PRC_PsiMeta_Twin", 6);
        if (Takes(w, spell, Option.Quicken) && w.Time - c.LastQuickCastAt >= Combat.CombatSystem.RoundSeconds) Try(Option.Quicken, FeatQuicken, "PRC_PsiMeta_Quicken", 6);
        if (Takes(w, spell, Option.Widen)) Try(Option.Widen, FeatWiden, "PRC_PsiMeta_Widen", 4);
        if (Takes(w, spell, Option.Chain)) Try(Option.Chain, FeatChain, "PRC_PsiMeta_Chain", 6);
        if (Takes(w, spell, Option.Split)) Try(Option.Split, FeatSplitRay, "PRC_PsiMeta_Split", 2);
        if (c.Locals.Ints.GetValueOrDefault("PRC_PsiMeta_Enlarge") != 0 && FeatEnlarge(w) is >= 0 and var enlarge && Takes(w, spell, Option.Enlarge))
            Try(Option.Enlarge, enlarge, "PRC_PsiMeta_Enlarge", 0);
        Try(Option.Endow, FeatEndowment, "PsionicEndowmentActive", 0);
        Try(Option.Penetrate, FeatPenetration, "PowerPenetrationActive", 0);
        Try(Option.Specialize, FeatSpecialization, "PowerSpecializationActive", 0);
        if (overchannel > 0 && level <= 3) Try(Option.Talented, FeatTalented, "TalentedActive", 0);
        return (options, extra);
    }

    /// <summary>How many times over the creature's own psionic focus can be expended: none unfocused, one, one more per Epic Psionic Focus.</summary>
    static int OwnFoci(World w, Creature c)
    {
        int foci = 0;
        if (ForkClassRules.PsionicallyFocused(c))
            for (foci = 1; foci <= FeatEpicFocus10 - FeatEpicFocus1 + 1 && Has(w, c, FeatEpicFocus1 + foci - 1); foci++) { }
        return foci;
    }

    /// <summary>What Psionic Endowment adds to the save DC of the power being manifested.</summary>
    public static int DcBonus(Creature c) => c.Locals.Ints.GetValueOrDefault("OW_PSI_DC") + ForkMetaconcert.Count(c);

    /// <summary>What Power Penetration adds against power resistance, while the creature's last spell is a power.</summary>
    public static int PenetrationBonus(World w, Creature c) =>
        c.LastSpell is { } last && IsManifester(w, last.ClassType) ? c.Locals.Ints.GetValueOrDefault("OW_PSI_PEN") : 0;

    /// <summary>The module's Wild Talent and Speed of Thought feats, and the spell its own psionics hang the speed on.</summary>
    public const int FeatWildTalent = 4831, FeatSpeedOfThought = 4834, SpellSpeedOfThought = 2820;

    /// <summary>Wild Talent (tabletop rules): a reserve of 2 power points, on top of any a class gives.</summary>
    public static bool WildTalent(World w, Creature c) =>
        On(w) && CreatureRules.HasFeat(w, c, FeatWildTalent, ignoreUses: true);

    /// <summary>Speed of Thought (tabletop rules): psionically focused and in no heavy armour (base AC 6 or more).</summary>
    public static bool SpeedOfThought(World w, Creature c) =>
        On(w) && ForkClassRules.PsionicallyFocused(c) && CreatureRules.ArmourBaseAC(w, c) < 6
        && CreatureRules.HasFeat(w, c, FeatSpeedOfThought, ignoreUses: true);

    /// <summary>
    /// What Speed of Thought puts on movement: 10 feet more than the race's own speed. The module's own bonus for
    /// the feat (the effects of <see cref="SpellSpeedOfThought"/>) doesn't count next to it.
    /// </summary>
    public static float SpeedOfThoughtFactor(World w, Creature c)
    {
        if (!SpeedOfThought(w, c)) return 1f;
        float feet = CreatureRules.RaceSpeedFeet(w, c);
        return (feet + 10f) / feet;
    }

    /// <summary>The negative levels on the creature (EffectNegativeLevel amounts).</summary>
    public static int NegativeLevels(Creature c)
    {
        int n = 0;
        foreach (var e in c.Effects)
            if (e.Type == NwRules.EffectNegativeLevel) n += Math.Max(0, e.Ints[0]);
        return n;
    }

    /// <summary>
    /// 接口 175 (XPH ch.4 Negative Levels; Mindwipe): for each negative level a manifester loses access to one
    /// power from the highest level it can manifest, and power points equal to that power's cost; both come back when
    /// the level goes. Tabletop rules. The powers lost: the highest levels first, the later spells.2da rows first
    /// among the same level, over all its manifesting classes (learnt, given and lent powers).
    /// </summary>
    public static List<(int Class, int Spell, int Level)> LostPowers(World w, Creature c)
    {
        var lost = new List<(int Class, int Spell, int Level)>();
        int n = NegativeLevels(c);
        if (n <= 0 || !On(w)) return lost;
        var all = new List<(int Class, int Spell, int Level)>();
        foreach (int cls in ClassesOf(w, c).ToList())
        {
            int max = MaxPowerLevel(w, c, cls);
            if (c.Classes.FirstOrDefault(k => k.Class == cls) is { } own)
                for (int level = 1; level <= Math.Min(max, own.KnownSpells.Length - 1); level++)
                    foreach (int spell in own.KnownSpells[level]) all.Add((cls, spell, level));
            foreach (var p in ExtraPowers(w, c, cls))
                if (p.Level >= 1 && p.Level <= max) all.Add((cls, p.Spell, p.Level));
        }
        lost.AddRange(all.Distinct().OrderByDescending(p => p.Level).ThenByDescending(p => p.Spell).Take(n));
        return lost;
    }

    /// <summary>Whether a negative level has taken the power (with that class) from the creature for now.</summary>
    public static bool PowerLost(World w, Creature c, int cls, int spell) =>
        NegativeLevels(c) > 0 && LostPowers(w, c).Any(p => p.Class == cls && p.Spell == spell);

    /// <summary>Extra power points a script gives the creature (a creature local int), counted with the innate ones.</summary>
    public const string LocalBonus = "OW_PSI_BONUS";
    /// <summary>Marks a creature as psionic whatever its race and classes (a creature local int).</summary>
    public const string LocalPsionic = "OW_PSIONIC";

    /// <summary>
    /// 接口 102: bonus power points a non-manifesting class gives (Wonderworker, BoED p.62): fork_psibonus.2da rows
    /// Class (the class giving them), Base (the manifesting class it adds to) and Divisor; the bonus is (Base levels +
    /// Class levels) / Divisor, psion 2 and psychic warrior 3. A class gives its best row only: the character picks one
    /// manifesting class. Tabletop rules only.
    /// </summary>
    public static int ClassBonusPoints(World w, Creature c)
    {
        if (!On(w)) return 0;
        var t = w.Resources.TwoDA("fork_psibonus");
        var best = new Dictionary<int, int>();
        for (int row = 0; row < t.RowCount; row++)
        {
            int giver = t.GetInt(row, "Class", -1), baseClass = t.GetInt(row, "Base", -1), divisor = t.GetInt(row, "Divisor", 0);
            if (giver < 0 || baseClass < 0 || divisor <= 0) continue;
            int gl = CreatureRules.ClassLevel(c, giver), bl = CreatureRules.ClassLevel(c, baseClass);
            if (gl <= 0 || bl <= 0 || ForkFallen.Is(w, c, giver) || ForkFallen.Is(w, c, baseClass)) continue;
            best[giver] = Math.Max(best.GetValueOrDefault(giver), (gl + bl) / divisor);
        }
        return best.Values.Sum();
    }

    /// <summary>
    /// Power points that need no manifesting class (XPH races: a duergar's 3, an elan's 2...): racialtypes.2da
    /// ForkPnpPowerPoints for the race, fork_psifeats.2da (Feat, Points) for each feat the creature has, and the
    /// OW_PSI_BONUS local. Tabletop rules only. They are part of the one pool: spent and restored with the rest.
    /// </summary>
    public static int InnatePoints(World w, Creature c)
    {
        if (!On(w)) return 0;
        int total = Math.Max(0, w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkPnpPowerPoints"));
        var feats = w.Resources.TwoDA("fork_psifeats");
        for (int row = 0; row < feats.RowCount; row++)
            if (feats.GetInt(row, "Feat", -1) is int feat and >= 0 && CreatureRules.OwnsFeat(w, c, feat)) total += feats.GetInt(row, "Points");
        // request 719: OW_PP_BONUS (a template's) is power points here too, so its bearer is a psionic creature (XPH)
        return Math.Max(0, total + c.Locals.Ints.GetValueOrDefault(LocalBonus) + c.Locals.Ints.GetValueOrDefault(PrcPsionics.BonusPointsLocal));
    }

    /// <summary>
    /// A psionic creature (XPH p.166 psibane and the like): racialtypes.2da ForkPsionic = 1, the OW_PSIONIC local, or,
    /// under the tabletop rules, a manifesting class or any power points.
    /// </summary>
    public static bool IsPsionic(World w, Creature c) =>
        w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkPsionic") == 1 || c.Locals.Ints.GetValueOrDefault(LocalPsionic) != 0
        || On(w) && (ClassesOf(w, c).Any() || MaxPoints(w, c) > 0);

    /// <summary>The points left, temporary ones too (接口 215); a remote-viewing sensor's are its body's (ForkRemoteView.PoolOf, 接口 196).</summary>
    public static int PointsLeft(World w, Creature c)
    {
        var pool = ForkRemoteView.PoolOf(c);
        return Math.Max(0, MaxPoints(w, pool) - pool.Locals.Ints.GetValueOrDefault(LocalSpent)) + ForkPsiTemp.Left(w, pool)
            + ForkMetaconcert.Pool(w, pool);   // 接口 244: a conductor manifests from the concert's pool
    }

    /// <summary>Takes the points, or none when there aren't enough.</summary>
    public static bool Spend(World w, Creature c, int points)
    {
        if (points < 0 || points > PointsLeft(w, c)) return false;
        if (ForkCheat.NoCost(c)) return true;
        c = ForkRemoteView.PoolOf(c);
        points = ForkMetaconcert.Spend(w, c, points);   // a metaconcert's pool first (接口 244)
        points = ForkPsiTemp.Spend(w, c, points);   // temporary points first (接口 215)
        c.Locals.Ints[LocalSpent] = c.Locals.Ints.GetValueOrDefault(LocalSpent) + points;
        c.Locals.Touch(LocalSpent);
        return true;
    }

    /// <summary>
    /// NWNX event (no BEFORE/AFTER) on a creature as it manifests a power and the points are paid (request 396): SPELL_ID,
    /// POINTS (what the manifestation cost, augmenting included), CLASS, CASTERLEVEL, TARGET. A script that finds the
    /// creatures around it (a Consumption aura) takes points with <see cref="Drain"/>. Not for a power cast from an item.
    /// </summary>
    public const string ManifestEvent = "OW_ON_POWER_MANIFEST";

    /// <summary>
    /// Takes up to <paramref name="points"/> power points from <paramref name="from"/> (all it has if fewer) and gives them to
    /// <paramref name="to"/> (request 396): first as spent points given back, what is over as temporary points for
    /// <paramref name="seconds"/> (0: until removed; tag OW_PSI_DRAIN, so one drain's gift replaces a smaller one). Returns what
    /// was taken. Without a beneficiary the points are only lost.
    /// </summary>
    public static int Drain(World w, Creature from, Creature? to, int points, float seconds = 60f)
    {
        int taken = Math.Min(Math.Max(0, points), PointsLeft(w, from));
        if (taken <= 0 || !Spend(w, from, taken)) return 0;
        if (to == null || to.IsDestroyed) return taken;
        var pool = ForkRemoteView.PoolOf(to);
        int owed = Math.Min(taken, pool.Locals.Ints.GetValueOrDefault(LocalSpent));
        if (owed > 0) GiveBack(to, owed);
        if (taken > owed) ForkPsiTemp.Give(w, to, taken - owed, seconds, "OW_PSI_DRAIN", from.Id);
        return taken;
    }

    public static void GiveBack(Creature c, int points)
    {
        c = ForkRemoteView.PoolOf(c);
        c.Locals.Ints[LocalSpent] = Math.Max(0, c.Locals.Ints.GetValueOrDefault(LocalSpent) - points);
        c.Locals.Touch(LocalSpent);
    }

    /// <summary>The extra points the creature puts into each power it manifests, as far as the power and its level allow.</summary>
    public const string LocalAugment = "OW_PSI_AUGMENT";

    public static void SetAugment(Creature c, int points)
    {
        c.Locals.Ints[LocalAugment] = Math.Max(0, points);
        c.Locals.Touch(LocalAugment);
    }

    /// <summary>The extra points for a power's second kind of augmentation (fork_powers.2da Augment2).</summary>
    public const string LocalAugment2 = "OW_PSI_AUGMENT2";
    /// <summary>The choice made for a power that asks for one: OW_PSI_PICK_&lt;spell&gt; = the chosen Value.</summary>
    public const string LocalPick = "OW_PSI_PICK_";

    /// <summary>
    /// 接口 197: a number the manifester enters for a power (XPH Psychofeedback: how much to raise a score). fork_powers.2da
    /// AmountMin and AmountMax bound it (a number, or ML: the manifester level); a power without AmountMax asks for none.
    /// The entered one is OW_PSI_AMOUNT_&lt;spell&gt; (request psi-amount, or a script); none entered = the least. The script
    /// reads OW_PSI_AMOUNT.
    /// </summary>
    public const string LocalAmount = "OW_PSI_AMOUNT_";

    /// <summary>The bounds of a power's amount at manifester level <paramref name="ml"/>; null for a power that asks for none.</summary>
    public static (int Min, int Max)? AmountRange(World w, int spell, int ml)
    {
        int row = PowerRow(w, spell);
        if (row < 0) return null;
        var t = w.Resources.TwoDA("fork_powers");
        int Bound(string column, int none)
        {
            string v = t.Get(row, column).Trim();
            return v.Length == 0 ? none : v.Equals("ML", StringComparison.OrdinalIgnoreCase) ? ml : int.TryParse(v, out int n) ? n : none;
        }
        if (t.Get(row, "AmountMax").Trim().Length == 0) return null;
        int min = Bound("AmountMin", 0), max = Bound("AmountMax", 0);
        return (min, Math.Max(min, max));
    }

    /// <summary>The amount a power is manifested with: the entered one within the bounds, else the least; 0 for a power that asks for none.</summary>
    public static int AmountOf(World w, Creature c, int spell, int ml) =>
        AmountRange(w, spell, ml) is not { } r ? 0
        : c.Locals.Ints.TryGetValue(LocalAmount + spell, out int v) ? Math.Clamp(v, r.Min, r.Max) : r.Min;

    /// <summary>Request 197 (XPH Psychofeedback: the boost is paid by burning any of the other abilities): the entered burn per ability, OW_PSI_SPLIT_&lt;spell&gt; "a,b,c,d,e,f".</summary>
    public const string LocalSplit = "OW_PSI_SPLIT_";

    /// <summary>
    /// The burn the manifester entered for a power that takes an amount, as it will be published: six numbers that add up to the
    /// amount, none taking an ability below 1, the one the choice raises (the choice's tens digit) not burned at all. "" when
    /// none was entered, or it does not fit: the script then burns the one ability of the choice, as before.
    /// </summary>
    public static string SplitOf(World w, Creature c, int spell, int ml)
    {
        if (!c.Locals.Strings.TryGetValue(LocalSplit + spell, out var text) || AmountRange(w, spell, ml) == null) return "";
        var parts = text.Split(',');
        if (parts.Length != 6 || parts.Any(x => !int.TryParse(x, out int n) || n < 0)) return "";
        var burn = parts.Select(int.Parse).ToArray();
        int up = ChoiceOf(w, c, spell) / 10;
        if (burn.Sum() != AmountOf(w, c, spell, ml) || up is < 0 or > 5 || burn[up] != 0) return "";
        for (int a = 0; a < 6; a++)
            if (burn[a] > CreatureRules.AbilityScore(w, c, a) - 1) return "";
        return text;
    }

    /// <summary>Whether the power's amount may be paid by burning several abilities (fork_powers column Split = 1; the spellbook entry then has "split").</summary>
    public static bool CanSplit(World w, int spell) =>
        PowerRow(w, spell) is >= 0 and var row && w.Resources.TwoDA("fork_powers").GetInt(row, "Split", 0) == 1;

    public static void SetSplit(Creature c, int spell, string text)
    {
        if (text.Length == 0) c.Locals.Strings.Remove(LocalSplit + spell); else c.Locals.Strings[LocalSplit + spell] = text;
        c.Locals.Touch(LocalSplit + spell);
    }

    public static void SetAmount(Creature c, int spell, int value)
    {
        c.Locals.Ints[LocalAmount + spell] = value;
        c.Locals.Touch(LocalAmount + spell);
    }

    /// <summary>The highest manifester level of any of the creature's manifesting classes; 0 for none (接口 197, XPH Bestow Power).</summary>
    public static int HighestManifesterLevel(World w, Creature c) =>
        ClassesOf(w, c).Select(k => ManifesterLevel(w, c, k)).DefaultIfEmpty(0).Max();

    public static void SetAugment2(Creature c, int points)
    {
        c.Locals.Ints[LocalAugment2] = Math.Max(0, points);
        c.Locals.Touch(LocalAugment2);
    }

    static int PowerRow(World w, int spell)
    {
        var powers = w.Resources.TwoDA("fork_powers");
        for (int row = 0; row < powers.RowCount; row++)
            if (powers.GetInt(row, "Spell", -1) == spell) return row;
        return -1;
    }

    /// <summary>What a power lets its manifester choose between (fork_powers.2da Choices names a table of Label strrefs and Values); empty for most.</summary>
    public static List<(int Label, int Value)> ChoicesOf(World w, int spell)
    {
        var list = new List<(int, int)>();
        int row = PowerRow(w, spell);
        if (row < 0 || w.Resources.TwoDA("fork_powers").Get(row, "Choices") is not { Length: > 0 } name) return list;
        var t = w.Resources.TwoDA(name);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Value").Length > 0) list.Add((t.GetInt(i, "Label", -1), t.GetInt(i, "Value")));
        return list;
    }

    /// <summary>The choice the creature manifests the power with: the one it picked, else the table's first; 0 for a power without choices.</summary>
    public static int ChoiceOf(World w, Creature c, int spell)
    {
        var choices = ChoicesOf(w, spell);
        if (choices.Count == 0) return 0;
        return c.Locals.Ints.TryGetValue(LocalPick + spell, out int picked) && choices.Any(x => x.Value == picked) ? picked : choices[0].Value;
    }

    /// <summary>Picks what a power is manifested with from now on. False when the power has no such choice.</summary>
    public static bool Choose(World w, Creature c, int spell, int value)
    {
        if (!ChoicesOf(w, spell).Any(x => x.Value == value)) return false;
        c.Locals.Ints[LocalPick + spell] = value;
        c.Locals.Touch(LocalPick + spell);
        return true;
    }

    /// <summary>The second augmentation's points per step (0: the power has none).</summary>
    public static int Augment2Step(World w, int spell) => PowerRow(w, spell) is int row and >= 0 ? Math.Max(0, w.Resources.TwoDA("fork_powers").GetInt(row, "Augment2")) : 0;

    /// <summary>
    /// The action a power takes when it isn't a standard one (fork_powers.2da Action: Swift, Immediate, Move, Free or
    /// Round, a full round), else 0.
    /// </summary>
    public static int ActionOf(World w, int spell)
    {
        int row = On(w) ? PowerRow(w, spell) : -1;
        if (row < 0) return TurnEconomy.None;
        string name = w.Resources.TwoDA("fork_powers").Get(row, "Action");
        if (name.Trim().Equals("round", StringComparison.OrdinalIgnoreCase)) return TurnEconomy.FullRound;
        return ForkFeatActions.CostNamed(name) is (TurnEconomy.Swift or TurnEconomy.Immediate or TurnEconomy.Move or TurnEconomy.Free or TurnEconomy.FullRound) and var cost ? cost : TurnEconomy.None;
    }

    /// <summary>
    /// 接口 296: the action it takes this manifester, with the augmentation chosen: fork_powers.2da AugmentAction (Standard
    /// or a name Action takes) instead, once the points of the augmentation reach AugmentActionAt, or those of the second
    /// kind Augment2ActionAt.
    /// </summary>
    public static int ActionOf(World w, int spell, Creature c, int cls = -1)
    {
        int plain = ActionOf(w, spell), row = On(w) ? PowerRow(w, spell) : -1;
        if (row < 0) return plain;
        // Request 471: a fork_spellaction row that counts for this manifester stands in for Action (Standard: a standard action).
        if (ForkSpellActions.Cost(w, c, spell) is not TurnEconomy.None and var byRow) return byRow == TurnEconomy.Standard ? TurnEconomy.None : byRow;
        var powers = w.Resources.TwoDA("fork_powers");
        string name = powers.Get(row, "AugmentAction").Trim();
        int at = powers.GetInt(row, "AugmentActionAt", 0), at2 = powers.GetInt(row, "Augment2ActionAt", 0);
        if (name.Length == 0 || (at <= 0 && at2 <= 0)) return plain;
        int with = ClassesOf(w, c).Where(k => (cls < 0 || k == cls) && PowerLevel(w, c, k, BaseOf(w, spell)) >= 1).DefaultIfEmpty(NwRules.ClassInvalid).First();
        if (with == NwRules.ClassInvalid || FindPowerOf(w, c, with, spell) is not { } power
            || !(at > 0 && power.Augment >= at || at2 > 0 && power.Augment2 >= at2)) return plain;
        if (name.Equals("standard", StringComparison.OrdinalIgnoreCase)) return TurnEconomy.None;
        if (name.Equals("round", StringComparison.OrdinalIgnoreCase)) return TurnEconomy.FullRound;
        return ForkFeatActions.CostNamed(name) is (TurnEconomy.Swift or TurnEconomy.Immediate or TurnEconomy.Move or TurnEconomy.Free or TurnEconomy.FullRound) and var cost ? cost : plain;
    }

    /// <summary>A power whose manifesting takes the whole round (XPH: manifesting time 1 round): it is cast like a spell, over a full round.</summary>
    public static bool TakesRound(World w, int spell) => ActionOf(w, spell) == TurnEconomy.FullRound;
    public static bool TakesRound(World w, int spell, Creature c, int cls = -1) => ActionOf(w, spell, c, cls) == TurnEconomy.FullRound;

    /// <summary>What a power costs before augmentation: fork_powers.2da Cost when it states one, else 2 x its level - 1.</summary>
    public static int BaseCost(World w, int spell, int level) =>
        PowerRow(w, spell) is int row and >= 0 && w.Resources.TwoDA("fork_powers").GetInt(row, "Cost", 0) is int stated and > 0 ? stated : 2 * level - 1;

    /// <summary>
    /// 接口 282: <see cref="BonusManifest"/> is set by a script (PnP): the next power of this round that takes no longer
    /// than a standard action costs no action, as long as no power was manifested earlier in the round
    /// (<see cref="ManifestedThisRound"/>). The round's end clears both.
    /// </summary>
    public const string BonusManifest = "OW_BONUS_MANIFEST", ManifestedThisRound = "OW_POWER_THIS_ROUND";

    /// <summary>
    /// Request 599 (Multitasking, Complete Psionic p.141): a manifestation with the round's extra swift action
    /// (<see cref="TurnEconomy.ExtraSwift"/>) and one with a normal action cannot both happen in one round, in either order.
    /// <see cref="ExtraManifested"/> and <see cref="NormalManifested"/> record which was used; the round's end clears them.
    /// </summary>
    public const string ExtraManifested = "OW_POWER_EXTRA", NormalManifested = "OW_POWER_NORMAL";

    /// <summary>The swift action <paramref name="cost"/> would be the extra one a script gave (the round's own swift is already used).</summary>
    public static bool IsExtraAction(Creature c, int cost) =>
        cost == TurnEconomy.Swift && TurnEconomy.Used(c, TurnEconomy.Swift) && c.Locals.Ints.GetValueOrDefault(TurnEconomy.ExtraSwift) > 0;

    /// <summary>Why a manifestation taking <paramref name="cost"/> is refused now by the extra-action rule (PnP), else null.</summary>
    public static string? MultitaskRefusal(World w, Creature c, int cost)
    {
        if (!ForkClassRules.Pnp(w) || !c.InCombat) return null;
        if (IsExtraAction(c, cost) && c.Locals.Ints.GetValueOrDefault(NormalManifested) != 0)
            return "The extra swift action can manifest nothing: a power was already manifested with a normal action this round.";
        if (!IsExtraAction(c, cost) && c.Locals.Ints.GetValueOrDefault(ExtraManifested) != 0)
            return "A power was already manifested with the extra swift action: no other action of this round can manifest one.";
        return null;
    }

    /// <summary>Whether a power taking <paramref name="cost"/> (TurnEconomy) would ride the bonus action now.</summary>
    public static bool BonusReady(World w, Creature c, int cost) =>
        cost is not (TurnEconomy.FullRound or TurnEconomy.Free) && c.Locals.Ints.GetValueOrDefault(BonusManifest) > 0
        && c.Locals.Ints.GetValueOrDefault(ManifestedThisRound) == 0 && ForkClassRules.Pnp(w);

    /// <summary>A power is manifested for this action cost: the round has had its power. True when it rides the bonus: no action is to be noted.</summary>
    public static bool NoteManifest(World w, Creature c, int cost)
    {
        bool bonus = BonusReady(w, c, cost);
        c.Locals.Ints[IsExtraAction(c, cost) ? ExtraManifested : NormalManifested] = 1;
        if (bonus) c.Locals.Ints.Remove(BonusManifest);
        c.Locals.Ints[ManifestedThisRound] = 1;
        return bonus;
    }

    /// <summary>
    /// Manifests a swift or immediate power at once (XPH manifesting time): it is not queued, draws no attack of
    /// opportunity and needs no concentration; the action and the points are taken and its script runs. True when the
    /// power is such a one (manifested or refused); false for any other spell, which the caller casts as ever.
    /// </summary>
    public static bool ManifestAtOnce(World w, Creature c, int spell, int cls, uint target, Location location)
    {
        int cost = ActionOf(w, spell, c, cls);
        bool second = SecondMindTakes(w, c, spell, cls, cost);
        if (!second && cost is TurnEconomy.None or TurnEconomy.FullRound && (!On(w) || c.Locals.Ints.GetValueOrDefault("PRC_PsiMeta_Quicken") == 0 && LegacyAbilities.PsiWaiting(w, c) != Option.Quicken)) return false;
        int with = ClassesOf(w, c).Where(k => (cls < 0 || k == cls) && PowerLevel(w, c, k, BaseOf(w, spell)) >= 1).DefaultIfEmpty(NwRules.ClassInvalid).First();
        if (with == NwRules.ClassInvalid) return false;
        using var lower = second ? CreatureRules.AddToLocal(c, SchismMind, 1) : null;
        if (!second && cost is TurnEconomy.None or TurnEconomy.FullRound)          // Quicken Power: a swift action, if this manifestation takes it
        {
            if (FindPowerOf(w, c, with, spell) is not { } quick || (quick.Options & (int)Option.Quicken) == 0) return false;
            cost = TurnEconomy.Swift;
        }
        string? why = c.IsDead || c.Area == null ? ""
            : cost != TurnEconomy.Immediate && w.ActGates.Ask(c).HasFlag(ActHold.Hold) ? "It is not your turn: only an immediate action can be taken now."
            : second ? null
            : MultitaskRefusal(w, c, cost) is { } multi ? multi
            : BonusReady(w, c, cost) ? null : TurnEconomy.Check(w, c, cost, pnp: true);
        var on = w.Get(target);
        if (why == null && on != null && on != c)
        {
            if (on.Area != c.Area) why = "";
        }
        var power = why == null ? FindPowerOf(w, c, with, spell) : null;
        if (why == null && power == null) why = "You cannot manifest that power now.";
        if (why == null && on != c && (on != null ? on.Position : w.Get(location.Area) != null ? location.Position : (System.Numerics.Vector3?)null) is { } aim
            && System.Numerics.Vector3.Distance(aim, c.Position) > Spells.SpellTable.Range(w, spell, c, ManifesterLevel(w, c, with)) * RangeFactor(power!.Options) + 0.5f)
            why = "The target is out of range.";
        if (why == null && !ForkPsiSenses.PayStatic(w, c, power!)) why = StaticFailed;   // 接口 195
        if (why != null)
        {
            if (c.IsPC && why.Length > 0) w.Output?.SendMessage(c, why);
            return true;
        }
        ForkPsiPool.Pay(w, c, power!);
        if (second) c.Locals.Ints[SchismUsed] = 1;
        else if (!NoteManifest(w, c, cost)) TurnEconomy.Note(w, c, cost);
        if ((power.Options & (int)Option.Quicken) != 0) c.LastQuickCastAt = w.Time;
        Publish(w, c, power);
        if (!ForkRemoteView.Manifests(w, c, power)) return true;        // 接口 313
        var info = new SpellCastInfo
        {
            SpellId = spell, CasterLevel = Math.Max(1, power.CasterLevel), MetaMagic = MetaWord(power.Options), SaveDC = -1, FeatId = -1,
            ClassType = power.Class, SpellLevel = power.SpellLevel, Instant = true, PowerPoints = power.Points,
            Target = on?.Id ?? (location.Area == GameObject.InvalidId || w.Get(location.Area) == null ? c.Id : GameObject.InvalidId),
            TargetLocation = on != null ? on.Location : w.Get(location.Area) != null ? location : c.Location,
        };
        using var onto = Combat.ForkCompanion.Onto(w, c, info, -1, power: true);
        var cast = onto?.Info ?? info;
        var shared = ForkPsicrystal.Sharing(w, c, cast);
        w.System<Spells.SpellSystem>().RunImpact(c, cast, impactScript: power.Script, power: true);
        if ((power.Options & (int)Option.Twin) != 0)                   // Twin Power: the same power again
            w.System<Spells.SpellSystem>().RunImpact(c, cast, impactScript: power.Script, power: true);
        shared?.Invoke();
        return true;
    }

    /// <summary>
    /// How to manifest a power the class knows, or null: fork_powers.2da (Spell, Script, Augment = points per
    /// augmentation step, 0 for none) names the powers whose scripts exist. The cost is 2 x power level - 1 plus the
    /// augmentation, in whole steps, and the whole cost can't exceed the manifester level. A row with a Base (another
    /// row's spell) is a form of that power (energy bolt's four energies): who knows the base knows its forms.
    /// </summary>
    public static Spells.SpellSlot? FindPower(World w, Creature c, int classIndex, int spell) => FindPowerOf(w, c, c.Classes[classIndex].Class, spell);

    /// <summary>The same by class: also the powers a class gives outright and those of a creature treated as having the class.</summary>
    /// <summary>What a manifester is told when a static field's surcharge stops its power (接口 195).</summary>
    public const string StaticFailed = "抑能术的力场让你付不出这次显现要多花的灵能点，异能没有显现。";

    public static Spells.SpellSlot? FindPowerOf(World w, Creature c, int cls, int spell)
    {
        int classIndex = c.Classes.FindIndex(k => k.Class == cls);
        int known = BaseOf(w, spell);                                  // a form is known with its base power
        int level = PowerLevel(w, c, cls, known);
        if (level < 1 || NullField.Psionic(w, c) || PowerLost(w, c, cls, known) || ForkPowerTheft.PowerTaken(c, known) || ForkRemoteView.Spent(c)) return null;
        bool borrowed = IsBorrowed(w, c, cls, known, out bool lent);    // 接口 239, 244: not held to the class's highest level
        if (!borrowed && level > MaxPowerLevel(w, c, cls)) return null;
        var powers = w.Resources.TwoDA("fork_powers");
        int row = 0;
        while (row < powers.RowCount && powers.GetInt(row, "Spell", -1) != spell) row++;
        if (row >= powers.RowCount) return null;                     // not written yet
        // A manifester level raised for a while (ForkLevelBoost) counts for this power, not for what the class gives; a forced
        // wild surge (chaos rift) adds its own and leaves no room to overchannel.
        int own = Math.Max(1, ManifesterLevel(w, c, cls) + ForkLevelBoost.Manifester(c)), surge = ForcedSurge(c), over = surge > 0 ? 0 : Overchannel(w, c, own);
        int ml = own + over + surge, cost = BaseCost(w, spell, level), step = powers.GetInt(row, "Augment"), step2 = powers.GetInt(row, "Augment2");
        var (options, extra) = Chosen(w, c, level, over, spell);
        // 接口 313: through a viewpoint a power costs a multiple of its points, and the multiple stays within the manifester level.
        int factor = ForkRemoteView.CostFactor(c), most = ml / factor;
        if (cost + extra > most) { options &= ~Metapsionic; extra = 0; }     // the whole cost can't pass the manifester level
        cost += extra;
        int augment = step > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment), most - cost)) / step * step : 0;
        // The second kind takes what the first left: the whole cost stays within the manifester level.
        int augment2 = step2 > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment2), most - cost - augment)) / step2 * step2 : 0;
        // A wild surge's levels augment for nothing (XPH p.33): only what goes past them is paid.
        int paid = cost + augment + augment2 - Math.Min(surge, augment + augment2);
        // request 630: Midnight Augmentation; the focus can't pay for metapsionics at the same time
        int cut = options == Option.None ? ForkIncarnum.AugmentCut(w, c, spell, level, augment + augment2 - Math.Min(surge, augment + augment2)) : 0;
        paid -= cut;
        paid *= factor;
        // request 718: a legacy item's metapsionic feat costs neither points nor focus
        var free = LegacyAbilities.PsiFree(w, c, level) & ~options;
        if (free == Option.Quicken && !Takes(w, spell, Option.Quicken) || free == Option.Enlarge && !Takes(w, spell, Option.Enlarge)) free = Option.None;
        var crystal = ForkPsiPool.Source(w, c, paid);        // request 650: a cognizance crystal that holds it all pays
        if (cost > most || crystal == null && paid > PointsLeft(w, c)) return null;
        return new Spells.SpellSlot
        {
            PoolItem = crystal?.Id ?? GameObject.InvalidId,
            Kind = Spells.SlotKind.Power, ClassIndex = classIndex, Class = cls, SlotLevel = level, SpellLevel = level,
            CasterLevel = ml, Points = paid, Augment = augment, Augment2 = augment2, AugmentCut = cut, AugmentSpell = spell, Choice = ChoiceOf(w, c, spell),
            Amount = AmountOf(w, c, spell, ml), Split = SplitOf(w, c, spell, ml), Script = powers.Get(row, "Script"), Options = (int)(options | free), FreeOptions = (int)free, Overchannel = over, Surge = surge,
            LentPower = lent ? known : -1,
        };
    }

    /// <summary>The power a spell is a form of (fork_powers.2da Base), or the spell itself.</summary>
    public static int BaseOf(World w, int spell)
    {
        var powers = w.Resources.TwoDA("fork_powers");
        for (int row = 0; row < powers.RowCount; row++)
            if (powers.GetInt(row, "Spell", -1) == spell) return powers.GetInt(row, "Base", -1) is >= 0 and var b ? b : spell;
        return spell;
    }

    /// <summary>The other forms of a known power: the rows whose Base it is.</summary>
    public static IEnumerable<int> Forms(World w, int spell)
    {
        var powers = w.Resources.TwoDA("fork_powers");
        for (int row = 0; row < powers.RowCount; row++)
            if (powers.GetInt(row, "Base", -1) == spell && powers.GetInt(row, "Spell", -1) is >= 0 and var form && form != spell) yield return form;
    }

    /// <summary>
    /// Request 722: what <see cref="Publish"/> leaves, for a power copied by OW_CastAs: not augmented, no metapsionic feat, nothing paid;
    /// the creature's own choice and amount for that power.
    /// </summary>
    public static void PublishCopy(World w, Creature c, int manifesterLevel, int level, int spell)
    {
        foreach (var (name, value) in new[]
        {
            ("OW_PSI_ML", manifesterLevel), ("OW_PSI_LEVEL", level), ("OW_PSI_AUGMENT_USED", 0), ("OW_PSI_AUGMENT2_USED", 0),
            ("OW_PSI_CHOICE", ChoiceOf(w, c, spell)), ("OW_PSI_AMOUNT", AmountOf(w, c, spell, manifesterLevel)), ("OW_PSI_META", 0),
            ("OW_PSI_AREA", 1), ("OW_PSI_RANGE", 1), ("OW_PSI_TARGETS", 0), ("OW_PSI_RAY", 0), ("OW_PSI_NEAR", 0), ("OW_PSI_DC", 0), ("OW_PSI_PEN", 0),
        }.Concat(Enumerable.Range(0, 6).Select(ability => ("OW_PSI_SPLIT_" + ability, 0))))
        {
            c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
        }
    }

    /// <summary>
    /// Leaves on the manifester what a power's script needs: OW_PSI_ML, OW_PSI_LEVEL, OW_PSI_AUGMENT_USED,
    /// OW_PSI_AUGMENT2_USED, OW_PSI_CHOICE, OW_PSI_AMOUNT, and what
    /// its feats do to this manifestation: OW_PSI_META (1 empowered, 2 maximized, 4 extended), OW_PSI_RAY (damage a ray
    /// or ranged touch power adds: Power Specialization's 2, or the key ability bonus with the focus spent), OW_PSI_AREA
    /// and OW_PSI_RANGE (2 widened or enlarged, else 1; the engine already doubles shapes, areas of effect and the
    /// casting range), OW_PSI_TARGETS (1 chained, 2 split: the engine runs the script again on the other targets), OW_PSI_NEAR
    /// (Greater Power Specialization's 2 within 30 feet), OW_PSI_DC and OW_PSI_PEN. Then the manifester pays: the
    /// psionic focus for the feats that expend it, and Overchannel's damage (1d8, 3d8 or 5d8) unless Talented spares it.
    /// </summary>
    public static void Publish(World w, Creature c, Spells.SpellSlot power, Func<int, int>? random = null)
    {
        var options = (Option)power.Options;
        int key = BookOf(w, power.Class) is { } book ? Math.Max(0, CreatureRules.Modifier(Score(w, c, book))) : 0;
        foreach (var (name, value) in new[]
        {
            ("OW_PSI_ML", power.CasterLevel), ("OW_PSI_LEVEL", power.SpellLevel), ("OW_PSI_AUGMENT_USED", power.Augment),
            ("OW_PSI_AUGMENT2_USED", power.Augment2), ("OW_PSI_CHOICE", power.Choice), ("OW_PSI_AMOUNT", power.Amount),
            ("OW_PSI_META", (int)(options & (Option.Empower | Option.Maximize | Option.Extend))),
            ("OW_PSI_AREA", options.HasFlag(Option.Widen) ? 2 : 1), ("OW_PSI_RANGE", (int)RangeFactor(power.Options)),
            ("OW_PSI_TARGETS", (options.HasFlag(Option.Chain) ? 1 : 0) | (options.HasFlag(Option.Split) ? 2 : 0)),
            ("OW_PSI_RAY", !Has(w, c, FeatSpecialization) ? 0 : options.HasFlag(Option.Specialize) ? key : 2),
            ("OW_PSI_NEAR", Has(w, c, FeatGreaterSpecialization) ? 2 : 0),
            ("OW_PSI_DC", !options.HasFlag(Option.Endow) ? 0 : Has(w, c, FeatGreaterEndowment) ? 2 : 1),
            ("OW_PSI_PEN", !options.HasFlag(Option.Penetrate) ? 0 : Has(w, c, FeatGreaterPenetration) ? 8 : 4),
        })
        {
            c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
        }
        {
            var burn = power.Split.Length > 0 ? power.Split.Split(',').Select(int.Parse).ToArray() : new int[6];
            for (int ability = 0; ability < 6; ability++)
            {
                c.Locals.Ints["OW_PSI_SPLIT_" + ability] = burn[ability];
                c.Locals.Touch("OW_PSI_SPLIT_" + ability);
            }
        }
        if (power.AugmentCut > 0) ForkIncarnum.AugmentUsed(w, c, power.AugmentSpell);
        if (power.FreeOptions != 0) LegacyAbilities.PsiSpent(w, c);
        if ((power.Options & ~power.FreeOptions) != 0)
        {
            // The manifester's own focus first; the psicrystal's when there is none, or more feats than it pays for.
            int uses = System.Numerics.BitOperations.PopCount((uint)(power.Options & ~power.FreeOptions));
            var crystal = uses > OwnFoci(w, c) ? ForkPsicrystal.FocusFor(w, c) : null;
            if (c.Locals.Ints.Remove(ForkClassRules.PsionicFocusLocal)) c.Locals.Touch(ForkClassRules.PsionicFocusLocal);
            if (crystal != null) PsionicFocus.Expend(w, crystal);
        }
        if (power.LentPower >= 0) ForkPowerTheft.Used(w, c, power.LentPower);   // 接口 239: a lent power is manifested once
        if (power.Overchannel > 0 && !options.HasFlag(Option.Talented))
        {
            int damage = 0;
            for (int die = 0; die < 2 * power.Overchannel - 1; die++) damage += (random ?? (n => Random.Shared.Next(n)))(8) + 1;
            HitPoints.Damage(w, c, c.Id, damage, CombatK.DamageMagical);
        }
        if (power.Surge > 0 || c.Locals.Ints.ContainsKey(LocalSurgeUsed)) Enervation(w, c, power, random);
    }

    /// <summary>
    /// A forced wild surge (接口 240, chaos rift): the manifester levels a script has put on the creature
    /// (OW_FORCED_SURGE). While it is set, every power it manifests is a wild surge of that many levels (XPH p.33):
    /// the levels add to its manifester level, augmenting up to them costs nothing, it can't overchannel, and each
    /// manifestation risks psychic enervation (5% a level): dazed for a round and the loss of power points equal to its
    /// wilder level (its manifester level when it has no wilder levels).
    /// </summary>
    public const string LocalForcedSurge = "OW_FORCED_SURGE";
    public const int ClassWilder = 148;
    /// <summary>The chance of psychic enervation and its result: OW_PSI_SURGE (the levels) and OW_PSI_ENERVATED (1) for scripts.</summary>
    public const string LocalSurgeUsed = "OW_PSI_SURGE", LocalEnervated = "OW_PSI_ENERVATED";
    public const string EnervatedMessage = "狂野冲动反噬：你心灵衰竭，陷入恍惚，失去了一些灵能点。";

    public static int ForcedSurge(Creature c) => Math.Clamp(c.Locals.Ints.GetValueOrDefault(LocalForcedSurge), 0, 20);

    static void Enervation(World w, Creature c, Spells.SpellSlot power, Func<int, int>? random)
    {
        bool hit = power.Surge > 0 && (random ?? (n => Random.Shared.Next(n)))(100) < 5 * power.Surge;
        c.Locals.Ints[LocalSurgeUsed] = power.Surge;
        c.Locals.Touch(LocalSurgeUsed);
        c.Locals.Ints[LocalEnervated] = hit ? 1 : 0;
        c.Locals.Touch(LocalEnervated);
        if (!hit) return;
        int wilder = CreatureRules.ClassLevel(c, ClassWilder), loss = Math.Min(wilder > 0 ? wilder : power.CasterLevel, PointsLeft(w, c));
        if (loss > 0) Spend(w, c, loss);
        var k = Scripting.EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Scripting.Effect { Type = CombatK.EffectDazed, SubType = k.Supernatural, Creator = c.Id }, k.Temporary, c, 6f);
        if (c.IsPC) w.Output?.SendMessage(c, EnervatedMessage);
    }

    public static void Rest(Creature c)
    {
        if (c.Locals.Ints.Remove(LocalSpent)) c.Locals.Touch(LocalSpent);
    }

    /// <summary>The highest power level the class can manifest: its table, and an ability score of 10 + the level.</summary>
    public static int MaxPowerLevel(World w, Creature c, int cls) =>
        BookOf(w, cls) is { } book
            ? Math.Max(0, Math.Min(Row(w, book, ManifesterLevel(w, c, cls), "MaxPowerLevel"), Score(w, c, book) - 10))
            : 0;

    /// <summary>
    /// The powers a class can learn, with their levels (rows with a feat: the others are a power's sub-choices). A row
    /// with a Discipline (a discipline's feat) is only for a creature that has it.
    /// </summary>
    public static IEnumerable<(int Spell, int Level)> PowerList(World w, int cls, Creature? c = null)
    {
        if (BookOf(w, cls) is not { } book) yield break;
        var t = w.Resources.TwoDA(book.Powers);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "FeatID", -1) >= 0 && t.GetInt(row, "RealSpellID", -1) is int spell and >= 0
                && (t.GetInt(row, "Discipline", -1) is not (>= 0 and var discipline) || (c != null && c.Feats.Contains(discipline))))
                yield return (spell, t.GetInt(row, "Level"));
    }

    /// <summary>
    /// The powers a new level of <paramref name="leveling"/> (already counted in the creature) lets it learn: which
    /// class learns them, how many (any level it can manifest) and from what. Null when the level brings none.
    /// </summary>
    public static (int Target, int Count, Dictionary<int, List<int>> Choices)? PickFor(World w, Creature c, int leveling)
    {
        int target = IsManifester(w, leveling) ? leveling
            : Raises(w, leveling, CreatureRules.ClassLevel(c, leveling)) ? AdvanceTarget(w, c, leveling) : NwRules.ClassInvalid;
        if (BookOf(w, target) is not { } book) return null;
        int after = ManifesterLevel(w, c, target);
        int count = Row(w, book, after, "PowersKnown") - Row(w, book, after - 1, "PowersKnown");
        int max = MaxPowerLevel(w, c, target);
        var known = c.Classes.First(k => k.Class == target).KnownSpells.SelectMany(l => l).ToHashSet();
        var found = OwnPowers(w, c, target).Where(p => !known.Contains(p.Spell)).ToList();
        int extra = Math.Min(ExpandedUnused(w, c), 10);
        if (extra > 0)
            foreach (var p in ForeignPowers(w, c, target).Where(p => !known.Contains(p.Spell)).ToList()) found.Add(p);
        else extra = 0;
        var choices = found.GroupBy(p => p.Level).ToDictionary(g => g.Key, g => g.Select(p => p.Spell).Distinct().ToList());
        choices = ForkMantles.Filter(w, c, target, choices, known);                        // request 356: primary and secondary mantles
        count = Math.Min(count + extra, choices.Values.Sum(l => l.Count));
        return count > 0 ? (target, count, choices) : null;
    }

    static IEnumerable<(int Spell, int Level)> OwnPowers(World w, Creature c, int cls)
    {
        int max = Math.Min(MaxPowerLevel(w, c, cls), 9);
        return PowerList(w, cls, c).Where(p => p.Level >= 1 && p.Level <= max);
    }

    /// <summary>
    /// Expanded Knowledge (XPH p.45): the powers from outside the class's list it may add, from any manifesting class's
    /// list or another discipline's, of up to one level below the highest it can manifest, each at its lowest such level.
    /// </summary>
    public static IEnumerable<(int Spell, int Level)> ForeignPowers(World w, Creature c, int cls)
    {
        int top = Math.Min(MaxPowerLevel(w, c, cls), 10) - 1;
        if (top < 1) return Enumerable.Empty<(int, int)>();
        var own = OwnPowers(w, c, cls).Select(p => p.Spell).ToHashSet();
        var found = new Dictionary<int, int>();
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
        {
            if (t.GetInt(row, "Class", -1) is not (>= 0 and var other) || BookOf(w, other) is not { } book) continue;
            var list = w.Resources.TwoDA(book.Powers);
            for (int i = 0; i < list.RowCount; i++)
            {
                if (list.GetInt(i, "FeatID", -1) < 0 || list.GetInt(i, "RealSpellID", -1) is not (>= 0 and var spell) || own.Contains(spell)) continue;
                int level = list.GetInt(i, "Level");
                if (level >= 1 && level <= top && (!found.TryGetValue(spell, out int had) || level < had)) found[spell] = level;
            }
        }
        return found.Select(p => (p.Key, p.Value));
    }

    /// <summary>The level history field: how many of that level's new powers Expanded Knowledge gave.</summary>
    public const string ExpandedField = "OwExpanded";

    /// <summary>The Expanded Knowledge feats whose power hasn't been picked yet (tabletop rules).</summary>
    public static int ExpandedUnused(World w, Creature c)
    {
        if (!On(w)) return 0;
        int owned = 0;
        for (int feat = FeatExpandedKnowledge1; feat <= FeatExpandedKnowledge10; feat++)
            if (c.Feats.Contains(feat)) owned++;
        if (owned == 0) return 0;
        int used = c.Template.GetList("LvlStatList").Sum(e => e.Has(ExpandedField) ? (int)e.GetInt(ExpandedField) : 0);
        return Math.Max(0, owned - used);
    }

    /// <summary>
    /// Whether the powers picked at a level fit its slots: of <paramref name="extra"/> Expanded Knowledge picks and the
    /// rest the class's own, a power from outside the list needs an Expanded Knowledge pick, and one of the highest
    /// level the class manifests needs a slot of the class's own.
    /// </summary>
    public static bool PicksFit(World w, Creature c, int target, int count, int extra, IReadOnlyCollection<(int Spell, int Level)> picked)
    {
        var own = OwnPowers(w, c, target).Select(p => p.Spell).ToHashSet();
        int max = MaxPowerLevel(w, c, target);
        return picked.Count(p => !own.Contains(p.Spell)) <= extra && picked.Count(p => p.Level >= max) <= count - extra;
    }
}
