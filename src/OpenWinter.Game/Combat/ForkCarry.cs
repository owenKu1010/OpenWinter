using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// One creature carrying others along (request 84: an air elemental's whirlwind, a water elemental's vortex; MM 3.5).
/// <see cref="Carry"/> puts the carried creature beside its carrier every frame; it can't move on its own but can still
/// be attacked. Each round the carrier's local string <see cref="ScriptLocal"/> runs once for each creature it carries,
/// with the carrier as OBJECT_SELF and the carried creature on the carrier's local object <see cref="CarryingLocal"/>
/// (damage, the Reflex save to break free: the script lets go with <see cref="Drop"/>). The carried creature is set down
/// when the carrier dies or leaves the area, when the time runs out, or when the hold is taken off. The hold is an effect
/// renewed each round, so after loading a saved game everyone stands where they were.
/// </summary>
public sealed class ForkCarrySystem : IWorldSystem
{
    /// <summary>The tag of the effect that holds a carried creature.</summary>
    public const string Tag = "OW_CARRIED_BY";
    /// <summary>Carried creature's local object: who carries it.</summary>
    public const string CarrierLocal = "OW_CARRIER";
    /// <summary>Carrier's local string: the script that runs each round for each creature it carries.</summary>
    public const string ScriptLocal = "OW_CARRY_SCRIPT";
    /// <summary>Carrier's local object while that script runs: the creature it is about.</summary>
    public const string CarryingLocal = "OW_CARRYING";
    const float Spacing = 0.6f;

    sealed class Hold
    {
        public uint Carrier;
        public double Until;     // game time; 0 = until let go
        public float Round;
    }

    readonly World _world;
    readonly Dictionary<uint, Hold> _held = new();

    public ForkCarrySystem(World world) { _world = world; }
    public int Order => 55;

    public IEnumerable<Creature> CarriedBy(Creature carrier) =>
        _held.Where(kv => kv.Value.Carrier == carrier.Id).Select(kv => _world.Get<Creature>(kv.Key)).OfType<Creature>();

    public Creature? CarrierOf(Creature c) => _held.TryGetValue(c.Id, out var h) ? _world.Get<Creature>(h.Carrier) : null;

    /// <summary>
    /// <paramref name="carrier"/> picks up <paramref name="carried"/> for <paramref name="seconds"/> (0 or less: until let
    /// go). False when it can't (either dead, in different areas, the same creature, or the carrier itself carried).
    /// </summary>
    public bool Carry(Creature carrier, Creature carried, float seconds = 0)
    {
        if (carrier == carried || carrier.IsDead || carried.IsDead || carrier.IsDestroyed || carried.IsDestroyed
            || carrier.Area == null || carrier.Area != carried.Area || _held.ContainsKey(carrier.Id)) return false;
        Drop(carried);
        _held[carried.Id] = new Hold { Carrier = carrier.Id, Until = seconds > 0 ? _world.GameTime + seconds : 0 };
        carried.Locals.Objects[CarrierLocal] = carrier.Id;
        ActionQueues.Clear(_world, carried);
        Renew(carried, carrier);
        Place(carrier);
        return true;
    }

    /// <summary>Sets the creature down where it is. False when nobody was carrying it.</summary>
    public bool Drop(Creature carried)
    {
        bool was = _held.Remove(carried.Id);
        carried.Locals.Objects.Remove(CarrierLocal);
        _world.System<EffectSystem>().RemoveWhere(carried, e => e.Tag == Tag);
        return was;
    }

    void Renew(Creature carried, Creature carrier)
    {
        var fx = _world.System<EffectSystem>();
        var k = EffectConstants.Of(_world);
        fx.RemoveWhere(carried, e => e.Tag == Tag);
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENEIMMOBILIZE"], SubType = k.Extraordinary, Creator = carrier.Id, Tag = Tag },
            k.Temporary, carried, CombatSystem.RoundSeconds + 1);
    }

    /// <summary>Puts each creature the carrier holds in a ring around it.</summary>
    void Place(Creature carrier)
    {
        var list = CarriedBy(carrier).ToList();
        if (carrier.Area == null) return;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            float angle = carrier.Facing + MathF.PI + i * 2 * MathF.PI / list.Count;
            var pos = carrier.Position + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * Spacing;
            if (Vector3.DistanceSquared(c.Position, pos) < 0.0001f) continue;
            c.Position = pos;
            c.Facing = carrier.Facing;
            carrier.Area.CreatureGrid.Update(c);
            _world.MarkChanged(c);
        }
    }

    public void Step(float dt)
    {
        if (_held.Count == 0) return;
        var carriers = new HashSet<Creature>();
        foreach (var (id, h) in _held.ToList())
        {
            var c = _world.Get<Creature>(id);
            var carrier = _world.Get<Creature>(h.Carrier);
            if (c == null) { _held.Remove(id); continue; }
            if (carrier == null || carrier.IsDead || carrier.IsDestroyed || c.IsDead || c.IsDestroyed || carrier.Area == null
                || carrier.Area != c.Area || !c.Effects.Any(e => e.Tag == Tag) || (h.Until > 0 && _world.GameTime >= h.Until))
            {
                Drop(c);
                continue;
            }
            carriers.Add(carrier);
            if ((h.Round += dt) < CombatSystem.RoundSeconds) continue;
            h.Round = 0;
            Renew(c, carrier);
            if (carrier.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 } script && _world.Scripts != null)
            {
                carrier.Locals.Objects[CarryingLocal] = c.Id;
                _world.Scripts.Run(script, carrier.Id);
                carrier.Locals.Objects.Remove(CarryingLocal);
            }
        }
        foreach (var carrier in carriers) Place(carrier);
    }
}
