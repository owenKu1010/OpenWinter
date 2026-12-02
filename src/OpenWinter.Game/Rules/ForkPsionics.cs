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
        return total + InnatePoints(w, c);
    }

    /// <summary>Extra power points a script gives the creature (a creature local int), counted with the innate ones.</summary>
    public const string LocalBonus = "OW_PSI_BONUS";
    /// <summary>Marks a creature as psionic whatever its race and classes (a creature local int).</summary>
    public const string LocalPsionic = "OW_PSIONIC";

    /// <summary>
    /// Power points that need no manifesting class (XPH races: a duergar's 3, an elan's 2...): racialtypes.2da
    /// ForkPnpPowerPoints for the race, fork_psifeats.2da (Feat, Points) for each feat the creature has, and the
    /// OW_PSI_BONUS local. Tabletop rules only. They are part of the one pool: spent and restored with the rest.
    /// </summary>
    public static int InnatePoints(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
        int total = Math.Max(0, w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkPnpPowerPoints"));
        var feats = w.Resources.TwoDA("fork_psifeats");
        for (int row = 0; row < feats.RowCount; row++)
            if (feats.GetInt(row, "Feat", -1) is int feat and >= 0 && CreatureRules.OwnsFeat(w, c, feat)) total += feats.GetInt(row, "Points");
        return Math.Max(0, total + c.Locals.Ints.GetValueOrDefault(LocalBonus));
    }

    /// <summary>
    /// A psionic creature (XPH p.166 psibane and the like): racialtypes.2da ForkPsionic = 1, the OW_PSIONIC local, or,
    /// under the tabletop rules, a manifesting class or any power points.
    /// </summary>
    public static bool IsPsionic(World w, Creature c) =>
        w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkPsionic") == 1 || c.Locals.Ints.GetValueOrDefault(LocalPsionic) != 0
        || ForkClassRules.Pnp(w) && (c.Classes.Any(k => k.Level > 0 && IsManifester(w, k.Class)) || MaxPoints(w, c) > 0);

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

    /// <summary>The extra points for a power's second kind of augmentation (fork_powers.2da Augment2).</summary>
    public const string LocalAugment2 = "OW_PSI_AUGMENT2";
    /// <summary>The choice made for a power that asks for one: OW_PSI_PICK_&lt;spell&gt; = the chosen Value.</summary>
    public const string LocalPick = "OW_PSI_PICK_";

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

    /// <summary>The action a power takes when it isn't a standard one (fork_powers.2da Action: Swift or Immediate), else 0.</summary>
    public static int ActionOf(World w, int spell)
    {
        int row = ForkClassRules.Pnp(w) ? PowerRow(w, spell) : -1;
        return row >= 0 && ForkFeatActions.CostNamed(w.Resources.TwoDA("fork_powers").Get(row, "Action")) is (TurnEconomy.Swift or TurnEconomy.Immediate) and var cost ? cost : TurnEconomy.None;
    }

    /// <summary>
    /// Manifests a swift or immediate power at once (XPH manifesting time): it is not queued, draws no attack of
    /// opportunity and needs no concentration; the action and the points are taken and its script runs. True when the
    /// power is such a one (manifested or refused); false for any other spell, which the caller casts as ever.
    /// </summary>
    public static bool ManifestAtOnce(World w, Creature c, int spell, int cls, uint target, Location location)
    {
        int cost = ActionOf(w, spell);
        if (cost == TurnEconomy.None) return false;
        int ci = c.Classes.FindIndex(k => (cls < 0 || k.Class == cls) && IsManifester(w, k.Class) && k.KnownSpells.Any(l => l.Contains(spell)));
        if (ci < 0) return false;
        string? why = c.IsDead || c.Area == null ? ""
            : cost != TurnEconomy.Immediate && w.ActGates.Ask(c).HasFlag(ActHold.Hold) ? "It is not your turn: only an immediate action can be taken now."
            : TurnEconomy.Check(w, c, cost, pnp: true);
        var on = w.Get(target);
        if (why == null && on != null && on != c)
        {
            if (on.Area != c.Area) why = "";
            else if (System.Numerics.Vector3.Distance(on.Position, c.Position) > Spells.SpellTable.Range(w, spell) + 0.5f) why = "The target is out of range.";
        }
        var power = why == null ? FindPower(w, c, ci, spell) : null;
        if (why == null && power == null) why = "You cannot manifest that power now.";
        if (why != null)
        {
            if (c.IsPC && why.Length > 0) w.Output?.SendMessage(c, why);
            return true;
        }
        Spend(w, c, power!.Points);
        TurnEconomy.Note(w, c, cost);
        Publish(c, power);
        var info = new SpellCastInfo
        {
            SpellId = spell, CasterLevel = Math.Max(1, power.CasterLevel), MetaMagic = NwRules.MetaNone, SaveDC = -1, FeatId = -1,
            ClassType = power.Class, SpellLevel = power.SpellLevel, Instant = true, PowerPoints = power.Points,
            Target = on?.Id ?? (location.Area == GameObject.InvalidId || w.Get(location.Area) == null ? c.Id : GameObject.InvalidId),
            TargetLocation = on != null ? on.Location : w.Get(location.Area) != null ? location : c.Location,
        };
        w.System<Spells.SpellSystem>().RunImpact(c, info, impactScript: power.Script);
        return true;
    }

    /// <summary>
    /// How to manifest a power the class knows, or null: fork_powers.2da (Spell, Script, Augment = points per
    /// augmentation step, 0 for none) names the powers whose scripts exist. The cost is 2 x power level - 1 plus the
    /// augmentation, in whole steps, and the whole cost can't exceed the manifester level.
    /// </summary>
    public static Spells.SpellSlot? FindPower(World w, Creature c, int classIndex, int spell)
    {
        int cls = c.Classes[classIndex].Class;
        int level = Array.FindIndex(c.Classes[classIndex].KnownSpells, l => l.Contains(spell));
        if (level < 1 || level > MaxPowerLevel(w, c, cls)) return null;
        var powers = w.Resources.TwoDA("fork_powers");
        int row = 0;
        while (row < powers.RowCount && powers.GetInt(row, "Spell", -1) != spell) row++;
        if (row >= powers.RowCount) return null;                     // not written yet
        int ml = ManifesterLevel(w, c, cls), cost = 2 * level - 1, step = powers.GetInt(row, "Augment"), step2 = powers.GetInt(row, "Augment2");
        int augment = step > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment), ml - cost)) / step * step : 0;
        // The second kind takes what the first left: the whole cost stays within the manifester level.
        int augment2 = step2 > 0 ? Math.Max(0, Math.Min(c.Locals.Ints.GetValueOrDefault(LocalAugment2), ml - cost - augment)) / step2 * step2 : 0;
        if (cost > ml || cost + augment + augment2 > PointsLeft(w, c)) return null;
        return new Spells.SpellSlot
        {
            Kind = Spells.SlotKind.Power, ClassIndex = classIndex, Class = cls, SlotLevel = level, SpellLevel = level,
            CasterLevel = ml, Points = cost + augment + augment2, Augment = augment, Augment2 = augment2, Choice = ChoiceOf(w, c, spell),
            Script = powers.Get(row, "Script"),
        };
    }

    /// <summary>Leaves on the manifester what a power's script needs: OW_PSI_ML, OW_PSI_LEVEL, OW_PSI_AUGMENT_USED, OW_PSI_AUGMENT2_USED, OW_PSI_CHOICE.</summary>
    public static void Publish(Creature c, Spells.SpellSlot power)
    {
        foreach (var (name, value) in new[] { ("OW_PSI_ML", power.CasterLevel), ("OW_PSI_LEVEL", power.SpellLevel), ("OW_PSI_AUGMENT_USED", power.Augment),
            ("OW_PSI_AUGMENT2_USED", power.Augment2), ("OW_PSI_CHOICE", power.Choice) })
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

    /// <summary>The powers a class can learn, with their levels (rows with a feat: the others are a power's sub-choices).</summary>
    public static IEnumerable<(int Spell, int Level)> PowerList(World w, int cls)
    {
        if (BookOf(w, cls) is not { } book) yield break;
        var t = w.Resources.TwoDA(book.Powers);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "FeatID", -1) >= 0 && t.GetInt(row, "RealSpellID", -1) is int spell and >= 0)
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
        var choices = PowerList(w, target).Where(p => p.Level >= 1 && p.Level <= Math.Min(max, 9) && !known.Contains(p.Spell))
            .GroupBy(p => p.Level).ToDictionary(g => g.Key, g => g.Select(p => p.Spell).ToList());
        count = Math.Min(count, choices.Values.Sum(l => l.Count));
        return count > 0 ? (target, count, choices) : null;
    }
}
