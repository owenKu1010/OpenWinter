using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the Rod of Flame Extinguishing does to a lasting magical flame (DMG p.234): it is held down six rounds, not dispelled, and burns again after.
/// The fire effects of a spell on a creature (EffectSystem.SetSuppressed: they stay in the list, their time runs on, but they do nothing) come back
/// when the six rounds are over; the flames a creature has of its own, a fire creature's (its natural weapons' fire damage, and its auras), are out
/// the same time (<see cref="Out"/>). A null field's lifting of what it held (<see cref="Holds"/>) leaves these alone.
/// </summary>
public sealed class ForkRodFlame : IWorldSystem
{
    public const float Rounds = 36f;

    readonly World _w;
    readonly Dictionary<uint, double> _out = new();                 // creature -> world second its own flames come back
    readonly Dictionary<(uint Creature, long Effect), double> _held = new();
    float _timer;

    public ForkRodFlame(World w) => _w = w;
    public int Order => 108;

    /// <summary>Whether the creature's own flames (a fire creature's natural fire damage) are held down.</summary>
    public static bool Out(World w, Creature c) => w.System<ForkRodFlame>() is { } s && s._out.TryGetValue(c.Id, out double until) && w.Time < until;

    /// <summary>Whether this effect is one the rod holds down (a null field's release leaves it).</summary>
    public bool Holds(Effect e) => _held.Keys.Any(k => k.Effect == e.UniqueId);

    /// <summary>
    /// Holds down the creature's fire for six rounds: the effects spells with the fire descriptor put on it, and, with <paramref name="own"/>, its own flames
    /// and the auras it has. Returns how many effects were held (the own flames count one).
    /// </summary>
    public int Smother(Creature c, bool own)
    {
        double until = _w.Time + Rounds;
        var effects = _w.System<EffectSystem>();
        int held = 0;
        foreach (var e in c.Effects.ToList())
        {
            bool fire = e.SpellId >= 0 && (ForkDescriptorResistance.Descriptors(_w, null, e.SpellId) & ForkElementals.FireDescriptor) != 0;
            bool aura = own && e.Tag.StartsWith(ForkAuras.TagPrefix, StringComparison.Ordinal);
            if (!(fire || aura) || e.SuppressedType != 0 || !effects.CanSuppress(e)) continue;
            effects.SetSuppressed(c, e, true);
            _held[(c.Id, e.UniqueId)] = until;
            held++;
        }
        if (own) { _out[c.Id] = until; held++; }
        if (held > 0) _w.MarkChanged(c);
        return held;
    }

    public void Step(float dt)
    {
        if (_held.Count == 0 && _out.Count == 0) return;
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 1f;
        Expire(_w.Time);
    }

    /// <summary>What was held down for six rounds as of this world second works again.</summary>
    public void Expire(double now)
    {
        foreach (var (key, until) in _held.ToList())
        {
            if (now < until) continue;
            _held.Remove(key);
            if (_w.Get<Creature>(key.Creature) is { IsDestroyed: false } c && c.Effects.FirstOrDefault(e => e.UniqueId == key.Effect && e.SuppressedType != 0) is { } e)
                _w.System<EffectSystem>().SetSuppressed(c, e, false);
        }
        foreach (var (id, until) in _out.ToList())
            if (now >= until) _out.Remove(id);
    }
}
