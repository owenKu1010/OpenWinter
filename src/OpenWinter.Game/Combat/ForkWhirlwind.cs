using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// An air elemental's whirlwind (request 424 item 6; Monster Manual, Elemental, Air; tabletop rules only). A creature whose
/// int OW_WHIRLWIND is not 0 can turn into a whirlwind (<see cref="Start"/>): once every 10 minutes, for 1 round per 2 Hit
/// Dice (at least 1), its ground speed as fast as its fly speed (OW_FLY_SPEED), and while it lasts it makes no slam attack and
/// threatens nothing. The int OW_WHIRL_ON is 1 while it is one (the engine writes it, scripts read it); the float OW_WHIRL_READY
/// is the game time it may turn again.
/// A creature of a smaller size (one size or more) that touches it (comes within 5 feet of it) once a round, unless it is the
/// whirlwind's friend, makes a Reflex save or takes the damage of the whirlwind's size (Small 1d4, Medium 1d6, Large 2d6, Huge
/// and up 2d8, bludgeoning); then a second Reflex save, or it is caught up: held with <see cref="ForkCarrySystem"/>, it
/// takes the same damage automatically every round, cannot move, has -4 Dexterity and -2 on attacks. A caught creature that
/// flies makes a Reflex save every round to break free (it still takes the damage). The save DC is 11 Small, 13 Medium, 16 Large,
/// 22 Huge (25 from 21 Hit Dice, 28 from 24); the creature int OW_WHIRL_DC takes its place when it is above 0. When the
/// whirlwind ends, the creature dies or leaves the area, everyone it holds is set down where the whirlwind is.
/// It stands as tall as its size allows (<see cref="HeightFeet"/>: a creature up its column is touched), raises a cloud of dust round it on the ground (<see cref="Dust"/>: concealment,
/// and a Concentration check DC 15 + spell level to cast inside), and a creature caught up in it (<see cref="Caught"/>) casts only with a Concentration check of DC 10 + spell level.
/// The water elemental's whirlpool is not this system.
/// </summary>
public sealed class ForkWhirlwind : IWorldSystem
{
    public const string WhirlwindLocal = "OW_WHIRLWIND", OnLocal = "OW_WHIRL_ON", ReadyLocal = "OW_WHIRL_READY", DcLocal = "OW_WHIRL_DC";
    public const string SlowTag = "OW_WHIRLED";
    const string SpeedLocal = "OW_SPEED", KeptSpeedLocal = "OW_WHIRL_SPEED";
    public const int Done = 1, NotApplicable = 0, AlreadyOn = 2, NotReady = -1, Underwater = -2, Classic = -5;
    public const float Cooldown = 600f, Round = 6f, Contact = 1.5f, Interval = 0.25f;

    sealed class Form
    {
        public double End;
        public float Round;
        /// <summary>Request 691: a whirlwind made by something else than the creature's own nature has that size, not the creature's.</summary>
        public int Size;
        public uint Source = GameObject.InvalidId;
        public readonly Dictionary<uint, double> Touched = new();
    }

    readonly World _w;
    readonly Dictionary<uint, Form> _forms = new();
    float _timer, _scan, _passed;

    public ForkWhirlwind(World w) => _w = w;
    public int Order => 56;

    const float FootMetres = 0.3048f;

    /// <summary>How tall the whirlwind stands, in feet, by its size (MM 3.5, Elemental, Air: small 20, medium 30, large 40, huge 50, greater and elder 60).</summary>
    public static float HeightFeet(Creature whirl) => HeightFeet(whirl.Size, whirl.TotalLevel);

    static float HeightFeet(int size, int level) => size <= 2 ? 20 : size == 3 ? 30 : size == 4 ? 40 : level >= 21 ? 60 : 50;

    int SizeOf(Creature whirl) => _forms.TryGetValue(whirl.Id, out var form) && form.Size > 0 ? form.Size : whirl.Size;

    float Height(Creature whirl) => HeightFeet(SizeOf(whirl), whirl.TotalLevel);

    /// <summary>
    /// The cloud of dust a whirlwind that is on the ground (not flying) raises around itself: its diameter is half its height; within 5 feet of the elemental a creature has concealment
    /// (20% miss chance), farther in 50%. 0 when not in one; the whirlwind itself is not hidden by it.
    /// </summary>
    public int Dust(Creature c)
    {
        if (_forms.Count == 0) return 0;
        int best = 0;
        foreach (var id in _forms.Keys)
        {
            if (id == c.Id || _w.Get(id) is not Creature e || e.Area != c.Area || CreatureRules.IsFlying(e)) continue;
            float d = System.Numerics.Vector2.Distance(new(c.Position.X, c.Position.Y), new(e.Position.X, e.Position.Y));
            if (d > Height(e) / 4f * FootMetres) continue;
            best = Math.Max(best, d <= 5f * FootMetres ? 20 : 50);
        }
        return best;
    }

    /// <summary>Caught up in a whirlwind (it casts only with a Concentration check).</summary>
    public static bool Caught(Creature c) => c.Effects.Any(e => e.Tag == SlowTag);

    /// <summary>Whether the creature is a whirlwind now (static: the attack rules ask without a world).</summary>
    public static bool Whirling(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(OnLocal) != 0;

    /// <summary>The creature turns into a whirlwind: <see cref="Done"/>, <see cref="AlreadyOn"/>, <see cref="NotReady"/>, <see cref="Underwater"/>, <see cref="NotApplicable"/> (not one that can) or <see cref="Classic"/>.</summary>
    public int Start(Creature c)
    {
        if (!ForkRaceGaps.Tabletop(_w)) return Classic;
        if (c.IsDead || c.IsDestroyed || c.Area == null || c.Locals.Ints.GetValueOrDefault(WhirlwindLocal) == 0) return NotApplicable;
        if (_forms.ContainsKey(c.Id)) return AlreadyOn;
        if (_w.GameTime < c.Locals.Floats.GetValueOrDefault(ReadyLocal)) return NotReady;
        if (CreatureRules.IsSwimming(_w, c)) return Underwater;
        int rounds = Math.Max(1, Math.Max(ForkMonsterClass.HitDice(_w, c), c.TotalLevel) / 2);
        _forms[c.Id] = new Form { End = _w.GameTime + rounds * Round };
        Begin(c);
        return Done;
    }

    /// <summary>
    /// Request 691: a creature turned into a whirlwind by something it wears: <paramref name="rounds"/> rounds, the save DC, damage and
    /// height of an air elemental of <paramref name="size"/> (4 Large), none of the creature's own OW_WHIRLWIND, hit dice or 10-minute wait.
    /// It ends early when <paramref name="source"/> (an item, or null) is no longer worn.
    /// </summary>
    public int Start(Creature c, int rounds, int size, Item? source = null)
    {
        if (!ForkRaceGaps.Tabletop(_w)) return Classic;
        if (c.IsDead || c.IsDestroyed || c.Area == null || rounds <= 0 || size <= 0) return NotApplicable;
        if (_forms.ContainsKey(c.Id)) return AlreadyOn;
        if (CreatureRules.IsSwimming(_w, c)) return Underwater;
        _forms[c.Id] = new Form { End = _w.GameTime + rounds * Round, Size = size, Source = source?.Id ?? GameObject.InvalidId };
        Begin(c);
        return Done;
    }

    /// <summary>Whether the creature is a whirlwind of the kind <paramref name="source"/> made.</summary>
    public bool From(Creature c, Item source) => _forms.TryGetValue(c.Id, out var form) && form.Source == source.Id;

    void Begin(Creature c)
    {
        Put(c, OnLocal, 1);
        int fly = c.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal), ground = CreatureRules.RaceSpeedFeet(_w, c);
        if (fly > ground)
        {
            Put(c, KeptSpeedLocal, c.Locals.Ints.GetValueOrDefault(SpeedLocal) + 1);
            Put(c, SpeedLocal, fly);
        }
        _w.System<CombatSystem>().Stop(c, leaveCombat: false);
        _w.MarkChanged(c);
    }

    /// <summary>The whirlwind ends now and sets down what it holds. False when the creature was not one.</summary>
    public bool End(Creature c)
    {
        if (!_forms.Remove(c.Id, out var form)) return false;
        Finish(c, form.Size == 0);
        return true;
    }

    void Finish(Creature c, bool own = true)
    {
        var carry = _w.System<ForkCarrySystem>();
        foreach (var held in carry.CarriedBy(c).ToList()) carry.Drop(held);
        Put(c, OnLocal, 0);
        if (c.Locals.Ints.TryGetValue(KeptSpeedLocal, out int kept))
        {
            Put(c, SpeedLocal, kept - 1);
            Put(c, KeptSpeedLocal, 0);
        }
        if (own)
        {
            c.Locals.Floats[ReadyLocal] = (float)(_w.GameTime + Cooldown);
            c.Locals.Touch(ReadyLocal);
        }
        _w.MarkChanged(c);
    }

    static void Put(Creature c, string name, int value)
    {
        if (c.Locals.Ints.GetValueOrDefault(name) == value) return;
        if (value != 0) c.Locals.Ints[name] = value;
        else c.Locals.Ints.Remove(name);
        c.Locals.Touch(name);
    }

    /// <summary>Reflex DC, and the dice (count, sides) of the whirlwind of this creature.</summary>
    public (int Dc, int Dice, int Sides) Strength(Creature c)
    {
        int hd = Math.Max(ForkMonsterClass.HitDice(_w, c), c.TotalLevel);
        int size = SizeOf(c);
        var (dc, dice, sides) = size switch
        {
            <= 2 => (11, 1, 4),
            3 => (13, 1, 6),
            4 => (16, 2, 6),
            _ => (hd >= 24 ? 28 : hd >= 21 ? 25 : 22, 2, 8),
        };
        if (size == c.Size && c.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var own) dc = own;
        return (dc, dice, sides);
    }

    int Roll(int dice, int sides)
    {
        int sum = 0;
        for (int i = 0; i < dice; i++) sum += 1 + Random.Shared.Next(sides);
        return sum;
    }

    void Hurt(Creature whirl, Creature c, (int Dc, int Dice, int Sides) s) =>
        HitPoints.Damage(_w, c, whirl.Id, Roll(s.Dice, s.Sides), CombatK.DamageBludgeoning);

    /// <summary>A creature touches the whirlwind: Reflex save or damage, then a second save or it is caught up.</summary>
    void Touch(Creature whirl, Creature c)
    {
        var s = Strength(whirl);
        var combat = _w.System<CombatSystem>();
        if (combat.SavingThrow(c, NwRules.SaveReflex, s.Dc, 0, whirl) == 0) Hurt(whirl, c, s);
        if (c.IsDead || c.IsDestroyed) return;
        if (combat.SavingThrow(c, NwRules.SaveReflex, s.Dc, 0, whirl) == 0 && _w.System<ForkCarrySystem>().Carry(whirl, c)) Hold(whirl, c);
    }

    void Hold(Creature whirl, Creature c)
    {
        var fx = _w.System<EffectSystem>();
        var k = EffectConstants.Of(_w);
        fx.RemoveWhere(c, e => e.Tag == SlowTag);
        var dex = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = whirl.Id, Tag = SlowTag };
        dex.Ints[0] = NwRules.AbilityDex;
        dex.Ints[1] = 4;
        fx.Apply(dex, k.Temporary, c, CombatSystem.RoundSeconds + 1);
        var hit = new Effect { Type = k["EFFECT_TYPE_ATTACK_DECREASE"], SubType = k.Extraordinary, Creator = whirl.Id, Tag = SlowTag };
        hit.Ints[0] = 2;
        hit.Ints[1] = CombatK.AttackBonusMisc;
        fx.Apply(hit, k.Temporary, c, CombatSystem.RoundSeconds + 1);
    }

    /// <summary>Each round: what is caught takes the damage, and one that flies may break free.</summary>
    void Spin(Creature whirl, Form form)
    {
        var s = Strength(whirl);
        var carry = _w.System<ForkCarrySystem>();
        var combat = _w.System<CombatSystem>();
        foreach (var held in carry.CarriedBy(whirl).ToList())
        {
            if (held.IsDead || held.IsDestroyed) continue;
            Hurt(whirl, held, s);
            if (held.IsDead) { carry.Drop(held); continue; }
            Hold(whirl, held);
            if (CreatureRules.IsFlying(held) && combat.SavingThrow(held, NwRules.SaveReflex, s.Dc, 0, whirl) != 0)
            {
                carry.Drop(held);
                _w.System<EffectSystem>().RemoveWhere(held, e => e.Tag == SlowTag);
                form.Touched[held.Id] = _w.GameTime + Round;       // it may not be caught again at once
            }
        }
    }

    public void Step(float dt)
    {
        if ((_scan -= dt) <= 0) { _scan = 3f; Sweep(); }
        if (_forms.Count == 0) return;
        _timer -= dt;
        _passed += dt;
        if (_timer > 0) return;
        _timer = Interval;
        float elapsed = _passed;
        _passed = 0;
        foreach (var (id, form) in _forms.ToArray())
        {
            if (_w.Get<Creature>(id) is not { } whirl || whirl.IsDead || whirl.IsDestroyed || whirl.Area == null || !ForkRaceGaps.Tabletop(_w)
                || _w.GameTime >= form.End
                || form.Source != GameObject.InvalidId && !whirl.Equipment.Values.Any(i => i.Id == form.Source))
            {
                _forms.Remove(id);
                if (_w.Get<Creature>(id) is { } gone) Finish(gone, form.Size == 0);
                continue;
            }
            if ((form.Round += elapsed) >= Round) { form.Round = 0; Spin(whirl, form); }
            var near = new List<Creature>();
            whirl.Area.CreatureGrid.Near(whirl.Position, Math.Max(Contact, Height(whirl) * FootMetres), near);
            foreach (var c in near)
            {
                if (c == whirl || c.IsDead || c.IsDestroyed || c.Size > SizeOf(whirl) - 1 || _w.Factions.IsFriend(whirl, c)
                    || _w.System<ForkCarrySystem>().CarrierOf(c) != null) continue;
                if (form.Touched.TryGetValue(c.Id, out double until) && _w.GameTime < until) continue;
                // It has a height: a creature up the column is touched as much as one at its foot (the whirlwind is as tall as its size allows, 20 to 60 feet).
                float up = c.Position.Z - whirl.Position.Z;
                if (System.Numerics.Vector2.Distance(new(whirl.Position.X, whirl.Position.Y), new(c.Position.X, c.Position.Y)) > Contact || up < -1f || up > Height(whirl) * FootMetres) continue;
                form.Touched[c.Id] = _w.GameTime + Round;
                Touch(whirl, c);
            }
        }
    }

    /// <summary>A whirlwind mark left from a saved game with nothing running behind it is taken off.</summary>
    void Sweep()
    {
        foreach (var c in _w.AllObjects.OfType<Creature>().ToList())
            if (!c.IsDestroyed && Whirling(c) && !_forms.ContainsKey(c.Id)) Finish(c);
    }
}
