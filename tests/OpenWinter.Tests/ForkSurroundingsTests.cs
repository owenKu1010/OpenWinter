using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The time of day, sun, glare, wet clothes, frostbite, made food, creatures not of the party, and gravity.</summary>
public class ForkSurroundingsTests
{
    static (World W, Creature Pc, ForkWeatherSystem Weather) Start(ModuleTransitionTests.Fixture f, int hour = 13)
    {
        var (session, _) = f.Join("Traveller");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Race = 6;
        pc.BaseHitPoints = 1000;
        pc.MaxHitPoints = pc.CurrentHitPoints = 1000;
        pc.Abilities[NwRules.AbilityCon] = 10;
        CreatureRules.SyncHitPoints(w, pc);
        var area = pc.Area!;
        area.Are.SetDWord("Flags", 0);                                  // outdoors, with day and night
        area.Are.SetByte("DayNightCycle", 1);
        var env = AreaSettings.Of(w, area);
        (env.WindPower, env.WeatherOverride) = (0, 0);
        w.Clock.Set(hour, 0, 0, 0);
        pc.Mode = OpenWinter.Net.MovementMode.Walk;
        var weather = w.System<ForkWeatherSystem>();
        weather.Dice = _ => 1;
        return (w, pc, weather);
    }

    /// <summary>For the older tests: no wind, clear skies, heat that doesn't follow the hour, and a hat against the sun.</summary>
    internal static void Steady(World w, Creature pc)
    {
        var env = AreaSettings.Of(w, pc.Area!);
        (env.WindPower, env.WeatherOverride) = (0, 0);
        pc.Area!.Locals.Ints["OW_HEAT_STEADY"] = 1;
        pc.Equipment[EquipSlot.Head] = new Item();
    }

    static double Hours(World w, double hours) => hours * w.Clock.HourMs / 1000.0;

    static Item Worn(Creature c, int slot, string local, int value = 1)
    {
        var item = new Item();
        item.Locals.Ints[local] = value;
        c.Equipment[slot] = item;
        return item;
    }

    /// <summary>Sandstorm: hottest from noon to three, cooler before and after and at night; wind and hot mist a step hotter.</summary>
    [DataTheory]
    [InlineData(2, 13, 0, 0, 2)]
    [InlineData(2, 9, 0, 0, 1)]
    [InlineData(2, 6, 0, 0, 0)]       // dawn
    [InlineData(3, 0, 0, 0, 0)]       // night
    [InlineData(2, 13, 1, 0, 3)]
    [InlineData(2, 13, 0, 1, 3)]
    [InlineData(2, 13, 2, 1, 4)]
    [InlineData(130, 9, 0, 0, 1)]     // 110 degrees
    [InlineData(130, 13, 0, 0, 2)]
    public void HeatFollowsTheTimeOfDayAndWindAndMistMakeItWorse(int heat, int hour, int wind, int mist, int expected)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f, hour);
        var area = pc.Area!;
        (area.Locals.Ints["OW_HEAT"], area.Locals.Ints["OW_MIST"]) = (heat, mist);
        AreaSettings.Of(w, area).WindPower = wind;
        Assert.Equal(expected, weather.HeatBand(pc));
        area.Locals.Ints["OW_HEAT_STEADY"] = 1;
        Assert.Equal(Math.Min(5, (heat > 3 ? 2 : heat) + (wind > 0 ? 1 : 0) + mist), weather.HeatBand(pc));
    }

    [DataFact]
    public void SteamScaldsEveryRoundWithoutASave()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_STEAM"] = 1;
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, 3);
        Assert.Equal(hp, HitPoints.Current(pc));
        weather.Pass(pc, 3);
        Assert.Equal(hp - 1, HitPoints.Current(pc));
    }

    [DataFact]
    public void TheSunBurnsTheUncoveredAfterThreeHoursAndBadlyAfterSix()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f, 9);
        pc.Area!.Locals.Ints["OW_SUN"] = 1;
        int save = weather.SaveBonus(pc, cold: false);
        weather.Pass(pc, Hours(w, 2.9));
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, Hours(w, 0.2));
        Assert.Equal(1, Nonlethal.Of(pc));
        weather.Pass(pc, Hours(w, 3));
        Assert.Equal(3, Nonlethal.Of(pc));                              // 2d6 more
        Assert.Equal(save - 2, weather.SaveBonus(pc, cold: false));
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(save, weather.SaveBonus(pc, cold: false));        // till that damage heals

        w.Clock.Set(0, 0, 0, 0);
        weather.Pass(pc, 1);                                             // the hours begin again
        w.Clock.Set(9, 0, 0, 0);
        Worn(pc, EquipSlot.Head, "OW_NOTHING");
        weather.Pass(pc, Hours(w, 7));
        Assert.Equal(0, Nonlethal.Of(pc));
        pc.Equipment.Remove(EquipSlot.Head);
        pc.Locals.Ints["OW_DARK_SKIN"] = 1;
        weather.Pass(pc, Hours(w, 5));
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, Hours(w, 1.1));
        Assert.Equal(1, Nonlethal.Of(pc));
    }

    [DataFact]
    public void GlareDazzlesTheUnprotectedUntilTheirEyesRecover()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_GLARE"] = 1;
        Worn(pc, EquipSlot.Head, "OW_EYES");
        weather.Pass(pc, 1);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.GlareTag);
        pc.Equipment.Remove(EquipSlot.Head);
        weather.Pass(pc, 1);
        var attack = Assert.Single(pc.Effects, e => e.Tag == ForkWeatherSystem.GlareTag && e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ATTACK_DECREASE"]);
        Assert.Equal(1, attack.Ints[0]);
        Assert.Equal(3, pc.Effects.Count(e => e.Tag == ForkWeatherSystem.GlareTag));
        area.Locals.Ints.Remove("OW_GLARE");
        weather.Pass(pc, Hours(w, 0.9));                                  // 1d4 hours
        Assert.Contains(pc.Effects, e => e.Tag == ForkWeatherSystem.GlareTag);
        weather.Pass(pc, Hours(w, 0.2));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.GlareTag);

        pc.Locals.Ints["OW_LIGHT_SENSITIVE"] = 1;
        area.Locals.Ints["OW_GLARE"] = 1;
        weather.Pass(pc, 1);
        Assert.Equal(2, pc.Effects.First(e => e.Tag == ForkWeatherSystem.GlareTag && e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ATTACK_DECREASE"]).Ints[0]);
    }

    [DataFact]
    public void SnowGlareBlindsTravellersWhoFailTheHourlySave()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_GLARE"] = 2;
        pc.Mode = OpenWinter.Net.MovementMode.Stand;
        weather.Pass(pc, Hours(w, 2));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag);
        AreaSettings.Of(w, pc.Area).WeatherOverride = 2;                // snowing: no sun
        pc.Mode = OpenWinter.Net.MovementMode.Walk;
        weather.Pass(pc, Hours(w, 2));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag);
        AreaSettings.Of(w, pc.Area).WeatherOverride = 0;
        weather.Pass(pc, Hours(w, 0.9));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag);
        weather.Pass(pc, Hours(w, 0.2));
        var k = EffectConstants.Of(w);
        Assert.Contains(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag && e.Type == k["EFFECT_TYPE_MOVEMENT_SPEED_DECREASE"] && e.Ints[0] == 50);
        Assert.Contains(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag && e.Type == k["EFFECT_TYPE_SKILL_DECREASE"] && e.Ints[0] == SkillIds.Tumble && e.Ints[1] == 4);
        Assert.Contains(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag && e.Type == k["EFFECT_TYPE_MISS_CHANCE"] && e.Ints[0] == 20);
        Assert.True(ForkDeniedDex.Denied(w, pc));                       // blind: no Dexterity to AC
        pc.Area.Are.SetDWord("Flags", 1);                               // indoors: an hour
        weather.Pass(pc, Hours(w, 1.1));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.SnowBlindTag);
    }

    [DataFact]
    public void FrostbiteTakesDexterityUntilTreatedAndAFireBurns()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_COLD"] = 1;
        int dex = CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex);
        weather.Pass(pc, weather.Seconds(60));
        Assert.True(ForkWeatherSystem.Frostbitten(pc));
        Assert.Equal(dex - 4, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));   // frostbite and fatigued
        Assert.Equal(18, weather.FrostbiteDc(pc));                        // 15, 3 more in the cold
        Assert.Equal(18, weather.TreatmentDc(pc));
        area.Locals.Ints["OW_FIRE"] = 1;
        Assert.Equal(16, weather.FrostbiteDc(pc));
        int hp = HitPoints.Current(pc);
        weather.Treat(pc, 16);
        Assert.False(ForkWeatherSystem.Frostbitten(pc));
        Assert.Equal(hp - 1, HitPoints.Current(pc));                      // 1d4 fire
        Assert.Equal(0, ForkWeatherSystem.Hypothermia(pc));               // and the mild hypothermia with it
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        Assert.Equal(dex, CreatureRules.AbilityScore(w, pc, NwRules.AbilityDex));
        area.Locals.Ints["OW_WARM_WATER"] = 1;
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(13, weather.FrostbiteDc(pc));
    }

    [DataFact]
    public void WorseHypothermiaOutlastsTheDamageAndWetClothesAndBodyHeatCount()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_COLD"] = 1;
        weather.Pass(pc, weather.Seconds(60));
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(ForkWeatherSystem.Moderate, ForkWeatherSystem.Hypothermia(pc));
        area.Locals.Ints.Remove("OW_COLD");
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(ForkWeatherSystem.Moderate, ForkWeatherSystem.Hypothermia(pc));
        Assert.Equal(15, weather.HypothermiaDc(pc));
        pc.Locals.Ints["OW_WET"] = 1;
        weather.Pass(pc, 1);
        Assert.True(ForkWeatherSystem.Wet(pc));
        Assert.Equal(17, weather.HypothermiaDc(pc));
        var ally = new Creature { Master = pc.Id, Race = pc.Race };
        w.AddToArea(ally, area, pc.Position, 0, exact: true, enterEvent: false);
        Assert.Equal(16, weather.HypothermiaDc(pc));
        weather.Pass(pc, Hours(w, 0.9));
        Assert.True(ForkWeatherSystem.Wet(pc));
        area.Locals.Ints["OW_FIRE"] = 1;
        weather.Pass(pc, Hours(w, 0.02));                                 // a fire dries six times as fast
        Assert.False(ForkWeatherSystem.Wet(pc));
    }

    [DataFact]
    public void LargeCreaturesNeedThreeTimesAsMuch()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_DRY"] = 1;
        pc.Size = 4;
        var skin = new Item();
        skin.Locals.Ints["OW_WATER"] = 4;
        pc.Inventory.Add(skin);
        weather.Pass(pc, Hours(w, weather.DryLimit(pc) + 1));
        Assert.Equal(1, skin.Locals.Ints["OW_WATER"]);
        weather.Pass(pc, Hours(w, weather.DryLimit(pc) + 1));            // not enough left
        Assert.Equal(1, skin.Locals.Ints["OW_WATER"]);
        Assert.Equal(1, Nonlethal.Of(pc));
    }

    [DataFact]
    public void KnockedOutByHungerItLosesHitPointsWithoutACheck()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_BARREN"] = 1;
        weather.Pass(pc, Hours(w, 73));
        Assert.Equal(1, Nonlethal.Of(pc));
        weather.Dice = sides => sides == 20 ? 20 : 1;
        weather.Pass(pc, Hours(w, 24));
        Assert.Equal(1, Nonlethal.Of(pc));                                // the check made
        Nonlethal.Add(w, pc, HitPoints.Current(pc));
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, Hours(w, 24));
        Assert.Equal(hp - 1, HitPoints.Current(pc));
    }

    [DataFact]
    public void MadeFoodKeepsADayForTheBandAndCloseRangeLimitsWhoIsServed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_BARREN"] = 1;
        var ally = new Creature { Master = pc.Id, Race = pc.Race };
        w.AddToArea(ally, area, pc.Position + new System.Numerics.Vector3(9, 0, 0), 0, exact: true, enterEvent: false);
        ally.Abilities[NwRules.AbilityCon] = 10;
        foreach (var c in new[] { pc, ally }) weather.Pass(c, Hours(w, 20));
        pc.Locals.Ints["OW_CREATE_FOOD"] = 3;
        pc.Locals.Ints["OW_CREATE_LEVEL"] = 1;                            // 25 feet
        weather.Pass(pc, 1);
        Assert.True(pc.Locals.Floats["OW_HUNGER_HOURS"] < 1);
        Assert.True(ally.Locals.Floats["OW_HUNGER_HOURS"] > 19);
        Assert.Equal(4, pc.Locals.Ints["OW_MADE_FOOD"]);                  // two people's left
        weather.Pass(pc, Hours(w, 20));
        Assert.Equal(4, pc.Locals.Ints["OW_MADE_FOOD"]);                  // eaten only when needed
        weather.Pass(pc, Hours(w, 5));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_MADE_FOOD"));         // spoilt after a day
    }

    [DataFact]
    public void TheWeatherTouchesEveryCreatureWherePlayersAreButOnlyThePartyThirsts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        var wolf = new Creature { Race = pc.Race };
        w.AddToArea(wolf, area, pc.Position + new System.Numerics.Vector3(20, 0, 0), 0, exact: true, enterEvent: false);
        wolf.BaseHitPoints = wolf.MaxHitPoints = wolf.CurrentHitPoints = 100;
        wolf.Abilities[NwRules.AbilityCon] = 10;
        area.Locals.Ints["OW_COLD"] = 1;
        area.Locals.Ints["OW_DRY"] = 1;
        weather.Step((float)weather.Seconds(60));
        Assert.Equal(1, Nonlethal.Of(wolf));
        Assert.False(wolf.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
        Assert.True(pc.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
        area.Locals.Ints["OW_NATIVE"] = 1;                                // the land's own
        Assert.Equal(1, weather.Protection(wolf, cold: true));
        Assert.Equal(0, weather.Protection(pc, cold: true));
    }

    [DataFact]
    public void AltitudeSicknessHealsAPointADayNotByRest()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        int wis = CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis);
        area.Locals.Ints["OW_ALTITUDE"] = 2;
        weather.Pass(pc, weather.Seconds(360));
        Assert.Equal(wis - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        area.Locals.Ints.Remove("OW_ALTITUDE");
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(wis - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        weather.Pass(pc, Hours(w, 24));
        Assert.Equal(wis, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        Assert.False(pc.Locals.Ints.ContainsKey("OW_ALTITUDE_DAMAGE"));
    }

    [DataTheory]
    [InlineData("heavy", Gravity.Heavy, 2f, 0.5f, 10, true)]
    [InlineData("Light", Gravity.Light, 0.5f, 2f, 4, true)]
    [InlineData("none", Gravity.None, 0f, 1f, 0, false)]
    [InlineData("subjective", Gravity.Subjective, 1f, 1f, 6, false)]
    [InlineData("4", Gravity.Objective, 1f, 1f, 6, false)]
    [InlineData("normal", Gravity.Normal, 1f, 1f, 6, false)]
    [InlineData("sideways", Gravity.Normal, 1f, 1f, 6, false)]
    public void GravityChangesAttacksSkillsWeightRangeAndFalling(string plane, Gravity gravity, float weight, float range, int die, bool penalised)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Start(f);
        var system = w.System<ForkGravitySystem>();
        pc.Area!.Locals.Strings["OW_PLANE_GRAVITY"] = plane;              // the planes system's word
        system.Update(pc);
        Assert.Equal((weight, range, die), (ForkGravity.WeightFactor(w, pc), ForkGravity.RangeFactor(w, pc), ForkGravity.FallDie(w, pc)));
        var k = EffectConstants.Of(w);
        Assert.Equal(penalised, pc.Effects.Any(e => e.Tag == ForkGravity.Tag && e.Type == k["EFFECT_TYPE_ATTACK_DECREASE"] && e.Ints[0] == 2));
        Assert.Equal(penalised, pc.Effects.Any(e => e.Tag == ForkGravity.Tag && e.Ints[0] == SkillIds.Tumble && e.Ints[1] == 2));
        Assert.Equal(gravity, ForkGravity.Of(w, pc));
        Assert.Equal(gravity is Gravity.None or Gravity.Subjective, ForkTerrain.Unhampered(w, pc));
        pc.Area.Locals.Ints["OW_GRAVITY"] = 1;                             // the area's own over the plane's
        system.Update(pc);
        Assert.Equal(Gravity.Heavy, ForkGravity.Of(w, pc));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        system.Update(pc);
        Assert.Equal(Gravity.Normal, ForkGravity.Of(w, pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkGravity.Tag);
    }

    [DataFact]
    public void GravityChangesAClimbsDcWithoutAClimbSkillAndTheFallsDie()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Start(f);
        pc.MaxHitPoints = pc.CurrentHitPoints = 100;
        bool skill = w.System<SkillSystem>().Added("Climb") >= 0;
        Assert.Equal(0, ForkClimb.GravityDc(w, pc));
        pc.Area!.Locals.Ints["OW_GRAVITY"] = 1;                             // heavy
        Assert.Equal(skill ? 0 : 2, ForkClimb.GravityDc(w, pc));            // the skill carries the -2 itself
        ForkClimb.Fall(w, pc);                                             // on the ground: one die, a d10
        Assert.InRange(pc.CurrentHitPoints, 90, 99);
        pc.Area.Locals.Ints["OW_GRAVITY"] = 2;                             // light
        Assert.Equal(skill ? 0 : -2, ForkClimb.GravityDc(w, pc));
        pc.Area.Locals.Ints["OW_GRAVITY"] = 3;                             // none: it lets go and floats
        int hp = pc.CurrentHitPoints;
        ForkClimb.Fall(w, pc);
        Assert.Equal(hp, pc.CurrentHitPoints);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkClimb.GravityDc(w, pc));
    }

    sealed class HeavyPlanes : IPlaneRules, IWorldSystem
    {
        public void Step(float dt) { }
        public string Of(OpenWinter.Game.Areas.Area area) => "acheron";
        public string HomeOf(Creature c) => ForkPlaneRules.Material;
        public void SetHome(Creature c, string plane) { }
        public bool IsExtraplanar(Creature c) => true;
        public int? Trait(string plane, int trait) => plane == "acheron" && trait == ForkGravity.PlaneTrait ? (int)Gravity.Heavy : null;
        public IReadOnlyList<GameObject> Entries(string plane) => [];
        public int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius) => ForkPlaneRules.NoSuchPlane;
        public IReadOnlyList<PlaneDestination> Destinations(Creature c) => [];
    }

    [DataFact]
    public void WithoutAMarkTheGravityIsThePlanesTrait()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Start(f);
        Assert.Equal(Gravity.Normal, ForkGravity.Of(w, pc));                // no planes system: normal
        w.Systems.RemoveAll(x => x is IPlaneRules);                         // the real one (ForkPlaneSystem) is made with the world
        w.Systems.Add(new HeavyPlanes());
        Assert.Equal(Gravity.Heavy, ForkGravity.Of(w, pc));                 // the plane's gravity trait
        pc.Area!.Locals.Strings["OW_PLANE_GRAVITY"] = "light";              // the area's word over the plane's trait
        Assert.Equal(Gravity.Light, ForkGravity.Of(w, pc));
        pc.Area.Locals.Ints["OW_GRAVITY"] = 3;                             // and the mark over both
        Assert.Equal(Gravity.None, ForkGravity.Of(w, pc));
    }

    [DataFact]
    public void ChangingDownInSubjectiveGravityGetsHarderEachRound()
    {
        Assert.Equal((16, 22, 28), (ForkGravity.ChangeDown(0), ForkGravity.ChangeDown(1), ForkGravity.ChangeDown(2)));
        Assert.Equal((150, 300), (ForkGravity.SubjectiveFall(true), ForkGravity.SubjectiveFall(false)));
    }

    [Theory]
    [InlineData(2, null, 1)]
    [InlineData(1, null, 0)]
    [InlineData(2, 0, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(2, 8, 1)]
    [InlineData(2, 9, 0)]
    [InlineData(1, 7, 1)]
    [InlineData(1, 8, 0)]
    public void RestingAnHourEasesExhaustionAndEightEndFatigue(int level, int? hours, int after) =>
        Assert.Equal(after, ForkFatigue.Rested(level, hours));

    [DataFact]
    public void TheEnginesRestLengthDecidesWhatARestTakesOff()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        ForkFatigue.Exhaust(w, pc);
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 1;
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 4;
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        w.Module.Locals.Ints[ForkRestTime.HoursVariable] = 8;
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
    }

    [DataFact]
    public void WarforgedNeitherTireNorEatNorDrinkAndElementalsAndOutsidersNeitherEatNorDrink()
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new OpenWinter.Game.Persistence.MemorySource("races");
        source.Set(OpenWinter.Aurora.Resources.ResKey.Of("racialtypes", OpenWinter.Aurora.Resources.ResType.TwoDA),
            System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n Label\n0 Dwarf\n1 WarforgedScout\n2 Warforged\n"));
        rm.AddFirst(source);
        var w = new World(rm);
        var weather = w.System<ForkWeatherSystem>();
        var dwarf = new Creature { Race = 0 };
        var scout = new Creature { Race = 1 };
        var forged = new Creature { Race = 2 };
        Assert.False(ForkFatigue.LivingConstruct(w, dwarf));
        Assert.True(ForkFatigue.LivingConstruct(w, scout) && ForkFatigue.LivingConstruct(w, forged));
        Assert.True(weather.NeedsFood(dwarf) && weather.NeedsWater(dwarf));
        Assert.False(weather.NeedsFood(forged) || weather.NeedsWater(forged));
        ForkFatigue.Tire(w, dwarf);
        ForkFatigue.Tire(w, forged);
        ForkFatigue.Exhaust(w, scout);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, dwarf));
        Assert.Equal(0, ForkFatigue.Level(w, forged));
        Assert.Equal(0, ForkFatigue.Level(w, scout));
        Assert.False(ForkFatigue.Immune(forged));                                    // heat and cold still reach them

        var elemental = new Creature { Race = 16 };
        var outsider = new Creature { Race = 20 };
        Assert.False(weather.NeedsFood(elemental) || weather.NeedsFood(outsider) || weather.NeedsWater(elemental) || weather.NeedsWater(outsider));
        var sprite = new Creature { Race = 0 };                                     // a race that is no stock row, but of a type that needn't eat
        sprite.Locals.Strings["OW_TYPE"] = "Elemental";
        var statue = new Creature { Race = 0 };
        statue.Locals.Strings["OW_TYPE"] = "Construct";
        var ghoul = new Creature { Race = 0 };
        ghoul.Locals.Strings["OW_TYPE"] = "Undead";
        Assert.False(weather.NeedsFood(sprite) || weather.NeedsWater(statue) || weather.NeedsFood(ghoul));
        var giant = new Creature { Race = 0 };
        giant.Locals.Strings["OW_TYPE"] = "Giant";
        Assert.True(weather.NeedsFood(giant));
    }

    [DataFact]
    public void TheEnvironmentSubRuleLeavesOutTerrainGravityAndWeatherButNotThirst()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        (area.Locals.Ints[ForkTerrain.DifficultLocal], area.Locals.Ints[ForkGravity.GravityLocal]) = (1, 1);
        (area.Locals.Ints["OW_COLD"], area.Locals.Ints[ForkWeatherSystem.DryAreaLocal]) = (1, 1);
        w.PnpOffChoice = 1 << (int)PnpRule.Environment;
        Assert.False(w.Pnp(PnpRule.Environment));
        Assert.True(w.Pnp(PnpRule.Survival));
        Assert.Equal(0, ForkTerrain.Difficulty(w, pc, pc.Position));
        Assert.Equal(Gravity.Normal, ForkGravity.Of(w, pc));
        weather.Pass(pc, weather.Seconds(60));
        Assert.False(ForkWeatherSystem.Frostbitten(pc));
        Assert.Equal(0, ForkWeatherSystem.Hypothermia(pc));
        Assert.True(pc.Locals.Floats.ContainsKey(ForkWeatherSystem.DryLocal));      // the thirst still counts
        ForkFatigue.Tire(w, pc);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));

        w.PnpOffChoice = 0;
        Assert.Equal(1, ForkTerrain.Difficulty(w, pc, pc.Position));
        Assert.Equal(Gravity.Heavy, ForkGravity.Of(w, pc));
        weather.Pass(pc, weather.Seconds(60));
        Assert.True(ForkWeatherSystem.Frostbitten(pc));
    }

    [DataFact]
    public void TheSurvivalSubRuleLeavesOutHungerThirstAndFatigueButNotTheCold()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        (area.Locals.Ints["OW_COLD"], area.Locals.Ints[ForkWeatherSystem.DryAreaLocal]) = (1, 1);
        ForkFatigue.Tire(w, pc);
        w.PnpOffChoice = 1 << (int)PnpRule.Survival;
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));                                   // what was there is gone
        ForkFatigue.Tire(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        weather.Pass(pc, weather.Seconds(60));
        Assert.False(pc.Locals.Floats.ContainsKey(ForkWeatherSystem.DryLocal));
        Assert.True(ForkWeatherSystem.Frostbitten(pc));                              // the cold still bites

        w.PnpOffChoice = 0;
        ForkFatigue.Tire(w, pc);
        Assert.True(ForkFatigue.Level(w, pc) >= ForkFatigue.Fatigued);
        weather.Pass(pc, weather.Seconds(60));
        Assert.True(pc.Locals.Floats.ContainsKey(ForkWeatherSystem.DryLocal));
    }

    [DataFact]
    public void TheClassicRulesLeaveOutBothSubRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Start(f);
        pc.Area!.Locals.Ints[ForkTerrain.DifficultLocal] = 1;
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(w.Pnp(PnpRule.Environment) || w.Pnp(PnpRule.Survival));
        Assert.Equal(0, ForkTerrain.Difficulty(w, pc, pc.Position));
        ForkFatigue.Tire(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
    }
}
