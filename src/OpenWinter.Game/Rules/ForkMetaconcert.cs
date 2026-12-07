using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Psionic creatures that pour power points into one pool a conductor manifests from (a fork addition, request 244;
/// XPH metaconcert). Tabletop rules. <see cref="Join"/> takes a member's points into the conductor's pool for a time;
/// each member carries an effect that shows nothing, and leaves when it goes.
/// While it lasts the conductor pays for its powers from the pool first, knows every member's powers, and has +1 a
/// member (itself too) to the save DCs of its powers and to its own saves against powers.
/// A member that leaves early - by a script, its effect ending, dying, or being more than 20 feet from the conductor -
/// takes back the pool divided by the number of members. When the conductor leaves or its effect ends the concert is
/// over: what is left is divided among all, the conductor taking the remainder. Who is too far is looked at whenever
/// the pool is asked for or paid from.
/// </summary>
public static class ForkMetaconcert
{
    public const string Mark = "OW_METACONCERT|", MembersLocal = "OW_METACONCERT", PoolLocal = "OW_METACONCERT_POOL";
    public const int MaxMembers = 10;
    public const int Joined = 1, Classic = 2, NotPsionic = 3, TooFar = 4, Full = 5, TooFewPoints = 6, Elsewhere = 7, NotCreature = -1;
    const float Reach = 20 * 0.3048f;

    static List<uint> Ids(Creature conductor) =>
        conductor.Locals.Strings.GetValueOrDefault(MembersLocal, "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) ? id : GameObject.InvalidId)
            .Where(id => id != GameObject.InvalidId).ToList();

    static void Keep(Creature conductor, List<uint> ids, int pool)
    {
        if (ids.Count == 0)
        {
            conductor.Locals.Strings.Remove(MembersLocal);
            conductor.Locals.Ints.Remove(PoolLocal);
        }
        else
        {
            conductor.Locals.Strings[MembersLocal] = string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            conductor.Locals.Ints[PoolLocal] = Math.Max(0, pool);
        }
        conductor.Locals.Touch(MembersLocal);
        conductor.Locals.Touch(PoolLocal);
    }

    static uint MarkedFor(Effect e) =>
        e.Strings.Length >= 4 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
        && uint.TryParse(s.AsSpan(Mark.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) ? id : GameObject.InvalidId;

    /// <summary>How many are in the concert the creature conducts (itself too); 0 when it conducts none.</summary>
    public static int Count(Creature c) => c.Locals.Strings.ContainsKey(MembersLocal) ? Ids(c).Count : 0;

    /// <summary>The conductor of the concert the creature is in (itself when it conducts), or null.</summary>
    public static Creature? ConductorOf(World w, Creature c)
    {
        foreach (var e in c.Effects)
            if (MarkedFor(e) is var id && id != GameObject.InvalidId && w.Get<Creature>(id) is { } conductor && Ids(conductor).Contains(c.Id)) return conductor;
        return null;
    }

    /// <summary>The members of the concert the creature conducts, itself first.</summary>
    public static List<Creature> Members(World w, Creature conductor) =>
        Ids(conductor).Select(id => w.Get<Creature>(id)).Where(m => m != null).Select(m => m!).OrderBy(m => m == conductor ? 0 : 1).ToList();

    /// <summary>
    /// Takes <paramref name="points"/> of the member's power points into the conductor's pool for <paramref name="seconds"/>.
    /// The first to join a conductor starts its concert (the conductor is in it from then, with no points until it
    /// joins itself); joining again adds points. The duration is each member's own.
    /// </summary>
    public static int Join(World w, Creature conductor, Creature member, int points, float seconds)
    {
        if (!ForkPsionics.On(w)) return Classic;
        if (!ForkPsionics.IsPsionic(w, member) || !ForkPsionics.IsPsionic(w, conductor) || member.IsDead || conductor.IsDead) return NotPsionic;
        if (member.Area != conductor.Area || Vector3.Distance(member.Position, conductor.Position) > Reach + 0.01f) return TooFar;
        if (ConductorOf(w, conductor) is { } above && above != conductor) return Elsewhere;
        if (ConductorOf(w, member) is { } other && other != conductor) return Elsewhere;
        var ids = Ids(conductor);
        int need = (ids.Contains(member.Id) ? 0 : 1) + (ids.Contains(conductor.Id) || member == conductor ? 0 : 1);
        if (ids.Count + need > MaxMembers) return Full;
        points = Math.Max(0, points);
        // The member's own points only: a conductor doesn't pour its pool back into itself.
        int own = ForkPsionics.PointsLeft(w, member) - (member == conductor ? Pool(w, conductor) : 0);
        if (points > own) return TooFewPoints;
        int pool = PoolOf(conductor);
        foreach (var who in member == conductor ? new[] { conductor } : new[] { conductor, member })
        {
            if (ids.Contains(who.Id)) continue;
            ids.Add(who.Id);
            Keep(conductor, ids, pool);
            Carry(w, conductor, who, seconds);
        }
        if (points > 0)
        {
            SpendOwn(w, member, points, conductor);
            Keep(conductor, ids, pool + points);
        }
        return Joined;
    }

    static int PoolOf(Creature conductor) => Math.Max(0, conductor.Locals.Ints.GetValueOrDefault(PoolLocal));

    // A conductor's own points, past its pool: the pool is set aside while they are taken.
    static void SpendOwn(World w, Creature member, int points, Creature conductor)
    {
        if (member != conductor) { ForkPsionics.Spend(w, member, points); return; }
        int pool = PoolOf(conductor);
        conductor.Locals.Ints[PoolLocal] = 0;
        ForkPsionics.Spend(w, member, points);
        conductor.Locals.Ints[PoolLocal] = pool;
    }

    static void Carry(World w, Creature conductor, Creature member, float seconds)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Supernatural, Creator = conductor.Id };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + conductor.Id.ToString(CultureInfo.InvariantCulture);
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, member, seconds);
    }

    /// <summary>The member leaves its concert (the conductor: ends it). False when it is in none.</summary>
    public static bool Leave(World w, Creature member)
    {
        if (ConductorOf(w, member) is not { } conductor) return false;
        var fx = w.System<EffectSystem>();
        foreach (var e in member.Effects.Where(e => MarkedFor(e) == conductor.Id).ToList()) fx.Remove(member, e);
        return true;
    }

    /// <summary>EffectSystem: a member's effect has gone - it leaves with its share, or the concert ends with the conductor's.</summary>
    public static void Removed(World w, Effect e, GameObject target)
    {
        uint id = MarkedFor(e);
        if (id == GameObject.InvalidId || target is not Creature member || w.Get<Creature>(id) is not { } conductor) return;
        var ids = Ids(conductor);
        if (!ids.Contains(member.Id)) return;
        if (member.Effects.Any(x => x != e && MarkedFor(x) == id)) return;      // joined again: still in
        int pool = PoolOf(conductor);
        if (member != conductor)
        {
            int share = pool / ids.Count;
            ids.Remove(member.Id);
            Keep(conductor, ids, pool - share);
            if (!member.IsDestroyed) ForkPsionics.GiveBack(member, share);
            return;
        }
        var all = Members(w, conductor);
        int each = pool / Math.Max(1, ids.Count);
        Keep(conductor, new List<uint>(), 0);                                   // over: the members' effects find nothing to do
        var fx = w.System<EffectSystem>();
        foreach (var m in all)
        {
            if (m == conductor) continue;
            if (!m.IsDestroyed) ForkPsionics.GiveBack(m, each);
            pool -= each;
            foreach (var x in m.Effects.Where(x => MarkedFor(x) == id).ToList()) fx.Remove(m, x);
        }
        if (!conductor.IsDestroyed) ForkPsionics.GiveBack(conductor, pool);     // its share and the remainder
    }

    static void Prune(World w, Creature conductor)
    {
        foreach (uint id in Ids(conductor))
        {
            if (id == conductor.Id) continue;
            var m = w.Get<Creature>(id);
            if (m == null) { var ids = Ids(conductor); ids.Remove(id); Keep(conductor, ids, PoolOf(conductor)); continue; }
            if (m.IsDead || m.IsDestroyed || m.Area != conductor.Area || Vector3.Distance(m.Position, conductor.Position) > Reach + 0.01f) Leave(w, m);
        }
    }

    /// <summary>The points in the pool of the concert the creature conducts; 0 when it conducts none.</summary>
    public static int Pool(World w, Creature c)
    {
        if (!c.Locals.Strings.ContainsKey(MembersLocal)) return 0;
        Prune(w, c);
        return PoolOf(c);
    }

    /// <summary>Pays up to <paramref name="points"/> from the pool the creature conducts; returns what is still to pay.</summary>
    public static int Spend(World w, Creature c, int points)
    {
        int pool = Pool(w, c);
        if (points <= 0 || pool <= 0) return points;
        int take = Math.Min(points, pool);
        Keep(c, Ids(c), pool - take);
        return points - take;
    }

    /// <summary>The powers the other members learnt, which their conductor knows while the concert lasts.</summary>
    public static IEnumerable<(int Spell, int Level)> Shared(World w, Creature conductor)
    {
        if (!conductor.Locals.Strings.ContainsKey(MembersLocal)) yield break;
        foreach (var m in Members(w, conductor))
        {
            if (m == conductor) continue;
            foreach (var p in ForkPowerTheft.Known(w, m)) yield return (p.Spell, p.Level);
        }
    }

    /// <summary>The land speed (feet per round) a group of two or more in a concert is held to (不照书清单·追加五: "the whole group moves at 10 feet").</summary>
    public const int GroupSpeedFeet = 10;

    /// <summary>The cap the concert puts on a member's land speed, in feet per round, or null: it is in a concert of two or more. Tabletop rules (no concert exists under classic rules).</summary>
    public static int? SpeedCapFeet(World w, Creature c) =>
        c.Effects.Count > 0 && ConductorOf(w, c) is { } conductor && Count(conductor) >= 2 ? GroupSpeedFeet : null;

    /// <summary>The nth member of the concert the creature is in (0: its conductor, then the others in the order they joined), or null.</summary>
    public static Creature? MemberAt(World w, Creature c, int index)
    {
        if (ConductorOf(w, c) is not { } conductor) return null;
        Prune(w, conductor);
        var members = Members(w, conductor);
        return index >= 0 && index < members.Count ? members[index] : null;
    }

    /// <summary>
    /// Splits an experience cost of the conductor's power among the members of its concert, each paying an equal part and the conductor the remainder.
    /// Nobody loses a level for it: if any one's share would take it below the experience of its level, nothing is spent. Returns what was spent (0 for a creature
    /// in no concert, or one of one, which pays nothing here), or -1 when someone could not pay.
    /// </summary>
    public static int SpendXp(World w, Creature c, int xp)
    {
        if (xp <= 0 || ConductorOf(w, c) is not { } conductor) return 0;
        Prune(w, conductor);
        var members = Members(w, conductor);
        if (members.Count < 2) return 0;
        if (ForkCheat.NoCost(c)) return xp;
        int share = xp / members.Count, rest = xp - share * members.Count;
        int Part(Creature m) => share + (m == conductor ? rest : 0);
        foreach (var m in members)
            if (m.Experience - Part(m) < CreatureRules.XPForLevel(w, Math.Max(1, m.TotalLevel))) return -1;
        foreach (var m in members) CreatureRules.SetXP(w, m, m.Experience - Part(m));
        return xp;
    }

    /// <summary>What a conductor's saves against a power gain: 1 a member.</summary>
    public static int SaveBonus(World w, Creature c, int spell)
    {
        int count = Count(c);
        if (count == 0 || spell < 0) return 0;
        var powers = w.Resources.TwoDA("fork_powers");
        for (int r = 0; r < powers.RowCount; r++)
            if (powers.GetInt(r, "Spell", -1) == spell) return count;
        return 0;
    }
}
