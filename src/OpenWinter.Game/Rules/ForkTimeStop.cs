using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Time Stop by the 3.5 text (a fork addition; under the classic rules a time stop still never lands, as on nwserver).
/// While a creature has a time stop effect, every other creature of its area without one (or an immunity to it) is out
/// of time (<see cref="Creature.OutOfTime"/>): it doesn't act (<see cref="ActGates"/>) or notice anything, no time passes
/// for the effects on it, and nothing from those who do act touches it or what it carries. What was already on its
/// way to it, or from it, waits until it is let go. Areas of effect leave it alone until then.
/// </summary>
public sealed class ForkTimeStop : IWorldSystem
{
    /// <summary>vfx_persistent.2da row (VFX_PER_NEW_TIMESTOP) PRC's scripts use for a time stop of their own.</summary>
    const int PrcAura = 140;
    public const string Refusal = "You can't affect it while time is stopped.";

    sealed class Waiting
    {
        public Effect Effect = null!;
        public int DurationType;
        public uint Target;
        public float Duration;
    }

    readonly World _world;
    readonly HashSet<uint> _stoppers = new();
    readonly HashSet<uint> _held = new();
    readonly List<Waiting> _waiting = new();
    double _ruleTime;

    public ForkTimeStop(World world) => _world = world;

    public int Order => -50;     // before effects run out or tick

    public static bool Pnp(World w) => !ForkMetaMagic.Classic(w);

    /// <summary>EffectAreaOfEffect: PRC's local time stop is a time stop, whatever its switches say.</summary>
    public static bool IsPrcAura(World w, int row) => row == PrcAura && Pnp(w);

    static ActHold Gate(GameObject o) => o is Creature { OutOfTime: true } ? ActHold.Hold | ActHold.Heartbeat : ActHold.None;

    public static bool HeldFrom(GameObject? target, GameObject? by) =>
        target is Creature { OutOfTime: true } t && t != by && by is not Creature { OutOfTime: true };

    /// <summary>A time stop landed on a creature.</summary>
    internal void Landed(Creature c)
    {
        _stoppers.Add(c.Id);
        Refresh();
    }

    bool Stops(Creature c) => !c.IsDestroyed && !c.IsDead && c.Area != null && Free(c);

    static bool Free(Creature c)
    {
        foreach (var e in c.Effects) if (e.Type is CombatK.EffectTimeStop && !e.Hidden) return true;
        return false;
    }

    bool Immune(Creature c)
    {
        int type = EffectConstants.Of(_world)["EFFECT_TYPE_TIMESTOP_IMMUNITY"];
        foreach (var e in c.Effects) if (e.Type == type) return true;
        return false;
    }

    void Refresh()
    {
        bool pnp = Pnp(_world);
        _stoppers.RemoveWhere(id => !pnp || _world.Get(id) is not Creature c || !Stops(c));
        var now = new HashSet<uint>();
        foreach (var area in _stoppers.Select(id => ((Creature)_world.Get(id)!).Area!).Distinct().ToList())
            foreach (var o in area.Objects)
                if (o is Creature c && !c.IsDestroyed && !Free(c) && !Immune(c) && !(c.Player?.IsDM ?? false)) now.Add(c.Id);
        foreach (var id in _held) if (!now.Contains(id) && _world.Get(id) is Creature c) c.OutOfTime = false;
        foreach (var id in now) ((Creature)_world.Get(id)!).OutOfTime = true;
        _held.Clear();
        _held.UnionWith(now);
        if (_held.Count > 0 && !_world.ActGates.Asks(Gate)) _world.ActGates.Add(Gate);
        else if (_held.Count == 0 && _world.ActGates.Asks(Gate)) _world.ActGates.Remove(Gate);
    }

    public void Step(float dt)
    {
        double passed = _world.RuleTime - _ruleTime;
        _ruleTime = _world.RuleTime;
        if (_stoppers.Count == 0 && _held.Count == 0 && _waiting.Count == 0) return;
        if (_held.Count > 0 && passed > 0) _world.System<EffectSystem>().Postpone(_held, passed);
        Refresh();
        if (_waiting.Count == 0) return;
        foreach (var w in _waiting.ToList())
        {
            var target = _world.Get(w.Target);
            if (target == null || target.IsDestroyed) { _waiting.Remove(w); continue; }
            if (Waits(w.Effect, target)) continue;
            _waiting.Remove(w);
            _world.System<EffectSystem>().Apply(w.Effect, w.DurationType, target, w.Duration);
        }
    }

    Creature? Bearer(GameObject target) => target as Creature ?? (target is Item i ? _world.Inventory.Owner(i) as Creature : null);

    /// <summary>What was under way to or from a creature out of time when time stopped. A cloud already there still works on those who act.</summary>
    bool Waits(Effect e, GameObject target) =>
        Bearer(target) is { OutOfTime: true } || !e.OfArea && _world.Get(e.Creator) is Creature { OutOfTime: true };

    /// <summary>Whether an effect doesn't take hold now: never (by someone time hasn't stopped for) or only once time goes on.</summary>
    internal bool Intercept(Effect e, int durationType, GameObject target, float duration)
    {
        if (_held.Count == 0 || !Waits(e, target)) return false;
        // Summoned while time was stopped: what its summoner's scripts give it, it has when time goes on.
        if (Bearer(target) is { OutOfTime: true } held && _world.Get(e.Creator) is Creature { OutOfTime: false } by && held.Master != by.Id) return true;
        _waiting.Add(new Waiting { Effect = e, DurationType = durationType, Target = target.Id, Duration = duration });
        return true;
    }
}
