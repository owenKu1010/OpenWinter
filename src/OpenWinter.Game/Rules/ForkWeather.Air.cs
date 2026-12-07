using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What is in the air. A greater dust storm (OW_DUST): 1d3 nonlethal damage a round, and choking: after twice the Constitution
/// score in rounds (ten times with a worn item that has the local int OW_SCARF) a Constitution check each round, DC 10 and
/// 1 more each time, or 0 hit points, then -1, then death; a round in combat counts two. Out of the dust the breath comes back.
/// Smoke (OW_SMOKE, DMG p.304): a creature that breathes it makes a Fortitude save each round, DC 15 and 1 more for each one
/// before, or spends the round choking and coughing (stunned for the round); two rounds of choking in a row cost 1d6 nonlethal
/// damage each round that goes on. Out of the smoke the count starts again; those who don't breathe, or hold their breath in
/// the dust rules' way (shaped savants), are not troubled.
/// Quicksand (OW_QUICKSAND, DMG p.88, under "difficult terrain"): a creature in it makes a Swim check each round, DC 10: a miss
/// is a round of struggling, a miss by 5 or more takes it under, where there is no air (the held breath and the suffocation
/// checks of swimming). Those who fly, burrow, swim or float are not caught; mark the ground very difficult (OW_DIFFICULT 2) to
/// slow the way out.
/// Altitude (OW_ALTITUDE): 1, a high pass: a Fortitude save each hour (DC 15, 1 more for each one before) or fatigue until
/// the creature comes down; the acclimated (the local int OW_ACCLIMATED, or the racialtypes.2da column ForkPnpAltitude) make none.
/// 2, a high peak: that for everybody, and a save every six hours or a point of damage to every ability (+4 for the acclimated);
/// the damage heals a point a day, not by resting (the count is the creature's local int OW_ALTITUDE_DAMAGE).
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string ScarfLocal = "OW_SCARF", AltitudeLocal = "OW_ALTITUDE", AcclimatedLocal = "OW_ACCLIMATED", SicknessTag = "OW_ALTITUDE",
        SicknessLocal = "OW_ALTITUDE_DAMAGE", SicknessHealLocal = "OW_ALTITUDE_HEAL", SmokeLocal = "OW_SMOKE", QuicksandLocal = "OW_QUICKSAND";
    const int SandDc = 10, SmokeDc = 15, ScarfRounds = 10, BreathDc = 10, AcclimatedBonus = 4, HighPeak = 2;

    sealed class Storm
    {
        public double Since;
        public int Rounds, Checks, Stage;
    }

    sealed class Air
    {
        public double SinceCheck, SinceSick;
        public int Checks, SickChecks;
    }

    sealed class Smoky
    {
        public double Since;
        public int Checks, Choked;
    }

    readonly Dictionary<uint, Smoky> _smoke = new();
    readonly Dictionary<uint, double> _sand = new();
    readonly Dictionary<uint, Storm> _dust = new();
    readonly Dictionary<uint, Air> _air = new();

    void Dust(Creature c, double seconds)
    {
        if (Mark(c, DustLocal) == 0)
        {
            _dust.Remove(c.Id);
            return;
        }
        if (!_dust.TryGetValue(c.Id, out var s)) _dust[c.Id] = s = new Storm();
        if ((s.Since += seconds) < Round) return;
        s.Since = 0;
        Nonlethal.Add(_world, c, Dice(3));
        if (!Combat.SavantForm.Shaped(c) && CreatureRules.NeedsBreath(_world, c))
        {
            s.Rounds += _world.System<Skills.SkillSystem>().InCombat(c) ? 2 : 1;
            if (s.Rounds > BreathInDust(c)) Choke(c, s);
        }
    }

    void Smoke(Creature c, double seconds)
    {
        if (Mark(c, SmokeLocal) == 0 || Combat.SavantForm.Shaped(c) || !CreatureRules.NeedsBreath(_world, c))
        {
            _smoke.Remove(c.Id);
            return;
        }
        if (!_smoke.TryGetValue(c.Id, out var s)) _smoke[c.Id] = s = new Smoky();
        if ((s.Since += seconds) < Round) return;
        s.Since = 0;
        if (!Fails(c, SmokeDc + s.Checks++, 0)) { s.Choked = 0; return; }
        Tell(c, "You choke and cough on the smoke!");
        var k = EffectConstants.Of(_world);
        _world.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Extraordinary, Creator = c.Id }, k.Temporary, c, Round);
        if (++s.Choked >= 2) Nonlethal.Add(_world, c, Dice(6));
    }

    void Quicksand(Creature c, double seconds)
    {
        if (Mark(c, QuicksandLocal) == 0 || ForkTerrain.Unhampered(_world, c))
        {
            _sand.Remove(c.Id);
            return;
        }
        double since = _sand.GetValueOrDefault(c.Id) + seconds;
        if (since < Round) { _sand[c.Id] = since; return; }
        _sand[c.Id] = 0;
        int outcome = CreatureRules.SwimOutcome(Dice(20), CreatureRules.SwimBonus(_world, c), SandDc);
        if (outcome == 0) return;
        if (outcome == 1) { Tell(c, "You struggle in the quicksand."); return; }
        Tell(c, "The quicksand pulls you under!");
        SwimmingSystem.NoAir(_world, c, Round);
    }

    /// <summary>Rounds the creature goes without breathing in the dust.</summary>
    public int BreathInDust(Creature c)
    {
        bool scarf = c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(ScarfLocal) != 0);
        int each = Math.Max(1, _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpBreath", 2));
        return (scarf ? Math.Max(ScarfRounds, each) : each) * Math.Max(1, CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon));
    }

    void Choke(Creature c, Storm s)
    {
        if (s.Stage == 0 && ConstitutionCheck(c, BreathDc + s.Checks++)) return;
        Tell(c, "You choke on the dust!");
        int hp = HitPoints.Current(c);
        if (++s.Stage >= 3)
        {
            HitPoints.Kill(_world, c, GameObject.InvalidId);
            return;
        }
        // 0 hit points, then -1.
        int amount = s.Stage == 1 ? hp : hp > 0 ? hp + 1 : 1;
        if (amount > 0) HitPoints.Damage(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [1] = amount }, 0, ignoreReductions: true);
    }

    bool ConstitutionCheck(Creature c, int dc) =>
        ForkOnceEffect.CheckPasses(_world, c, Dice(20), CreatureRules.Modifier(CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon))
            + Combat.ForkClassRules.AbilityCheck(_world, c, NwRules.AbilityCon, rolled: true) + CreatureRules.EnduranceBonus(_world, c), dc, out _, () => Dice(20));      // hunger, thirst, holding the breath

    void Altitude(Creature c, double seconds)
    {
        Mend(c, seconds);
        int height = Math.Min(Mark(c, AltitudeLocal), HighPeak);
        if (height == 0 || Combat.SavantForm.Shaped(c) || !CreatureRules.NeedsBreath(_world, c))      // the thin air is nothing to a shaped savant
        {
            _air.Remove(c.Id);
            ForkFatigue.SetCause(_world, c, ForkFatigue.Altitude, false);
            return;
        }
        bool acclimated = c.Locals.Ints.GetValueOrDefault(AcclimatedLocal) != 0 || _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpAltitude", 0) != 0;
        if (!_air.TryGetValue(c.Id, out var a)) _air[c.Id] = a = new Air();
        if (acclimated && height < HighPeak) return;
        int bonus = acclimated ? AcclimatedBonus : 0;
        if ((a.SinceCheck += seconds) >= Seconds(60))
        {
            a.SinceCheck = 0;
            if (Fails(c, BaseDc + a.Checks++, bonus))
            {
                ForkFatigue.SetCause(_world, c, ForkFatigue.Altitude, true);
                Tell(c, "The thin air leaves you breathless.");
            }
        }
        if (height < HighPeak) return;
        if ((a.SinceSick += seconds) < Seconds(360)) return;
        a.SinceSick = 0;
        if (!Fails(c, BaseDc + a.SickChecks++, bonus)) return;
        SetHurt(c, SicknessLocal, Hurt(c, SicknessLocal) + 1);
        Sicken(c);
        Tell(c, "The height makes you ill.");
    }

    /// <summary>The ability damage of altitude sickness heals a point a day, and is put back if a rest took it away.</summary>
    void Mend(Creature c, double seconds)
    {
        int damage = Hurt(c, SicknessLocal);
        var floats = c.Locals.Floats;
        if (damage == 0)
        {
            if (floats.Remove(SicknessHealLocal)) c.Locals.Touch(SicknessHealLocal);
            return;
        }
        float hours = floats.GetValueOrDefault(SicknessHealLocal) + (float)(seconds * 1000 / _world.Clock.HourMs);
        if (hours >= 24)
        {
            hours -= 24;
            SetHurt(c, SicknessLocal, --damage);
        }
        if (damage > 0) floats[SicknessHealLocal] = hours;
        else floats.Remove(SicknessHealLocal);
        c.Locals.Touch(SicknessHealLocal);
        Sicken(c);
    }

    /// <summary>Makes the ability damage of altitude sickness on the creature what its count says.</summary>
    void Sicken(Creature c)
    {
        int damage = Hurt(c, SicknessLocal);
        var fx = _world.System<EffectSystem>();
        var have = c.Effects.Where(e => e.Tag == SicknessTag).ToList();
        if (have.Count == 6 && have.All(e => e.Ints[1] == damage)) return;
        if (have.Count > 0) fx.RemoveWhere(c, e => e.Tag == SicknessTag);
        if (damage == 0) return;
        var k = EffectConstants.Of(_world);
        for (int ability = NwRules.AbilityStr; ability < NwRules.AbilityStr + 6; ability++)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = c.Id, Tag = SicknessTag };
            e.Ints[0] = ability;
            e.Ints[1] = damage;
            fx.Apply(e, k.Permanent, c, 0);
        }
    }

    bool Fails(Creature c, int dc, int bonus) =>
        CreatureRules.RollSave(_world, c, NwRules.SaveFort, dc, NwRules.SaveTypeAll, null, Dice, bonus) == CreatureRules.SaveFailed;
}
