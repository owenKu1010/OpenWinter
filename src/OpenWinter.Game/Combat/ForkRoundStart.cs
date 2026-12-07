using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 706-14, the real-time half of <see cref="ForkTurnBased.RoundStartEvent"/>: a creature with the local int
/// OW_ROUND_WATCH above 0 that is in no turn-based encounter gets the event every 6 seconds. In an encounter it gets it as
/// each of its turns opens, whether it has the local or not.
/// </summary>
public sealed class ForkRoundStart(World world) : IWorldSystem
{
    public const string WatchLocal = "OW_ROUND_WATCH";
    readonly Dictionary<uint, double> _next = new();
    float _wait;

    /// <summary>Test hook: the event is about to fire for the creature in real time.</summary>
    public static Action<Creature>? Fired;

    public void Step(float dt)
    {
        if ((_wait += dt) < 0.5f) return;
        _wait = 0;
        var turns = world.System<ForkTurnBased>();
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => x.Locals.Ints.GetValueOrDefault(WatchLocal) > 0).ToList())
        {
            if (c.IsDestroyed || turns.Involves(c)) { _next.Remove(c.Id); continue; }
            if (!_next.TryGetValue(c.Id, out double at)) { _next[c.Id] = world.Time + ForkTurnOrder.RoundSeconds; continue; }
            if (world.Time < at) continue;
            _next[c.Id] = at + ForkTurnOrder.RoundSeconds;
            Fired?.Invoke(c);
            Nwnx.NwnxEvent.Begin(world, ForkTurnBased.RoundStartEvent, c)?.Add("CREATURE", c).Add("TURNBASED", 0).Fire();
        }
    }
}
