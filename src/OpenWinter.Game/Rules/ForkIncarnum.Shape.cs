using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Shaping soulmelds (Magic of Incarnum p.49-51). A meldshaper rests, then meditates and chooses every soulmeld of the
/// day at once: the ones kept from before stay as they were, the others are unmelded, the new ones shaped. Each soulmeld
/// occupies one chakra; two can't occupy the same. A soulmeld can also be linked to the chakra it occupies (the totem
/// chakra is no place: a totemist links any soulmeld to it); only a link blocks the magic items worn at that body place.
/// What is chosen can't change until the next rest.
/// fork_meld.2da lists the soulmelds, a row each (the row is the soulmeld's number, which is saved, so rows are only
/// ever added): Label, Classes (class numbers separated by '|'), Chakras (the chakras it can occupy, '|'),
/// Align (GOOD, EVIL, LAWFUL, CHAOTIC separated by '|': the descriptors an incarnate's or soulborn's alignment must have).
/// The state is the creature's local ints (<see cref="LocalCount"/> and one set per soulmeld), so a saved game keeps it.
/// </summary>
public static partial class ForkIncarnum
{
    public const string MeldTable = "fork_meld";
    /// <summary>Creature local ints: how many soulmelds are shaped, and (with the slot appended) each one's soulmeld, class, chakra, links and essentia.</summary>
    public const string LocalCount = "OW_INC_N", LocalMeld = "OW_INC_M", LocalClass = "OW_INC_C", LocalChakra = "OW_INC_K",
        LocalLinks = "OW_INC_L", LocalEssentia1 = "OW_INC_E";
    /// <summary>Creature local int: 1 once the day's soulmelds are shaped; a finished rest clears it.</summary>
    public const string LocalShaped = "OW_INC_SHAPED";
    /// <summary>Creature local int: chakras where two soulmelds may sit (the Double Chakra feat).</summary>
    public const string LocalDouble = "OW_INC_DOUBLE";
    public const int MaxSlots = 32;

    /// <summary>The alignment descriptors of a soulmeld, and what an alignment has.</summary>
    [Flags] public enum Descriptor { None = 0, Good = 1, Evil = 2, Lawful = 4, Chaotic = 8, Aligned = 16 }

    public readonly record struct Meld(int Row, string Label, int[] Classes, Chakra Chakras, Descriptor Align);

    /// <summary>One soulmeld shaped: which, for which class, where it sits, where it is linked, the essentia in it.</summary>
    public readonly record struct Shaped(int Meld, int Class, Chakra Chakra, Chakra Links, int Essentia);

    /// <summary>What the meldshaper asks for: the soulmeld, the class it is shaped for, the chakra it sits at and the chakras it is linked to.</summary>
    public readonly record struct ShapeRequest(int Meld, int Class, Chakra Chakra, Chakra Links)
    {
        /// <summary>Expanded Soulmeld Capacity is put on this soulmeld (chosen at each shaping; A12). None chosen in the whole request: the first ones, as many as the feat is owned.</summary>
        public bool Expanded { get; init; }
    }

    /// <summary>Creature local int (prefix, then the soulmeld's row): Expanded Soulmeld Capacity is on that soulmeld until the next shaping.</summary>
    public const string LocalExpandedPrefix = "OW_INC_XP";

    public enum ShapeError
    {
        None, Off, AlreadyShaped, UnknownMeld, WrongClass, Alignment, Duplicate, TooMany, BadChakra, Occupied, LinkChakra, LinkCount,
        LinkTaken, Changed, DualLink, Slots, Expanded,
    }

    /// <summary>The outcome of <see cref="Shape"/>; <see cref="Index"/> is the request that was refused.</summary>
    public readonly record struct ShapeResult(ShapeError Error, int Index)
    {
        public bool Ok => Error == ShapeError.None;
    }

    // ------------------------------------------------------------------ the soulmeld list

    public static Meld? MeldOf(World w, int row)
    {
        var t = w.Resources.TwoDA(MeldTable);
        if (row < 0 || row >= t.RowCount) return null;
        var classes = new List<int>();
        foreach (var s in t.Get(row, "Classes").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(s, out int k)) classes.Add(k);
        var align = Descriptor.None;
        foreach (var s in t.Get(row, "Align").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse<Descriptor>(s, true, out var d)) align |= d;
        return new Meld(row, t.Get(row, "Label"), classes.ToArray(), ParseChakras(t.Get(row, "Chakras")), align);
    }

    static Chakra ParseChakras(string text)
    {
        var r = Chakra.None;
        foreach (var name in text.Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse<Chakra>(name, true, out var k)) r |= k;
        return r;
    }

    /// <summary>What the creature may shape for this class (or Shape Soulmeld's place): the class's list, or the feat's one soulmeld.</summary>
    public static IEnumerable<Meld> ShapeableMelds(World w, Creature c, int cls)
    {
        if (!IsFeatClass(cls)) return MeldsOf(w, cls);
        return MeldOf(w, ShapeFeatMeld(w, c, cls)) is { } m ? [m] : [];
    }

    /// <summary>The soulmelds of the class's list, in the list's order.</summary>
    public static IEnumerable<Meld> MeldsOf(World w, int cls)
    {
        var t = w.Resources.TwoDA(MeldTable);
        for (int row = 0; row < t.RowCount; row++)
            if (MeldOf(w, row) is { } m && m.Classes.Contains(cls)) yield return m;
    }

    /// <summary>What the creature's alignment has to match a soulmeld's descriptors (good and evil from 70 and 30, as the game counts them).</summary>
    public static Descriptor AlignmentOf(Creature c)
    {
        var d = Descriptor.None;
        if (c.GoodEvil >= 70) d |= Descriptor.Good;
        if (c.GoodEvil <= 30) d |= Descriptor.Evil;
        if (c.LawfulChaotic >= 70) d |= Descriptor.Lawful;
        if (c.LawfulChaotic <= 30) d |= Descriptor.Chaotic;
        return d;
    }

    /// <summary>Whether the class lets the creature shape the soulmeld: on its list, and for an incarnate or a soulborn, with descriptors its alignment has.</summary>
    public static bool MayShape(World w, Creature c, int cls, Meld m) =>
        IsFeatClass(cls) ? ShapeFeatMeld(w, c, cls) == m.Row :
        BookOf(w, cls) is { } b && m.Classes.Contains(cls) && (!b.Aligned || (m.Align & ~AlignmentOf(c) & ~Descriptor.Aligned & ~(Owned(w, c, "ACOLYTE") > 0 ? Descriptor.Evil : 0)) == Descriptor.None);

    // ------------------------------------------------------------------ the state

    /// <summary>The soulmelds the creature has shaped.</summary>
    public static List<Shaped> ShapedMelds(Creature c)
    {
        var list = new List<Shaped>();
        int n = Math.Min(MaxSlots, c.Locals.Ints.GetValueOrDefault(LocalCount));
        for (int i = 0; i < n; i++)
            list.Add(new Shaped(c.Locals.Ints.GetValueOrDefault(LocalMeld + i), c.Locals.Ints.GetValueOrDefault(LocalClass + i),
                (Chakra)c.Locals.Ints.GetValueOrDefault(LocalChakra + i), (Chakra)c.Locals.Ints.GetValueOrDefault(LocalLinks + i),
                c.Locals.Ints.GetValueOrDefault(LocalEssentia1 + i)));
        return list;
    }

    internal static void Store(Creature c, IReadOnlyList<Shaped> melds)
    {
        int old = c.Locals.Ints.GetValueOrDefault(LocalCount);
        for (int i = 0; i < Math.Max(old, MaxSlots); i++)
            foreach (var p in (ReadOnlySpan<string>)[LocalMeld, LocalClass, LocalChakra, LocalLinks, LocalEssentia1])
                c.Locals.Ints.Remove(p + i);
        if (melds.Count == 0) { c.Locals.Ints.Remove(LocalCount); return; }
        c.Locals.Ints[LocalCount] = melds.Count;
        for (int i = 0; i < melds.Count; i++)
        {
            c.Locals.Ints[LocalMeld + i] = melds[i].Meld;
            c.Locals.Ints[LocalClass + i] = melds[i].Class;
            c.Locals.Ints[LocalChakra + i] = (int)melds[i].Chakra;
            if (melds[i].Links != Chakra.None) c.Locals.Ints[LocalLinks + i] = (int)melds[i].Links;
            if (melds[i].Essentia > 0) c.Locals.Ints[LocalEssentia1 + i] = melds[i].Essentia;
        }
    }

    /// <summary>The variables of the shaped soulmelds that go with the character into another module (the rest of its locals do not).</summary>
    public static List<GffStruct> Carried(Creature c)
    {
        var list = new List<GffStruct>();
        foreach (var (name, value) in c.Locals.Ints)
            if (value != 0 && name.StartsWith("OW_INC_", StringComparison.Ordinal) && name != LocalEssentia && name != LocalCapacity)
                list.Add(new GffStruct(0).SetString("Name", name).SetDWord("Type", 1).SetInt("Value", value));
        return list;
    }

    /// <summary>The creature may shape now: it has not yet today (a new character has not, and a finished rest clears it).</summary>
    public static bool CanShape(World w, Creature c) => Enabled(w) && c.Locals.Ints.GetValueOrDefault(LocalShaped) == 0;

    /// <summary>A rest has finished: the creature may shape its soulmelds again (RestAction calls it). A soulmeld stays until it is unmelded.</summary>
    public static void Rested(World w, Creature c)
    {
        if (!Enabled(w)) return;
        c.Locals.Ints.Remove(LocalShaped);
        AbilitiesRested(c);
        ActsRested(c);
        foreach (var key in c.Locals.Ints.Keys.Where(x => x.StartsWith(FeatLockPrefix, StringComparison.Ordinal)).ToList()) c.Locals.Ints.Remove(key);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag.StartsWith(TempHpTag, StringComparison.Ordinal), includeHidden: true);
        Heal(w, c, 1);                                                                 // a night's rest heals one point of essentia damage
    }

    /// <summary>The chakras something is linked to, over all the creature's soulmelds (not the totem chakra).</summary>
    public static Chakra LinkedBody(Creature c)
    {
        var r = Chakra.None;
        foreach (var m in ShapedMelds(c)) r |= m.Links;
        return r & ~Chakra.Totem;
    }

    static int Count(Chakra c) => System.Numerics.BitOperations.PopCount((uint)c);

    // ------------------------------------------------------------------ shaping

    /// <summary>
    /// Checks a choice of soulmelds against the rules without shaping them. The choice is the whole set the creature
    /// will have: a soulmeld it already has must come back as it was (same class, chakra and links), the others are
    /// unmelded.
    /// </summary>
    public static ShapeResult Check(World w, Creature c, IReadOnlyList<ShapeRequest> request)
    {
        if (!Enabled(w)) return new(ShapeError.Off, -1);
        if (c.Locals.Ints.GetValueOrDefault(LocalShaped) != 0) return new(ShapeError.AlreadyShaped, -1);
        if (request.Count > MaxSlots) return new(ShapeError.Slots, -1);
        if (request.Count > TotalMelds(w, c)) return new(ShapeError.TooMany, TotalMelds(w, c));
        var have = ShapedMelds(c);
        var seen = new HashSet<int>();
        var perClass = new Dictionary<int, int>();
        var linksPerClass = new Dictionary<int, int>();
        var seats = new Dictionary<Chakra, int>();     // body chakras occupied and linked: how many soulmelds each
        var linked = new Dictionary<Chakra, int>();
        Chakra doubled = (Chakra)c.Locals.Ints.GetValueOrDefault(LocalDouble) | FeatChakras(w, c, "DOUBLE");
        for (int i = 0; i < request.Count; i++)
        {
            var r = request[i];
            if (MeldOf(w, r.Meld) is not { } m) return new(ShapeError.UnknownMeld, i);
            if (IsFeatClass(r.Class) ? ShapeFeatMeld(w, c, r.Class) != r.Meld
                : BookOf(w, r.Class) == null || CreatureRules.ClassLevel(c, r.Class) <= 0 || !m.Classes.Contains(r.Class)) return new(ShapeError.WrongClass, i);
            if (!MayShape(w, c, r.Class, m)) return new(ShapeError.Alignment, i);
            if (!seen.Add(r.Meld)) return new(ShapeError.Duplicate, i);
            perClass[r.Class] = perClass.GetValueOrDefault(r.Class) + 1;
            if (perClass[r.Class] > MaxMelds(w, c, r.Class)) return new(ShapeError.TooMany, i);
            // One body chakra, one the soulmeld can sit at.
            if (Count(r.Chakra) != 1 || (r.Chakra & Chakra.Totem) != 0 || (m.Chakras & r.Chakra) == 0) return new(ShapeError.BadChakra, i);
            seats[r.Chakra] = seats.GetValueOrDefault(r.Chakra) + 1;
            if (seats[r.Chakra] > ((doubled & r.Chakra) != 0 ? 2 : 1)) return new(ShapeError.Occupied, i);
            // Links: its own chakra and the totem chakra, nothing else; each chakra the class can link, once for all its soulmelds.
            if ((r.Links & ~(r.Chakra | Chakra.Totem)) != 0 || (r.Links & ~LinkableChakras(w, c, r.Class)) != 0) return new(ShapeError.LinkChakra, i);
            if (r.Links.HasFlag(Chakra.Totem) && r.Links != Chakra.Totem && Cell(w, c, r.Class, "Dual") == 0) return new(ShapeError.DualLink, i);
            linksPerClass[r.Class] = linksPerClass.GetValueOrDefault(r.Class) + Count(r.Links);
            if (linksPerClass[r.Class] > MaxLinks(w, c, r.Class)) return new(ShapeError.LinkCount, i);
            foreach (var k in AllChakras)
            {
                if ((r.Links & k) == 0) continue;
                linked[k] = linked.GetValueOrDefault(k) + 1;
                if (linked[k] > ((doubled & k) != 0 && k != Chakra.Totem ? 2 : 1)) return new(ShapeError.LinkTaken, i);
            }
            // What was chosen before stays chosen until the soulmeld is unmelded.
            var was = have.FindIndex(h => h.Meld == r.Meld);
            if (was >= 0 && (have[was].Class != r.Class || have[was].Chakra != r.Chakra || have[was].Links != r.Links)) return new(ShapeError.Changed, i);
            // Expanded Soulmeld Capacity: one soulmeld for each time the feat is owned (Magic of Incarnum, chapter 3).
            if (r.Expanded && request.Take(i + 1).Count(x => x.Expanded) > Owned(w, c, "EXPANDED")) return new(ShapeError.Expanded, i);
        }
        return new(ShapeError.None, -1);
    }

    static readonly Chakra[] AllChakras = Enum.GetValues<Chakra>().Where(k => k != Chakra.None).ToArray();

    /// <summary>
    /// Shapes the creature's soulmelds as asked: unmelds those left out, keeps (with their essentia) those kept, shapes the rest,
    /// and links them. Refused, it changes nothing. A creature can do it once between rests.
    /// </summary>
    public static ShapeResult Shape(World w, Creature c, IReadOnlyList<ShapeRequest> request)
    {
        var result = Check(w, c, request);
        if (!result.Ok) return result;
        var have = ShapedMelds(c);
        var now = new List<Shaped>();
        foreach (var r in request)
        {
            var was = have.FindIndex(h => h.Meld == r.Meld);
            now.Add(new Shaped(r.Meld, r.Class, r.Chakra, r.Links, was >= 0 ? have[was].Essentia : 0));
        }
        // Expanded Soulmeld Capacity is chosen anew at each shaping (a soulmeld kept may lose it); what is invested stays as far as it holds.
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(LocalExpandedPrefix, StringComparison.Ordinal)).ToList()) c.Locals.Ints.Remove(key);
        foreach (var r in request) if (r.Expanded) c.Locals.Ints[LocalExpandedPrefix + r.Meld] = 1;
        for (int i = 0; i < now.Count; i++) now[i] = now[i] with { Essentia = Math.Min(now[i].Essentia, CapacityIn(w, c, now[i], now)) };
        Store(c, now);
        c.Locals.Ints[LocalShaped] = 1;
        w.System<ForkIncarnumLinks>().Reconcile(c);
        w.MarkChanged(c);
        return result;
    }

    /// <summary>
    /// A hand at the soulmeld's chakra for the items: the inventory slot and (where two chakras share a slot) the base item
    /// of what its link blocks, from fork_inc_chakra.2da (Chakra, Slot, Base). -1: nothing.
    /// </summary>
    public static (int Slot, int BaseItem) PlaceOf(World w, Chakra chakra)
    {
        var t = w.Resources.TwoDA("fork_inc_chakra");
        for (int row = 0; row < t.RowCount; row++)
            if (string.Equals(t.Get(row, "Chakra"), chakra.ToString(), StringComparison.OrdinalIgnoreCase))
                return (t.GetInt(row, "Slot", -1), t.GetInt(row, "Base", -1));
        return (-1, -1);
    }
}
