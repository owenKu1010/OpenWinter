using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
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
            World.Systems.RemoveAll(x => x is ForkRandomWeather);          // these tests set the wind themselves; the random weather would roll its own over it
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
        /// <summary>Another player in the same place, aloft with its own wings.</summary>
        public Creature Friend(int speed = 60)
        {
            var c = _f.Join("Friend").Item1.Creature!;
            var parties = PartyService.Of(World);
            parties.ListenToPlayerList(c);
            Assert.True(parties.Invite(Pc, c));
            Assert.True(parties.Answer(c, Pc, "accept"));
            c.Position = Pc.Position;
            c.Locals.Ints[ForkFlight.SpeedLocal] = speed;
            c.Locals.Ints[ForkFlight.ManeuverLocal] = ForkFlight.Good;
            c.Locals.Ints[ForkFlight.WantLocal] = 1;
            return c;
        }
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
        Assert.Equal(ForkFlight.CruiseHeight(s.World, s.Pc), s.Pc.FlightAltitude, 2);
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
            Assert.Equal(ForkFlight.CruiseHeight(s.World, s.Pc), s.Pc.FlightAltitude, 2);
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

    // ------------------------------------------------------------------ turning, ceilings, wind, catching
    [Theory]
    [InlineData(ForkFlight.Good, 5f, 90f)]
    [InlineData(ForkFlight.Average, 5f, 45f)]
    [InlineData(ForkFlight.Poor, 5f, 45f)]
    [InlineData(ForkFlight.Clumsy, 5f, 22.5f)]
    [InlineData(ForkFlight.Clumsy, 10f, 45f)]
    [InlineData(ForkFlight.Perfect, 5f, 360f)]
    public void TurnsFollowTheSrdManeuverabilityTable(int man, float feet, float degrees) =>
        Assert.Equal(degrees, ForkFlight.TurnAllowed(man, feet * ForkFlight.MetresPerFoot) * 180f / MathF.PI, 0.1f);

    [DataFact]
    public void AnAverageFlierMustCurveButAPerfectOneTurnsOnTheSpot()
    {
        foreach (int man in new[] { ForkFlight.Average, ForkFlight.Good, ForkFlight.Perfect })
        {
            using var s = new Sky(man, speed: 40);
            s.Want();
            s.Pass(0.5f);
            for (int i = 0; i < 6; i++) { s.Pc.Position += new Vector3(0.4f, 0, 0); s.World.Step(0.25f); }
            float peak = s.Pc.Position.X;
            for (int i = 0; i < 4; i++) { s.Pc.Position += new Vector3(-0.4f, 0, 0); s.World.Step(0.25f); }
            if (man != ForkFlight.Average) Assert.True(s.Pc.Position.X < peak - 1f, "a perfect flier turns round at once and a good one flies backward");
            else
            {
                Assert.True(s.Pc.Position.X > peak, "an average flier goes on ahead round its turn");
                Assert.True(Math.Abs(s.Pc.Position.Y) > 0.2f, "and sideways");
            }
        }
    }

    [DataFact]
    public void ARoofKeepsAFlierAMetreBelowTheCeiling()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        var area = s.Pc.Area!;
        area.Are.SetDWord("Flags", 0u);
        Assert.Equal(4.5f, ForkFlight.CruiseHeight(s.World, s.Pc), 2);          // the open sky
        area.Are.SetDWord("Flags", 1u);
        area.Locals.Floats[CreatureRules.CeilingMetresLocal] = 2.5f;
        Assert.Equal(1.5f, ForkFlight.CruiseHeight(s.World, s.Pc), 2);
        area.Locals.Floats[CreatureRules.CeilingMetresLocal] = 8f;
        Assert.Equal(4.5f, ForkFlight.CruiseHeight(s.World, s.Pc), 2);          // a hall high enough for its own height
        area.Locals.Floats[CreatureRules.CeilingMetresLocal] = 2.5f;
        s.Want();
        s.Pass(6);
        Assert.Equal(1.5f, s.Pc.FlightAltitude, 2);
    }

    /// <summary>The creature's own size (1 tiny to 5 huge, 6 and up gargantuan and colossal); aloft it counts one smaller.</summary>
    [Theory]
    [InlineData(5, 3, ForkWind.None)]               // a light wind
    [InlineData(25, 3, ForkWind.None)]              // strong: only tiny or smaller are knocked down, and a flier counts a size smaller
    [InlineData(25, 2, ForkWind.KnockedDown)]
    [InlineData(40, 2, ForkWind.BlownAway)]         // severe: tiny blown away, small knocked down, medium checked, large none (aloft, a size less)
    [InlineData(40, 3, ForkWind.KnockedDown)]
    [InlineData(40, 4, ForkWind.Checked)]
    [InlineData(40, 5, ForkWind.None)]
    [InlineData(60, 3, ForkWind.BlownAway)]         // windstorm: small and smaller blown away, medium knocked down, large and huge checked
    [InlineData(60, 4, ForkWind.KnockedDown)]
    [InlineData(60, 5, ForkWind.Checked)]
    [InlineData(60, 7, ForkWind.None)]
    [InlineData(100, 4, ForkWind.BlownAway)]        // hurricane: medium and smaller blown away, large knocked down, huge checked
    [InlineData(100, 5, ForkWind.KnockedDown)]
    [InlineData(100, 6, ForkWind.Checked)]
    [InlineData(100, 7, ForkWind.None)]
    [InlineData(200, 5, ForkWind.BlownAway)]        // tornado: large and smaller blown away, huge knocked down, the biggest checked
    [InlineData(200, 6, ForkWind.KnockedDown)]
    [InlineData(200, 7, ForkWind.Checked)]
    public void WindsDoToFliersWhatTheSrdTableSays(int mph, int size, int effect) => Assert.Equal(effect, ForkWind.Effect(ForkWind.Force(mph), size, flying: true));

    [Theory]
    [InlineData(10, ForkWind.Light)]
    [InlineData(11, ForkWind.Moderate)]
    [InlineData(21, ForkWind.Strong)]
    [InlineData(31, ForkWind.Severe)]
    [InlineData(51, ForkWind.Windstorm)]
    [InlineData(75, ForkWind.Hurricane)]
    [InlineData(175, ForkWind.Tornado)]
    public void WindForcesAreTheSrdsMilesAnHour(int mph, int force) => Assert.Equal(force, ForkWind.Force(mph));

    [DataFact]
    public void AWindBlowsAFlierThatFailsItsSaveDownwindAndOnlyOnOpenGround()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        s.Pc.Size = 3;
        s.Pc.Area!.Are.SetDWord("Flags", 0u);
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 40;            // a severe wind: a medium flier, a size smaller aloft, is knocked down
        s.World.Module.Locals.Ints[ForkWind.DirectionLocal] = 360;      // blowing east
        s.Want();
        s.Pass(2);
        s.Flight.Dice = new Ones();
        float x = s.Pc.Position.X;
        s.Flight.BlowAbout(s.Pc, saved: true);
        s.Pass(2);
        Assert.Equal(x, s.Pc.Position.X, 1);                            // it held its course
        s.Flight.BlowAbout(s.Pc, saved: false);
        s.Pass(2);
        Assert.InRange(s.Pc.Position.X - x, 1.5f, 3.2f);                // 1d6 x 10 feet at one a die: ten feet, 3 m
        s.Pc.Area.Are.SetDWord("Flags", 1u);                            // under a roof the module's wind doesn't blow
        Assert.Equal(0, ForkWind.Speed(s.World, s.Pc.Area, s.Pc.Position));
    }

    [DataFact]
    public void ADustStormIsASevereWindAndWavesFollowTheWind()
    {
        using var s = new Sky();
        var area = s.Pc.Area!;
        area.Are.SetDWord("Flags", 0u);
        Assert.Equal(ForkWind.CalmWater, ForkWind.WaterState(s.World, s.Pc));
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 25;
        Assert.Equal(ForkWind.RoughWater, ForkWind.WaterState(s.World, s.Pc));
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 40;
        Assert.Equal(ForkWind.StormyWater, ForkWind.WaterState(s.World, s.Pc));
        area.Locals.Ints[ForkWind.WavesLocal] = ForkWind.CalmWater;     // the designer's word beats the wind
        Assert.Equal(ForkWind.CalmWater, ForkWind.WaterState(s.World, s.Pc));
        area.Locals.Ints.Remove(ForkWind.WavesLocal);
        s.World.Module.Locals.Ints.Remove(ForkWind.WindLocal);
        area.Locals.Ints[ForkWeatherSystem.DustLocal] = 1;
        Assert.Equal(ForkWind.DustStormMph, ForkWind.Speed(s.World, area, s.Pc.Position));
    }

    [Theory]
    [InlineData(ForkWind.CalmWater, 10)]
    [InlineData(ForkWind.RoughWater, 15)]
    [InlineData(ForkWind.StormyWater, 20)]
    public void TheSwimDcIsTenInCalmWaterFifteenInRoughAndTwentyInStormy(int state, int dc) => Assert.Equal(dc, ForkWind.WaterDc(state));

    [Theory]
    [InlineData(15, 0, 15, 0)]
    [InlineData(11, 0, 15, 1)]
    [InlineData(10, 0, 15, 2)]
    [InlineData(10, 0, 10, 0)]
    [InlineData(16, 0, 20, 1)]
    [InlineData(15, 0, 20, 2)]
    public void TheSwimOutcomeKeepsItsBandsAtAnyDc(int roll, int bonus, int dc, int outcome) => Assert.Equal(outcome, CreatureRules.SwimOutcome(roll, bonus, dc));

    [DataFact]
    public void RoughWaterMakesTheSwimCheckHarder()
    {
        using var s = new Sky();
        s.Pc.Area!.Are.SetDWord("Flags", 0u);
        int bonus = CreatureRules.SwimBonus(s.World, s.Pc), roll = Math.Clamp(10 - bonus, 1, 20);
        Assert.InRange(bonus, -20, 9);
        var swim = s.World.System<SwimmingSystem>();
        swim.Round(s.Pc, roll, 10);
        Assert.Equal(1, s.Get(CreatureRules.LocalSwimPass));            // calm water: DC 10
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 40;            // a storm: DC 20
        swim.Round(s.Pc, roll, 10);
        Assert.Equal(0, s.Get(CreatureRules.LocalSwimPass));
    }

    [DataFact]
    public void AFriendAloftCatchesAFallingCompanionAndSoftensTheFall()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        s.Flight.Dice = new Ones();
        Assert.False(s.Flight.Catch(s.Pc, 9f, saved: true));            // nobody about
        var friend = s.Friend();
        s.Pass(2);
        Assert.Equal(ForkFlight.Flying, friend.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal));
        Assert.False(s.Flight.Catch(s.Pc, 2f, saved: true));            // a short fall isn't worth it
        Assert.False(s.Flight.Catch(s.Pc, 9f, saved: false));           // it tried and missed
        Assert.True(s.Flight.Catch(s.Pc, 9f, saved: true));
        Assert.Equal(1, Nonlethal.Of(s.Pc));                            // 1d6, a one
        friend.Locals.Ints[ForkFlight.NoCatchLocal] = 1;
        Assert.False(s.Flight.Catch(s.Pc, 9f, saved: true));            // a friend that keeps out of it
    }

    [DataFact]
    public void TheCatchIsAskedByTheOneFallEntryForEverySource()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        HitPoints.Heal(s.World, s.Pc, 100);
        int before = HitPoints.Current(s.Pc);
        Assert.True(ForkFall.Fall(s.World, s.Pc, 9f, FallSource.Push, roll: (n, d) => n) > 0);   // nobody aloft: the fall hurts
        Assert.Equal(0, Nonlethal.Of(s.Pc));
        HitPoints.Heal(s.World, s.Pc, 100);
        before = HitPoints.Current(s.Pc);
        var friend = s.Friend();
        s.Pass(2);
        int dealt = ForkFall.Fall(s.World, s.Pc, 9f, FallSource.Released, roll: (n, d) => n);
        // A Reflex save decides: a catch leaves 1d6 nonlethal and no damage; a miss is the full fall.
        Assert.True(dealt == 0 ? Nonlethal.Of(s.Pc) > 0 : dealt == 2, $"dealt {dealt}");
        _ = friend;
    }

    [DataFact]
    public void ACatchTakesTheFallOffAFlierThatDropsToo()
    {
        using var s = new Sky(ForkFlight.Perfect, speed: 60);
        s.Set(ForkFlight.HeightLocal, 90);
        s.Want();
        s.Pass(4);
        var friend = s.Friend();
        friend.Locals.Ints[ForkFlight.NoCatchLocal] = 0;
        s.Pass(2);
        HitPoints.Heal(s.World, s.Pc, 100);
        s.Flight.Dice = new Ones();
        int before = HitPoints.Current(s.Pc);
        var k = EffectConstants.Of(s.World);
        s.World.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectStunned, Creator = s.Pc.Id }, k.Permanent, s.Pc, 0);
        s.Pass(3);
        // Caught or not (a Reflex save decides), a fall of 9 m is 3 dice at most and a catch leaves no more than nonlethal damage.
        int lost = before - HitPoints.Current(s.Pc);
        Assert.True(lost == 0 || lost == ForkFlight.FallDice(9f, false), $"lost {lost}");
    }

    // ------------------------------------------------------------------ angles, ground wind, ranged attacks, a tornado
    [Theory]
    [InlineData(ForkFlight.Perfect, 0, false, false)]
    [InlineData(ForkFlight.Good, 0, false, false)]
    [InlineData(ForkFlight.Average, 5, true, false)]
    [InlineData(ForkFlight.Poor, 10, true, true)]
    [InlineData(ForkFlight.Clumsy, 20, true, true)]
    public void ClimbAndDiveAnglesAndLevelFlightFollowTheSrdTable(int man, int level, bool limitedUp, bool limitedDown)
    {
        Assert.Equal(level, ForkFlight.LevelFeet(man));
        Assert.Equal(limitedUp, float.IsFinite(ForkFlight.UpSlope(man)));
        Assert.Equal(limitedDown, float.IsFinite(ForkFlight.DownSlope(man)));
    }

    [Fact]
    public void AnAverageFlierClimbsAtSixtyDegreesAndAPoorOneAtFortyFive()
    {
        Assert.Equal(MathF.Tan(MathF.PI / 3), ForkFlight.UpSlope(ForkFlight.Average), 3);
        Assert.Equal(1f, ForkFlight.UpSlope(ForkFlight.Poor), 3);
        Assert.Equal(1f, ForkFlight.DownSlope(ForkFlight.Clumsy), 3);
    }

    [DataFact]
    public void APoorFlierClimbsOnlyAsFastAsItMovesForwardButAGoodOneDoesNot()
    {
        (float, float) Altitude(int man)
        {
            using var s = new Sky(man, speed: 40);
            s.Want();
            float x = s.Pc.Position.X;
            s.Pass(4, moving: 0.4f);
            return (s.Pc.FlightAltitude, Math.Abs(s.Pc.Position.X - x));
        }
        Assert.InRange(Altitude(ForkFlight.Good).Item1, 3.5f, 4.6f);
        var (up, forward) = Altitude(ForkFlight.Poor);
        Assert.InRange(up, 1f, 4.2f);
        Assert.True(up <= 1.1f + 4 * 0.4f + forward + 0.5f, $"{up} up for {forward} forward");   // a metre of launch, then no more up than forward
    }

    [DataFact]
    public void AWindOnTheGroundChecksKnocksDownOrRollsAway()
    {
        using var s = new Sky();
        s.Pc.Size = 3;
        s.Pc.Area!.Are.SetDWord("Flags", 0u);
        s.World.Module.Locals.Ints[ForkWind.DirectionLocal] = 360;
        var wind = s.World.System<ForkWindSystem>();
        wind.Dice = new Ones();
        wind.SaveOverride = (_, _) => true;                              // the system itself always keeps its feet; the test calls the wind by hand
        bool Down() => s.Pc.Effects.Any(e => e.Type == CombatK.EffectKnockdown);
        float x = s.Pc.Position.X;
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 40;            // severe: a medium creature is only checked
        wind.BlowAbout(s.Pc, saved: true);
        s.Pass(2);
        Assert.Equal(x, s.Pc.Position.X, 1);
        wind.BlowAbout(s.Pc, saved: false);
        s.Pass(2);
        Assert.InRange(s.Pc.Position.X - x, 1.2f, 1.8f);                // back 5 feet
        Assert.False(Down());
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 60;            // a windstorm: knocked down
        wind.BlowAbout(s.Pc, saved: false);
        Assert.True(Down());
        s.Pass(7);
        Assert.False(Down());
        x = s.Pc.Position.X;
        s.World.Module.Locals.Ints[ForkWind.WindLocal] = 100;           // a hurricane: blown away
        wind.BlowAbout(s.Pc, saved: false);
        s.Pass(2);
        Assert.True(Down());
        Assert.InRange(s.Pc.Position.X - x, 2.5f, 3.3f);                // 1d4 x 10 feet, a one
        Assert.Equal(1, Nonlethal.Of(s.Pc));
    }

    [DataFact]
    public void WindSpoilsRangedAttacksFromAStrongWindOnAndNothingIndoors()
    {
        using var s = new Sky();
        var area = s.Pc.Area!;
        area.Are.SetDWord("Flags", 0u);
        foreach (var (mph, modifier) in new[] { (5, 0), (25, -2), (40, -4), (60, -20), (100, -20) })
        {
            s.World.Module.Locals.Ints[ForkWind.WindLocal] = mph;
            Assert.Equal(modifier, ForkWind.RangedModifier(s.World, s.Pc));
        }
        area.Are.SetDWord("Flags", 1u);
        Assert.Equal(0, ForkWind.RangedModifier(s.World, s.Pc));
    }

    Creature Funnel(Sky s, float metres)
    {
        var funnel = s.World.Creatures.FromBlueprint("nw_hen_gal_01")!;
        s.World.AddToArea(funnel, s.Pc.Area!, s.Pc.Position + new Vector3(metres, 0, 0), 0);
        funnel.Tag = ForkWindSystem.TornadoTag;
        return funnel;
    }

    [DataFact]
    public void ATornadoSucksInThoseThatFailTheSaveAndSparesThoseThatDont()
    {
        using var s = new Sky();
        var wind = s.World.System<ForkWindSystem>();
        wind.Dice = new Ones();
        Funnel(s, 20f);
        wind.SaveOverride = (_, _) => true;
        float x = s.Pc.Position.X;
        s.Pass(2);
        Assert.Equal(x, s.Pc.Position.X, 1);                            // it made the save
        wind.SaveOverride = (c, dc) => c != s.Pc;
        s.Pass(7);
        Assert.True(s.Pc.Position.X - x > 2f, $"it was sucked toward the funnel: {s.Pc.Position.X - x}");
    }

    [DataFact]
    public void ATornadoWhirlsAndThrowsOutWhatItTouches()
    {
        using var s = new Sky();
        var wind = s.World.System<ForkWindSystem>();
        wind.Dice = new Ones();
        HitPoints.Heal(s.World, s.Pc, 100);
        int before = HitPoints.Current(s.Pc);
        Funnel(s, 2f);
        s.Pass(1);
        Assert.Equal(90, s.Get(CreatureRules.FlyLocal));                // whirled nine metres up
        Assert.Equal(before - 6, HitPoints.Current(s.Pc));              // 6d6 a round, at one a die
        s.Pass(8);
        Assert.Equal(0, s.Get(CreatureRules.FlyLocal));
        Assert.Equal(0f, s.Pc.FlightAltitude);
        Assert.Equal(before - 6 - ForkFlight.FallDice(ForkWindSystem.WhirlHeight, false), HitPoints.Current(s.Pc));   // and falling from there
    }
}
