using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The dangers of heat, cold, dust storms, thin air, thirst and hunger (a fork addition, tabletop rules; the module local
/// OW_RULES_CLASSIC turns it off). Only where they are marked, so a module that marks nothing plays as before: the local ints of a
/// trigger, or else of the area, OW_COLD and OW_HEAT (1 cold or very hot, 2 severe, 3 extreme; OW_COLD 4 is unearthly cold, below -50
/// degrees), OW_DUST (1), OW_ALTITUDE (1, 2), OW_DRY (1) and OW_BARREN (1); -1 on a trigger is shelter from it. They touch every
/// creature in an area where a player is, but neither undead nor constructs; thirst and hunger only players and their followers (the
/// others are taken to have their own). A creature's local int OW_NATIVE, or for those not of a player's band the area's, is the
/// protection the land's own creatures have (Frostburn: 1 for those of cold lands, 2 for those of the frostfell); a race's ForkPnpColdProt or ForkPnpHeatProt, or the creature's OW_COLD_PROT or OW_HEAT_PROT, is the same protection, and the higher counts.
///
/// Cold, after Frostburn: Fortitude saves, DC 15 and 1 more for each one before, or 1d6 nonlethal damage, every hour (severe every 10
/// minutes); extreme cold takes 1d6 hit points and a save against 1d4 every 10 minutes; unearthly cold 1d6 and 1d4 nonlethal a minute
/// without a save. Heat, after Sandstorm: such saves or 1d4, every hour (severe every 10 minutes); extreme heat takes 1d6 hit points
/// and a save every 10 minutes; unearthly heat (over 180 degrees) 1d6 and 1d4 nonlethal a round without a save; burning heat (over 210)
/// 3d10 a round. Extremes of either do to metal armour what Chill Metal and Heat Metal do, over and over. Who has been hurt that way is
/// fatigued until that damage is gone, and it doesn't go while the creature is exposed. Knocked out by nonlethal damage it loses hit
/// points instead (in heat without a save), and so does in heat who is dehydrated. Resistance and immunity to cold or fire count
/// against all of it, and who can't be hurt at all makes no saves.
///
/// Time is the game's, but an interval is never shorter than a minute of real time (an hour of the game is two, as a rule). Winter
/// clothing (a worn item with the local int OW_WARM): +5 against cold; it, furs or armour: -4 against heat. Survival (taking 10 against
/// DC 15): +4 standing still, +2 unless running, and an ally beside for each point over the DC has it too. The creature locals
/// OW_COLD_SAVE and OW_HEAT_SAVE and the racialtypes.2da columns ForkPnpColdSave and ForkPnpHeatSave add to the saves. OW_HEAT may also
/// be the temperature itself, in degrees Fahrenheit (4 or more; over 90 is very hot, over 110 severe, over 140 extreme). Protection: no
/// harm in cold or heat no worse than its level; the next worse (and the unearthly from level 2) only in part, every hour (the
/// unearthly every 10 minutes); none helps in burning heat. Endure Elements is of level 3. The PRC8 feats Heat Endurance and its
/// improved form are of level 1 and 3 against heat; Heat Endurance also spares the saves to 120 degrees, where the temperature is
/// marked. Cold Endurance is of level 1 against cold, resistance of 5 to it 3; winter clothing or oiled armour (OW_OIL) adds 1, and
/// furs (OW_FUR) 1 more. Against heat a worn item adds its local int OW_COOL (armorbright, a desert outfit or keepcool salve 1, a
/// hydration suit 2). Improvised shelter (OW_SHELTER on a trigger or area, against both; OW_SHADE against heat) adds 3 to who isn't
/// travelling: anybody in a trigger but the running, in a marked area only who stands still. What either does to metal armour stays
/// for who isn't wholly protected; the book gives Chill Metal and Heat Metal here no save. The feats' +2 on saves against fire and cold effects is none on
/// these. Where feat.2da has something else there, they don't count. Metal armour is a body armour of 4 or more; the item's local int
/// OW_METAL (1, or -1 for none) decides first.
/// </summary>
public sealed partial class ForkWeatherSystem : IWorldSystem
{
    public const string ColdLocal = "OW_COLD", HeatLocal = "OW_HEAT", DustLocal = "OW_DUST", WarmLocal = "OW_WARM", FurLocal = "OW_FUR", OilLocal = "OW_OIL", CoolLocal = "OW_COOL", ShadeLocal = "OW_SHADE", ShelterLocal = "OW_SHELTER", NativeLocal = "OW_NATIVE", MetalLocal = "OW_METAL",
        ColdSaveLocal = "OW_COLD_SAVE", HeatSaveLocal = "OW_HEAT_SAVE", DamageLocal = "OW_WEATHER_NL";
    public const int EndureElements = 50, BaseDc = 15;
    public const int HeatEndurance = 5266, ImprovedHeatEndurance = 5265, ColdEndurance = 5318, LightSensitivityFeat = 4700, LightBlindnessFeat = 4701;
    const int Endures = 120, VeryHot = 90, SevereHeat = 110, ExtremeHeat = 140, UnearthlyHeat = 180, BurningHeat = 210;
    const int Severe = 2, Extreme = 3, Unearthly = 4, Burning = 5, WarmBonus = 5, EndureLevel = 3, ResistanceLevel = 3, Resistant = 5, ShadeLevel = 3, HeatPenalty = -4;
    const float Interval = 0.5f, Round = 6f, RealMinute = 60f, HelperRange = 10f;
    /// <summary>The d4 of Chill Metal and Heat Metal in each of their seven rounds.</summary>
    static readonly int[] MetalDice = [0, 1, 2, 2, 2, 1, 0];

    sealed class Exposure
    {
        public bool Cold;
        public int Checks, MetalRound;
        public double SinceCheck, SinceHarm, SinceMetal;
    }

    readonly World _world;
    readonly Dictionary<uint, Exposure> _exposed = new();
    float _wait;

    /// <summary>Rolls a die: returns 1..sides. Tests replace this.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public ForkWeatherSystem(World world)
    {
        _world = world;
        world.ObjectRemoved += o => Drop(o.Id);
    }

    public void Step(float dt)
    {
        Hook();
        if ((_wait += dt) < Interval) return;
        float passed = _wait;
        _wait = 0;
        var watched = _world.AllObjects.OfType<Creature>().Where(c => c.IsPC && c.Area != null).Select(c => c.Area).ToHashSet();
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(c => Cared(c) || c.Area != null && watched.Contains(c.Area)).ToList()) Pass(c, passed);
    }

    bool Cared(Creature c) => c.IsPC || _world.Get<Creature>(c.Master) is { IsPC: true };

    /// <summary>Lets <paramref name="seconds"/> of real time pass for a creature where it is.</summary>
    public void Pass(Creature c, double seconds)
    {
        Hook();
        ForkFatigue.Step(_world, c);
        if (!c.IsDead) March(c);
        bool environment = _world.Pnp(PnpRule.Environment), survival = _world.Pnp(PnpRule.HungerAndThirst);
        if (!environment && !survival || ForkFatigue.Immune(c) || c.IsDead)
        {
            Forget(c);
            return;
        }
        if (!environment || !survival) Forget(c, !environment, !survival);
        if (environment) ForgetLeftOut(c);
        if (c.Area == null) return;
        int degrees = 0, cold = environment ? Cold(c) : 0, heat = environment ? Heat(c, out degrees) : 0;
        bool endures = (cold > 0 || heat > 0) && EffectQueries.HasSpell(c, EndureElements);
        bool exposed = (cold > 0 || heat > 0) && _world.Pnp(PnpRule.ColdAndHeat);
        var (parched, starved) = survival && Cared(c) ? Needs(c, seconds, heat) : (false, false);
        Settle(c, exposed && !(endures && Math.Max(cold, heat) <= EndureLevel) || !_world.Pnp(PnpRule.ColdAndHeat) && _wet.ContainsKey(c.Id), parched, starved);
        if (!environment) return;
        if (Hurt(c, DamageLocal) == 0)
        {
            if (Hypothermia(c) == 1) Chill(c, 0);              // the mild kind is the damage; worse needs treating
            Frostbite(c, false);
        }
        if (exposed) Expose(c, cold >= heat, Math.Max(cold, heat), degrees, seconds);
        else if (Hurt(c, DamageLocal) == 0) _exposed.Remove(c.Id);
        if (!c.IsDead && _world.Pnp(PnpRule.Sunlight)) Sun(c, seconds, heat);
        if (!c.IsDead && _world.Pnp(PnpRule.ColdWater)) Water(c, seconds, cold);
        if (!c.IsDead && _world.Pnp(PnpRule.DustStorms)) { Dust(c, seconds); Smoke(c, seconds); }
        if (!c.IsDead && _world.Pnp(PnpRule.DifficultTerrain)) Quicksand(c, seconds);
        if (!c.IsDead && _world.Pnp(PnpRule.ColdAndHeat)) Lava(c, seconds);
        if (!c.IsDead && _world.Pnp(PnpRule.Altitude)) Altitude(c, seconds);
    }

    /// <summary>Hypothermia and frostbite come from cold weather and from icy water alike.</summary>
    bool ColdHarms => _world.Pnp(PnpRule.ColdAndHeat) || _world.Pnp(PnpRule.ColdWater);

    /// <summary>Drops what is left of the single pieces of terrain and weather that are left out.</summary>
    void ForgetLeftOut(Creature c)
    {
        if (!_world.Pnp(PnpRule.ColdAndHeat)) _exposed.Remove(c.Id);
        if (!ColdHarms) { Chill(c, 0); Frostbite(c, false); }
        if (!_world.Pnp(PnpRule.Sunlight))
        {
            _sky.Remove(c.Id);
            if (c.Effects.Any(e => e.Tag is GlareTag or SnowBlindTag))
                _world.System<EffectSystem>().RemoveWhere(c, e => e.Tag is GlareTag or SnowBlindTag);
            foreach (var local in new[] { SunburnLocal, SunburnDamageLocal, SnowBlindChecksLocal })
                if (c.Locals.Ints.ContainsKey(local)) SetHurt(c, local, 0);
            foreach (var local in new[] { SunLocal, GlareLeftLocal, SnowGlareLocal })
                if (c.Locals.Floats.Remove(local)) c.Locals.Touch(local);
        }
        if (!_world.Pnp(PnpRule.ColdWater))
        {
            _wet.Remove(c.Id);
            if (c.Locals.Floats.Remove(WetLocal)) c.Locals.Touch(WetLocal);
        }
        if (!_world.Pnp(PnpRule.DustStorms)) { _dust.Remove(c.Id); _smoke.Remove(c.Id); }
        if (!_world.Pnp(PnpRule.DifficultTerrain)) _sand.Remove(c.Id);
        if (!_world.Pnp(PnpRule.ColdAndHeat)) _lava.Remove(c.Id);
        if (!_world.Pnp(PnpRule.Altitude))
        {
            _air.Remove(c.Id);
            ForkFatigue.SetCause(_world, c, ForkFatigue.Altitude, false);
        }
    }

    int Mark(Creature c, string local) => Math.Clamp(ForkTerrain.Marked(c.Area!, c.Position, local, lowest: true), 0, Unearthly);

    /// <summary>How bad the heat is where the creature is: 0 none, 1 very hot, up to 5 burning.</summary>
    public int HeatBand(Creature c) => c.Area == null ? 0 : Heat(c, out _);

    /// <summary>How bad the heat is where the creature is, and how hot that is (0 = not marked).</summary>
    int Heat(Creature c, out int degrees)
    {
        int marked = ForkTerrain.Marked(c.Area!, c.Position, HeatLocal, lowest: true);
        int shift = marked > 0 ? HeatShift(c) : 0;
        degrees = marked > Extreme ? Math.Max(1, marked + shift * BandDegrees) : 0;
        int band = marked switch { <= Extreme => Math.Max(marked, 0), > BurningHeat => Burning, > UnearthlyHeat => Unearthly, > ExtremeHeat => Extreme, > SevereHeat => Severe, > VeryHot => 1, _ => 0 };
        if (marked > Extreme) return degrees switch { > BurningHeat => Burning, > UnearthlyHeat => Unearthly, > ExtremeHeat => Extreme, > SevereHeat => Severe, > VeryHot => 1, _ => 0 };
        return band > 0 ? Math.Clamp(band + shift, 0, Burning) : 0;
    }

    /// <summary>The creature's level of protection against cold or heat.</summary>
    public int Protection(Creature c, bool cold)
    {
        int level = EffectQueries.HasSpell(c, EndureElements) ? EndureLevel
            : cold ? Through(c, cold, Resistant) == 0 ? ResistanceLevel : Has(c, ColdEndurance, nameof(ColdEndurance)) ? 1 : 0
            : Has(c, ImprovedHeatEndurance, nameof(ImprovedHeatEndurance)) ? Extreme : Has(c, HeatEndurance, nameof(HeatEndurance)) ? 1 : 0;
        // the land's own creatures (OW_NATIVE) and a race's own protection (ForkPnpColdProt, ForkPnpHeatProt) are the same thing
        level += Math.Max(CreatureRules.NaturalProtection(_world, c, cold),
            Math.Max(c.Locals.Ints.GetValueOrDefault(NativeLocal), Cared(c) ? 0 : Math.Max(0, c.Area?.Locals.Ints.GetValueOrDefault(NativeLocal) ?? 0)));
        level += Sheltered(c, ShelterLocal) || !cold && Sheltered(c, ShadeLocal) ? ShadeLevel : 0;
        return cold ? level + (Wears(c, WarmLocal) || Wears(c, OilLocal) ? 1 : 0) + (Wears(c, FurLocal) ? 1 : 0)
            : level + c.Equipment.Values.Sum(i => Math.Max(0, i.Locals.Ints.GetValueOrDefault(CoolLocal)));
    }

    /// <summary>
    /// Whether the creature has stopped to shelter where a local marks it: in a trigger unless it runs, in a marked area only standing
    /// still (who isn't travelling).
    /// </summary>
    bool Sheltered(Creature c, string local)
    {
        if (c.Area == null) return false;
        foreach (var t in c.Area.TriggerCache ??= c.Area.Objects.OfType<Trigger>().ToArray())
            if (t.Locals.Ints.GetValueOrDefault(local) > 0 && t.Contains(c.Position)) return !Running(c);
        int high = 0, low = 0;
        WorldObjects.AreaZones.Mark(c.Area, c.Position, local, ref high, ref low);   // request 430
        if (high > 0) return !Running(c);
        return c.Area.Locals.Ints.GetValueOrDefault(local) > 0 && c.Mode == Net.MovementMode.Stand;
    }

    /// <summary>Whether a level of protection keeps from the harm of such cold or heat.</summary>
    static bool Comfortable(bool cold, int severity, int degrees, int level) =>
        severity < Burning && level > 0 && (severity <= level || !cold && degrees is > 0 and <= Endures);

    /// <summary>Whether a level of protection helps in part against such cold or heat.</summary>
    static bool Partly(int severity, int level) => severity is Severe or Extreme or Unearthly && level >= Math.Min(severity - 1, 2);

    bool Has(Creature c, int feat, string label) =>
        _world.Resources.TwoDA("feat").Get(feat, "LABEL") == label && CreatureRules.HasFeat(_world, c, feat, ignoreUses: true);

    /// <summary>Real seconds for some minutes of the game's time.</summary>
    public double Seconds(int minutes) => Math.Max(RealMinute, minutes * _world.Clock.HourMs / 60_000.0);

    /// <summary>
    /// The nonlethal damage of heat and cold, of thirst and of hunger doesn't heal while its cause goes on; afterwards it goes as any
    /// does, and the fatigue with it.
    /// </summary>
    void Settle(Creature c, bool exposed, bool parched, bool starved)
    {
        (string Local, bool On)[] causes = [(DamageLocal, exposed), (ThirstDamageLocal, parched), (HungerDamageLocal, starved)];
        if (!causes.All(x => Hurt(c, x.Local) == 0)) Hold(c, causes);
        ForkFatigue.SetCause(_world, c, ForkFatigue.Weather, Hurt(c, DamageLocal) > 0);
        ForkFatigue.SetCause(_world, c, ForkFatigue.Thirst, Hurt(c, ThirstDamageLocal) + Hurt(c, HungerDamageLocal) > 0);
    }

    void Hold(Creature c, (string Local, bool On)[] causes)
    {
        int held = causes.Where(x => x.On).Sum(x => Hurt(c, x.Local));
        if (Nonlethal.Of(c) < held) Nonlethal.Add(_world, c, held - Nonlethal.Of(c));
        int free = Nonlethal.Of(c) - held;
        foreach (var (local, on) in causes)
        {
            if (on) continue;
            int left = Math.Min(Hurt(c, local), free);
            SetHurt(c, local, left);
            free -= left;
        }
    }

    void Expose(Creature c, bool cold, int severity, int degrees, double seconds)
    {
        if (!_exposed.TryGetValue(c.Id, out var x) || x.Cold != cold) _exposed[c.Id] = x = new Exposure { Cold = cold };
        int level = Protection(c, cold);
        bool comfortable = Comfortable(cold, severity, degrees, level), partly = Partly(severity, level);
        double each = severity switch
        {
            Burning => Round,
            Unearthly => partly ? Seconds(10) : cold ? Seconds(1) : Round,
            _ => Seconds(partly ? 60 : 10),
        };
        if (severity >= Extreme && !comfortable && (x.SinceHarm += seconds) >= each)
        {
            x.SinceHarm = 0;
            if (severity == Burning) Harm(c, cold, Dice(10) + Dice(10) + Dice(10));
            else
            {
                Harm(c, cold, Dice(6));
                if (severity == Unearthly && !c.IsDead) Wear(c, cold, Dice(4));
            }
            if (c.IsDead) return;
        }
        if (severity >= Extreme && !comfortable && WearsMetal(c))
        {
            if ((x.SinceMetal += seconds) >= Round)
            {
                x.SinceMetal = 0;
                int burn = 0;
                for (int i = MetalDice[x.MetalRound++ % MetalDice.Length]; i > 0; i--) burn += Dice(4);
                if (burn > 0)
                {
                    Harm(c, cold, burn);
                    if (c.IsDead) return;
                    Tell(c, cold ? "Your metal armour is freezing cold." : "Your metal armour is searing hot.");
                }
            }
        }
        else (x.SinceMetal, x.MetalRound) = (0, 0);

        if (comfortable || severity >= Unearthly) return;
        if ((x.SinceCheck += seconds) < Seconds(severity == 1 || partly ? 60 : 10)) return;
        x.SinceCheck = 0;
        int sides = cold && severity < Extreme ? 6 : 4;
        if (Through(c, cold, sides) == 0) return;
        int dc = BaseDc + x.Checks++ + (cold && Wet(c) ? WetDc : 0);
        if (!Senseless(c) && CreatureRules.RollSave(_world, c, NwRules.SaveFort, dc, cold ? NwRules.SaveTypeCold : NwRules.SaveTypeFire, null, Dice, SaveBonus(c, cold) - CreatureRules.FeatSaveBonus(_world, c, cold ? NwRules.SaveTypeCold : NwRules.SaveTypeFire)) != CreatureRules.SaveFailed) return;
        bool chilled = cold && Hypothermia(c) > 0;
        Wear(c, cold, Dice(sides));
        if (chilled && !c.IsDead) Chill(c, Hypothermia(c) + 1);
    }

    static bool Senseless(Creature c) => Nonlethal.Of(c) > HitPoints.Current(c);

    /// <summary>Nonlethal damage of cold or heat, or what becomes of it.</summary>
    void Wear(Creature c, bool cold, int amount)
    {
        if (Senseless(c) || !cold && Dehydrated(c))
        {
            Harm(c, cold, amount);
            if (!cold) Worsen(c);
            return;
        }
        amount = Through(c, cold, amount);
        if (amount <= 0) return;
        SetHurt(c, DamageLocal, Hurt(c, DamageLocal) + amount);
        Nonlethal.Add(_world, c, amount);
        ForkFatigue.SetCause(_world, c, ForkFatigue.Weather, true);
        if (cold && Hypothermia(c) == 0) Chill(c, 1);
        if (cold) Frostbite(c, true);
        Tell(c, cold ? "The cold wears you down." : "The heat wears you down.");
    }

    static int Type(bool cold) => cold ? Combat.CombatK.DamageCold : Combat.CombatK.DamageFire;

    void Harm(Creature c, bool cold, int amount) => HitPoints.Damage(_world, c, GameObject.InvalidId, amount, Type(cold));

    /// <summary>What of some cold or fire damage gets past the creature's immunities and resistances (using none of them up).</summary>
    int Through(Creature c, bool cold, int amount) =>
        Math.Max(0, HitPoints.Defend(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [Type(cold)] = amount }, 0, false, false, null, null, consume: false).Values.Sum());

    static bool Wears(Creature c, string local) => c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(local) != 0);

    /// <summary>Whether the creature wears metal armour.</summary>
    public bool WearsMetal(Creature c) => c.Equipment.TryGetValue(EquipSlot.Chest, out var worn)
        && Combat.ForkStack.IsMetalBody(_world, worn);

    /// <summary>What the creature adds to its saves against the weather.</summary>
    public int SaveBonus(Creature c, bool cold)
    {
        int bonus = c.Locals.Ints.GetValueOrDefault(cold ? ColdSaveLocal : HeatSaveLocal)
            + _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), cold ? "ForkPnpColdSave" : "ForkPnpHeatSave", 0);
        bool warm = Wears(c, WarmLocal);
        bool armoured = c.Equipment.TryGetValue(EquipSlot.Chest, out var worn) && CreatureRules.ArmourItemAC(_world, worn) > 0;
        if (cold && warm) bonus += WarmBonus;
        if (!cold && (warm || armoured || Wears(c, FurLocal))) bonus += HeatPenalty;
        if (!cold && Sunburnt(c)) bonus += SunburnPenalty;
        bonus += CreatureRules.EnduranceBonus(_world, c);
        return bonus + Math.Max(OutdoorsBonus(c, c), Survives(c, BaseDc, 1) is { } helper ? OutdoorsBonus(c, helper) : 0);
    }

    /// <summary>Survival's bonus on the saves of <paramref name="c"/> by the skill of somebody: both must go slowly.</summary>
    int OutdoorsBonus(Creature c, Creature skilled)
    {
        if (Survival(skilled) is not { } total || total < BaseDc || Running(c) || Running(skilled)) return 0;
        return c.Mode == Net.MovementMode.Stand && skilled.Mode == Net.MovementMode.Stand ? 4 : 2;
    }

    /// <summary>The creature's Survival check taking 10; null when the module lacks the skill.</summary>
    int? Survival(Creature c)
    {
        var skills = _world.System<Skills.SkillSystem>();
        int survival = skills.Added(Skills.SkillSystem.SkillSurvival);
        return survival < 0 ? null : 10 + skills.Bonus(c, survival);
    }

    /// <summary>
    /// The ally beside the creature whose Survival check, taking 10 against a DC, looks after it too: one other for every
    /// <paramref name="per"/> points over the DC, those who can't look after themselves in turn.
    /// </summary>
    Creature? Survives(Creature c, int dc, int per)
    {
        if (Survival(c) is not { } own || own >= dc) return null;
        var band = Band(c);
        foreach (var helper in band)
        {
            if (helper == c || Survival(helper) is not { } total || total < dc + per) continue;
            var others = band.Where(o => o != helper && Near(o, helper) && Survival(o) is { } theirs && theirs < dc).OrderBy(o => o.Id).ToList();
            int place = others.IndexOf(c);
            if (place >= 0 && place < (total - dc) / per) return helper;
        }
        return null;
    }

    static bool Running(Creature c) => c.Mode is Net.MovementMode.Run or Net.MovementMode.MouseRun or Net.MovementMode.RunForwardLeft or Net.MovementMode.RunForwardRight;

    static bool Near(Creature a, Creature b) => a.Area == b.Area && System.Numerics.Vector3.Distance(a.Position, b.Position) <= HelperRange;

    /// <summary>The players of the creature's party and their followers, in its area.</summary>
    List<Creature> Band(Creature c)
    {
        if ((c.IsPC ? c : _world.Get<Creature>(c.Master)) is not { IsPC: true } lead || c.Area == null) return [c];
        var players = Society.PartyService.Of(_world).PartyOf(lead).Select(p => p.Id).Append(lead.Id).ToHashSet();
        return c.Area.Objects.OfType<Creature>().Where(o => !o.IsDead && (players.Contains(o.Id) || players.Contains(o.Master))).ToList();
    }

    void Tell(Creature c, string text)
    {
        if (c.HasPlayer) _world.Output?.SendMessage(c, text);
    }

    static int Hurt(Creature c, string local) => c.Locals.Ints.GetValueOrDefault(local);

    static void SetHurt(Creature c, string local, int amount)
    {
        if (amount > 0) c.Locals.Ints[local] = amount;
        else c.Locals.Ints.Remove(local);
        c.Locals.Touch(local);
    }

    void Drop(uint id)
    {
        _exposed.Remove(id);
        _dust.Remove(id);
        _air.Remove(id);
        _wet.Remove(id);
        _sky.Remove(id);
        _thirst.Wants.Remove(id);
        _hunger.Wants.Remove(id);
    }

    /// <summary>
    /// Leaves off what the weather has done to the creature: the surroundings (cold, heat, sun, water, dust, altitude; the
    /// Environment sub-rule) and its wants (thirst and hunger; the Survival sub-rule).
    /// </summary>
    void Forget(Creature c, bool environment = true, bool survival = true)
    {
        if (environment)
        {
            _exposed.Remove(c.Id);
            _dust.Remove(c.Id);
            _smoke.Remove(c.Id);
            _sand.Remove(c.Id);
            _lava.Remove(c.Id);
            _air.Remove(c.Id);
            _wet.Remove(c.Id);
            _sky.Remove(c.Id);
            Chill(c, 0);
            Frostbite(c, false);
            if (c.Effects.Any(e => e.Tag is GlareTag or SnowBlindTag))
                _world.System<EffectSystem>().RemoveWhere(c, e => e.Tag is GlareTag or SnowBlindTag);
        }
        if (survival)
        {
            _thirst.Wants.Remove(c.Id);
            _hunger.Wants.Remove(c.Id);
        }
        string[] hurts = [.. environment ? new[] { DamageLocal, WorseLocal, SunburnLocal, SunburnDamageLocal, SnowBlindChecksLocal } : [],
            .. survival ? new[] { ThirstDamageLocal, HungerDamageLocal, ThirstWoundLocal } : []];
        foreach (var local in hurts)
            if (c.Locals.Ints.ContainsKey(local)) SetHurt(c, local, 0);
        string[] floats = [.. environment ? new[] { SunLocal, GlareLeftLocal, SnowGlareLocal, WetLocal } : [],
            .. survival ? new[] { DryLocal, HungerLocal, CareLocal } : []];
        foreach (var local in floats)
            if (c.Locals.Floats.Remove(local)) c.Locals.Touch(local);
        int[] causes = [.. environment ? new[] { ForkFatigue.Weather, ForkFatigue.Altitude } : [], .. survival ? new[] { ForkFatigue.Thirst } : []];
        foreach (int cause in causes) ForkFatigue.SetCause(_world, c, cause, false);
    }
}
