using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Players;

/// <summary>What a creature left to itself does about its leader.</summary>
public enum StandInMode
{
    /// <summary>Keeps near the leader.</summary>
    Follow,
    /// <summary>Stays where it is.</summary>
    Stay,
}

/// <summary>
/// A plain stand-in for a creature nobody is driving (a fork addition, request 80): it follows a leader and answers a
/// fight with ordinary attacks, with no module script. Written for a player's own character while the player drives a
/// companion (<see cref="FamiliarPossession.ControlCompanion"/>), but any creature can be given one. It casts nothing,
/// uses no item and opens nothing. It does nothing while a connection drives the creature, and isn't saved.
/// </summary>
public sealed class ForkStandIn : IWorldSystem
{
    sealed class State
    {
        public uint Leader;
        public float Distance;
        public StandInMode Mode;
        public bool Attack;
        public float Wait;
    }

    /// <summary>How far from itself the stand-in looks for an enemy to answer, in metres.</summary>
    public const float Reach = 15f;
    const float Every = 0.5f;

    readonly World _world;
    readonly Dictionary<uint, State> _states = [];

    public ForkStandIn(World world)
    {
        _world = world;
        world.ObjectRemoved += o => { if (o.IsDestroyed) _states.Remove(o.Id); };
    }

    /// <summary>Gives a creature the stand-in, or changes the one it has. Distance is the follow distance in metres.</summary>
    public void Set(Creature c, GameObject? leader, StandInMode mode = StandInMode.Follow, bool attack = true, float distance = 3f)
    {
        _states[c.Id] = new State { Leader = leader?.Id ?? GameObject.InvalidId, Distance = Math.Max(0.5f, distance), Mode = mode, Attack = attack };
        if (!c.IsControlled) DropFollow(c);
    }

    /// <summary>Takes the stand-in away; the follow it began ends, an attack it began is left to finish.</summary>
    public void Clear(Creature c)
    {
        if (_states.Remove(c.Id)) DropFollow(c);
    }

    public bool Has(Creature c) => _states.ContainsKey(c.Id);

    /// <summary>The stand-in a creature has: its leader, mode and whether it fights back; null when it has none.</summary>
    public (uint Leader, StandInMode Mode, bool Attack, float Distance)? Of(Creature c) =>
        _states.TryGetValue(c.Id, out var s) ? (s.Leader, s.Mode, s.Attack, s.Distance) : null;

    void DropFollow(Creature c)
    {
        foreach (var follow in c.Actions.OfType<CommandFunctions.FollowAction>().ToList())
        {
            follow.Cancel(_world, c);
            c.Actions.Remove(follow);
        }
    }

    public void Step(float dt)
    {
        if (_states.Count == 0) return;
        foreach (var (id, s) in _states.ToList())
        {
            if ((s.Wait -= dt) > 0) continue;
            s.Wait = Every;
            if (_world.Get(id) is not Creature c || c.IsDestroyed) { _states.Remove(id); continue; }
            if (c.IsControlled || c.IsDead || c.Area == null || !ActionQueues.Accepts(c)) continue;
            Think(c, s);
        }
    }

    void Think(Creature c, State s)
    {
        var leader = _world.Get(s.Leader) as Creature;
        var current = c.Actions.FirstOrDefault();
        if (current is AttackAction) return;
        if (s.Attack && (c.InCombat || leader is { InCombat: true }) && Enemy(c, leader) is { } foe)
        {
            ActionQueues.Clear(_world, c);
            c.Actions.Add(new AttackAction { Target = foe.Id });
            _world.System<CombatSystem>().EnterCombat(c, foe);
            return;
        }
        // Anything else it is doing (an order queued before the player left, a script's action) is left to finish.
        if (current != null && current is not CommandFunctions.FollowAction) return;
        if (s.Mode != StandInMode.Follow || leader == null || leader.IsDestroyed || leader == c)
        {
            if (current != null) DropFollow(c);
            return;
        }
        if (current is CommandFunctions.FollowAction { } follow && follow.Leader == leader.Id && follow.Distance == s.Distance) return;
        DropFollow(c);
        c.Actions.Add(new CommandFunctions.FollowAction { Leader = leader.Id, Distance = s.Distance });
    }

    /// <summary>The nearest living enemy it can see within <see cref="Reach"/> of itself, or of its leader when that is in the same area.</summary>
    Creature? Enemy(Creature c, Creature? leader)
    {
        Creature? best = null; float bestDistance = float.MaxValue;
        foreach (var other in c.Area!.Objects.OfType<Creature>())
        {
            if (other == c || other.IsDestroyed || HitPoints.IsDead(other) || !_world.Factions.IsEnemyOf(c, other)) continue;
            float d = Vector3.Distance(c.Position, other.Position);
            float near = leader != null && leader.Area == c.Area ? Math.Min(d, Vector3.Distance(leader.Position, other.Position)) : d;
            if (near > Reach || d >= bestDistance || !CombatVision.CanSee(_world, c, other)) continue;
            best = other; bestDistance = d;
        }
        return best;
    }
}
