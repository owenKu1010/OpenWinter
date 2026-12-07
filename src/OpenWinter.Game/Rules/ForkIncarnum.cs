using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Incarnum by the book (Magic of Incarnum, a fork addition that is to replace PRC8's). This stage reads the rules'
/// numbers: how many soulmelds a class lets a creature shape, its essentia, its soulmeld capacity, the chakras it
/// can link and the level a meldshaper counts as. The module variable <see cref="Switch"/> is set on the character
/// selection screen beside the rules choice (<see cref="ForkSystems"/>); while the engine's soulmelds are not done,
/// PRC8's incarnum runs either way.
/// fork_incarnum.2da names the meldshaping classes: Class, Book (a table with a row per class level), Ability (the
/// ability the save DCs use: WIS for an incarnate, CON for the others), Half (1 where the meldshaper level is half
/// the class level: the soulborn) and Aligned (1 where the soulmelds it shapes must fit its alignment: incarnate, soulborn).
/// A book's rows: Level, MeldMax, Essentia, Links, Chakras (the chakras it can link by then, cumulative, names
/// separated by '|'), CapMeld (soulmeld capacity added to this class's soulmelds), CapTotem (added to those linked to
/// the totem chakra), TotemLevel (added to the meldshaper level of those) and Dual (1 where one soulmeld can be linked
/// to the totem chakra and to its own chakra both).
/// </summary>
public static partial class ForkIncarnum
{
    public const string Switch = "OW_INCARNUM";
    public const string Table = "fork_incarnum";
    /// <summary>Creature local int: essentia from outside the classes (race, feats, items), counted into the pool.</summary>
    public const string LocalEssentia = "OW_INC_ESSENTIA";
    /// <summary>Creature local int: capacity a feat or item adds to every soulmeld.</summary>
    public const string LocalCapacity = "OW_INC_CAPACITY";

    /// <summary>The body places a soulmeld occupies; the totem chakra is no place.</summary>
    [Flags]
    public enum Chakra
    {
        None = 0, Crown = 1, Feet = 2, Palm = 4, Arm = 8, Brow = 16, Shoulder = 32, Throat = 64, Waist = 128,
        Heart = 256, Soul = 512, Totem = 1024,
    }

    public readonly record struct Book(int Class, string Table, int Ability, bool Half, bool Aligned);

    /// <summary>The game was started with the engine's incarnum; never under the classic rules.</summary>
    public static bool Enabled(World w) => ForkSystems.On(w, ForkSystems.Incarnum);

    public static Book? BookOf(World w, int cls)
    {
        if (!Enabled(w) || IsFeatClass(cls)) return null;
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
            if (ClassOfRow(w, t, row) == cls)
                return new Book(cls, t.Get(row, "Book"), NwRules.AbilityFromLabel(t.Get(row, "Ability")), t.GetInt(row, "Half", 0) != 0, t.GetInt(row, "Aligned", 0) != 0);
        return null;
    }

    /// <summary>A prestige class is not numbered until the pack is built, so its row may name it by its Label in classes.2da (the Label column) instead of the Class column.</summary>
    static int ClassOfRow(World w, TwoDA t, int row)
    {
        int cls = t.GetInt(row, "Class", -1);
        if (cls >= 0) return cls;
        return t.Get(row, "Label") is { Length: > 0 } label and not "****" ? ClassNumber(w, label) : -1;
    }

    static int ClassNumber(World w, string label) => w.Resources.TwoDA("classes").Find("Label", label);

    public const string AdvanceTable = "fork_inc_adv";

    /// <summary>
    /// The meldshaping class the levels of a prestige class that raise "the meldshaper level you had" go to: the one the creature
    /// has the most levels in (the lowest number when they tie). fork_inc_adv.2da: Label (a prestige class), Level, Add (the
    /// levels it adds from that class level on, in all).
    /// </summary>
    static int AdvanceTarget(World w, Creature c)
    {
        int best = -1, bestLevel = 0;
        foreach (var k in ClassesOf(w, c))
        {
            int level = CreatureRules.ClassLevel(c, k);
            if (level > bestLevel || (level == bestLevel && k < best)) (best, bestLevel) = (k, level);
        }
        return best;
    }

    static int Advance(World w, Creature c)
    {
        var t = w.Resources.TwoDA(AdvanceTable);
        var best = new Dictionary<int, (int Level, int Add)>();
        for (int row = 0; row < t.RowCount; row++)
        {
            int cls = t.Get(row, "Label") is { Length: > 0 } label ? ClassNumber(w, label) : -1;
            if (cls < 0) continue;
            int at = t.GetInt(row, "Level", 0);
            if (at <= CreatureRules.ClassLevel(c, cls) && (!best.TryGetValue(cls, out var b) || at > b.Level)) best[cls] = (at, t.GetInt(row, "Add", 0));
        }
        return best.Values.Sum(b => b.Add);
    }

    /// <summary>The level the creature counts in a meldshaping class: its class levels and what its prestige classes add to it.</summary>
    public static int Level(World w, Creature c, int cls)
    {
        int level = CreatureRules.ClassLevel(c, cls);
        if (level <= 0 || w.Resources.TwoDA(AdvanceTable).RowCount == 0 || AdvanceTarget(w, c) != cls) return level;
        return level + Advance(w, c);
    }

    public static bool IsMeldshaper(World w, int cls) => cls >= 0 && BookOf(w, cls) != null;

    /// <summary>The meldshaping classes the creature has levels in.</summary>
    public static IEnumerable<int> ClassesOf(World w, Creature c)
    {
        if (!Enabled(w)) yield break;
        foreach (var k in c.Classes)
            if (k.Level > 0 && BookOf(w, k.Class) != null) yield return k.Class;
    }

    /// <summary>A class level's row in its book, or -1 for a level the book does not reach.</summary>
    static int Row(World w, Book b, int level)
    {
        var t = w.Resources.TwoDA(b.Table);
        int last = 0;
        for (int row = 0; row < t.RowCount; row++) last = Math.Max(last, t.GetInt(row, "Level", 0));
        level = Math.Min(level, last);                                                   // a prestige class can take a level past the last
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Level", -1) == level) return row;
        return -1;
    }

    static int Cell(World w, Creature c, int cls, string column)
    {
        if (BookOf(w, cls) is not { } b) return 0;
        int level = Level(w, c, cls);
        if (level <= 0) return 0;
        int row = Row(w, b, level);
        return row < 0 ? 0 : w.Resources.TwoDA(b.Table).GetInt(row, column, 0);
    }

    /// <summary>The level the creature counts as a meldshaper of this class: the class level, half of it for a soulborn, less its negative levels.</summary>
    public static int MeldshaperLevel(World w, Creature c, int cls)
    {
        if (IsFeatClass(cls)) return ShapeFeatMeld(w, c, cls) >= 0 ? Math.Max(0, ShapeFeatLevel(w, c, cls) - ForkPsionics.NegativeLevels(c)) : 0;
        if (BookOf(w, cls) is not { } b) return 0;
        int level = Level(w, c, cls);
        return Math.Max(0, (b.Half ? level / 2 : level) - ForkPsionics.NegativeLevels(c));   // a negative level takes one off
    }

    /// <summary>
    /// How many soulmelds of this class the creature can have shaped: its Constitution score minus 10 or the class's
    /// number for its level, whichever is less (a 4th level incarnate with Constitution 13 shapes three); never below 0.
    /// </summary>
    public static int MaxMelds(World w, Creature c, int cls)
    {
        int table = IsFeatClass(cls) ? (ShapeFeatMeld(w, c, cls) >= 0 ? 1 : 0) : BookOf(w, cls) == null ? 0 : Cell(w, c, cls, "MeldMax");
        if (table <= 0) return 0;
        return Math.Max(0, Math.Min(CreatureRules.AbilityScore(w, c, ConstitutionFor(w, c)) - 10, table));
    }

    /// <summary>The creature's essentia pool, one pool for all its classes: what each gives plus the creature's own (race, feats).</summary>
    public static int EssentiaPool(World w, Creature c)
    {
        int n = c.Locals.Ints.GetValueOrDefault(LocalEssentia);
        foreach (int cls in ClassesOf(w, c)) n += Cell(w, c, cls, "Essentia");
        n += FeatEssentia(w, c) + ForkSoulborn.Temp(w, c) + StackedTemp(c) + SoulSpeedMost(c);
        return Math.Max(0, n);
    }

    /// <summary>Soulmeld capacity by character level (table 2-1): 1 up to level 5, 2 up to 11, 3 up to 17, 4 after.</summary>
    public static int BaseCapacity(Creature c) => c.TotalLevel switch { <= 5 => 1, <= 11 => 2, <= 17 => 3, _ => 4 };

    /// <summary>
    /// The essentia that can go into one soulmeld of this class: the character level's capacity, the creature's own
    /// bonus and what the class adds to its soulmelds (an incarnate's expanded capacity); a soulmeld linked to the
    /// totem chakra gets the totemist's addition too.
    /// </summary>
    public static int Capacity(World w, Creature c, int cls, bool totemLinked = false)
    {
        if (IsFeatClass(cls)) return ShapeFeatMeld(w, c, cls) >= 0 ? BaseCapacity(c) + c.Locals.Ints.GetValueOrDefault(LocalCapacity) : 0;
        if (BookOf(w, cls) == null) return 0;
        int n = BaseCapacity(c) + c.Locals.Ints.GetValueOrDefault(LocalCapacity) + Cell(w, c, cls, "CapMeld");
        if (totemLinked) n += Cell(w, c, cls, "CapTotem");
        return n;
    }

    /// <summary>The meldshaper level of a soulmeld linked to the totem chakra: the class's level plus its addition.</summary>
    public static int TotemMeldshaperLevel(World w, Creature c, int cls) => MeldshaperLevel(w, c, cls) + Cell(w, c, cls, "TotemLevel");

    /// <summary>How many chakra links the class lets the creature have active at once.</summary>
    public static int MaxLinks(World w, Creature c, int cls) => IsFeatClass(cls) ? (LinkableChakras(w, c, cls) != Chakra.None ? 1 : 0) : Cell(w, c, cls, "Links");

    /// <summary>The chakras the class lets the creature link soulmelds to at its level.</summary>
    public static Chakra LinkableChakras(World w, Creature c, int cls)
    {
        // Shape Soulmeld: linked to any chakra the creature can link (its classes' and the feats' opened ones, as the skarn monk's arm), where the soulmeld can be.
        if (IsFeatClass(cls)) return ShapeFeatMeld(w, c, cls) < 0 ? Chakra.None : (ClassesOf(w, c).Aggregate(Chakra.None, (r, k) => r | LinkableChakras(w, c, k)) | FeatChakras(w, c, "OPEN")) & ~Chakra.Totem;
        if (BookOf(w, cls) is not { } b) return Chakra.None;
        int level = Level(w, c, cls);
        if (level <= 0) return Chakra.None;
        int row = Row(w, b, level);
        if (row < 0) return Chakra.None;
        var r = Chakra.None;
        foreach (var name in w.Resources.TwoDA(b.Table).Get(row, "Chakras").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse<Chakra>(name, true, out var k)) r |= k;
        return r | FeatChakras(w, c, "OPEN");
    }

    /// <summary>The save DC of a soulmeld's ability: 10 plus the essentia in it plus the class's ability modifier.</summary>
    public static int SaveDc(World w, Creature c, int cls, int essentia) =>
        IsFeatClass(cls) ? 10 + essentia + CreatureRules.AbilityModifier(w, c, ShapeFeatAbility(w, c, cls)) :
        BookOf(w, cls) is { } b && b.Ability >= 0 ? 10 + essentia + CreatureRules.AbilityModifier(w, c, b.Ability == NwRules.AbilityCon ? ConstitutionFor(w, c) : b.Ability) : 10 + essentia;
}
