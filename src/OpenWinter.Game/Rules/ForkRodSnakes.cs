using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Rod of the Python while it is thrown down or a snake (<see cref="ForkRods.Python"/>): every second it makes the snake when the round is over,
/// and turns the snake back into the rod when it is called back (the full round of the request "rod-recall" is up), slain, gone, or beyond 100 feet of
/// the holder or in another area. The state is in the rod's item ints (OW_ROD_SNAKE_AT the world second the snake comes, OW_ROD_SNAKE its id,
/// OW_ROD_HOLDER the holder, OW_ROD_RECALL when the recall is done), so a rod found with them after a load is taken up at the next tick.
/// </summary>
public sealed class ForkRodSnakes : IWorldSystem
{
    readonly World _w;
    readonly HashSet<uint> _rods = new();
    float _timer;
    bool _scanned;

    public ForkRodSnakes(World w) => _w = w;
    public int Order => 106;

    /// <summary>A rod thrown down: it is watched from now.</summary>
    public void Watch(Item rod) => _rods.Add(rod.Id);

    /// <summary>The rod this holder has thrown down (null: none).</summary>
    public Item? Of(Creature holder)
    {
        Scan();
        foreach (uint id in _rods)
            if (_w.Get<Item>(id) is { IsDestroyed: false } rod && rod.Locals.Ints.GetValueOrDefault(ForkRods.HolderLocal) == (int)holder.Id) return rod;
        return null;
    }

    void Scan()
    {
        if (_scanned) return;
        _scanned = true;
        foreach (var rod in _w.AllObjects.OfType<Item>())
            if (rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeAtLocal) != 0 || rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal) != 0) _rods.Add(rod.Id);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 1f;
        Tick();
    }

    public void Tick()
    {
        Scan();
        foreach (uint id in _rods.ToList())
        {
            if (_w.Get<Item>(id) is not { IsDestroyed: false } rod || rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeAtLocal) == 0 && rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal) == 0)
            {
                _rods.Remove(id);
                continue;
            }
            Check(rod);
            if (rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeAtLocal) == 0 && rod.Locals.Ints.GetValueOrDefault(ForkRods.SnakeLocal) == 0) _rods.Remove(id);
        }
    }

    void Check(Item rod)
    {
        var ints = rod.Locals.Ints;
        var holder = _w.Get<Creature>((uint)ints.GetValueOrDefault(ForkRods.HolderLocal));
        uint snakeId = (uint)ints.GetValueOrDefault(ForkRods.SnakeLocal);
        if (snakeId == 0)
        {
            if (_w.Time < ints.GetValueOrDefault(ForkRods.SnakeAtLocal)) return;
            if (holder == null || holder.IsDestroyed || holder.IsDead) ForkRods.Revert(_w, rod, slain: false);
            else ForkRods.Spawn(_w, rod, holder);
            return;
        }
        var snake = _w.Get<Creature>(snakeId);
        if (snake == null || snake.IsDestroyed) { ForkRods.Revert(_w, rod, slain: false); return; }
        if (snake.IsDead) { ForkRods.Revert(_w, rod, slain: true); return; }
        int recall = ints.GetValueOrDefault(ForkRods.RecallLocal);
        if (recall != 0 && _w.Time >= recall) { ForkRods.Revert(_w, rod, slain: false); return; }
        if (holder == null || holder.IsDestroyed || holder.Area != snake.Area || Vector3.Distance(holder.Position, snake.Position) > ForkRods.SnakeLeash)
            ForkRods.Revert(_w, rod, slain: false);
    }
}
