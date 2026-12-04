using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 124 (Frostburn p.67, 99): walking on ice (frozen terrain, <see cref="Terrain.Frozen"/>) is a Balance check. Under the
/// tabletop rules a creature that has kept moving on frozen ground for a round (6 seconds) makes a Balance check, DC
/// <see cref="Dc"/>; failing it throws the creature to the ground for <see cref="FallSeconds"/>. A creature that flies, swims,
/// burrows or floats (<see cref="ForkTerrain.Unhampered"/>) isn't asked, and neither is one whose creature local int
/// <see cref="WalkLocal"/> (OW_ICE_WALK, the ice skate's gift) isn't 0: it needs no check. A game without a Balance skill row
/// in skills.2da (matched by label) asks for a Dexterity check instead.
/// </summary>
public sealed class ForkIce : IWorldSystem
{
    public const string WalkLocal = "OW_ICE_WALK";
    public const int Dc = 10;
    public const float FallSeconds = 3f, Round = 6f;
    const float Interval = 1f, Moved = 0.5f;

    sealed class State { public Vector3 At; public float Walked; }
    readonly ConditionalWeakTable<Creature, State> _states = new();
    readonly World _world;
    float _wait;

    public ForkIce(World world) => _world = world;

    /// <summary>Whether the creature needs no Balance check on ice.</summary>
    public static bool Walks(Creature c) => c.Locals.Ints.GetValueOrDefault(WalkLocal) != 0;

    /// <summary>The check: Balance when the game has the skill, else a Dexterity check (d20 + modifier).</summary>
    bool Balances(Creature c, int balance) =>
        balance >= 0 ? CreatureRules.SkillCheck(_world, c, balance, Dc)
        : Random.Shared.Next(20) + 1 + CreatureRules.AbilityModifier(_world, c, NwRules.AbilityDex) >= Dc;

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        float elapsed = _wait; _wait = 0;
        if (!Combat.ForkClassRules.Pnp(_world)) return;
        int balance = _world.Resources.TwoDA("skills").Find("Label", "Balance");
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
        {
            if (c.Area == null || c.IsDead || c.IsDestroyed) continue;
            var s = _states.GetOrCreateValue(c);
            bool moved = Vector3.Distance(s.At, c.Position) > Moved; s.At = c.Position;
            if (!moved || Walks(c) || ForkTerrain.Unhampered(_world, c) || ForkTerrain.Of(_world, c) != Terrain.Frozen) { s.Walked = 0; continue; }
            if ((s.Walked += elapsed) < Round) continue;
            s.Walked = 0;
            if (Balances(c, balance)) continue;
            var k = EffectConstants.Of(_world);
            var e = new Effect { Type = k["EFFECT_TYPE_KNOCKDOWN"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1 };
            _world.System<EffectSystem>().Apply(e, k.Temporary, c, FallSeconds);
            if (c.HasPlayer) _world.Output?.SendMessage(c, "You slip on the ice.");
        }
    }
}
