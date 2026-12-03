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
        if (!Enabled(w)) return null;
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Class", -1) == cls)
                return new Book(cls, t.Get(row, "Book"), NwRules.AbilityFromLabel(t.Get(row, "Ability")), t.GetInt(row, "Half", 0) != 0, t.GetInt(row, "Aligned", 0) != 0);
        return null;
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
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Level", -1) == level) return row;
        return -1;
    }

    static int Cell(World w, Creature c, int cls, string column)
    {
        if (BookOf(w, cls) is not { } b) return 0;
        int level = CreatureRules.ClassLevel(c, cls);
        if (level <= 0) return 0;
        int row = Row(w, b, level);
        return row < 0 ? 0 : w.Resources.TwoDA(b.Table).GetInt(row, column, 0);
    }

    /// <summary>The level the creature counts as a meldshaper of this class: the class level, half of it for a soulborn, less its negative levels.</summary>
    public static int MeldshaperLevel(World w, Creature c, int cls)
    {
        if (BookOf(w, cls) is not { } b) return 0;
        int level = CreatureRules.ClassLevel(c, cls);
        return Math.Max(0, (b.Half ? level / 2 : level) - ForkPsionics.NegativeLevels(c));   // a negative level takes one off
    }

    /// <summary>
    /// How many soulmelds of this class the creature can have shaped: its Constitution score minus 10 or the class's
    /// number for its level, whichever is less (a 4th level incarnate with Constitution 13 shapes three); never below 0.
    /// </summary>
    public static int MaxMelds(World w, Creature c, int cls)
    {
        if (BookOf(w, cls) == null) return 0;
        int table = Cell(w, c, cls, "MeldMax");
        return Math.Max(0, Math.Min(CreatureRules.AbilityScore(w, c, NwRules.AbilityCon) - 10, table));
    }

    /// <summary>The creature's essentia pool, one pool for all its classes: what each gives plus the creature's own (race, feats).</summary>
    public static int EssentiaPool(World w, Creature c)
    {
        int n = c.Locals.Ints.GetValueOrDefault(LocalEssentia);
        foreach (int cls in ClassesOf(w, c)) n += Cell(w, c, cls, "Essentia");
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
        if (BookOf(w, cls) == null) return 0;
        int n = BaseCapacity(c) + c.Locals.Ints.GetValueOrDefault(LocalCapacity) + Cell(w, c, cls, "CapMeld");
        if (totemLinked) n += Cell(w, c, cls, "CapTotem");
        return n;
    }

    /// <summary>The meldshaper level of a soulmeld linked to the totem chakra: the class's level plus its addition.</summary>
    public static int TotemMeldshaperLevel(World w, Creature c, int cls) => MeldshaperLevel(w, c, cls) + Cell(w, c, cls, "TotemLevel");

    /// <summary>How many chakra links the class lets the creature have active at once.</summary>
    public static int MaxLinks(World w, Creature c, int cls) => Cell(w, c, cls, "Links");

    /// <summary>The chakras the class lets the creature link soulmelds to at its level.</summary>
    public static Chakra LinkableChakras(World w, Creature c, int cls)
    {
        if (BookOf(w, cls) is not { } b) return Chakra.None;
        int level = CreatureRules.ClassLevel(c, cls);
        if (level <= 0) return Chakra.None;
        int row = Row(w, b, level);
        if (row < 0) return Chakra.None;
        var r = Chakra.None;
        foreach (var name in w.Resources.TwoDA(b.Table).Get(row, "Chakras").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse<Chakra>(name, true, out var k)) r |= k;
        return r;
    }

    /// <summary>The save DC of a soulmeld's ability: 10 plus the essentia in it plus the class's ability modifier.</summary>
    public static int SaveDc(World w, Creature c, int cls, int essentia) =>
        BookOf(w, cls) is { } b && b.Ability >= 0 ? 10 + essentia + CreatureRules.AbilityModifier(w, c, b.Ability) : 10 + essentia;
}
