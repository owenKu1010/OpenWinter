using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Grafts: living parts set for good into a body (a fork addition; Lords of Madness p.208-216 and the Graft Flesh
/// feat, Libris Mortis p.70, Fiend Folio p.207; the body places, the limit of five and the hit points given up are
/// Magic of Eberron p.127 and Races of the Dragon ch.8). Both rule sets: the tables decide.
/// <para>
/// fork_graft.2da, a row a graft: Label, Type (a fork_grafttype.2da Label), Slot (free text such as HEAD, SKIN, FLESH,
/// LEGS, ARMS; two grafts with the same Slot never share a body; empty: no place taken), Price (gold, the market
/// price), XP (what its making costs; empty: Price / 25), HP (hit points the bearer gives up while it is worn: not
/// damage, never healed), Feats (feat rows it gives, comma separated), Script (run on the bearer as it goes in and
/// as it comes out, OW_GRAFT_EVENT 1 or 2 and OW_GRAFT_ROW on the bearer) and RaceReq (the bearer's race, kin counted).
/// </para>
/// <para>
/// fork_grafttype.2da, a row a kind: Label, Feat (the Graft Flesh feat of that kind), CreatorRace (the maker's race;
/// empty: any), Limit (how many grafts of the kind a body carries; 0: any number) and Exclusive (1: a body with one
/// carries no graft of another kind). A maker knows a kind by its feat and race, or by the int local
/// OW_GRAFT_KNOW_&lt;Label&gt; or the optional column KnowFeat (a feat row), which ask no race (the fleshwarper's graft mastery).
/// </para>
/// <para>
/// Making (<see cref="Begin"/>): half the price in gold and the XP are paid as the work starts; it takes a day of
/// eight hours' work a 1,000 gp of price (DMG ch.7), or an hour for a maker with enough levels in a class whose
/// classes.2da ForkGraftFast gives the level. The XP comes first from the maker's graft pool (fork_graftpool.2da:
/// Class, Level, XP; the highest row reached in each class, filled again and the rest lost whenever those class
/// levels change), all of it for a graft on oneself and half at most for one on another; the rest is the maker's
/// own and never costs a level. A fork_grafttype.2da row with OneDay 1 asks a single day whatever the price and the
/// XP only as the graft goes in; IdleDays (7 in Magic of Eberron) is how long an unfinished graft of the kind
/// lives without work: after it the work and what was paid are lost.
/// </para>
/// <para>
/// The work is done in sittings (<see cref="Resume"/>; <see cref="Begin"/> starts the first): an action in the
/// maker's queue, eight game hours long (one for the fast maker), with the body at hand. Another order, a fight or
/// the body walking off breaks the sitting and its hours count for nothing; nothing paid is lost and the days need
/// not follow each other, but an ordinary maker sits once in 24 hours. fork_graft.2da Spells (spell rows, comma
/// separated) are the spells the maker must have ready at each sitting: one casting of each is used up. What is
/// left is kept on the maker (OW_GRAFT_JOB, OW_GRAFT_JOB_ON, OW_GRAFT_JOB_LEFT ...) and so is saved; a sitting under
/// way is not. <see cref="Work"/> tells the hours left, <see cref="Skip"/> passes the time, <see cref="Cancel"/>
/// drops the work with what was paid. Taking one out (<see cref="BeginRemoval"/>) is one sitting of eight hours.
/// </para>
/// <para>
/// A kind with Reuse (dice, "4d6") leaves a graft taken out by such work as a spare on the surgeon
/// (OW_GRAFT_SPARE_&lt;row&gt;) for 24 hours: setting it into another body then costs nothing but one sitting, and the
/// new bearer takes that much Constitution damage. A kind with WitherDays (dice, "1d4+1") lets its grafts into a
/// body that does not suit them (the graft's RaceReq, the kind's NotRaces and Host, the body's OW_GRAFT_UNFIT):
/// they drop off after that many days (OW_GRAFT_WITHER_&lt;row&gt;). Without WitherDays such a body is refused.
/// A kind with Lab 1 is made and taken out only in an area carrying the int local OW_GRAFT_LAB (a quiet, fitted place).
/// </para>
/// A body's grafts are the string local OW_GRAFTS (rows, comma separated) and the feats each brought OW_GRAFT_FEATS_&lt;row&gt;.
/// OW_ON_GRAFT is raised on the bearer as one goes in or comes out (GRAFT, EVENT 1 or 2, MAKER, WITHERED), and on
/// the maker when a sitting is broken (EVENT 3) or an unfinished graft dies (EVENT 4).
/// </summary>
public static class ForkGraft
{
    public const string Table = "fork_graft", TypeTable = "fork_grafttype", PoolTable = "fork_graftpool";
    public const string ListLocal = "OW_GRAFTS", FeatsLocal = "OW_GRAFT_FEATS_", KnowLocal = "OW_GRAFT_KNOW_";
    public const string PoolLocal = "OW_GRAFT_XP", PoolStampLocal = "OW_GRAFT_XP_LEVELS";
    public const string JobLocal = "OW_GRAFT_JOB", JobOnLocal = "OW_GRAFT_JOB_ON", JobDueLocal = "OW_GRAFT_JOB_DUE";
    public const string EventLocal = "OW_GRAFT_EVENT", RowLocal = "OW_GRAFT_ROW", Event = "OW_ON_GRAFT";
    public const string JobLeftLocal = "OW_GRAFT_JOB_LEFT", JobNextLocal = "OW_GRAFT_JOB_NEXT", JobIdleLocal = "OW_GRAFT_JOB_IDLE";
    public const string JobXpLocal = "OW_GRAFT_JOB_XP", JobSpareLocal = "OW_GRAFT_JOB_SPARE";
    public const string SpareLocal = "OW_GRAFT_SPARE_", WitherLocal = "OW_GRAFT_WITHER_", WitheringLocal = "OW_GRAFT_WITHERING";
    public const string HostLocal = "OW_GRAFT_HOST_", UnfitLocal = "OW_GRAFT_UNFIT", LabLocal = "OW_GRAFT_LAB";
    public const int In = 1, Out = 2, Broken = 3, Died = 4;
    public const int Ok = 1, NoSuch = 0, UnknownKind = -1, MakerRace = -2, BearerRace = -3, SlotTaken = -4, LimitReached = -5,
        OtherKind = -6, NoGold = -7, NoXp = -8, Busy = -9, TooFar = -10, HasIt = -11, NotWorn = -12, NoSpell = -13,
        TooSoon = -14, Fighting = -15, NoPlace = -16;
    public const int RemovalHours = 8, SittingHours = 8, SpareHours = 24;
    /// <summary>Tests set the dice (the size in, the roll out).</summary>
    public static Func<int, int>? Die;
    const float ReachMetres = 3f;

    static OpenWinter.Aurora.Formats.TwoDA Grafts(World w) => w.Resources.TwoDA(Table);
    static OpenWinter.Aurora.Formats.TwoDA Kinds(World w) => w.Resources.TwoDA(TypeTable);

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string column) =>
        t.Get(row, column).Trim() is { Length: > 0 } s and not "****" ? s : "";

    public static bool Valid(World w, int graft) => graft >= 0 && graft < Grafts(w).RowCount && Cell(Grafts(w), graft, "Label").Length > 0;

    /// <summary>The fork_graft.2da row with that Label, or -1.</summary>
    public static int Find(World w, string label)
    {
        var t = Grafts(w);
        for (int i = 0; i < t.RowCount; i++)
            if (Cell(t, i, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The fork_grafttype.2da row of the graft's kind, or -1 for a graft of no kind.</summary>
    public static int Kind(World w, int graft)
    {
        string type = Cell(Grafts(w), graft, "Type");
        var k = Kinds(w);
        for (int i = 0; type.Length > 0 && i < k.RowCount; i++)
            if (Cell(k, i, "Label").Equals(type, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    // ---- What a body carries -----------------------------------------------------

    public static List<int> List(GameObject c) =>
        c.Locals.Strings.TryGetValue(ListLocal, out var s) && s.Length > 0
            ? s.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out int v) ? v : -1).Where(v => v >= 0).ToList()
            : new List<int>();

    static void Store(GameObject c, List<int> rows)
    {
        if (rows.Count == 0) c.Locals.Strings.Remove(ListLocal); else c.Locals.Strings[ListLocal] = string.Join(",", rows);
        c.Locals.Touch(ListLocal);
    }

    public static bool Has(GameObject c, int graft) => List(c).Contains(graft);

    /// <summary>The graft in that place of the body, or -1.</summary>
    public static int InSlot(World w, GameObject c, string slot)
    {
        if (slot.Length == 0) return -1;
        foreach (int g in List(c))
            if (Valid(w, g) && Cell(Grafts(w), g, "Slot").Equals(slot, StringComparison.OrdinalIgnoreCase)) return g;
        return -1;
    }

    /// <summary>The hit points the body gives up to its grafts.</summary>
    public static int HitPointCost(World w, Creature c)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal)) return 0;
        if (c.Locals.Ints.ContainsKey(WitheringLocal) && Withered(w, c).Count > 0)
        {
            uint id = c.Id;
            w.After(0, () => { if (w.Get<Creature>(id) is { } b) Wither(w, b); }, persist: false);
        }
        int cost = 0;
        foreach (int g in List(c)) if (Valid(w, g)) cost += Math.Max(0, Grafts(w).GetInt(g, "HP", 0));
        return cost;
    }

    static string WitherDice(World w, int graft) => Kind(w, graft) is >= 0 and var k ? Cell(Kinds(w), k, "WitherDays") : "";

    /// <summary>
    /// Whether the body is one the graft is meant for: the graft's RaceReq, its kind's NotRaces (races that never
    /// suit, comma separated) and Host (1: only a body with the int local OW_GRAFT_HOST_&lt;Label&gt;), and the body's own
    /// OW_GRAFT_UNFIT (a body no graft suits: the module says which, an incorporeal one for instance).
    /// </summary>
    public static bool Suits(World w, Creature bearer, int graft)
    {
        if (!Valid(w, graft)) return false;
        int race = Grafts(w).GetInt(graft, "RaceReq", -1);
        if (race >= 0 && !bearer.IsRace(race)) return false;
        int kind = Kind(w, graft);
        if (kind < 0) return true;
        var k = Kinds(w);
        if (bearer.Locals.Ints.GetValueOrDefault(UnfitLocal) != 0 && (Cell(k, kind, "NotRaces").Length > 0 || k.GetInt(kind, "Host", 0) != 0)) return false;
        foreach (string r in Cell(k, kind, "NotRaces").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(r.Trim(), out int not) && bearer.IsRace(not)) return false;
        return k.GetInt(kind, "Host", 0) == 0 || bearer.Locals.Ints.GetValueOrDefault(HostLocal + Cell(k, kind, "Label").ToUpperInvariant()) != 0;
    }

    /// <summary>Rolls "2d4", "1d4+1" or a plain number; 0 for an empty cell.</summary>
    public static int Roll(string dice)
    {
        dice = dice.Trim().ToLowerInvariant();
        if (dice.Length == 0) return 0;
        int plus = 0, at = dice.IndexOfAny(new[] { '+', '-' }, 1);
        if (at > 0) { int.TryParse(dice[at..], out plus); dice = dice[..at]; }
        int d = dice.IndexOf('d');
        if (d < 0) return int.TryParse(dice, out int flat) ? flat + plus : plus;
        int count = d == 0 ? 1 : int.TryParse(dice[..d], out int n) ? n : 0;
        if (!int.TryParse(dice[(d + 1)..], out int size) || size <= 0) return plus;
        int total = plus;
        for (int i = 0; i < count; i++) total += Die?.Invoke(size) ?? Random.Shared.Next(1, size + 1);
        return total;
    }

    /// <summary>Why the body cannot take the graft (a code below 1), or <see cref="Ok"/>.</summary>
    public static int Fits(World w, Creature bearer, int graft)
    {
        if (!Valid(w, graft)) return NoSuch;
        var t = Grafts(w);
        var worn = List(bearer);
        if (worn.Contains(graft)) return HasIt;
        if (!Suits(w, bearer, graft) && WitherDice(w, graft).Length == 0) return BearerRace;
        if (InSlot(w, bearer, Cell(t, graft, "Slot")) >= 0) return SlotTaken;
        int kind = Kind(w, graft);
        bool exclusive = kind >= 0 && Kinds(w).GetInt(kind, "Exclusive", 0) != 0;
        int same = 0;
        foreach (int g in worn)
        {
            if (!Valid(w, g)) continue;
            int other = Kind(w, g);
            if (other == kind) { same++; continue; }
            if (exclusive || other >= 0 && Kinds(w).GetInt(other, "Exclusive", 0) != 0) return OtherKind;
        }
        int limit = kind >= 0 ? Kinds(w).GetInt(kind, "Limit", 0) : 0;
        return limit > 0 && same >= limit ? LimitReached : Ok;
    }

    /// <summary>Sets the graft into the body at once, with nothing paid (a creature made with it, a reward, the end of the work).</summary>
    /// <param name="force">Whatever the place, the limit and the race say.</param>
    public static int Install(World w, Creature bearer, int graft, GameObject? maker = null, bool force = false)
    {
        int fits = Fits(w, bearer, graft);
        if (fits != Ok && (!force || fits is NoSuch or HasIt)) return fits;
        var worn = List(bearer);
        worn.Add(graft);
        Store(bearer, worn);
        var given = new List<int>();
        foreach (string f in Cell(Grafts(w), graft, "Feats").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(f.Trim(), out int feat) && feat >= 0 && !bearer.Feats.Contains(feat)) { bearer.Feats.Add(feat); given.Add(feat); }
        if (given.Count > 0) bearer.Locals.Strings[FeatsLocal + graft] = string.Join(",", given);
        if (!Suits(w, bearer, graft) && Roll(WitherDice(w, graft)) is > 0 and var days) SetWither(w, bearer, graft, days * 24);
        Changed(w, bearer, graft, In, maker);
        return Ok;
    }

    /// <summary>Takes the graft out at once: its feats and its price in hit points go with it.</summary>
    public static int Remove(World w, Creature bearer, int graft, GameObject? maker = null, bool withered = false)
    {
        var worn = List(bearer);
        if (!worn.Remove(graft)) return NotWorn;
        Store(bearer, worn);
        if (bearer.Locals.Strings.Remove(WitherLocal + graft)) CountWithering(bearer);
        if (bearer.Locals.Strings.Remove(FeatsLocal + graft, out var feats))
            foreach (string f in feats.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(f, out int feat)) bearer.Feats.Remove(feat);
        Changed(w, bearer, graft, Out, maker, withered);
        return Ok;
    }

    // ---- Withering -----------------------------------------------------------------

    static void CountWithering(Creature c)
    {
        int n = c.Locals.Strings.Keys.Count(k => k.StartsWith(WitherLocal, StringComparison.Ordinal));
        if (n == 0) c.Locals.Ints.Remove(WitheringLocal); else c.Locals.Ints[WitheringLocal] = n;
    }

    /// <summary>The worn graft drops off after that many game hours; 0 or less: it stays after all.</summary>
    public static bool SetWither(World w, Creature bearer, int graft, int hours)
    {
        if (!Has(bearer, graft)) return false;
        if (hours <= 0) bearer.Locals.Strings.Remove(WitherLocal + graft);
        else
        {
            bearer.Locals.Strings[WitherLocal + graft] = (w.Clock.TotalMs + hours * w.Clock.HourMs).ToString();
            uint id = bearer.Id;
            w.After(hours * w.Clock.HourMs / 1000.0 + 0.05, () => { if (w.Get<Creature>(id) is { } b) Wither(w, b); }, persist: false);
        }
        CountWithering(bearer);
        return true;
    }

    /// <summary>The game hours before the worn graft drops off (rounded up); 0: it is not withering.</summary>
    public static int WitherLeft(World w, Creature bearer, int graft) =>
        Stamp(bearer, WitherLocal + graft) is > 0 and var due ? (int)Math.Max(1, (due - w.Clock.TotalMs + w.Clock.HourMs - 1) / w.Clock.HourMs) : 0;

    static List<int> Withered(World w, Creature c) =>
        List(c).Where(g => Stamp(c, WitherLocal + g) is > 0 and var due && due <= w.Clock.TotalMs).ToList();

    /// <summary>Drops the grafts whose time is up (OW_ON_GRAFT with WITHERED 1); how many went.</summary>
    public static int Wither(World w, Creature c)
    {
        var gone = Withered(w, c);
        foreach (int g in gone) Remove(w, c, g, null, withered: true);
        return gone.Count;
    }

    static long Stamp(GameObject c, string local) => c.Locals.Strings.TryGetValue(local, out var s) && long.TryParse(s, out long v) ? v : 0;

    static void Changed(World w, Creature bearer, int graft, int what, GameObject? maker, bool withered = false)
    {
        CreatureRules.SyncHitPoints(w, bearer);
        if (Valid(w, graft) && Cell(Grafts(w), graft, "Script") is { Length: > 0 } script)
        {
            bearer.Locals.Ints[EventLocal] = what;
            bearer.Locals.Ints[RowLocal] = graft;
            w.Scripts?.Run(script, bearer.Id, new EventContext());
            bearer.Locals.Ints.Remove(EventLocal);
            bearer.Locals.Ints.Remove(RowLocal);
        }
        NwnxEvent.Begin(w, Event, bearer)?.Add("GRAFT", graft).Add("EVENT", what).Add("MAKER", maker).Add("WITHERED", withered ? 1 : 0).Fire();
    }

    // ---- Who can make what -------------------------------------------------------

    /// <summary>
    /// 接口 334: whether the creature has anything to do at a graft panel as a maker: it knows at least one kind
    /// (<see cref="Knows"/> above 0) or holds a spare still good (<see cref="Spare"/>).
    /// </summary>
    public static bool CanMakeAny(World w, Creature c)
    {
        var k = Kinds(w);
        for (int kind = 0; kind < k.RowCount; kind++)
            if (Knows(w, c, kind) > 0) return true;
        foreach (var name in c.Locals.Strings.Keys.Where(n => n.StartsWith(SpareLocal, StringComparison.Ordinal)).ToList())
            if (int.TryParse(name.AsSpan(SpareLocal.Length), out int graft) && Spare(w, c, graft) > 0) return true;
        return false;
    }

    /// <summary>How the maker knows the kind: 0 not at all, 1 by its feat (and race), 2 by OW_GRAFT_KNOW_&lt;Label&gt; (no race asked), 3 a graft of no kind.</summary>
    public static int Knows(World w, Creature maker, int kind)
    {
        if (kind < 0) return 3;
        var k = Kinds(w);
        if (maker.Locals.Ints.GetValueOrDefault(KnowLocal + Cell(k, kind, "Label").ToUpperInvariant()) != 0) return 2;
        if (k.GetInt(kind, "KnowFeat", -1) is >= 0 and var knowFeat && CreatureRules.HasFeat(w, maker, knowFeat, ignoreUses: true)) return 2;   // request 456 (48): the fleshwarper's graft mastery feats, no race asked
        int feat = k.GetInt(kind, "Feat", -1);
        if (feat < 0 || !CreatureRules.HasFeat(w, maker, feat, ignoreUses: true)) return 0;
        int race = k.GetInt(kind, "CreatorRace", -1);
        return race >= 0 && !maker.IsRace(race) ? -1 : 1;
    }

    // ---- The graft pool ----------------------------------------------------------

    static (int Xp, int Levels) PoolFull(World w, Creature c)
    {
        var t = w.Resources.TwoDA(PoolTable);
        int xp = 0, levels = 0;
        foreach (var k in c.Classes)
        {
            if (k.Level <= 0) continue;
            int best = -1, at = 0;
            for (int i = 0; i < t.RowCount; i++)
            {
                if (t.GetInt(i, "Class", -1) != k.Class) continue;
                int lvl = t.GetInt(i, "Level", 1);
                if (lvl <= k.Level && lvl >= at) { at = lvl; best = t.GetInt(i, "XP", 0); }
            }
            if (best < 0) continue;
            xp += best;
            levels += k.Level * 1000 + k.Class;
        }
        return (xp, levels);
    }

    /// <summary>The XP left in the maker's graft pool: filled again, the rest lost, whenever the levels that give it change.</summary>
    public static int Pool(World w, Creature c)
    {
        var (full, levels) = PoolFull(w, c);
        if (levels == 0) { c.Locals.Ints.Remove(PoolLocal); c.Locals.Ints.Remove(PoolStampLocal); return 0; }
        if (c.Locals.Ints.GetValueOrDefault(PoolStampLocal) != levels)
        {
            c.Locals.Ints[PoolStampLocal] = levels;
            c.Locals.Ints[PoolLocal] = full;
        }
        return Math.Max(0, c.Locals.Ints.GetValueOrDefault(PoolLocal));
    }

    public static void SetPool(World w, Creature c, int xp)
    {
        if (Pool(w, c) == 0 && PoolFull(w, c).Levels == 0) return;
        c.Locals.Ints[PoolLocal] = Math.Max(0, xp);
    }

    // ---- Making ------------------------------------------------------------------

    /// <summary>The level a class makes grafts in hours from (classes.2da ForkGraftFast), reached by the maker.</summary>
    public static bool Fast(World w, Creature maker)
    {
        var classes = w.Resources.TwoDA("classes");
        return maker.Classes.Any(k => classes.GetInt(k.Class, "ForkGraftFast", 0) is > 0 and var need && k.Level >= need);
    }

    static bool KindFlag(World w, int graft, string column) => Kind(w, graft) is >= 0 and var k && Kinds(w).GetInt(k, column, 0) != 0;

    /// <summary>The game hours left for the spare of that graft the surgeon keeps (rounded up); 0: none.</summary>
    public static int Spare(World w, Creature surgeon, int graft)
    {
        long due = Stamp(surgeon, SpareLocal + graft);
        if (due <= 0) return 0;
        if (due <= w.Clock.TotalMs) { surgeon.Locals.Strings.Remove(SpareLocal + graft); return 0; }
        return (int)((due - w.Clock.TotalMs + w.Clock.HourMs - 1) / w.Clock.HourMs);
    }

    /// <summary>Gives the creature a spare of the graft good for that many game hours (0 or less: takes it away).</summary>
    public static void SetSpare(World w, Creature surgeon, int graft, int hours)
    {
        if (hours <= 0 || !Valid(w, graft)) surgeon.Locals.Strings.Remove(SpareLocal + graft);
        else surgeon.Locals.Strings[SpareLocal + graft] = (w.Clock.TotalMs + hours * w.Clock.HourMs).ToString();
    }

    /// <summary>
    /// What making the graft costs that maker: gold, XP in all, the part of it the pool pays, and the game hours of
    /// work (an ordinary maker does eight in a day). A spare at hand costs one sitting and nothing else.
    /// </summary>
    public static (int Gold, int Xp, int FromPool, int Hours) Cost(World w, Creature maker, Creature bearer, int graft)
    {
        var cost = FullCost(w, maker, bearer, graft);
        return ItemCrafting.Free(maker) ? (0, 0, 0, cost.Hours) : cost;   // request 687 M
    }

    static (int Gold, int Xp, int FromPool, int Hours) FullCost(World w, Creature maker, Creature bearer, int graft)
    {
        if (!Valid(w, graft)) return default;
        bool fast = Fast(w, maker);
        if (Spare(w, maker, graft) > 0) return (0, 0, 0, fast ? 1 : SittingHours);
        var t = Grafts(w);
        int price = Math.Max(0, t.GetInt(graft, "Price", 0));
        int xp = Cell(t, graft, "XP").Length > 0 ? Math.Max(0, t.GetInt(graft, "XP", 0)) : price / 25;
        int pool = Pool(w, maker);
        int fromPool = Math.Min(pool, maker == bearer ? xp : xp / 2);
        int units = KindFlag(w, graft, "OneDay") ? 1 : Math.Max(1, (price + 999) / 1000);
        return (price / 2, xp, fromPool, fast ? units : units * SittingHours);
    }

    static IEnumerable<int> Spells(World w, int graft) =>
        Cell(Grafts(w), graft, "Spells").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out int v) ? v : -1).Where(v => v >= 0);

    static OpenWinter.Game.Spells.SpellSlot? Ready(World w, Creature maker, int spell)
    {
        foreach (var k in maker.Classes)
            if (OpenWinter.Game.Spells.SpellSlots.Find(w, maker, spell, OpenWinter.Game.Spells.SpellSlots.MetaAny, k.Class, 0, false, anyMetaInClass: true) is { } slot) return slot;
        return null;
    }

    /// <summary>The first spell the graft's making asks that the maker has not ready, or -1.</summary>
    public static int MissingSpell(World w, Creature maker, int graft)
    {
        foreach (int spell in Spells(w, graft)) if (Ready(w, maker, spell) == null) return spell;
        return -1;
    }

    /// <summary>Why the maker cannot start that graft on that body (a code below 1), or <see cref="Ok"/>.</summary>
    public static int Refusal(World w, Creature maker, Creature bearer, int graft)
    {
        if (!Valid(w, graft)) return NoSuch;
        Tick(w, maker);
        if (maker.Locals.Ints.GetValueOrDefault(JobLocal) != 0) return Busy;
        int knows = Knows(w, maker, Kind(w, graft));
        if (knows == 0) return UnknownKind;
        if (knows < 0) return MakerRace;
        if (!Near(w, maker, bearer)) return TooFar;
        if (maker.InCombat || bearer.InCombat) return Fighting;
        if (!Place(w, maker, graft)) return NoPlace;
        int fits = Fits(w, bearer, graft);
        if (fits != Ok) return fits;
        if (Spare(w, maker, graft) > 0) return Ok;
        var cost = Cost(w, maker, bearer, graft);
        if (cost.Gold > maker.Gold) return NoGold;
        int own = cost.Xp - cost.FromPool;
        if (own > 0 && maker.Experience - own < CreatureRules.XPForLevel(w, maker.TotalLevel)) return NoXp;
        return MissingSpell(w, maker, graft) >= 0 ? NoSpell : Ok;
    }

    /// <summary>A kind with Lab 1 is worked on only in a quiet, fitted place: an area with the int local OW_GRAFT_LAB.</summary>
    public static bool Place(World w, Creature maker, int graft) =>
        ForkGraftWorkshop.IsVirtual(maker) || !KindFlag(w, graft, "Lab") || w.Whereabouts(maker).Area is { } area && area.Locals.Ints.GetValueOrDefault(LabLocal) != 0;

    public static bool Near(World w, Creature a, Creature b) =>
        ForkGraftWorkshop.IsVirtual(a) ? ForkGraftWorkshop.Present(w, a, b) : a == b || w.Whereabouts(a).Area is { } area && area == w.Whereabouts(b).Area && System.Numerics.Vector3.Distance(a.Position, b.Position) <= ReachMetres + 0.5f;

    /// <summary>Starts the work: pays the gold and the XP and sits down to it. <see cref="Ok"/>, or <see cref="Refusal"/>'s code.</summary>
    public static int Begin(World w, Creature maker, Creature bearer, int graft)
    {
        int no = Refusal(w, maker, bearer, graft);
        if (no != Ok) return no;
        var cost = Cost(w, maker, bearer, graft);
        bool spare = Spare(w, maker, graft) > 0;
        if (cost.Gold > 0) w.Inventory.ChangeGold(maker, -cost.Gold);
        Note(w, maker, bearer, graft + 1, cost.Hours);
        if (spare)
        {
            maker.Locals.Strings.Remove(SpareLocal + graft);
            maker.Locals.Ints[JobSpareLocal] = 1;
        }
        else if (KindFlag(w, graft, "OneDay")) { if (cost.Xp > 0) maker.Locals.Ints[JobXpLocal] = cost.Xp; }
        else PayXp(w, maker, cost.Xp, cost.FromPool);
        return Resume(w, maker);
    }

    static void PayXp(World w, Creature maker, int xp, int fromPool)
    {
        if (fromPool > 0) maker.Locals.Ints[PoolLocal] = Math.Max(0, maker.Locals.Ints.GetValueOrDefault(PoolLocal) - fromPool);
        int own = xp - fromPool;
        if (own > 0) CreatureRules.SetXP(w, maker, Math.Max(CreatureRules.XPForLevel(w, maker.TotalLevel), maker.Experience - own));
    }

    /// <summary>Starts taking a graft out: one sitting of eight hours for one who knows its kind, nothing paid.</summary>
    public static int BeginRemoval(World w, Creature surgeon, Creature bearer, int graft)
    {
        if (!Has(bearer, graft)) return NotWorn;
        Tick(w, surgeon);
        if (surgeon.Locals.Ints.GetValueOrDefault(JobLocal) != 0) return Busy;
        if (Valid(w, graft) && Knows(w, surgeon, Kind(w, graft)) == 0) return UnknownKind;
        if (!Near(w, surgeon, bearer)) return TooFar;
        if (surgeon.InCombat || bearer.InCombat) return Fighting;
        Note(w, surgeon, bearer, -(graft + 1), RemovalHours);
        return Resume(w, surgeon);
    }

    internal static void Note(World w, Creature maker, Creature bearer, int job, int hours)
    {
        Clear(maker);
        maker.Locals.Ints[JobLocal] = job;
        maker.Locals.Ints[JobLeftLocal] = Math.Max(1, hours);
        if (bearer != maker) maker.Locals.Objects[JobOnLocal] = bearer.Id;
        Idle(w, maker);
    }

    // The unfinished graft lives IdleDays without work (its kind's column; 0: for ever).
    static void Idle(World w, Creature maker)
    {
        int job = maker.Locals.Ints.GetValueOrDefault(JobLocal);
        int days = job > 0 && Kind(w, job - 1) is >= 0 and var k ? Kinds(w).GetInt(k, "IdleDays", 0) : 0;
        if (days > 0) maker.Locals.Strings[JobIdleLocal] = (w.Clock.TotalMs + days * 24L * w.Clock.HourMs).ToString();
        else maker.Locals.Strings.Remove(JobIdleLocal);
    }

    /// <summary>The graft the maker is at work on (row), whether it is being taken out, and the body; null when idle.</summary>
    public static (int Graft, bool Removal, Creature? Bearer)? Job(World w, Creature maker)
    {
        int job = maker.Locals.Ints.GetValueOrDefault(JobLocal);
        if (job == 0) return null;
        var bearer = maker.Locals.Objects.TryGetValue(JobOnLocal, out uint id) ? w.Get<Creature>(id) : maker;
        return (Math.Abs(job) - 1, job < 0, bearer);
    }

    // ---- Sittings ------------------------------------------------------------------

    // A sitting lives only in memory: after a load the maker has to sit down again.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Creature, GraftWorkAction> Sittings = new();

    /// <summary>Whether the maker is at the work right now.</summary>
    public static bool Working(Creature maker) =>
        Sittings.TryGetValue(maker, out var a) && !a.Ended && maker.Locals.Strings.ContainsKey(JobDueLocal);

    static int Sitting(World w, Creature maker) =>
        Math.Min(maker.Locals.Ints.GetValueOrDefault(JobLeftLocal), maker.Locals.Ints.GetValueOrDefault(JobLocal) > 0 && Fast(w, maker) ? 1 : SittingHours);

    /// <summary>
    /// Sits down to the work under way: <see cref="Ok"/> (also when already at it), <see cref="NoSuch"/> without
    /// work, <see cref="TooSoon"/> before the next day's sitting, <see cref="TooFar"/>, <see cref="Fighting"/>, or
    /// <see cref="NoSpell"/>. The spells the graft asks are used up as the sitting starts.
    /// </summary>
    public static int Resume(World w, Creature maker)
    {
        Tick(w, maker);
        if (Job(w, maker) is not { } job) return NoSuch;
        if (Working(maker)) return Ok;
        if (Stamp(maker, JobNextLocal) > w.Clock.TotalMs) return TooSoon;
        if (job.Bearer is not { IsDead: false } bearer || !Near(w, maker, bearer)) return TooFar;
        if (maker.InCombat || bearer.InCombat) return Fighting;
        if (!Place(w, maker, job.Graft)) return NoPlace;
        bool spells = !job.Removal && maker.Locals.Ints.GetValueOrDefault(JobSpareLocal) == 0 && maker.Locals.Ints.GetValueOrDefault(ForkGraftShop.FreeLocal) == 0;   // a grafter hired by the hour has the spells (request 465)
        if (spells && MissingSpell(w, maker, job.Graft) >= 0) return NoSpell;
        if (spells)
            foreach (int spell in Spells(w, job.Graft))
                if (Ready(w, maker, spell) is { } slot) OpenWinter.Game.Spells.SpellSlots.Spend(w, maker, slot);
        if (ForkGraftWorkshop.IsVirtual(maker)) ForkGraftWorkshop.Begin(w, maker);
        int hours = Sitting(w, maker);
        maker.Locals.Strings[JobDueLocal] = (w.Clock.TotalMs + hours * w.Clock.HourMs).ToString();
        if (hours >= SittingHours) maker.Locals.Strings[JobNextLocal] = (w.Clock.TotalMs + 24 * w.Clock.HourMs).ToString();
        var action = new GraftWorkAction();
        Sittings.AddOrUpdate(maker, action);
        maker.Actions.Add(action);
        uint id = maker.Id;
        w.After(hours * w.Clock.HourMs / 1000.0 + 0.05, () => { if (w.Get<Creature>(id) is { } m) Tick(w, m); }, persist: false);
        return Ok;
    }

    /// <summary>The sitting ends unfinished: its hours count for nothing (OW_ON_GRAFT, EVENT 3, on the maker).</summary>
    public static void Break(World w, Creature maker)
    {
        if (!maker.Locals.Strings.Remove(JobDueLocal)) return;
        if (Sittings.TryGetValue(maker, out var a)) { a.Ended = true; Sittings.Remove(maker); }
        maker.Locals.Strings.Remove(JobNextLocal);          // the day is lost, not the right to try again
        if (Job(w, maker) is { } job) NwnxEvent.Begin(w, Event, maker)?.Add("GRAFT", job.Graft).Add("EVENT", Broken).Add("MAKER", maker).Add("WITHERED", 0).Fire();
    }

    // Brings the work up to the clock: a sitting whose time is up counts, one lost with a load is broken, an
    // unfinished graft left too long dies.
    static void Tick(World w, Creature maker)
    {
        if (Job(w, maker) is not { } job) return;
        long due = Stamp(maker, JobDueLocal);
        if (due > 0)
        {
            if (!Working(maker)) { Break(w, maker); return; }
            if (due > w.Clock.TotalMs) return;
            if (job.Bearer is not { IsDead: false } bearer || !Near(w, maker, bearer)) { Break(w, maker); return; }
            int left = maker.Locals.Ints.GetValueOrDefault(JobLeftLocal) - Sitting(w, maker);
            maker.Locals.Strings.Remove(JobDueLocal);
            if (Sittings.TryGetValue(maker, out var a)) { a.Ended = true; Sittings.Remove(maker); }
            if (left > 0) { maker.Locals.Ints[JobLeftLocal] = left; Idle(w, maker); return; }
            Finish(w, maker, bearer, job.Graft, job.Removal);
            return;
        }
        if (Stamp(maker, JobIdleLocal) is > 0 and var dead && dead <= w.Clock.TotalMs)
        {
            ForkGraftShop.Refund(w, maker);   // request 465: what was paid for the part not made comes back
            Clear(maker);
            NwnxEvent.Begin(w, Event, maker)?.Add("GRAFT", job.Graft).Add("EVENT", Died).Add("MAKER", maker).Add("WITHERED", 0).Fire();
        }
    }

    /// <summary>Request 687 M: the graft being worked in (or out) is finished now; false without work or its bearer.</summary>
    public static bool FinishNow(World w, Creature maker)
    {
        if (Job(w, maker) is not { Bearer: { IsDead: false } bearer } job) return false;
        Finish(w, maker, bearer, job.Graft, job.Removal);
        return true;
    }

    static void Finish(World w, Creature maker, Creature bearer, int graft, bool removal)
    {
        int xp = maker.Locals.Ints.GetValueOrDefault(JobXpLocal);
        bool spare = maker.Locals.Ints.GetValueOrDefault(JobSpareLocal) != 0;
        Clear(maker);
        if (removal)
        {
            if (Remove(w, bearer, graft, maker) == Ok && Valid(w, graft) && Kind(w, graft) is >= 0 and var k && Cell(Kinds(w), k, "Reuse").Length > 0)
                SetSpare(w, maker, graft, SpareHours);
            return;
        }
        if (xp > 0) PayXp(w, maker, xp, Math.Min(Pool(w, maker), maker == bearer ? xp : xp / 2));
        if (Install(w, bearer, graft, maker, force: true) != Ok || !spare) return;
        int harm = Kind(w, graft) is >= 0 and var kind ? Roll(Cell(Kinds(w), kind, "Reuse")) : 0;
        if (harm <= 0) return;
        var c = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectAbilityDecrease, SubType = c.Extraordinary, Creator = maker.Id };
        e.Ints[0] = NwRules.AbilityCon;
        e.Ints[1] = harm;
        w.System<EffectSystem>().Apply(e, c.Permanent, bearer, 0);
    }

    /// <summary>
    /// Looks at the maker's work: the game hours of work still to do (those of a sitting under way counted until it
    /// ends), 0 when there is none or it was just finished (the graft then goes in, or comes out).
    /// </summary>
    public static int Work(World w, Creature maker)
    {
        Tick(w, maker);
        return Job(w, maker) == null ? 0 : Math.Max(1, maker.Locals.Ints.GetValueOrDefault(JobLeftLocal));
    }

    static void Clear(Creature maker)
    {
        maker.Locals.Ints.Remove(JobLocal);
        maker.Locals.Ints.Remove(JobLeftLocal);
        maker.Locals.Ints.Remove(JobXpLocal);
        maker.Locals.Ints.Remove(JobSpareLocal);
        maker.Locals.Strings.Remove(JobDueLocal);
        maker.Locals.Strings.Remove(JobNextLocal);
        maker.Locals.Strings.Remove(JobIdleLocal);
        maker.Locals.Objects.Remove(JobOnLocal);
        ForkGraftShop.Forget(maker);
        if (Sittings.TryGetValue(maker, out var a)) { a.Ended = true; Sittings.Remove(maker); }
    }

    /// <summary>Drops the work under way; what was paid is lost.</summary>
    public static bool Cancel(Creature maker)
    {
        bool had = maker.Locals.Ints.GetValueOrDefault(JobLocal) != 0;
        Clear(maker);
        return had;
    }

    /// <summary>
    /// Passes the rest of the work at once: the module's clock moves on, sitting after sitting, and the graft goes
    /// in. Only out of combat and with one player in the game, unless forced (a game master's word). False when a
    /// sitting could not start (a spell not ready, the body gone): the clock stays where that left it.
    /// </summary>
    public static bool Skip(World w, Creature maker, bool force = false)
    {
        if (Job(w, maker) == null) return false;
        if (!force && (maker.InCombat || Players.FamiliarPossession.Players(w).Count() > 1)) return false;
        for (int guard = 0; guard < 1000 && Job(w, maker) != null; guard++)
        {
            if (!Working(maker))
            {
                Pass(w, Stamp(maker, JobNextLocal));
                if (Resume(w, maker) != Ok) return false;
            }
            Pass(w, Stamp(maker, JobDueLocal));
            Tick(w, maker);
        }
        return Job(w, maker) == null;
    }

    static void Pass(World w, long until)
    {
        double seconds = (until - w.Clock.TotalMs) / 1000.0;
        if (seconds > 0) { w.SkipTime(seconds); w.Clock.Advance(seconds); }
    }

    /// <summary>The maker's sitting in its action queue: any other order, a fight or the body walking off breaks it.</summary>
    public sealed class GraftWorkAction : GameAction
    {
        internal bool Ended;
        float _check;

        public override ActionStatus Step(World world, GameObject owner, float dt)
        {
            if (Ended || owner is not Creature maker || !Sittings.TryGetValue(maker, out var mine) || mine != this) return ActionStatus.Done;
            if ((_check -= dt) <= 0)
            {
                _check = 1f;
                var job = Job(world, maker);
                if (maker.IsDead || maker.InCombat || job?.Bearer is not { IsDead: false } bearer || !Near(world, maker, bearer))
                {
                    Break(world, maker);
                    return ActionStatus.Failed;
                }
            }
            Tick(world, maker);
            return Ended ? ActionStatus.Done : ActionStatus.InProgress;
        }

        public override void Cancel(World world, GameObject owner)
        {
            if (!Ended && owner is Creature maker && Sittings.TryGetValue(maker, out var mine) && mine == this) Break(world, maker);
        }
    }
}
