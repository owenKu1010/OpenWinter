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
/// </summary>
public static class ForkPsionics
{
    const string LocalSpent = "OW_PSI_SPENT";
    /// <summary>Which base class a prestige class raises: OW_PSI_ADV_&lt;prestige&gt; = the base class + 1.</summary>
    public const string LocalAdvance = "OW_PSI_ADV_";

    /// <summary>Late: the class levels before it manifests at all (fork_psionics.2da Late; a divine mind's 4).</summary>
    public readonly record struct Book(int Class, string Table, string Powers, int Ability, int Late = 0);

    public static Book? BookOf(World w, int cls)
    {
        if (!ForkClassRules.Pnp(w)) return null;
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
        if (!ForkClassRules.Pnp(w)) return true;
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
        if (CreatureRules.ClassLevel(c, cls) <= 0 || BookOf(w, cls) is not { } book) return 0;
        int level = CreatureRules.ClassLevel(c, cls) - book.Late;
        if (level <= 0) return 0;
        foreach (var k in c.Classes)
            if (k.Class != cls && !IsManifester(w, k.Class) && AdvanceTarget(w, c, k.Class) == cls)
                for (int l = 1; l <= k.Level; l++)
                    if (Raises(w, k.Class, l)) level++;
        return level;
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
        int total = 0;
        foreach (var k in c.Classes)
        {
            if (BookOf(w, k.Class) is not { } book) continue;
            int ml = ManifesterLevel(w, c, k.Class);
            total += Row(w, book, ml, "PowerPoints") + Math.Max(0, CreatureRules.Modifier(Score(w, c, book))) * ml / 2;
        }
        return total + (WildTalent(w, c) ? 2 : 0) + TalentPoints(w, c);
    }

    // ------------------------------------------------------------------ feats that ride on a manifestation
    // Tabletop rules. The feats are the module's (PRC8's rows); its own toggles leave the manifester's choice in the
    // locals named here, and what follows reads them when one of the fork's powers is manifested.
    public const int FeatPsionicTalent1 = 4835, FeatPsionicTalent10 = 4844, FeatOverchannel = 4826, FeatTalented = 4829,
        FeatEndowment = 4802, FeatGreaterEndowment = 4801, FeatPenetration = 4807, FeatGreaterPenetration = 4806,
        FeatSpecialization = 4805, FeatGreaterSpecialization = 4804,
        FeatEmpower = 4938, FeatExtend = 4939, FeatMaximize = 4940, FeatTwin = 4942, FeatEpicFocus1 = 4857, FeatEpicFocus10 = 4866;
    public const string LocalOverchannel = "PRC_Overchannel_Level";

    [Flags]
    public enum Option { None = 0, Empower = 1, Maximize = 2, Extend = 4, Twin = 8, Endow = 16, Penetrate = 32, Specialize = 64, Talented = 128 }
    const Option Metapsionic = Option.Empower | Option.Maximize | Option.Extend | Option.Twin;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>Psionic Talent: 2 points the first time, one more each time after (2, 3, 4...).</summary>
    public static int TalentPoints(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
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
    /// this order: Empower (+2), Maximize (+4), Extend (+2), Twin (+6), Psionic Endowment, Power Penetration, Power
    /// Specialization's ability bonus, Talented (a power of 3rd level or lower, overchannelled).
    /// </summary>
    public static (Option Options, int Extra) Chosen(World w, Creature c, int level, int overchannel)
    {
        int foci = 0;
        if (ForkClassRules.PsionicallyFocused(c))
            for (foci = 1; foci <= FeatEpicFocus10 - FeatEpicFocus1 + 1 && Has(w, c, FeatEpicFocus1 + foci - 1); foci++) { }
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
        Try(Option.Endow, FeatEndowment, "PsionicEndowmentActive", 0);
        Try(Option.Penetrate, FeatPenetration, "PowerPenetrationActive", 0);
        Try(Option.Specialize, FeatSpecialization, "PowerSpecializationActive", 0);
        if (overchannel > 0 && level <= 3) Try(Option.Talented, FeatTalented, "TalentedActive", 0);
        return (options, extra);
    }

    /// <summary>What Psionic Endowment adds to the save DC of the power being manifested.</summary>
    public static int DcBonus(Creature c) => c.Locals.Ints.GetValueOrDefault("OW_PSI_DC");

    /// <summary>What Power Penetration adds against power resistance, while the creature's last spell is a power.</summary>
    public static int PenetrationBonus(World w, Creature c) =>
        c.LastSpell is { } last && IsManifester(w, last.ClassType) ? c.Locals.Ints.GetValueOrDefault("OW_PSI_PEN") : 0;

    /// <summary>The module's Wild Talent and Speed of Thought feats, and the spell its own psionics hang the speed on.</summary>
    public const int FeatWildTalent = 4831, FeatSpeedOfThought = 4834, SpellSpeedOfThought = 2820;

    /// <summary>Wild Talent (tabletop rules): a reserve of 2 power points, on top of any a class gives.</summary>
    public static bool WildTalent(World w, Creature c) =>
        ForkClassRules.Pnp(w) && CreatureRules.HasFeat(w, c, FeatWildTalent, ignoreUses: true);

    /// <summary>Speed of Thought (tabletop rules): psionically focused and in no heavy armour (base AC 6 or more).</summary>
    public static bool SpeedOfThought(World w, Creature c) =>
        ForkClassRules.Pnp(w) && ForkClassRules.PsionicallyFocused(c) && CreatureRules.ArmourBaseAC(w, c) < 6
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

    public static int PointsLeft(World w, Creature c) => Math.Max(0, MaxPoints(w, c) - c.Locals.Ints.GetValueOrDefault(LocalSpent));

    /// <summary>Takes the points, or none when there aren't enough.</summary>
    public static bool Spend(World w, Creature c, int points)
    {
        if (points < 0 || points > PointsLeft(w, c)) return false;
        c.Locals.Ints[LocalSpent] = c.Locals.Ints.GetValueOrDefault(LocalSpent) + points;
        c.Locals.Touch(LocalSpent);
        return true;
    }

    public static void GiveBack(Creature c, int points)
    {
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

    /// <summary>
    /// How to manifest a power the class knows, or null: fork_powers.2da (Spell, Script, Augment = points per
    /// augmentation step, 0 for none) names the powers whose scripts exist. The cost is 2 x power level - 1 plus the
    /// augmentation, in whole steps, and the whole cost can't exceed the manifester level. A row with a Base (another
    /// row's spell) is a form of that power (energy bolt's four energies): who knows the base knows its forms.
    /// </summary>
    public static Spells.SpellSlot? FindPower(World w, Creature c, int classIndex, int spell)
    {
        int cls = c.Classes[classIndex].Class;
        int known = BaseOf(w, spell);
        int level = Array.FindIndex(c.Classes[classIndex].KnownSpells, l => l.Contains(known));
        if (level < 1 || level > MaxPowerLevel(w, c, cls)) return null;
        var powers = w.Resources.TwoDA("fork_powers");
        int row = 0;
        while (row < powers.RowCount && powers.GetInt(row, "Spell", -1) != spell) row++;
        if (row >= powers.RowCount) return null;                     // not written yet
        int own = ManifesterLevel(w, c, cls), over = Overchannel(w, c, own);
        int ml = own + over, cost = 2 * level - 1, step = powers.GetInt(row, "Augment");
        var (options, extra) = Chosen(w, c, level, over);
        if (cost + extra > ml) { options &= ~Metapsionic; extra = 0; }     // the whole cost can't pass the manifester level
        cost += extra;
        int augment = step > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment), ml - cost)) / step * step : 0;
        if (cost > ml || cost + augment > PointsLeft(w, c)) return null;
        return new Spells.SpellSlot
        {
            Kind = Spells.SlotKind.Power, ClassIndex = classIndex, Class = cls, SlotLevel = level, SpellLevel = level,
            CasterLevel = ml, Points = cost + augment, Augment = augment, Script = powers.Get(row, "Script"),
            Options = (int)options, Overchannel = over,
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
    /// Leaves on the manifester what a power's script needs: OW_PSI_ML, OW_PSI_LEVEL, OW_PSI_AUGMENT_USED, and what
    /// its feats do to this manifestation: OW_PSI_META (1 empowered, 2 maximized, 4 extended), OW_PSI_RAY (damage a ray
    /// or ranged touch power adds: Power Specialization's 2, or the key ability bonus with the focus spent), OW_PSI_NEAR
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
            ("OW_PSI_META", (int)(options & (Option.Empower | Option.Maximize | Option.Extend))),
            ("OW_PSI_RAY", !Has(w, c, FeatSpecialization) ? 0 : options.HasFlag(Option.Specialize) ? key : 2),
            ("OW_PSI_NEAR", Has(w, c, FeatGreaterSpecialization) ? 2 : 0),
            ("OW_PSI_DC", !options.HasFlag(Option.Endow) ? 0 : Has(w, c, FeatGreaterEndowment) ? 2 : 1),
            ("OW_PSI_PEN", !options.HasFlag(Option.Penetrate) ? 0 : Has(w, c, FeatGreaterPenetration) ? 8 : 4),
        })
        {
            c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
        }
        if (options != Option.None && c.Locals.Ints.Remove(ForkClassRules.PsionicFocusLocal)) c.Locals.Touch(ForkClassRules.PsionicFocusLocal);
        if (power.Overchannel > 0 && !options.HasFlag(Option.Talented))
        {
            int damage = 0;
            for (int die = 0; die < 2 * power.Overchannel - 1; die++) damage += (random ?? (n => Random.Shared.Next(n)))(8) + 1;
            HitPoints.Damage(w, c, c.Id, damage, CombatK.DamageMagical);
        }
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
        var choices = PowerList(w, target, c).Where(p => p.Level >= 1 && p.Level <= Math.Min(max, 9) && !known.Contains(p.Spell))
            .GroupBy(p => p.Level).ToDictionary(g => g.Key, g => g.Select(p => p.Spell).Distinct().ToList());
        count = Math.Min(count, choices.Values.Sum(l => l.Count));
        return count > 0 ? (target, count, choices) : null;
    }
}
