using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game;

/// <summary>What a gate holds of an object this step (<see cref="ActGates"/>).</summary>
[Flags]
public enum ActHold
{
    None = 0,
    /// <summary>It does not move, its action queue does not run, and its combat round neither advances nor swings.</summary>
    Hold = 1,
    /// <summary>Its heartbeat does not fire; the first one comes when it is let go.</summary>
    Heartbeat = 2,
    /// <summary>
    /// Delayed and assigned commands it is to run (DelayCommand, AssignCommand) wait: while it is held so they come
    /// due as much later as it was held, in the order they had. They stay in the saved queue.
    /// </summary>
    Commands = 4,
    /// <summary>What its player asks for that would act at once (equip, drop, use, cast, trade) is refused with a line saying so; looking things up still works.</summary>
    Requests = 8,
    /// <summary>Stopped altogether (time stop): all of the above.</summary>
    Everything = Hold | Heartbeat | Commands | Requests,
}

/// <summary>
/// Gates that keep single objects from acting (a fork addition, for turn-based combat): each is asked once per object
/// at the start of a world step. A held creature keeps its path, its queue and its attack order; orders still reach
/// it (ClearAllActions, new actions), it is still hit, hurt and killed, and its events other than the heartbeat still
/// run. The time it is held does not count: its waits run on <see cref="World.ActionGameTime"/> less
/// <see cref="Held"/>, and its combat timers are moved along (<see cref="CombatSystem.Held"/>).
/// Nothing changes while no gate is registered. A save keeps how long each object has been held and not the gates
/// themselves: after a load there are none, and whoever registered them registers them again.
/// </summary>
public sealed class ActGates
{
    readonly World _world;
    // The gates are code, which a save cannot hold: they live on the world, outside what it saves.
    List<Func<GameObject, ActHold>> _gates => _world.ActGateList;
    readonly Dictionary<uint, ActHold> _now = new();
    readonly Dictionary<uint, double> _held = new();
    CombatSystem? _combat;

    internal ActGates(World world) => _world = world;

    public int Count => _gates.Count;

    public void Add(Func<GameObject, ActHold> gate) => _gates.Add(gate);

    public bool Remove(Func<GameObject, ActHold> gate) => _gates.Remove(gate);

    /// <summary>Whether this gate is registered (after a load there are none: whoever owns one looks and adds it again).</summary>
    public bool Asks(Func<GameObject, ActHold> gate) => _gates.Contains(gate);

    public bool HoldsCommands(GameObject o) => _now.Count != 0 && (_now.GetValueOrDefault(o.Id) & ActHold.Commands) != 0;

    public bool HoldsRequests(GameObject o) => _now.Count != 0 && (_now.GetValueOrDefault(o.Id) & ActHold.Requests) != 0;

    /// <summary>What the gates say of an object right now (theirs combined).</summary>
    public ActHold Ask(GameObject o)
    {
        var hold = ActHold.None;
        foreach (var gate in _gates) hold |= gate(o);
        return hold;
    }

    /// <summary>What holds an object during this step: the answer taken at its start.</summary>
    public ActHold Now(GameObject o) => _now.Count == 0 ? ActHold.None : _now.GetValueOrDefault(o.Id);

    public bool Holds(GameObject o) => _now.Count != 0 && (_now.GetValueOrDefault(o.Id) & ActHold.Hold) != 0;

    public bool HoldsHeartbeat(GameObject o) => _now.Count != 0 && (_now.GetValueOrDefault(o.Id) & ActHold.Heartbeat) != 0;

    /// <summary>Seconds an object has been held in all (<see cref="ActHold.Hold"/>).</summary>
    public double Held(GameObject o) => _held.Count == 0 ? 0 : _held.GetValueOrDefault(o.Id);

    /// <summary>Asks the gates about every object for the step of <paramref name="dt"/> seconds that begins.</summary>
    internal void Begin(float dt, float rule)
    {
        _now.Clear();
        if (_gates.Count == 0) return;
        HashSet<uint>? waiting = null;
        foreach (var area in _world.Areas)
            foreach (var o in area.Objects)
            {
                if (o.IsDestroyed) continue;
                var hold = Ask(o);
                if (hold == ActHold.None) continue;
                _now[o.Id] = hold;
                if ((hold & ActHold.Commands) != 0) (waiting ??= new()).Add(o.Id);
                if ((hold & ActHold.Hold) == 0) continue;
                _held[o.Id] = _held.GetValueOrDefault(o.Id) + dt;
                if (o is Creature c) (_combat ??= _world.Systems.OfType<CombatSystem>().FirstOrDefault())?.Held(c, dt);
            }
        if (waiting != null) _world.Scripts?.Postpone(waiting, rule, dt);
    }
}

public sealed partial class World
{
    ActGates? _actGates;
    internal readonly List<Func<GameObject, ActHold>> ActGateList = new();
    /// <summary>Gates that keep single objects from acting (a fork addition); see <see cref="Game.ActGates"/>.</summary>
    public ActGates ActGates => _actGates ??= new ActGates(this);

    // The time the object now acting has been held: its waits don't count it.
    double _actorHeld;

    /// <summary><see cref="ActionGameTime"/> as one object's waits see it: without the time gates held it.</summary>
    public double ActionClock(GameObject o) => Time + _skipped - (_actGates?.Held(o) ?? 0);

    /// <summary>While this is open, <see cref="ActionGameTime"/> is <paramref name="o"/>'s own clock (<see cref="ActionClock"/>).</summary>
    public ActorScope Acting(GameObject o) => new(this, _actGates?.Held(o) ?? 0);

    public readonly struct ActorScope : IDisposable
    {
        readonly World _world;
        readonly double _before;

        internal ActorScope(World world, double held)
        {
            _world = world;
            _before = world._actorHeld;
            world._actorHeld = held;
        }

        public void Dispose() => _world._actorHeld = _before;
    }
}
