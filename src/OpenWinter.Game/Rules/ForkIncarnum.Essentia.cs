using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Essentia (Magic of Incarnum p.50 and the negative levels sidebar p.53): the one pool, what is invested where, essentia
/// damage and what a negative level takes. The pool is what the classes, race and feats give (<see cref="ForkIncarnum.EssentiaPool"/>)
/// less essentia damage and 2 for each negative level. Each turn the creature may redistribute it with a swift action:
/// into its soulmelds (never more than a soulmeld's capacity) and into other receptacles (race, feats, items), named by
/// the script that offers them. A loss takes the unspent essentia first, then essentia from a receptacle chosen at random.
/// Damage is temporary: one point heals a night's rest, a lesser restoration heals 1d4 and a restoration all of it.
/// </summary>
public static partial class ForkIncarnum
{
    /// <summary>Creature local int: essentia damage. Other receptacles: <see cref="OtherPrefix"/> and a name, the essentia in it.</summary>
    public const string LocalDamage = "OW_INC_DAMAGE", OtherPrefix = "OW_INC_R_";

    public enum InvestError { None, Off, DeadMagic, NoAction, Count, Capacity, Pool, NoName, FeatLocked }

    public readonly record struct InvestResult(InvestError Error, int Index)
    {
        public bool Ok => Error == InvestError.None;
    }

    /// <summary>Request 719 (MoI dread-soul zombie): 1 gives a creature its own essentia (1, and 1 per 6 Hit Dice) and the receptacle <see cref="SoulSpeed"/>.</summary>
    public const string SoulSpeedLocal = "OW_SOUL_SPEED", SoulSpeed = "SoulSpeed";

    public static int SoulSpeedMost(Creature c) => c.Locals.Ints.GetValueOrDefault(SoulSpeedLocal) > 0 ? 1 + c.TotalLevel / 6 : 0;

    /// <summary>The essentia in the creature's soul speed: each point is 10 feet on every speed and 2 on initiative (insight).</summary>
    public static int SoulSpeedPoints(Creature c) =>
        c.Locals.Ints.Count == 0 ? 0 : Math.Min(SoulSpeedMost(c), c.Locals.Ints.GetValueOrDefault(OtherPrefix + SoulSpeed));

    /// <summary>Request 780 (MoI dread-soul zombie, incarnum defense): 1 gives the receptacle <see cref="SoulDefense"/>, and the same essentia pool.</summary>
    public const string SoulDefenseLocal = "OW_SOUL_DEFENSE", SoulDefense = "SoulDefense";

    public static int SoulDefenseMost(Creature c) => c.Locals.Ints.GetValueOrDefault(SoulDefenseLocal) > 0 ? 1 + c.TotalLevel / 6 : 0;

    /// <summary>The essentia in incarnum defense: each point is an insight bonus of 1 to armour class and saves.</summary>
    public static int SoulDefensePoints(Creature c) =>
        c.Locals.Ints.Count == 0 ? 0 : Math.Min(SoulDefenseMost(c), c.Locals.Ints.GetValueOrDefault(OtherPrefix + SoulDefense));

    /// <summary>What a creature with essentia of its own (a dread-soul zombie) has: 1, and 1 per 6 Hit Dice.</summary>
    public static int SoulMost(Creature c) => Math.Max(SoulSpeedMost(c), SoulDefenseMost(c));

    public static int Damage(Creature c) => c.Locals.Ints.GetValueOrDefault(LocalDamage);

    /// <summary>The essentia the creature has to invest: the pool less damage and 2 for each negative level.</summary>
    public static int Pool(World w, Creature c) => Math.Max(0, EssentiaPool(w, c) - Damage(c) - 2 * ForkPsionics.NegativeLevels(c));

    /// <summary>The receptacles other than soulmelds that hold essentia, with what is in each.</summary>
    public static Dictionary<string, int> Others(Creature c)
    {
        var d = new Dictionary<string, int>();
        foreach (var (name, v) in c.Locals.Ints)
            if (v > 0 && name.StartsWith(OtherPrefix, StringComparison.Ordinal)) d[name[OtherPrefix.Length..]] = v;
        return d;
    }

    public static int Invested(Creature c) => ShapedMelds(c).Sum(m => m.Essentia) + Others(c).Values.Sum();

    /// <summary>The essentia not invested anywhere.</summary>
    public static int Free(World w, Creature c) => Math.Max(0, Pool(w, c) - Invested(c));

    public static int CapacityOf(World w, Creature c, Shaped m) => CapacityIn(w, c, m, ShapedMelds(c));

    /// <summary>The soulmeld's capacity as one of <paramref name="list"/> (the list being shaped, before it is stored).</summary>
    static int CapacityIn(World w, Creature c, Shaped m, IReadOnlyList<Shaped> list)
    {
        int n = Capacity(w, c, m.Class, (m.Links & Chakra.Totem) != 0);
        return n + ExpandedOn(w, c, m, list, n) + SoulBoost(w, c);
    }

    /// <summary>What the other receptacles take: the character level's capacity and what a feat or item adds.</summary>
    public static int OtherCapacity(World w, Creature c)
    {
        int n = BaseCapacity(c) + c.Locals.Ints.GetValueOrDefault(LocalCapacity);
        return n + (Owned(w, c, "IMPROVED") > 0 && n < CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon) ? 1 : 0) + SoulBoost(w, c);
    }

    /// <summary>How many soulmelds the creature can have all in all: what its classes allow, less a negative level each.</summary>
    public static int TotalMelds(World w, Creature c) =>
        Math.Max(0, ClassesOf(w, c).Concat(FeatClasses(w, c)).Sum(k => MaxMelds(w, c, k)) - ForkPsionics.NegativeLevels(c));

    public static bool InDeadMagic(World w, Creature c) => w.System<ForkPlaneSystem>().Magic.TraitHere(c) == ForkPlaneMagic.Dead;

    /// <summary>
    /// Checks a new distribution of the essentia: one amount for each shaped soulmeld (in <see cref="ShapedMelds"/> order,
    /// a missing one is 0) and the others by name. It replaces what was invested before.
    /// </summary>
    public static InvestResult CheckInvest(World w, Creature c, IReadOnlyList<int> melds, IReadOnlyDictionary<string, int>? others = null)
    {
        if (!Enabled(w)) return new(InvestError.Off, -1);
        var have = ShapedMelds(c);
        if (melds.Count > have.Count) return new(InvestError.Count, have.Count);
        int total = 0;
        for (int i = 0; i < melds.Count; i++)
        {
            if (melds[i] < 0 || melds[i] > CapacityOf(w, c, have[i])) return new(InvestError.Capacity, i);
            total += melds[i];
        }
        foreach (var (name, v) in others ?? new Dictionary<string, int>())
        {
            if (name.Length == 0) return new(InvestError.NoName, -1);
            if (v < 0 || v > (name == SoulSpeed ? SoulSpeedMost(c) : name == SoulDefense ? SoulDefenseMost(c) : OtherCapacity(w, c))) return new(InvestError.Capacity, have.Count);
            total += v;
        }
        return total > Pool(w, c) ? new(InvestError.Pool, -1) : new(InvestError.None, -1);
    }

    /// <summary>
    /// Redistributes the essentia (a swift action; not in a dead magic zone, where what was invested stays). Refused, it
    /// changes nothing. <paramref name="spend"/> false for a caller that has paid the action already.
    /// </summary>
    public static InvestResult Invest(World w, Creature c, IReadOnlyList<int> melds, IReadOnlyDictionary<string, int>? others = null, bool spend = true)
    {
        var r = CheckInvest(w, c, melds, others);
        if (!r.Ok) return r;
        if (InDeadMagic(w, c)) return new(InvestError.DeadMagic, -1);
        // An incarnum feat takes its essentia once a day and keeps it for 24 hours (Magic of Incarnum, chapter 3): a rest frees it.
        var before = Others(c);
        var changed = (others ?? new Dictionary<string, int>()).Where(p => IsFeatContainer(p.Key) && p.Value != before.GetValueOrDefault(p.Key)).Select(p => p.Key)
            .Concat(before.Keys.Where(k => IsFeatContainer(k) && !(others?.ContainsKey(k) ?? false) && before[k] > 0)).Distinct().Where(k => !IsReceptacle(w, c, k)).ToList();
        if (changed.Any(k => c.Locals.Ints.GetValueOrDefault(FeatLockPrefix + k) != 0)) return new(InvestError.FeatLocked, -1);
        if (spend && !TurnEconomy.Spend(w, c, TurnEconomy.Swift)) return new(InvestError.NoAction, -1);
        foreach (var k in changed) c.Locals.Ints[FeatLockPrefix + k] = 1;
        var have = ShapedMelds(c);
        for (int i = 0; i < have.Count; i++) have[i] = have[i] with { Essentia = i < melds.Count ? melds[i] : 0 };
        Store(c, have);
        foreach (var name in Others(c).Keys) c.Locals.Ints.Remove(OtherPrefix + name);
        foreach (var (name, v) in others ?? new Dictionary<string, int>())
            if (v > 0) c.Locals.Ints[OtherPrefix + name] = v;
        foreach (var k in changed) FeatInvested(w, c, k, others?.GetValueOrDefault(k) ?? 0);
        foreach (var k in changed)
            if (k[0] == 'I' && int.TryParse(k[1..], out int spell) && InvocationInvest.TryGetValue(spell, out var does)) does(w, c, others?.GetValueOrDefault(k) ?? 0);
        ApplyBonuses(w, c);
        w.MarkChanged(c);
        return r;
    }

    /// <summary>Creature local int (prefix, then the receptacle's name): the incarnum feat took its essentia today.</summary>
    public const string FeatLockPrefix = "OW_INC_FLOCK_";

    static bool IsFeatContainer(string name) => name.Length > 1 && name[0] is 'F' or 'I' && name[1..].All(char.IsAsciiDigit);   // 'I': an invocation (request 677)

    // ------------------------------------------------------------------ losing essentia

    /// <summary>Essentia damage (not more than there is to lose); what it takes from what was invested is chosen at random. How much was done.</summary>
    public static int Hurt(World w, Creature c, int amount, Func<int, int>? pick = null)
    {
        int room = Math.Max(0, EssentiaPool(w, c) - 2 * ForkPsionics.NegativeLevels(c) - Damage(c));
        int done = Math.Min(Math.Max(0, amount), room);
        if (done == 0) return 0;
        c.Locals.Ints[LocalDamage] = Damage(c) + done;
        Trim(w, c, pick);
        return done;
    }

    /// <summary>Heals essentia damage (a night's rest 1, lesser restoration 1d4, restoration all of it). How much was healed.</summary>
    public static int Heal(World w, Creature c, int amount)
    {
        int done = Math.Min(Math.Max(0, amount), Damage(c));
        if (done == 0) return 0;
        if (Damage(c) - done <= 0) c.Locals.Ints.Remove(LocalDamage); else c.Locals.Ints[LocalDamage] = Damage(c) - done;
        return done;
    }

    /// <summary>Takes invested essentia away, at random (<paramref name="pick"/>: n to 0..n-1), until what is invested fits the pool.</summary>
    public static void Trim(World w, Creature c, Func<int, int>? pick = null)
    {
        pick ??= n => Random.Shared.Next(n);
        int over = Invested(c) - Pool(w, c);
        if (over <= 0) return;
        var have = ShapedMelds(c);
        var others = Others(c);
        for (; over > 0; over--)
        {
            // Every point invested is one chance, so a receptacle with more in it is likelier to lose one.
            int total = have.Sum(m => m.Essentia) + others.Values.Sum();
            if (total <= 0) break;
            int at = pick(total);
            bool taken = false;
            for (int i = 0; i < have.Count && !taken; i++)
                if (at < have[i].Essentia) { have[i] = have[i] with { Essentia = have[i].Essentia - 1 }; taken = true; }
                else at -= have[i].Essentia;
            foreach (var name in others.Keys.ToList())
            {
                if (taken) break;
                if (at < others[name]) { others[name]--; taken = true; }
                else at -= others[name];
            }
        }
        Store(c, have);
        foreach (var name in Others(c).Keys) c.Locals.Ints.Remove(OtherPrefix + name);
        foreach (var (name, v) in others)
            if (v > 0) c.Locals.Ints[OtherPrefix + name] = v;
        ApplyBonuses(w, c);
        w.MarkChanged(c);
    }

    /// <summary>
    /// What negative levels do to a meldshaper (called now and then, and when a rest has finished): while it has more soulmelds than
    /// it may, one chosen at random is unmelded, with what was invested in it; the essentia is trimmed to the pool. Whatever was
    /// unmelded stays so when the levels go. Returns the soulmelds unmelded.
    /// </summary>
    public static int Enforce(World w, Creature c, Func<int, int>? pick = null)
    {
        if (!Enabled(w)) return 0;
        pick ??= n => Random.Shared.Next(n);
        var have = ShapedMelds(c);
        int gone = 0, limit = TotalMelds(w, c);
        while (have.Count > limit && have.Count > 0) { have.RemoveAt(pick(have.Count)); gone++; }
        if (gone > 0) { Store(c, have); w.MarkChanged(c); }
        Trim(w, c, pick);
        return gone;
    }
}
