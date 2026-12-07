using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Keeps the pacts of the engine's pact magic (<see cref="ForkBinding"/>) going: every second it finishes the bindings that are due,
/// ends the pacts whose 24 hours are over and puts the pacts' bonuses right (a level gained, a toggle, the sign). The state is the
/// creature's locals, so a loaded game takes it up again by itself; with PRC8's version played (or the classic rules) it takes back
/// whatever the native version gave.
/// </summary>
public sealed class ForkBindingTick : IWorldSystem
{
    const float Tick = 1f, Rescan = 15f;
    readonly World _world;
    readonly HashSet<uint> _creatures = new();
    float _tick, _rescan = Rescan;

    public ForkBindingTick(World world) { _world = world; }
    public int Order => 58;

    public void Step(float dt)
    {
        if ((_rescan += dt) >= Rescan)
        {
            _rescan = 0;
            foreach (var o in _world.AllObjects)
                if (o is Creature c && (c.Locals.Ints.ContainsKey(ForkBinding.LocalCount) || c.Locals.Strings.ContainsKey(ForkBinding.LocalPending)
                    || c.Locals.Strings.ContainsKey(ForkBinding.LocalEffects))) _creatures.Add(c.Id);
        }
        if (_creatures.Count == 0 || (_tick += dt) < Tick) return;
        _tick = 0;
        bool on = ForkBinding.On(_world);
        foreach (uint id in _creatures.ToList())
        {
            if (_world.Get<Creature>(id) is not { IsDestroyed: false } c) { _creatures.Remove(id); continue; }
            if (on) ForkBinding.Tick(_world, c);
            ForkBinding.Apply(_world, c);
            if (!c.Locals.Ints.ContainsKey(ForkBinding.LocalCount) && !c.Locals.Strings.ContainsKey(ForkBinding.LocalPending)) _creatures.Remove(id);
        }
    }

    /// <summary>Watches a creature at once (a binding just began).</summary>
    public void Watch(Creature c) => _creatures.Add(c.Id);
}
