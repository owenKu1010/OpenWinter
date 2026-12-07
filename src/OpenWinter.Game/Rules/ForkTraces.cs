using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What a trace records.</summary>
[Flags]
public enum ForkTraceKind
{
    None = 0,
    /// <summary>A creature moved by a teleport (a jump that was not a walk through a door or an area transition). From: where it left; To: where it went.</summary>
    Teleport = 1,
    /// <summary>A creature came into an area.</summary>
    Enter = 2,
    /// <summary>A creature left an area.</summary>
    Leave = 4,
    /// <summary>A creature attacked another (Other). One per pair per <see cref="ForkTraces.FightGapSeconds"/>.</summary>
    Attack = 8,
    /// <summary>A spell, power or spell-like ability took effect (Value: spells.2da row; Other: its target object).</summary>
    Spell = 16,
    /// <summary>A creature got an item (Other: whom or what it came from, invalid when it was made; Value: the stack size).</summary>
    Acquire = 32,
    /// <summary>A creature lost an item (dropped, given, sold, used up, destroyed).</summary>
    Lose = 64,
    /// <summary>A module script's own (<see cref="ForkTraces.Add"/>; Value: the script's number, Text: its words).</summary>
    Custom = 128,
    /// <summary>A creature only walked through (request 706-12): kept on the area, a spot every <see cref="ForkTracePasses.Metres"/>.</summary>
    Pass = 256,
    /// <summary>A creature put an item on or took it up in hand (request 735: owning it, not only handling it).</summary>
    Equip = 512,
}

/// <summary>One recorded deed: who did what, where and when. Names, race, gender and age are of the moment it happened.</summary>
public sealed record ForkTrace
{
    public ForkTraceKind Kind;
    /// <summary>When: the game clock's <see cref="GameClock.TotalMs"/>.</summary>
    public long Time;
    public uint Actor = GameObject.InvalidId;
    public string ActorName = "";
    /// <summary>The actor's racialtypes row, gender and age in years (-1 when it is not a creature).</summary>
    public int Race = -1, Gender = -1, Age = -1;
    /// <summary>The actor's alignment then, 0 to 100 (request 706-12; -1 when it is not a creature or was not kept).</summary>
    public int GoodEvil = -1, LawChaos = -1;
    /// <summary>The other one: the one attacked, the spell's target, where an item came from, or the item itself on a creature's or area's record.</summary>
    public uint Other = GameObject.InvalidId;
    public string OtherName = "";
    public int Value;
    /// <summary>Where it happened (a teleport: where it left from).</summary>
    public Location From = Location.Invalid;
    /// <summary>A teleport's destination; otherwise <see cref="Location.Invalid"/>.</summary>
    public Location To = Location.Invalid;
    public string Text = "";
}

/// <summary>
/// The engine's record of recent deeds (requests 253, 254, 255; for the psionic powers detect teleportation, trace
/// teleport, object reading, psychic divination and sensitivity to psychic impressions). One store, read three ways:
/// <list type="bullet">
/// <item>an area keeps what happened in it: teleports from and to it, creatures coming and going, attacks, spells and
/// scripts' own entries;</item>
/// <item>a creature keeps what it did and what was done to it: teleports, areas entered and left, whom it fought (both
/// sides), spells it used, items got and lost;</item>
/// <item>an item keeps who had it: every creature that got it and lost it, with where and from whom.</item>
/// </list>
/// Each object holds its entries in its string local <see cref="Local"/>, so a saved game keeps them and an item carries
/// its own as it changes hands; an object without it (an old save) has none. At most <see cref="MaxLocal"/> entries
/// (module int; default 100) younger than <see cref="HoursLocal"/> game hours (module int; default 24) are kept per object.
/// Module int <see cref="OffLocal"/> = 1 records nothing. Both rule sets.
/// </summary>
public static class ForkTraces
{
    public const string Local = "OW_TRACE";
    public const string MaxLocal = "OW_TRACE_MAX";
    public const string HoursLocal = "OW_TRACE_HOURS";
    public const string OffLocal = "OW_TRACE_OFF";
    public const int DefaultMax = 100, DefaultHours = 24, MaxPasses = 20;
    /// <summary>Further blows between the same two within this many seconds are the same fight.</summary>
    public const double FightGapSeconds = 30;
    const float Foot = 0.3048f;
    const float TeleportFeet = 10;

    /// <summary>Recorded on an object (the object, the entry).</summary>
    public static event Action<World, GameObject, ForkTrace>? Recorded;

    sealed class Cache { public string Raw = ""; public List<ForkTrace> List = new(); }
    static readonly ConditionalWeakTable<GameObject, Cache> Caches = new();

    // ------------------------------------------------------------------ reading

    /// <summary>
    /// The entries <paramref name="o"/> keeps, newest first: only the kinds in <paramref name="kinds"/> (None: all) and
    /// only those no older than <paramref name="seconds"/> (0 or less: all kept).
    /// </summary>
    public static List<ForkTrace> Of(World w, GameObject? o, ForkTraceKind kinds = ForkTraceKind.None, double seconds = 0)
    {
        if (o == null) return new();
        var list = Entries(o);
        var found = new List<ForkTrace>();
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var t = list[i];
            if (kinds != ForkTraceKind.None && (t.Kind & kinds) == 0) continue;
            if (seconds > 0 && AgeSeconds(w, t) > seconds) continue;
            found.Add(t);
        }
        return found;
    }

    /// <summary>The teleports recorded in <paramref name="area"/> (from it or to it) in the last <paramref name="seconds"/>.</summary>
    public static List<ForkTrace> RecentTeleports(World w, Area area, double seconds) => Of(w, area, ForkTraceKind.Teleport, seconds);

    /// <summary>How long ago it happened, in real seconds of game time (never below 0).</summary>
    public static double AgeSeconds(World w, ForkTrace t) => Math.Max(0, w.Clock.TotalMs - t.Time) / 1000.0;

    static List<ForkTrace> Entries(GameObject o)
    {
        string raw = o.Locals.Strings.GetValueOrDefault(Local) ?? "";
        var cache = Caches.GetOrCreateValue(o);
        if (!ReferenceEquals(cache.Raw, raw) && cache.Raw != raw) { cache.Raw = raw; cache.List = Parse(raw); }
        return cache.List;
    }

    // ------------------------------------------------------------------ recording

    static bool Off(World w) => w.Module.Locals.Ints.GetValueOrDefault(OffLocal) == 1;

    /// <summary>Makes an entry of the moment for <paramref name="actor"/>.</summary>
    public static ForkTrace Make(World w, ForkTraceKind kind, GameObject actor, GameObject? other = null, int value = 0, string text = "")
    {
        var t = new ForkTrace
        {
            Kind = kind, Time = w.Clock.TotalMs, Actor = actor.Id, ActorName = NameOf(w, actor),
            Other = other?.Id ?? GameObject.InvalidId, OtherName = other != null ? NameOf(w, other) : "",
            Value = value, Text = Clean(text), From = actor.Area != null ? actor.Location : Location.Invalid,
        };
        if (actor is Creature c)
        {
            t.Race = c.Race;
            t.Gender = c.Gender;
            t.GoodEvil = c.GoodEvil;
            t.LawChaos = c.LawfulChaotic;
            t.Age = ForkAgeRules.Of(w).Info(c).Years;
        }
        return t;
    }

    /// <summary>Keeps <paramref name="t"/> on each object given (nulls and repeats are passed over).</summary>
    public static void Keep(World w, ForkTrace t, params GameObject?[] on)
    {
        if (Off(w)) return;
        var done = new HashSet<GameObject>();
        foreach (var o in on)
            if (o != null && !o.IsDestroyed && done.Add(o)) Append(w, o, t);
    }

    static void Append(World w, GameObject o, ForkTrace t)
    {
        var list = new List<ForkTrace>(Entries(o)) { t };
        int max = w.Module.Locals.Ints.TryGetValue(MaxLocal, out int m) && m > 0 ? m : DefaultMax;
        int hours = w.Module.Locals.Ints.TryGetValue(HoursLocal, out int h) && h > 0 ? h : DefaultHours;
        long oldest = w.Clock.TotalMs - hours * w.Clock.HourMs;
        int drop = 0;
        while (drop < list.Count - 1 && (list.Count - drop > max || list[drop].Time < oldest)) drop++;
        if (drop > 0) list.RemoveRange(0, drop);
        // Passers-by never crowd out the deeds.
        for (int spare = list.Count(x => x.Kind == ForkTraceKind.Pass) - MaxPasses; spare > 0; spare--)
            list.RemoveAt(list.FindIndex(x => x.Kind == ForkTraceKind.Pass));
        string raw = ToText(list);
        o.Locals.Strings[Local] = raw;
        o.Locals.Touch(Local);
        var cache = Caches.GetOrCreateValue(o);
        cache.Raw = raw;
        cache.List = list;
        Recorded?.Invoke(w, o, t);
    }

    /// <summary>A script's own entry: kept on the actor, its area and the other one. False when nothing is recorded.</summary>
    public static bool Add(World w, GameObject actor, int number, string text, GameObject? other)
    {
        if (Off(w) || actor.IsDestroyed) return false;
        Keep(w, Make(w, ForkTraceKind.Custom, actor, other, number, text), actor, actor.Area, other);
        return true;
    }

    /// <summary>
    /// A creature was moved by a jump (<see cref="World.Jump"/>) from <paramref name="fromArea"/>/<paramref name="from"/>
    /// to <paramref name="to"/>. Walks through doors and area transitions are not teleports and don't come here; a hop
    /// of 10 feet or less in the same area is not kept.
    /// </summary>
    public static void Teleported(World w, GameObject moved, Area? fromArea, Vector3 from, Location to)
    {
        if (moved is not Creature || Off(w)) return;
        var toArea = w.Get(to.Area) as Area;
        if (fromArea == toArea && Vector3.Distance(from, to.Position) <= TeleportFeet * Foot) return;
        var t = Make(w, ForkTraceKind.Teleport, moved);
        t.From = fromArea != null ? new Location(fromArea.Id, from, moved.FacingDegrees) : Location.Invalid;
        t.To = to;
        Keep(w, t, moved, fromArea, toArea);
    }

    /// <summary>A creature came into an area or left it.</summary>
    public static void Moved(World w, Creature c, Area area, bool entered)
    {
        if (Off(w)) return;
        var t = Make(w, entered ? ForkTraceKind.Enter : ForkTraceKind.Leave, c);
        t.From = new Location(area.Id, c.Position, c.FacingDegrees);
        Keep(w, t, c, area);
    }

    /// <summary>A creature walked past here: kept on the area only.</summary>
    public static void Passed(World w, Creature c)
    {
        if (Off(w) || c.Area is not { } area) return;
        Keep(w, Make(w, ForkTraceKind.Pass, c), area);
    }

    /// <summary>An attack: kept on both and the area, once per pair per <see cref="FightGapSeconds"/>.</summary>
    public static void Attacked(World w, Creature attacker, GameObject target)
    {
        if (Off(w)) return;
        foreach (var e in Entries(attacker).AsEnumerable().Reverse())
        {
            if (AgeSeconds(w, e) > FightGapSeconds) break;
            if (e.Kind == ForkTraceKind.Attack && e.Actor == attacker.Id && e.Other == target.Id) return;
        }
        Keep(w, Make(w, ForkTraceKind.Attack, attacker, target), attacker, target as Creature, attacker.Area);
    }

    /// <summary>A spell took effect, used by <paramref name="caster"/> at <paramref name="target"/> (null: at a spot).</summary>
    public static void SpellUsed(World w, GameObject caster, int spell, GameObject? target)
    {
        if (Off(w) || spell < 0) return;
        Keep(w, Make(w, ForkTraceKind.Spell, caster, target, spell), caster, caster.Area);
    }

    /// <summary>A creature got an item (from: whom or what it came from; null: made for it).</summary>
    public static void Acquired(World w, Creature by, Item item, GameObject? from, int stack)
    {
        if (Off(w)) return;
        var t = Make(w, ForkTraceKind.Acquire, by, from, stack);
        Keep(w, t, item);
        var mine = t with { Other = item.Id, OtherName = NameOf(w, item) };
        Keep(w, mine, by);
    }

    /// <summary>A creature equipped an item: kept on the item only.</summary>
    public static void Equipped(World w, Creature by, Item item)
    {
        if (Off(w)) return;
        Keep(w, Make(w, ForkTraceKind.Equip, by, item), item);
    }

    /// <summary>A creature lost an item.</summary>
    public static void Lost(World w, Creature by, Item item)
    {
        if (Off(w)) return;
        var t = Make(w, ForkTraceKind.Lose, by, item);
        Keep(w, t, item, by);
    }

    static string NameOf(World w, GameObject o) => Clean(o.DisplayName(w.Resources.Talk) is { Length: > 0 } n ? n : o.Tag);

    // ------------------------------------------------------------------ text form

    static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    static string N(long v) => v.ToString(CultureInfo.InvariantCulture);
    static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);

    static void Loc(StringBuilder sb, Location l) =>
        sb.Append('\t').Append(N(l.Area)).Append('\t').Append(F(l.Position.X)).Append('\t').Append(F(l.Position.Y))
          .Append('\t').Append(F(l.Position.Z)).Append('\t').Append(F(l.FacingDegrees));

    /// <summary>One line per entry, tab-separated (kind, time, actor, name, race, gender, age, other, name, value, from ×5, to ×5, text).</summary>
    public static string ToText(IEnumerable<ForkTrace> list)
    {
        var sb = new StringBuilder();
        foreach (var t in list)
        {
            sb.Append(N((int)t.Kind)).Append('\t').Append(N(t.Time)).Append('\t').Append(N(t.Actor)).Append('\t').Append(Clean(t.ActorName))
              .Append('\t').Append(N(t.Race)).Append('\t').Append(N(t.Gender)).Append('\t').Append(N(t.Age))
              .Append('\t').Append(N(t.Other)).Append('\t').Append(Clean(t.OtherName)).Append('\t').Append(N(t.Value));
            Loc(sb, t.From);
            Loc(sb, t.To);
            sb.Append('\t').Append(Clean(t.Text)).Append('\t').Append(N(t.GoodEvil)).Append('\t').Append(N(t.LawChaos)).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Reads <see cref="ToText"/>'s form; a line that doesn't read is passed over.</summary>
    public static List<ForkTrace> Parse(string raw)
    {
        var list = new List<ForkTrace>();
        foreach (var line in raw.Split('\n'))
        {
            var p = line.Split('\t');
            if (p.Length < 21) continue;
            try
            {
                list.Add(new ForkTrace
                {
                    Kind = (ForkTraceKind)I(p[0]), Time = long.Parse(p[1], CultureInfo.InvariantCulture), Actor = U(p[2]), ActorName = p[3],
                    Race = I(p[4]), Gender = I(p[5]), Age = I(p[6]), Other = U(p[7]), OtherName = p[8], Value = I(p[9]),
                    From = L(p, 10), To = L(p, 15), Text = p[20],
                    GoodEvil = p.Length > 22 ? I(p[21]) : -1, LawChaos = p.Length > 22 ? I(p[22]) : -1,
                });
            }
            catch (FormatException) { }
            catch (OverflowException) { }
        }
        return list;
        static int I(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        static uint U(string s) => uint.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        static float Fl(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        static Location L(string[] p, int i) => new(U(p[i]), new Vector3(Fl(p[i + 1]), Fl(p[i + 2]), Fl(p[i + 3])), Fl(p[i + 4]));
    }
}

/// <summary>Request 706-12: notes the creatures that only walk by, each time one has gone <see cref="Metres"/> from its last spot.</summary>
public sealed class ForkTracePasses(World world) : IWorldSystem
{
    public const float Metres = 10f;
    const float Every = 3f;
    readonly Dictionary<uint, (uint Area, Vector3 At)> _last = new();
    float _wait;

    public void Step(float dt)
    {
        if ((_wait += dt) < Every) return;
        _wait = 0;
        foreach (var c in world.AllObjects.OfType<Creature>())
        {
            if (c.Area is not { } area || c.IsDestroyed || c.IsDead) continue;
            if (!_last.TryGetValue(c.Id, out var was) || was.Area != area.Id) { _last[c.Id] = (area.Id, c.Position); continue; }
            if (Vector3.Distance(was.At, c.Position) < Metres) continue;
            _last[c.Id] = (area.Id, c.Position);
            ForkTraces.Passed(world, c);
        }
    }
}
