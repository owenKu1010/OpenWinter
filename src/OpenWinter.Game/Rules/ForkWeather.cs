using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The dangers of heat, cold and dust storms (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off).
/// Only where they are marked, so a module that marks nothing plays as before: the local ints of a trigger, or else of the
/// area, OW_COLD and OW_HEAT (1 cold or very hot, 2 severe, 3 extreme) and OW_DUST (1); -1 on a trigger is shelter from it.
/// They touch players and their followers, and neither undead nor constructs.
///
/// Fortitude saves, DC 15 and 1 more for each one before, or nonlethal damage: cold every hour (severe every 10 minutes),
/// 1d6; heat every hour (severe every 10 minutes, extreme every 5), 1d4. Extreme cold takes 1d6 hit points a minute and a save
/// against 1d4 more; extreme heat 1d6 a minute. Who has been hurt that way is fatigued until that damage is gone, and it
/// doesn't go while the creature is exposed. Knocked out by nonlethal damage it loses hit points instead. A greater dust storm deals
/// 1d3 nonlethal damage a round.
///
/// Time is the game's, but an interval is never shorter than a minute of real time (an hour of the game is two, as a rule).
/// Winter clothing (a worn item with the local int OW_WARM): +5 against cold, no saves in mere cold, hourly ones in severe cold;
/// it or armour: -4 against heat. Survival (taking 10 against DC 15): +4 standing still, +2 unless running. Endure Elements
/// keeps its owner from everything but extreme heat. The creature locals OW_COLD_SAVE and OW_HEAT_SAVE and the racialtypes.2da
/// columns ForkPnpColdSave and ForkPnpHeatSave add to the saves.
/// </summary>
public sealed class ForkWeatherSystem : IWorldSystem
{
    public const string ColdLocal = "OW_COLD", HeatLocal = "OW_HEAT", DustLocal = "OW_DUST", WarmLocal = "OW_WARM",
        ColdSaveLocal = "OW_COLD_SAVE", HeatSaveLocal = "OW_HEAT_SAVE", DamageLocal = "OW_WEATHER_NL";
    public const int EndureElements = 50, BaseDc = 15;
    const int Severe = 2, Extreme = 3, WarmBonus = 5, HeatPenalty = -4;
    const float Interval = 0.5f, Round = 6f, RealMinute = 60f;

    sealed class Exposure
    {
        public bool Cold;
        public int Checks;
        public double SinceCheck, SinceHarm;
    }

    readonly World _world;
    readonly Dictionary<uint, Exposure> _exposed = new();
    readonly Dictionary<uint, double> _dust = new();
    float _wait;

    /// <summary>Rolls a die: returns 1..sides. Tests replace this.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public ForkWeatherSystem(World world)
    {
        _world = world;
        world.ObjectRemoved += o => { _exposed.Remove(o.Id); _dust.Remove(o.Id); };
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        float passed = _wait;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(Cared).ToList()) Pass(c, passed);
    }

    bool Cared(Creature c) => c.IsPC || _world.Get<Creature>(c.Master) is { IsPC: true };

    /// <summary>Lets <paramref name="seconds"/> of real time pass for a creature where it is.</summary>
    public void Pass(Creature c, double seconds)
    {
        ForkFatigue.Step(_world, c);
        bool rules = ForkRaceGaps.Tabletop(_world) && !ForkFatigue.Immune(c);
        if (!rules || c.IsDead)
        {
            Forget(c);
            return;
        }
        if (c.Area == null) return;
        int cold = Mark(c, ColdLocal), heat = Mark(c, HeatLocal);
        if (heat < Extreme && EffectQueries.HasSpell(c, EndureElements)) cold = heat = 0;
        else if (cold > 0 && EffectQueries.HasSpell(c, EndureElements)) cold = 0;
        if (cold > 0 || heat > 0) Expose(c, cold >= heat, Math.Max(cold, heat), seconds);
        else if (c.Locals.Ints.GetValueOrDefault(DamageLocal) is > 0 and var hurt)
        {
            // Out of it the damage goes as any does, and the fatigue with it.
            hurt = Math.Min(hurt, Nonlethal.Of(c));
            Hurt(c, hurt);
            if (hurt == 0) Forget(c);
        }
        else _exposed.Remove(c.Id);
        if (Mark(c, DustLocal) > 0) Dust(c, seconds);
        else _dust.Remove(c.Id);
    }

    int Mark(Creature c, string local) => Math.Clamp(ForkTerrain.Marked(c.Area!, c.Position, local, lowest: true), 0, Extreme);

    /// <summary>Real seconds for some minutes of the game's time.</summary>
    public double Seconds(int minutes) => Math.Max(RealMinute, minutes * _world.Clock.HourMs / 60_000.0);

    void Expose(Creature c, bool cold, int severity, double seconds)
    {
        if (!_exposed.TryGetValue(c.Id, out var x) || x.Cold != cold) _exposed[c.Id] = x = new Exposure { Cold = cold };
        // What the weather did doesn't heal in it.
        if (c.Locals.Ints.GetValueOrDefault(DamageLocal) is > 0 and var hurt)
        {
            if (Nonlethal.Of(c) < hurt) Nonlethal.Add(_world, c, hurt - Nonlethal.Of(c));
            ForkFatigue.SetWeather(_world, c, true);
        }
        if (severity >= Extreme && (x.SinceHarm += seconds) >= Seconds(1))
        {
            x.SinceHarm = 0;
            Harm(c, cold, Dice(6));
            if (c.IsDead) return;
        }
        bool warm = c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(WarmLocal) != 0);
        if (cold && severity == 1 && warm) return;
        int minutes = (cold, severity) switch { (_, 1) => 60, (true, Severe) when warm => 60, (_, Severe) => 10, (true, _) => 1, _ => 5 };
        if ((x.SinceCheck += seconds) < Seconds(minutes)) return;
        x.SinceCheck = 0;
        int dc = BaseDc + x.Checks++;
        if (CreatureRules.RollSave(_world, c, NwRules.SaveFort, dc, cold ? NwRules.SaveTypeCold : NwRules.SaveTypeFire, null, Dice, SaveBonus(c, cold)) != CreatureRules.SaveFailed) return;
        int amount = Dice(cold && severity < Extreme ? 6 : 4);
        if (Nonlethal.Of(c) > HitPoints.Current(c))
        {
            Harm(c, cold, amount);
            return;
        }
        Hurt(c, c.Locals.Ints.GetValueOrDefault(DamageLocal) + amount);
        Nonlethal.Add(_world, c, amount);
        ForkFatigue.SetWeather(_world, c, true);
        if (c.IsPC) _world.Output?.SendMessage(c, cold ? "The cold wears you down." : "The heat wears you down.");
    }

    void Dust(Creature c, double seconds)
    {
        double since = _dust.GetValueOrDefault(c.Id) + seconds;
        if (since >= Round)
        {
            since = 0;
            Nonlethal.Add(_world, c, Dice(3));
        }
        _dust[c.Id] = since;
    }

    void Harm(Creature c, bool cold, int amount) =>
        HitPoints.Damage(_world, c, GameObject.InvalidId, amount, cold ? Combat.CombatK.DamageCold : Combat.CombatK.DamageFire);

    /// <summary>What the creature adds to its saves against the weather.</summary>
    public int SaveBonus(Creature c, bool cold)
    {
        int bonus = c.Locals.Ints.GetValueOrDefault(cold ? ColdSaveLocal : HeatSaveLocal)
            + _world.Resources.TwoDA("racialtypes").GetInt(c.Race, cold ? "ForkPnpColdSave" : "ForkPnpHeatSave", 0);
        bool warm = c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(WarmLocal) != 0);
        bool armoured = c.Equipment.TryGetValue(EquipSlot.Chest, out var worn) && CreatureRules.ArmourItemAC(_world, worn) > 0;
        if (cold && warm) bonus += WarmBonus;
        if (!cold && (warm || armoured)) bonus += HeatPenalty;
        var skills = _world.System<Skills.SkillSystem>();
        int survival = skills.Added(Skills.SkillSystem.SkillSurvival);
        if (survival >= 0 && 10 + skills.Bonus(c, survival) >= BaseDc && c.Mode != Net.MovementMode.Run)
            bonus += c.Mode == Net.MovementMode.Stand ? 4 : 2;
        return bonus;
    }

    static void Hurt(Creature c, int amount)
    {
        if (amount > 0) c.Locals.Ints[DamageLocal] = amount;
        else c.Locals.Ints.Remove(DamageLocal);
        c.Locals.Touch(DamageLocal);
    }

    void Forget(Creature c)
    {
        _exposed.Remove(c.Id);
        _dust.Remove(c.Id);
        if (c.Locals.Ints.ContainsKey(DamageLocal)) Hurt(c, 0);
        ForkFatigue.SetWeather(_world, c, false);
    }
}
