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

    public readonly record struct Book(int Class, string Table, string Powers, int Ability);

    public static Book? BookOf(World w, int cls)
    {
        if (!ForkClassRules.Pnp(w)) return null;
        var t = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls)
                return new Book(cls, t.Get(row, "Book"), t.Get(row, "Powers"), NwRules.AbilityFromLabel(t.Get(row, "Ability")));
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
        int level = CreatureRules.ClassLevel(c, cls);
        if (level <= 0 || !IsManifester(w, cls)) return 0;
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
        return total;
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
        int ml = ManifesterLevel(w, c, cls), cost = 2 * level - 1, step = powers.GetInt(row, "Augment");
        int augment = step > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment), ml - cost)) / step * step : 0;
        if (cost > ml || cost + augment > PointsLeft(w, c)) return null;
        return new Spells.SpellSlot
        {
            Kind = Spells.SlotKind.Power, ClassIndex = classIndex, Class = cls, SlotLevel = level, SpellLevel = level,
            CasterLevel = ml, Points = cost + augment, Augment = augment, Script = powers.Get(row, "Script"),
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

    /// <summary>Leaves on the manifester what a power's script needs: OW_PSI_ML, OW_PSI_LEVEL, OW_PSI_AUGMENT_USED.</summary>
    public static void Publish(Creature c, Spells.SpellSlot power)
    {
        foreach (var (name, value) in new[] { ("OW_PSI_ML", power.CasterLevel), ("OW_PSI_LEVEL", power.SpellLevel), ("OW_PSI_AUGMENT_USED", power.Augment) })
        {
            c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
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
            .GroupBy(p => p.Level).ToDictionary(g => g.Key, g => g.Select(p => p.Spell).ToList());
        count = Math.Min(count, choices.Values.Sum(l => l.Count));
        return count > 0 ? (target, count, choices) : null;
    }
}
