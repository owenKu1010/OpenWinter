using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 13 (XPH Astral Caravan and Astral Traveler, tabletop rules): the journey through the Astral Plane as a state the
/// engine keeps. A leader begins it (<see cref="Begin"/>) with the creatures that show the Astral Traveler power (creature int
/// OW_ASTRAL_TRAVELER = 1) joined hand in hand with it: each within <see cref="ChainReach"/> metres of the one before. Moving the party into the
/// Astral Plane, and out at the end, is the module's (OW_PlaneTravel); the engine keeps the book's rules for the way:
/// the chain (unless the leader paid for the membrane, flag 1): a link more than ChainReach long for 2 rounds in a row ends the journey,
/// the party stranded where it is; every 24 hours (12 with the membrane) the leader makes a Knowledge (Planes) check against DC 20 (creature
/// int OW_ASTRAL_DC; the leader may take 10) plus the modifier given at the start (what is known of the destination); 6 successes within 12
/// days end it with the leader arrived, 10 to 1000 miles (1d% x 10) from where it aimed (leader int OW_ASTRAL_MILES). Each traveler's
/// int OW_ASTRAL_SPEED is the speed in feet others see it go at (30, 40 with the membrane) and OW_ASTRAL_CORD 1 says the silver cord is
/// still on. An end (arrived, stranded, dismissed, ended by <see cref="End"/>) clears those and runs the module's script named by the
/// string OW_ON_ASTRAL_END with the leader as OBJECT_SELF, the leader's string OW_ASTRAL_RESULT saying which. Not saved.
/// </summary>
public sealed class ForkAstralJourney : IWorldSystem
{
    public const string TravelerLocal = "OW_ASTRAL_TRAVELER", SpeedLocal = "OW_ASTRAL_SPEED", CordLocal = "OW_ASTRAL_CORD",
        DcLocal = "OW_ASTRAL_DC", ResultLocal = "OW_ASTRAL_RESULT", MilesLocal = "OW_ASTRAL_MILES", EndScript = "OW_ON_ASTRAL_END";
    public const int SkillPlanes = 58, Needed = 6, WindowDays = 12, BreakRounds = 2, DefaultDc = 20;
    public const float ChainReach = 2f, Round = 6f;
    /// <summary>Results of <see cref="Begin"/>.</summary>
    public const int Begun = 1, Already = -2, Classic = -3, BadArgument = -4;

    sealed class Journey
    {
        public Creature Leader = null!;
        public List<Creature> Members = [];
        public bool Membrane;
        public int Modifier;
        public long NextCheckMs;
        public List<long> Successes = [];
        public int Broken;
    }

    readonly World _world;
    readonly Dictionary<uint, Journey> _journeys = new();
    float _round;
    /// <summary>Tests put the check here (the leader, the DC it has to meet; true = passed); null is the leader's Knowledge (Planes) check.</summary>
    public static Func<Creature, int, bool>? Check;

    public ForkAstralJourney(World world) => _world = world;

    public static ForkAstralJourney Of(World w) => w.System<ForkAstralJourney>();

    /// <summary>
    /// The leader begins a journey with the travelers around it (flag 1 = the membrane: no hand-holding, speed 40, a check every 12 hours),
    /// <paramref name="modifier"/> the Knowledge (Planes) modifier for what is known of the destination.
    /// <see cref="Begun"/> or why not.
    /// </summary>
    public int Begin(Creature leader, int flags, int modifier)
    {
        if (!ForkClassRules.Pnp(_world)) return Classic;
        if (leader.IsDestroyed || leader.IsDead || leader.Area == null) return BadArgument;
        if (_journeys.ContainsKey(leader.Id) || _journeys.Values.Any(j => j.Members.Contains(leader))) return Already;
        bool membrane = (flags & 1) != 0;
        var j = new Journey { Leader = leader, Membrane = membrane, Modifier = modifier };
        // The travelers join the chain nearest first, each within reach of one already in it.
        var pool = _world.AllObjects.OfType<Creature>().Where(c => c != leader && c.Area == leader.Area && !c.IsDead && !c.IsDestroyed
            && c.Locals.Ints.GetValueOrDefault(TravelerLocal) != 0 && !_journeys.Values.Any(o => o.Members.Contains(c))).ToList();
        var chain = new List<Creature> { leader };
        float reach = membrane ? 2 * ChainReach : ChainReach;
        for (bool grew = true; grew && pool.Count > 0;)
        {
            grew = false;
            var next = pool.Where(c => chain.Any(m => Vector3.Distance(m.Position, c.Position) <= reach)).OrderBy(c => chain.Min(m => Vector3.Distance(m.Position, c.Position))).FirstOrDefault();
            if (next != null) { chain.Add(next); pool.Remove(next); grew = true; }
        }
        j.Members = chain;                                    // leader first, then the order they hold hands in
        long hours = (membrane ? 12 : 24) * _world.Clock.HourMs;
        j.NextCheckMs = _world.Clock.TotalMs + hours;
        _journeys[leader.Id] = j;
        foreach (var c in chain)
        {
            SetInt(c, SpeedLocal, membrane ? 40 : 30);
            SetInt(c, CordLocal, 1);
        }
        return Begun;
    }

    /// <summary>The members of the leader's journey, leader first; empty when it has none.</summary>
    public IReadOnlyList<Creature> Members(Creature leader) => _journeys.TryGetValue(leader.Id, out var j) ? j.Members : [];

    /// <summary>The checks the leader has passed in the last 12 days, or -1 when it is not on a journey.</summary>
    public int Progress(Creature leader)
    {
        if (!_journeys.TryGetValue(leader.Id, out var j)) return -1;
        Drop(j);
        return j.Successes.Count;
    }

    /// <summary>Ends the leader's journey with that result ("dismissed", "dispelled", ...); false when it has none.</summary>
    public bool End(Creature leader, string result)
    {
        if (!_journeys.Remove(leader.Id, out var j)) return false;
        Finish(j, result, 0);
        return true;
    }

    /// <summary>One traveller leaves its journey (request 642: its silver cord); the leader leaving ends the journey.</summary>
    public void Drop(Creature traveler, string result)
    {
        if (_journeys.ContainsKey(traveler.Id)) { End(traveler, result); return; }
        foreach (var j in _journeys.Values) j.Members.Remove(traveler);
        Forget(traveler, SpeedLocal); Forget(traveler, CordLocal);
    }

    void Finish(Journey j, string result, int miles)
    {
        foreach (var c in j.Members) { Forget(c, SpeedLocal); Forget(c, CordLocal); }
        j.Leader.Locals.Strings[ResultLocal] = result; j.Leader.Locals.Touch(ResultLocal);
        if (miles > 0) SetInt(j.Leader, MilesLocal, miles); else Forget(j.Leader, MilesLocal);
        if (_world.Module.Locals.Strings.TryGetValue(EndScript, out var script) && script.Length > 0) _world.Scripts?.Run(script, j.Leader.Id);
    }

    void Drop(Journey j)
    {
        long cutoff = _world.Clock.TotalMs - WindowDays * 24 * _world.Clock.HourMs;
        j.Successes.RemoveAll(t => t < cutoff);
    }

    public void Step(float dt)
    {
        if (_journeys.Count == 0) return;
        _round += dt;
        bool round = _round >= Round;
        if (round) _round -= Round;
        foreach (var j in _journeys.Values.ToList())
        {
            if (j.Leader.IsDestroyed || j.Leader.IsDead) { _journeys.Remove(j.Leader.Id); Finish(j, "stranded", 0); continue; }
            j.Members.RemoveAll(m => m != j.Leader && (m.IsDestroyed || m.IsDead));
            if (round && !j.Membrane)
            {
                bool intact = true;
                for (int i = 1; i < j.Members.Count && intact; i++)
                    intact = j.Members[i].Area == j.Members[i - 1].Area && Vector3.Distance(j.Members[i].Position, j.Members[i - 1].Position) <= ChainReach;
                j.Broken = intact ? 0 : j.Broken + 1;
                if (j.Broken >= BreakRounds) { _journeys.Remove(j.Leader.Id); Finish(j, "stranded", 0); continue; }
            }
            long every = (j.Membrane ? 12 : 24) * _world.Clock.HourMs;
            while (_world.Clock.TotalMs >= j.NextCheckMs)
            {
                j.NextCheckMs += every;
                int dc = j.Leader.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var set ? set : DefaultDc;
                // The leader may take 10 but never 20: the better of the roll and a 10.
                bool ok = Check != null ? Check(j.Leader, dc - j.Modifier)
                    : CreatureRules.SkillCheck(_world, j.Leader, Row(), dc - j.Modifier, n => Math.Max(Random.Shared.Next(n), 9));
                if (ok) j.Successes.Add(_world.Clock.TotalMs);
                Drop(j);
                if (j.Successes.Count >= Needed)
                {
                    _journeys.Remove(j.Leader.Id);
                    Finish(j, "arrived", 10 * _world.System<CombatSystem>().Dice.Roll(100));
                    break;
                }
            }
        }
    }

    /// <summary>The skills.2da row of Knowledge (Planes): found by its label, 58 where the table has no such label.</summary>
    int Row() => _world.System<Skills.SkillSystem>().Found("KnowPlanes") is >= 0 and var found ? found : SkillPlanes;

    static void SetInt(Creature c, string name, int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }
    static void Forget(Creature c, string name) { if (c.Locals.Ints.Remove(name) | c.Locals.Strings.Remove(name)) c.Locals.Touch(name); }
}
