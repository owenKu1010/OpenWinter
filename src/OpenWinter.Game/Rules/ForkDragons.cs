using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// True dragons as player races (a fork addition). fork_dragon.2da (Race, HD, Age, Str..Cha, Natural, DR, SR, ...) says
/// from how many dragon Hit Dice (levels of the Dragon racial class) a dragon of that race is in an age category and
/// what it then has; the ability columns are what it has gained since it was a wyrmling. Without the table nothing here
/// does anything, and nothing here applies while polymorphed into something else.
/// </summary>
public static partial class ForkDragons
{
    public const int DragonClass = 18;
    public const string Table = "fork_dragon";
    /// <summary>A +1 weapon overcomes the "magic" of a dragon's damage reduction.</summary>
    const int MagicPower = 1;
    /// <summary>On a dragon that isn't of a player race (a dragon companion): the race in fork_dragon.2da whose ages it grows through.</summary>
    public const string KinLocal = "OW_DRAGON_KIN";
    static readonly string[] AbilityColumns = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };

    /// <summary>Each race's rows, youngest first. Abilities are asked for constantly, so the table is read once.</summary>
    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, (int Hd, int Row)[]>> Cache = new();

    static (int Hd, int Row)[] Rows(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_dragon");
        if (t.RowCount == 0) return [];
        var byRace = Cache.GetValue(t, static t => Enumerable.Range(0, t.RowCount)
            .GroupBy(i => t.GetInt(i, "Race", -1))
            .ToDictionary(g => g.Key, g => g.Select(i => (t.GetInt(i, "HD", int.MaxValue), i)).Order().ToArray()));
        return byRace.GetValueOrDefault(c.Locals.Ints.GetValueOrDefault(KinLocal, c.Race), []);
    }

    /// <summary>Whether a creature is one of the true dragons the table knows.</summary>
    public static bool IsTrueDragon(World w, Creature c) => Rows(w, c).Length > 0;

    /// <summary>The table row of the dragon's present age, or -1. Fewer Hit Dice than a wyrmling's count as a wyrmling.</summary>
    static int Row(World w, Creature c) => c.PolymorphForm != null ? -1 : AgeRow(w, c);

    /// <summary>
    /// The table row of the age for its look (request 410), and whether the dragon is away from its own shape (polymorphed, or in
    /// a ForkForms form that has its own appearance), when its look is not the age's to set. Row -1: not a dragon.
    /// </summary>
    public static (int Row, bool Away) LookRow(World w, Creature c) =>
        (AgeRow(w, c), c.PolymorphForm != null || c.Locals.Ints.ContainsKey(ForkForms.AppearanceWasLocal));

    static int AgeRow(World w, Creature c)
    {
        var rows = Rows(w, c);
        if (rows.Length == 0) return -1;
        int dice = CreatureRules.ClassLevel(c, DragonClass), at = rows[0].Row;
        foreach (var (hd, row) in rows)
            if (hd <= dice) at = row;
        return at;
    }

    static int Value(World w, Creature c, string column) =>
        Row(w, c) is int r and >= 0 ? w.Resources.TwoDA("fork_dragon").GetInt(r, column, 0) : 0;

    /// <summary>The sorcerer caster level of its age (the Caster column; 0 none): see <see cref="ForkExtraCasterLevels"/>.</summary>
    public static int InnateCasterLevel(World w, Creature c) => Value(w, c, "Caster");

    /// <summary>
    /// Request 478: the dragon's total level adjustment at its present age (the LA column; empty or **** none), null when it has none
    /// or the creature is no true dragon. Polymorph does not change it.
    /// </summary>
    public static int? AgeLA(World w, Creature c)
    {
        int r = AgeRow(w, c);
        if (r < 0) return null;
        return int.TryParse(w.Resources.TwoDA(Table).Get(r, "LA").Trim(), out int la) ? la : null;
    }

    /// <summary>The age category, 0 wyrmling to 11 great wyrm, or -1 for anything but a true dragon.</summary>
    public static int Age(World w, Creature c) => Row(w, c) is int r and >= 0 ? w.Resources.TwoDA("fork_dragon").GetInt(r, "Age", 0) : -1;

    /// <summary>
    /// The base attack bonus a true dragon's Hit Dice give a prerequisite under tabletop rules: one each, however many
    /// (the game gives every second level after the 20th, which would put a +30 out of reach).
    /// </summary>
    public static int HitDiceAttack(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0 && IsTrueDragon(w, c)
            ? CreatureRules.ClassLevel(c, DragonClass) : 0;

    /// <summary>Where a true dragon is in its growth: its age, the dragon Hit Dice that put it there, its size and innate sorcerer level, and what the next age (more Dragon levels) brings; NextDice 0 at the last.</summary>
    public readonly record struct Stage(int Age, int Dice, int Size, int Caster, int NextAge, int NextDice, int NextSize, int NextCaster);

    public static Stage? StageOf(World w, Creature c)
    {
        var rows = Rows(w, c);
        int at = Row(w, c);
        if (rows.Length == 0 || at < 0) return null;
        var t = w.Resources.TwoDA("fork_dragon");
        int i = Array.FindIndex(rows, r => r.Row == at);
        var (hd, row) = rows[i];
        bool last = i + 1 >= rows.Length;
        var next = last ? (Hd: 0, Row: row) : rows[i + 1];
        return new(t.GetInt(row, "Age", 0), hd, t.GetInt(row, "Size", 0), t.GetInt(row, "Caster", 0),
            last ? 0 : t.GetInt(next.Row, "Age", 0), last ? 0 : next.Hd, t.GetInt(next.Row, "Size", 0), t.GetInt(next.Row, "Caster", 0));
    }

    public static int AbilityGrowth(World w, Creature c, int ability) => Value(w, c, AbilityColumns[ability]);

    /// <summary>The natural armor of its age; what a creature's blueprint doesn't already give a wyrmling, for one that isn't of a player race.</summary>
    public static int NaturalArmor(World w, Creature c) =>
        Value(w, c, "Natural") - (c.Locals.Ints.ContainsKey(KinLocal) && Rows(w, c) is { Length: > 0 } rows && Row(w, c) >= 0
            ? w.Resources.TwoDA("fork_dragon").GetInt(rows[0].Row, "Natural", 0) : 0);

    // Dragon Ascendant (Draconomicon p.91-92)
    public const int FeatLifewarding = 27362, FeatEpicReduction = 27363, FeatMoreReduction = 27364, FeatDeflection = 27365,
        FeatIronMind = 27366, FeatAscendantResistance = 27367;
    const int AscendantResistance = 33, MoreReduction = 5, EpicPower = 6;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    public static int SpellResistance(World w, Creature c) =>
        Math.Max(Value(w, c, "SR"), Has(w, c, FeatAscendantResistance) ? AscendantResistance : 0);

    /// <summary>The damage reduction a dragon's age (and an ascendant's power) gives, against any weapon (0: none).</summary>
    public static int DamageReduction(World w, Creature c) =>
        Value(w, c, "DR") is int dr and > 0 ? dr + (Has(w, c, FeatMoreReduction) ? MoreReduction : 0) : 0;

    /// <summary>The same, against a hit of this power; only an epic weapon (+6) overcomes an ascendant's.</summary>
    public static int DamageReduction(World w, GameObject o, int power) =>
        o is Creature c && DamageReduction(w, c) is int dr and > 0 && power < (Has(w, c, FeatEpicReduction) ? EpicPower : MagicPower) ? dr : 0;

    /// <summary>A Dragon Ascendant's deflection bonus: its Charisma bonus.</summary>
    public static int Deflection(World w, Creature c) =>
        Has(w, c, FeatDeflection) ? Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha)) : 0;

    /// <summary>Lifewarding (no energy drain or ability loss) and Iron Mind (nothing that affects the mind).</summary>
    public static bool Immune(World w, Creature c, int immunity) =>
        immunity == NwRules.ImmunityMind ? Has(w, c, FeatIronMind)
        : (immunity is NwRules.ImmunityAbilityDecrease or NwRules.ImmunityNegativeLevel) && Has(w, c, FeatLifewarding);

    public const int FeatMoreHitPoints = 27374, FeatMoreHitPointsLast = 27378, FeatFullHitPoints = 27379,
        FeatTransmutationImmunity = 27380, FeatImmortality = 27381;

    /// <summary>
    /// A Dragon Ascendant's extra hit points: one per Hit Die (the dragon's own and its class levels alike) for each
    /// step it has taken, never past the most its Hit Dice could have rolled; the last step gives all of that.
    /// </summary>
    public static int HitPoints(World w, Creature c)
    {
        bool full = Has(w, c, FeatFullHitPoints);
        int steps = 0;
        for (int f = FeatMoreHitPoints; f <= FeatMoreHitPointsLast; f++)
            if (Has(w, c, f)) steps++;
        if (!full && steps == 0) return 0;
        int room = Math.Max(0, c.Classes.Sum(k => k.Level * Progression.ProgressionRules.HitDie(w, k.Class)) - c.BaseHitPoints);
        return full ? room : Math.Min(room, steps * c.TotalLevel);
    }

    public const string KeepFormTable = "fork_keepform", KeepFormLocal = "OW_KEEPS_FORM";

    /// <summary>
    /// Nothing another creature does polymorphs it (or, with petrify, petrifies it); its own magic still works on it.
    /// Transmutation Immunity gives both. Request 353 adds two more ways: the creature's integer variable OW_KEEPS_FORM
    /// (1 polymorph, 2 polymorph and petrification) and fork_keepform.2da rows: Class with MinLevel (default 1) or Feat,
    /// Petrify (1 = petrification too; empty = polymorph only) and Book (1 = only under the book rules).
    /// </summary>
    public static bool KeepsItsForm(World w, Creature c, bool petrify = true)
    {
        if (Has(w, c, FeatTransmutationImmunity)) return true;
        int local = c.Locals.Ints.GetValueOrDefault(KeepFormLocal);
        if (local == 2 || (local == 1 && !petrify)) return true;
        var t = w.Resources.TwoDA(KeepFormTable);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (petrify && t.GetInt(i, "Petrify", 0) == 0) continue;
            if (t.GetInt(i, "Revert", 0) != 0) continue;   // request 456, 16: this row lets the change land and undoes it (RevertsForm)
            if (t.GetInt(i, "Book", 0) != 0 && !Combat.ForkClassRules.Pnp(w)) continue;
            if (RowFits(w, c, t, i)) return true;
        }
        return false;
    }

    /// <summary>Whether the creature is what a fork_keepform row names: Class (with MinLevel), Feat, or Spell (request 456, 47: a spell effect of that number on it, a vestige's).</summary>
    static bool RowFits(World w, Creature c, OpenWinter.Aurora.Formats.TwoDA t, int i)
    {
        int cls = t.GetInt(i, "Class", -1), feat = t.GetInt(i, "Feat", -1), spell = t.GetInt(i, "Spell", -1);
        if (cls < 0 && feat < 0 && spell < 0) return false;
        if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(i, "MinLevel", 1))) return false;
        if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false;
        if (spell >= 0 && !c.Effects.Any(e => e.SpellId == spell)) return false;
        return true;
    }

    /// <summary>Request 456, 16: a fork_keepform row with Revert 1 that fits the creature (Class/MinLevel/Feat, Book as for the others): another's polymorph takes hold but is gone a round later (a hagspawn's).</summary>
    public static bool RevertsForm(World w, Creature c, bool petrify = false)
    {
        var t = w.Resources.TwoDA(KeepFormTable);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Revert", 0) == 0 || t.GetInt(i, "Book", 0) != 0 && !Combat.ForkClassRules.Pnp(w)) continue;
            if (petrify && t.GetInt(i, "Petrify", 0) == 0) continue;   // request 456, 47: a row with Petrify 1 lets petrification land and lifts it as well
            if (RowFits(w, c, t, i)) return true;
        }
        return false;
    }

    /// <summary>Immortality: it no longer needs to breathe.</summary>
    public static bool NeedsNoBreath(World w, Creature c) => Has(w, c, FeatImmortality);
}
