using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Flying under one's own power (tabletop rules): taking off, staying up, tiring, gliding, falling and diving.</summary>
public class ForkFlightTests
{
    sealed class Sky : IDisposable
    {
        readonly ModuleTransitionTests.Fixture _f = new();
        public readonly Creature Pc;
        public World World => _f.Server.World;
        public ForkFlight Flight => World.System<ForkFlight>();
        public Sky(int man = ForkFlight.Average, int speed = 40)
        {
            Pc = _f.Join("Flier").Item1.Creature!;
            Set(ForkFlight.SpeedLocal, speed);
            Set(ForkFlight.ManeuverLocal, man);
        }
        public void Set(string name, int value) => Pc.Locals.Ints[name] = value;
        public int Get(string name) => Pc.Locals.Ints.GetValueOrDefault(name);
        public int State => Get(ForkFlight.StateLocal);
        public void Want() => Set(ForkFlight.WantLocal, 1);
        /// <summary>Passes time; <paramref name="moving"/> metres a second back and forth.</summary>
        public void Pass(float seconds, float moving = 0)
        {
            for (int i = 0; i < seconds * 4; i++)
            {
                if (moving > 0) Pc.Position += new Vector3(i % 2 == 0 ? moving / 4 : -moving / 4, 0, 0);
                World.Step(0.25f);
            }
        }
        public void Con(int score) => Pc.Abilities[NwRules.AbilityCon] = score;
        public void Dispose() => _f.Dispose();
    }

    [Theory]
    [InlineData(20, 15)]
    [InlineData(30, 20)]
    [InlineData(40, 30)]
    [InlineData(60, 40)]
    [InlineData(70, 50)]
    public void ArmourSlowsAFlierAsItDoesAWalker(int feet, int slowed) => Assert.Equal(slowed, ForkFlight.ArmouredSpeed(feet));

    [Theory]
    [InlineData(2.9f, false, 0)]
    [InlineData(4.5f, false, 1)]
    [InlineData(9f, false, 2)]
    [InlineData(9f, true, 1)]
    [InlineData(2f, true, 0)]
    [InlineData(500f, false, 20)]
    public void FallsHurtByTheTenFeet(float metres, bool wings, int dice) => Assert.Equal(dice, ForkFlight.FallDice(metres, wings));

    [DataFact]
    public void ASwitchTakesOffAndLands()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Want();
        s.Pass(8);
        Assert.Equal(ForkFlight.Flying, s.State);
        Assert.Equal(ForkFlight.CruiseHeight(s.Pc), s.Pc.FlightAltitude, 2);
        s.Pc.Locals.Ints.Remove(ForkFlight.WantLocal);
        s.Pass(6);
        Assert.Equal(0, s.State);
        Assert.Equal(0f, s.Pc.FlightAltitude);
        Assert.False(CreatureRules.IsFlying(s.Pc));
    }

    [DataFact]
    public void ClassicRulesDontTakeOffAndBringAFlierDown()
    {
        using var s = new Sky(ForkFlight.Good);
        s.World.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        s.Want();
        s.Pass(1);
        Assert.Equal(0, s.State);
        Assert.Equal(0, s.Get(CreatureRules.FlyLocal));
        Assert.Null(ForkFlight.SpeedFactor(s.World, s.Pc));
        s.World.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        s.Want();
        s.Pass(2);
        Assert.Equal(ForkFlight.Flying, s.State);
        s.World.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        s.Pass(4);
        Assert.Equal(0, s.State);
        Assert.Equal(0f, s.Pc.FlightAltitude);
    }

    [DataFact]
    public void TheFlightSubRuleLeftOutGroundsWingsAsClassicRulesDo()
    {
        using var s = new Sky(ForkFlight.Good);
        // On (nothing left out, or another part left out): takes off.
        s.World.PnpOffChoice = 1 << (int)PnpRule.Swimming;
        Assert.True(s.World.Pnp(PnpRule.Flight));
        s.Want();
        s.Pass(2);
        Assert.Equal(ForkFlight.Flying, s.State);
        // Off while aloft: comes down; and can't take off again.
        s.World.PnpOffChoice = 1 << (int)PnpRule.Flight;
        Assert.False(s.World.Pnp(PnpRule.Flight));
        Assert.True(s.World.Pnp(PnpRule.Swimming));
        s.Pass(4);
        Assert.Equal(0, s.State);
        Assert.Equal(0f, s.Pc.FlightAltitude);
        Assert.Equal("You can't fly.", ForkFlight.Hindrance(s.World, s.Pc));
        s.Want();
        s.Pass(1);
        Assert.Equal(0, s.State);
        Assert.Equal(0, s.Get(CreatureRules.FlyLocal));
        Assert.Null(ForkFlight.SpeedFactor(s.World, s.Pc));
        // Back on: flies again when asked (a refused take-off isn't kept waiting).
        s.World.PnpOffChoice = 0;
        Assert.Null(ForkFlight.Hindrance(s.World, s.Pc));
        s.Want();
        s.Pass(2);
        Assert.Equal(ForkFlight.Flying, s.State);
    }

    [DataFact]
    public void TheFlightSubRuleDoesntTouchABareHeight()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Pc.Locals.Ints.Remove(ForkFlight.SpeedLocal);
        s.World.PnpOffChoice = 1 << (int)PnpRule.Flight;
        s.Set(CreatureRules.FlyLocal, 30);
        s.Pass(2);
        Assert.Equal(30, s.Get(CreatureRules.FlyLocal));
        Assert.True(CreatureRules.IsFlying(s.Pc));
    }

    [DataFact]
    public void HitDiceLoadFatigueAndGrapplesForbidTakingOff()
    {
        using var s = new Sky();
        Assert.Null(ForkFlight.Hindrance(s.World, s.Pc));
        s.Set(ForkFlight.HitDiceLocal, 20);
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
        s.Set(ForkFlight.HitDiceLocal, 0);
        s.Pc.LoadStage = 1;
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
        s.Pc.LoadStage = 0;
        s.Set(GrappleSystem.PrcLocal, 1);
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
        s.Set(GrappleSystem.PrcLocal, 0);
        ForkFatigue.Tire(s.World, s.Pc);
        Assert.True(ForkFlight.IsFatigued(s.World, s.Pc));
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
    }

    [DataFact]
    public void ACreatureMayFlyUnderTheLoadItsWingsBear()
    {
        using var s = new Sky(ForkFlight.Good, 60);
        s.Pc.LoadStage = 1;
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));                 // light load only, as before
        s.Set(ForkFlight.LoadLocal, 1);                                      // dragon shaman's wings: medium load too
        Assert.Null(ForkFlight.Hindrance(s.World, s.Pc));
        Assert.Equal(60, ForkFlight.WingSpeed(null, s.Pc));                         // no medium speed: the fly speed
        s.Set(ForkFlight.LoadedSpeedLocal, 40);
        Assert.Equal(40, ForkFlight.WingSpeed(null, s.Pc));
        s.Pc.LoadStage = 2;
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
        s.Pc.LoadStage = 0;
        Assert.Equal(60, ForkFlight.WingSpeed(null, s.Pc));
    }

    [DataFact]
    public void OnlyGoodFliersHover()
    {
        using (var s = new Sky(ForkFlight.Average)) { s.Want(); s.Pass(16); Assert.Equal(0, s.State); }
        using (var s = new Sky(ForkFlight.Average)) { s.Want(); s.Pass(16, moving: 2f); Assert.Equal(ForkFlight.Flying, s.State); }
        using (var s = new Sky(ForkFlight.Perfect)) { s.Want(); s.Pass(16); Assert.Equal(ForkFlight.Flying, s.State); }
    }

    [DataFact]
    public void PerfectFliersClimbAtFullSpeedOthersAtHalfAndAllSinkAtDouble()
    {
        using var s = new Sky(ForkFlight.Average, speed: 30);
        Assert.Null(ForkFlight.VerticalRate(s.Pc, true));          // on the ground: the old rate
        s.Set(ForkFlight.StateLocal, ForkFlight.Flying);
        Assert.Equal(0.762f, ForkFlight.VerticalRate(s.Pc, true)!.Value, 3);
        Assert.Equal(3.048f, ForkFlight.VerticalRate(s.Pc, false)!.Value, 3);
        s.Set(ForkFlight.ManeuverLocal, ForkFlight.Perfect);
        Assert.Equal(1.524f, ForkFlight.VerticalRate(s.Pc, true)!.Value, 3);
    }

    [DataFact]
    public void WingsTireAfterTheSafeRoundsAndGlideBetween()
    {
        using var s = new Sky();
        s.Con(10);                                                  // one safe round
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Set(ForkFlight.GlideLocal, 40);
        s.Want();
        s.Pass(7, moving: 2f);
        Assert.Equal(ForkFlight.Gliding, s.State);
        Assert.False(ForkFlight.IsFatigued(s.World, s.Pc));
        s.Set(ForkFlight.TirelessLocal, 1);                         // enough hit dice: never tires
        Assert.False(ForkFlight.Tires(s.Pc));
    }

    [DataFact]
    public void WithoutGlidingTiredWingsLand()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Con(10);
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Want();
        s.Pass(14);
        Assert.Equal(0, s.State);
        Assert.False(ForkFlight.IsFatigued(s.World, s.Pc));
    }

    [DataFact]
    public void ExertionDoublesTheRoundsAndFatigues()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Con(10);
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Set(ForkFlight.ExertLocal, 1);
        s.Want();
        s.Pass(8);
        Assert.Equal(ForkFlight.Flying, s.State);
        s.Pass(6);
        Assert.True(ForkFlight.IsFatigued(s.World, s.Pc));
        Assert.NotEqual(ForkFlight.Flying, s.State);
    }

    [DataFact]
    public void TenMinutesADayFatigue()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Con(30);
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Set(ForkFlight.DayLocal, (int)s.World.Clock.DayNumber);
        s.Set(ForkFlight.SecondsLocal, 599);
        s.Want();
        s.Pass(8);
        Assert.True(ForkFlight.IsFatigued(s.World, s.Pc));
    }

    /// <summary>An exhausting flight: one safe round and one more.</summary>
    static void FlyTooLong(Sky s)
    {
        s.Con(10);
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Set(ForkFlight.ExertLocal, 1);
        s.Want();
        s.Pass(14);
    }

    [DataFact]
    public void FlyingTooLongIsTheSameFatigueAsAnyOther()
    {
        using var s = new Sky(ForkFlight.Good);
        FlyTooLong(s);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(s.World, s.Pc));
        int strength = Penalty(s);
        Assert.Equal(2, strength);
        ForkFatigue.Tire(s.World, s.Pc);                            // something else tiring: exhausted, not fatigued anew
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(s.World, s.Pc));
        Assert.Equal(6, Penalty(s));
        ForkFatigue.Cure(s.World, s.Pc);
        Assert.Equal(0, Penalty(s));
        Assert.Null(ForkFlight.Hindrance(s.World, s.Pc));
    }

    [DataFact]
    public void FlyingTooLongKeepsItsFatigueWhenPrc8sOwnIsAddedAndGoes()
    {
        using var s = new Sky(ForkFlight.Good);
        FlyTooLong(s);
        var fx = s.World.System<EffectSystem>();
        fx.Apply(new Effect { Type = NwRules.EffectAbilityDecrease, Tag = ForkFatigue.PrcFatigue, Creator = s.Pc.Id }, EffectConstants.Of(s.World).Permanent, s.Pc, 0);
        s.Pass(2);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(s.World, s.Pc));
        fx.RemoveWhere(s.Pc, e => e.Tag == ForkFatigue.PrcFatigue);
        s.Pass(2);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(s.World, s.Pc));
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
    }

    [DataFact]
    public void AnyFatigueGroundsAFlier()
    {
        using var s = new Sky(ForkFlight.Good);
        s.Want();
        s.Pass(2);
        Assert.Equal(ForkFlight.Flying, s.State);
        ForkFatigue.Tire(s.World, s.Pc);
        s.Pass(6);
        Assert.Equal(0, s.State);
        ForkFatigue.Cure(s.World, s.Pc);
        // PRC8's fatigue puts nothing of ours on the creature.
        s.World.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectAbilityDecrease, Tag = ForkFatigue.PrcExhausted, Creator = s.Pc.Id },
            EffectConstants.Of(s.World).Permanent, s.Pc, 0);
        Assert.NotNull(ForkFlight.Hindrance(s.World, s.Pc));
    }

    static int Penalty(Sky s) => s.Pc.Effects.Where(e => e.Type == NwRules.EffectAbilityDecrease && e.Ints[0] == NwRules.AbilityStr).Sum(e => e.Ints[1]);

    [DataFact]
    public void AGlideSinksAQuarterOfTheWayForward()
    {
        using var s = new Sky();
        s.Con(10);
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Set(ForkFlight.GlideLocal, 40);
        s.Want();
        s.Pass(6.25f, moving: 2f);
        Assert.Equal(ForkFlight.Gliding, s.State);
        float from = s.Pc.FlightAltitude;
        s.Pass(4, moving: 2f);                                      // 8 m
        Assert.InRange(from - s.Pc.FlightAltitude, 1.7f, 2.3f);
    }

    [DataFact]
    public void AHelplessFlierFallsAndGlidingWingsSoftenIt()
    {
        foreach (bool glides in new[] { false, true })
        {
            using var s = new Sky(ForkFlight.Perfect, speed: 60);
            s.Set(ForkFlight.HeightLocal, 90);
            if (glides) s.Set(ForkFlight.GlideLocal, 40);
            s.Want();
            s.Pass(4);
            Assert.Equal(ForkFlight.CruiseHeight(s.Pc), s.Pc.FlightAltitude, 2);
            float high = s.Pc.FlightAltitude;
            HitPoints.Heal(s.World, s.Pc, 100);
            s.Flight.Dice = new Ones();
            int before = HitPoints.Current(s.Pc);
            var k = EffectConstants.Of(s.World);
            s.World.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectStunned, Creator = s.Pc.Id }, k.Permanent, s.Pc, 0);
            s.Pass(3);
            Assert.Equal(0f, s.Pc.FlightAltitude);
            Assert.Equal(0, s.State);
            Assert.Equal(ForkFlight.FallDice(high, glides), before - HitPoints.Current(s.Pc));
        }
    }

    [DataFact]
    public void FeatherFallComesDownSlowlyAndUnhurt()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        s.Set(ForkFlight.HeightLocal, 90);
        s.Want();
        s.Pass(4);
        HitPoints.Heal(s.World, s.Pc, 100);
        int before = HitPoints.Current(s.Pc);
        var k = EffectConstants.Of(s.World);
        var effects = s.World.System<EffectSystem>();
        effects.Apply(new Effect { Type = NwRules.EffectArcaneSpellFailure, Creator = s.Pc.Id, Tag = ForkFlight.FeatherTag }, k.Permanent, s.Pc, 0);
        effects.Apply(new Effect { Type = NwRules.EffectStunned, Creator = s.Pc.Id }, k.Permanent, s.Pc, 0);
        s.Pass(3);
        // 60 feet a round: after three seconds it is still well above the ground (a plain fall has landed by now).
        Assert.True(s.Pc.FlightAltitude > 4, $"{s.Pc.FlightAltitude}");
        s.Pass(8);
        Assert.Equal(0f, s.Pc.FlightAltitude);
        Assert.Equal(before, HitPoints.Current(s.Pc));
    }

    sealed class Ones : IDice { public int Roll(int sides) => 1; }
    sealed class Top : IDice { public int Roll(int sides) => sides; }

    /// <summary>接口 168: a fall rolls gravity's die (d10 heavy, d4 light) and does nothing where nothing pulls.</summary>
    [DataFact]
    public void AFallRollsTheGravitysDie()
    {
        foreach (var (gravity, die) in new[] { (0, 6), (1, 10), (2, 4), (3, 0) })
        {
            using var s = new Sky(ForkFlight.Perfect, speed: 60);
            s.Set(ForkFlight.HeightLocal, 50);                         // one die: a d10 still leaves the flier alive
            s.Want();
            s.Pass(4);
            float high = s.Pc.FlightAltitude;
            Assert.Equal(1, ForkFlight.FallDice(high, false));
            HitPoints.Heal(s.World, s.Pc, 500);
            s.Flight.Dice = new Top();
            int before = HitPoints.Current(s.Pc);
            s.Pc.Area!.Locals.Ints[ForkGravity.GravityLocal] = gravity;
            Assert.Equal(die, ForkGravity.FallDie(s.World, s.Pc));
            var k = EffectConstants.Of(s.World);
            s.World.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectStunned, Creator = s.Pc.Id }, k.Permanent, s.Pc, 0);
            s.Pass(3);
            Assert.Equal(ForkFlight.FallDice(high, false) * die, before - HitPoints.Current(s.Pc));
        }
    }

    [DataFact]
    public void ADiveNeedsHeightAndDistanceAndDoublesItsFirstBlowOnly()
    {
        using var s = new Sky(ForkFlight.Average);
        var foe = s.World.Creatures.FromBlueprint("nw_goblina")!;
        s.World.AddToArea(foe, s.Pc.Area!, s.Pc.Position + new Vector3(2, 0, 0), 0);
        s.Set(ForkFlight.DiveAnyWeaponLocal, 1);
        s.Want();
        s.Pass(0.25f);
        s.Pc.FlightAltitude = 1f;
        Assert.Contains("higher", s.Flight.DiveHindrance(s.Pc, foe));
        s.Pc.FlightAltitude = 4.5f;
        foe.Position = s.Pc.Position + new Vector3(2, 0, 0);
        Assert.Contains("close", s.Flight.DiveHindrance(s.Pc, foe));
        foe.Position = s.Pc.Position + new Vector3(60, 0, 0);
        Assert.Contains("far", s.Flight.DiveHindrance(s.Pc, foe));
        foe.Position = s.Pc.Position + new Vector3(9, 0, 0);
        s.Set(ForkFlight.DiveAnyWeaponLocal, 0);
        Assert.Contains("piercing", s.Flight.DiveHindrance(s.Pc, foe));     // bare hands
        s.Set(ForkFlight.DiveAnyWeaponLocal, 1);
        float slow = ForkFlight.SpeedFactor(s.World, s.Pc)!.Value;
        Assert.True(s.Flight.BeginDive(s.Pc, foe.Id));
        Assert.Equal(slow * 2, ForkFlight.SpeedFactor(s.World, s.Pc)!.Value);
        Assert.IsType<AttackAction>(Assert.Single(s.Pc.Actions));
        AttackContext Blow() => new() { World = s.World, Attacker = s.Pc, Target = foe, Dice = new Ones() };
        var first = Blow();
        ForkFlight.DiveSwing(s.World, s.Pc, foe, first);
        Assert.Equal(2, first.Modifier);
        Assert.Equal(1, ForkFlight.DiveExtra(first));
        var rules = (CreatureCombatRules)s.World.System<CombatSystem>().Rules;
        var second = Blow();
        ForkFlight.DiveSwing(s.World, s.Pc, foe, second);
        Assert.Equal(0, second.Modifier);
        Assert.Equal(0, ForkFlight.DiveExtra(second));
        rules.Prepare(first);
        rules.Prepare(second);
        Assert.Equal(2 * rules.Damage(second, false).Total, rules.Damage(first, false).Total);
    }

    [DataFact]
    public void APlayerTakesOffAndLandsByTheFlyMode()
    {
        using var s = new Sky(ForkFlight.Good);
        Assert.True(ForkFlight.HasMode(s.World, s.Pc));
        Assert.True(AbilityRequests.SetMode(s.World, s.Pc, ForkFlight.Mode, true));
        s.Pass(8);
        Assert.Equal(ForkFlight.Flying, s.State);
        Assert.True(ForkFlight.ModeOn(s.Pc));
        Assert.True(AbilityRequests.SetMode(s.World, s.Pc, ForkFlight.Mode, false));
        s.Pass(6);
        Assert.Equal(0, s.State);
        Assert.False(ForkFlight.ModeOn(s.Pc));
        s.Set(ForkFlight.OwnedLocal, 1);                                          // a feat of its own takes off and lands
        Assert.False(ForkFlight.HasMode(s.World, s.Pc));
        Assert.False(AbilityRequests.SetMode(s.World, s.Pc, ForkFlight.Mode, true));
        s.Set(ForkFlight.OwnedLocal, 0);
        s.World.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                       // classic: wings are only a look
        Assert.False(ForkFlight.HasMode(s.World, s.Pc));
    }

    [DataFact]
    public void AFlyModeAttackFromHighAboveIsADive()
    {
        using var s = new Sky(ForkFlight.Average);
        var foe = s.World.Creatures.FromBlueprint("nw_goblina")!;
        s.World.AddToArea(foe, s.Pc.Area!, s.Pc.Position + new Vector3(9, 0, 0), 0);
        s.Set(ForkFlight.DiveAnyWeaponLocal, 1);
        Assert.False(ForkFlight.DiveOnAttack(s.World, s.Pc, foe));               // on the ground
        Assert.True(ForkFlight.SetMode(s.World, s.Pc, true));
        s.Pass(0.25f);
        s.Pc.FlightAltitude = 4.5f;
        foe.Position = s.Pc.Position + new Vector3(9, 0, 0);
        Assert.True(ForkFlight.DiveOnAttack(s.World, s.Pc, foe));
        Assert.IsType<AttackAction>(Assert.Single(s.Pc.Actions));
        foe.Position = s.Pc.Position + new Vector3(2, 0, 0);
        Assert.False(ForkFlight.DiveOnAttack(s.World, s.Pc, foe));               // too close: an ordinary attack
    }

    [DataFact]
    public void FlyingSpeedReplacesTheRacesOwn()
    {
        using var s = new Sky(ForkFlight.Good, speed: 60);
        float walk = Movement.MaxSpeed(s.World, s.Pc, out _);
        s.Want();
        s.Pass(0.25f);
        Assert.Equal(walk * 2, Movement.MaxSpeed(s.World, s.Pc, out _), 2);
    }

    [DataFact]
    public void TheStatusStripShowsAFlightOnlyWhileItLasts()
    {
        using var s = new Sky(speed: 40);
        StatusRow? Row() => s.World.System<ForkStatus>().Rows(s.Pc).Own.FirstOrDefault(r => r.Id == ForkFlight.StatusId);
        s.Pass(1);
        Assert.Null(Row());                                         // on the ground: nothing
        s.Con(14);                                                  // two safe rounds
        s.Set(ForkFlight.TirelessLocal, 40);
        s.Want();
        s.Pass(2, moving: 4f);
        var up = Row()!;
        Assert.Equal("Flying", up.Title);
        Assert.Equal(StatusKind.Bar, up.Kind);                      // tiring wings: rounds out of the safe ones
        Assert.Equal(2, up.Max);
        Assert.Equal($"{MathF.Round(s.Pc.FlightAltitude)} m", up.Value);
        Assert.Contains("Fly speed: 40 ft.", up.Detail);
        Assert.Contains("Maneuverability: average.", up.Detail);
        Assert.Equal(StatusSeverity.Normal, up.Severity);
        s.Pass(6, moving: 4f);                                      // the last safe round
        Assert.Equal(StatusSeverity.Warning, Row()!.Severity);
        var k = EffectConstants.Of(s.World);
        s.Set(ForkFlight.HeightLocal, 90);
        s.World.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectStunned, Creator = s.Pc.Id }, k.Permanent, s.Pc, 0);
        s.Pass(3);
        Assert.Null(Row());                                         // down again
    }

    [DataFact]
    public void AFlierThatCantHoverIsWarnedWhenItLingers()
    {
        using var s = new Sky(ForkFlight.Poor, speed: 40);
        StatusRow? Row() => s.World.System<ForkStatus>().Rows(s.Pc).Own.FirstOrDefault(r => r.Id == ForkFlight.StatusId);
        s.Want();
        s.Pass(6.5f, moving: 4f);                                   // a round moving: fine
        Assert.Equal(StatusKind.Text, Row()!.Kind);                 // never tires: no bar
        s.Pass(3.5f);                                               // half a round standing still
        var row = Row()!;
        Assert.Equal(StatusSeverity.Warning, row.Severity);
        Assert.Contains("Too slow: move on or you will come down.", row.Detail);
    }
}
