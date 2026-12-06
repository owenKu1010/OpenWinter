using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What wind does to creatures that are not in the air (a fork addition, tabletop rules; fliers are <see cref="ForkFlight"/>'s, which asks
/// <see cref="ForkWind"/> the same questions), and a tornado's funnel.
/// <list type="bullet">
/// <item>Every round on the ground in a strong wind or worse, a creature makes the Fortitude save of <see cref="ForkWind.SaveDc"/>. Failing it (SRD
/// Table: Wind Effects, by the creature's size): checked, it can't walk on against the wind, and here is blown back 5 feet; knocked down, it falls
/// prone for the round; blown away, it falls prone and is rolled 1d4 x 10 feet downwind, taking 1d4 nonlethal damage for each 10 feet.</item>
/// <item>A tornado is any object tagged <see cref="TornadoTag"/> (a placeable or a creature a script moves; the funnel goes forward at about
/// 30 mph by whatever moves it). In a round, a creature within <see cref="PullLocal"/> metres of it (30 m without the local float) that fails the
/// tornado's Fortitude save (DC 30) is sucked 2d6 x 10 feet toward it; one that comes within <see cref="RadiusLocal"/> metres (4.5 m) of the funnel is picked
/// up and whirled for 1d10 rounds, taking 6d6 damage a round, and expelled, falling from the height it was whirled at (9 m). The SRD gives only the save, the
/// damage and the rounds; the two distances and the height are ours.</item>
/// </list>
/// </summary>
public sealed class ForkWindSystem : IWorldSystem
{
    public const string TornadoTag = "OW_TORNADO", PullLocal = "OW_TORNADO_PULL", RadiusLocal = "OW_TORNADO_RADIUS";
    public const float DefaultPull = 30f, DefaultRadius = 4.5f, WhirlHeight = 9f;
    const float Interval = 0.5f, Round = 6f, PushRate = 6f;
    const int TornadoDamageDice = 6, TornadoDc = 30;

    sealed class Gust { public float Left; public Vector2 Dir; }
    sealed class Whirl { public double Until, Next; public Vector3 Funnel; }

    readonly World _world;
    readonly Dictionary<uint, Gust> _gusts = new();
    readonly Dictionary<uint, double> _next = new();
    readonly Dictionary<uint, Whirl> _whirls = new();
    readonly Dictionary<uint, double> _pulled = new(), _spared = new();
    float _wait;
    /// <summary>Rolls the wind's and the funnel's dice (tests replace it).</summary>
    public IDice Dice = new RandomDice();
    /// <summary>Says whether a creature makes a Fortitude save against the wind or the funnel (tests replace it; the real save is the combat system's).</summary>
    public Func<Creature, int, bool>? SaveOverride;

    bool Saves(Creature c, int dc) => SaveOverride?.Invoke(c, dc) ?? _world.System<CombatSystem>().SavingThrow(c, NwRules.SaveFort, dc, NwRules.SaveTypeAll, null) != 0;

    public ForkWindSystem(World world) { _world = world; }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        float passed = _wait;
        _wait = 0;
        if (!ForkRaceGaps.Tabletop(_world)) { _gusts.Clear(); return; }
        var creatures = _world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead).ToList();
        foreach (var c in creatures)
        {
            if (_gusts.Count > 0 && _gusts.ContainsKey(c.Id)) Slide(c, passed);
            if (ForkFlight.IsAloft(c) || _whirls.ContainsKey(c.Id)) continue;
            if (_world.Time < _next.GetValueOrDefault(c.Id)) continue;
            _next[c.Id] = _world.Time + Round;
            Buffet(c);
        }
        Tornado(creatures);
        foreach (uint id in _next.Keys.Where(id => _world.Get(id) is not Creature).ToList()) { _next.Remove(id); _gusts.Remove(id); _whirls.Remove(id); _pulled.Remove(id); _spared.Remove(id); }
    }

    // ------------------------------------------------------------------ wind on the ground
    void Buffet(Creature c)
    {
        if (c.Area is not { } area) return;
        int force = ForkWind.Force(ForkWind.Speed(_world, area, c.Position));
        if (ForkWind.Effect(force, c.Size, flying: false) == ForkWind.None) return;
        BlowAbout(c, Saves(c, ForkWind.SaveDc(force)));
    }

    /// <summary>The wind's round for a creature on the ground; with <paramref name="saved"/> it keeps its feet.</summary>
    public void BlowAbout(Creature c, bool saved)
    {
        if (c.Area is not { } area) return;
        int force = ForkWind.Force(ForkWind.Speed(_world, area, c.Position)), effect = ForkWind.Effect(force, c.Size, flying: false);
        if (effect == ForkWind.None || saved) return;
        var dir = ForkWind.Direction(_world, area, c.Position);
        switch (effect)
        {
            case ForkWind.Checked:
                Say(c, "The wind pushes you back!");
                Blow(c, 5 * ForkFlight.MetresPerFoot, dir);
                break;
            case ForkWind.KnockedDown:
                Say(c, "The wind knocks you down!");
                Knock(c);
                break;
            default:
                int tens = Dice.Roll(1, 4);
                Say(c, "The wind sweeps you off your feet and rolls you along!");
                Knock(c);
                Blow(c, tens * 10 * ForkFlight.MetresPerFoot, dir);
                Nonlethal.Add(_world, c, Dice.Roll(tens, 4));
                break;
        }
    }

    void Knock(Creature c)
    {
        var k = EffectConstants.Of(_world);
        _world.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectKnockdown, Creator = c.Id }, k.Temporary, c, Round);
    }

    void Blow(Creature c, float metres, Vector2 dir) => _gusts[c.Id] = new Gust { Left = metres, Dir = dir };

    void Slide(Creature c, float dt)
    {
        var g = _gusts[c.Id];
        float step = Math.Min(g.Left, PushRate * dt);
        if (step <= 0 || !ForkWind.Shift(_world, c, c.Position, g.Dir, step)) { _gusts.Remove(c.Id); return; }
        if ((g.Left -= step) <= 0.01f) _gusts.Remove(c.Id);
    }

    // ------------------------------------------------------------------ a tornado
    void Tornado(List<Creature> creatures)
    {
        var funnels = _whirls.Count == 0 && !_world.AllObjects.Any(o => o.Tag == TornadoTag) ? null
            : _world.AllObjects.Where(o => o.Tag == TornadoTag && o.Area != null).ToList();
        foreach (var (id, w) in _whirls.ToList())
        {
            if (_world.Get(id) is not Creature c || c.IsDead) { _whirls.Remove(id); continue; }
            if (_world.Time >= w.Until) { Expel(c); continue; }
            if (_world.Time < w.Next) continue;
            w.Next = _world.Time + Round;
            Hurt(c, "The tornado batters you!");
        }
        if (funnels == null) return;
        foreach (var funnel in funnels)
        {
            float pull = funnel.Locals.Floats.GetValueOrDefault(PullLocal) is > 0 and var p ? p : DefaultPull;
            float radius = funnel.Locals.Floats.GetValueOrDefault(RadiusLocal) is > 0 and var r ? r : DefaultRadius;
            foreach (var c in creatures)
            {
                if (c.Id == funnel.Id || c.Area != funnel.Area || _whirls.ContainsKey(c.Id)) continue;
                float far = Vector2.Distance(new(c.Position.X, c.Position.Y), new(funnel.Position.X, funnel.Position.Y));
                if (far <= radius) { if (_world.Time >= _spared.GetValueOrDefault(c.Id)) Seize(c, funnel); continue; }
                if (far > pull || _world.Time < _pulled.GetValueOrDefault(c.Id)) continue;
                _pulled[c.Id] = _world.Time + Round;
                if (Saves(c, TornadoDc)) continue;
                var toward = new Vector2(funnel.Position.X - c.Position.X, funnel.Position.Y - c.Position.Y);
                if (toward.LengthSquared() < 0.0001f) continue;
                Say(c, "The tornado sucks you in!");
                Blow(c, Math.Min(Dice.Roll(2, 6) * 10 * ForkFlight.MetresPerFoot, far - radius * 0.5f), Vector2.Normalize(toward));
            }
        }
    }

    /// <summary>Picks a creature up: it is held in the funnel, out of the fight, for 1d10 rounds.</summary>
    void Seize(Creature c, GameObject funnel)
    {
        int rounds = Dice.Roll(1, 10);
        _whirls[c.Id] = new Whirl { Until = _world.Time + rounds * Round, Next = _world.Time + Round, Funnel = funnel.Position };
        _gusts.Remove(c.Id);
        var k = EffectConstants.Of(_world);
        _world.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectStunned, Creator = c.Id }, k.Temporary, c, rounds * Round);
        c.Locals.Ints[CreatureRules.FlyLocal] = (int)(WhirlHeight * 10);
        Say(c, "The tornado picks you up!");
        Hurt(c, null);
    }

    void Hurt(Creature c, string? text)
    {
        if (text != null) Say(c, text);
        HitPoints.Damage(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageBludgeoning] = Dice.Roll(TornadoDamageDice, 6) }, 0);
    }

    /// <summary>Violently expelled: the creature comes down from where it was whirled (a friend aloft may catch it).</summary>
    void Expel(Creature c)
    {
        var from = _whirls.GetValueOrDefault(c.Id)?.Funnel ?? c.Position;
        _whirls.Remove(c.Id);
        _spared[c.Id] = _world.Time + 2 * Round;
        c.Locals.Ints.Remove(CreatureRules.FlyLocal);
        c.FlightAltitude = 0;
        _world.MarkChanged(c);
        Say(c, "The tornado hurls you out!");
        var away = new Vector2(c.Position.X - from.X, c.Position.Y - from.Y);
        if (away.LengthSquared() > 0.0001f) Blow(c, 3f, Vector2.Normalize(away));
        if (_world.System<ForkFlight>().Catch(c, WhirlHeight)) return;
        int dice = ForkFlight.FallDice(WhirlHeight, false);
        if (dice > 0 && !c.IsDead) HitPoints.Damage(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageBludgeoning] = Dice.Roll(dice, 6) }, 0);
    }

    void Say(Creature c, string text) => _world.Output?.SendMessage(c, text);
}
