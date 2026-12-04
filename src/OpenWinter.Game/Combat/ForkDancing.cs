using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>Request 165: makes every dancing weapon strike once a round (6 seconds), see <see cref="CombatSystem.StartDance"/>.</summary>
public sealed class ForkDancing : IWorldSystem
{
    const float Round = 6f;
    readonly World _world;
    float _wait;

    public ForkDancing(World world) => _world = world;

    public void Step(float dt)
    {
        if ((_wait += dt) < Round) return;
        _wait = 0;
        var combat = _world.System<CombatSystem>();
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(CombatSystem.Dancing).ToList()) combat.DanceRound(c);
    }
}
