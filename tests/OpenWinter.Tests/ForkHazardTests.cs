using System.Text;
using System.Text.RegularExpressions;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Metal armour, resistances, dust, altitude, thirst and Survival shared, in marked surroundings.</summary>
public class ForkHazardTests
{
    static (World W, Creature Pc, ForkWeatherSystem Weather) Start(ModuleTransitionTests.Fixture f)
    {
        var (session, _) = f.Join("Traveller");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Race = 6;
        pc.BaseHitPoints = 1000;
        pc.MaxHitPoints = pc.CurrentHitPoints = 1000;
        pc.Abilities[NwRules.AbilityCon] = 10;
        CreatureRules.SyncHitPoints(w, pc);
        ForkSurroundingsTests.Steady(w, pc);
        var weather = w.System<ForkWeatherSystem>();
        weather.Dice = _ => 1;
        return (w, pc, weather);
    }

    static Item Worn(Creature c, int slot, string local, int value = 1)
    {
        var item = new Item();
        item.Locals.Ints[local] = value;
        c.Equipment[slot] = item;
        return item;
    }

    static void Resist(World w, Creature c, string type, params int[] ints)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id };
        for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
    }

    [DataFact]
    public void MetalArmourFreezesInExtremeColdAsByChillMetal()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_COLD"] = 3;
        Assert.False(weather.WearsMetal(pc));
        var mail = Worn(pc, EquipSlot.Chest, "OW_METAL");
        Assert.True(weather.WearsMetal(pc));
        int hp = HitPoints.Current(pc);
        var lost = new List<int>();
        for (int i = 0; i < 7; i++)
        {
            int before = HitPoints.Current(pc);
            weather.Pass(pc, 6);
            lost.Add(before - HitPoints.Current(pc));
        }
        Assert.Equal([0, 1, 2, 2, 2, 1, 0], lost);
        mail.Locals.Ints["OW_METAL"] = -1;
        int now = HitPoints.Current(pc);
        weather.Pass(pc, 6);
        weather.Pass(pc, 6);
        Assert.Equal(now, HitPoints.Current(pc));

        mail.Locals.Ints["OW_METAL"] = 1;                                // not in merely severe cold
        pc.Area.Locals.Ints["OW_COLD"] = 2;
        for (int i = 0; i < 5; i++) weather.Pass(pc, 6);
        Assert.Equal(now, HitPoints.Current(pc));
    }

    [DataFact]
    public void ResistanceAndImmunityCountAgainstAllOfIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_COLD"] = 2;
        Resist(w, pc, "DAMAGE_RESISTANCE", 32, 2);
        weather.Dice = sides => sides == 20 ? 1 : sides;                 // the save fails, the damage is the most it can be
        weather.Pass(pc, weather.Seconds(10));
        Assert.Equal(4, Nonlethal.Of(pc));                               // 6 less 2
        Nonlethal.Clear(w, pc);
        pc.Area.Locals.Ints.Remove("OW_COLD");
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));

        Resist(w, pc, "DAMAGE_IMMUNITY_INCREASE", 32, 100);
        pc.Area.Locals.Ints["OW_COLD"] = 3;
        int hp = HitPoints.Current(pc), saves = 0;
        weather.Dice = sides => { if (sides == 20) saves++; return 1; };
        for (int i = 0; i < 5; i++) weather.Pass(pc, weather.Seconds(10));
        Assert.Equal((0, hp, 0), (Nonlethal.Of(pc), HitPoints.Current(pc), saves));
        pc.Area.Locals.Ints.Remove("OW_COLD");
        pc.Area.Locals.Ints["OW_HEAT"] = 2;                              // fire is another matter
        weather.Pass(pc, weather.Seconds(10));
        Assert.Equal(1, Nonlethal.Of(pc));
    }

    [DataFact]
    public void SmokeMakesYouChokeAndTwoBadRoundsInARowHurt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_SMOKE"] = 1;
        weather.Dice = _ => 20;                                          // holds on
        for (int i = 0; i < 3; i++) weather.Pass(pc, 6);
        Assert.Equal(0, Nonlethal.Of(pc));
        Assert.DoesNotContain(pc.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_STUNNED"]);
        weather.Dice = _ => 1;                                           // chokes
        weather.Pass(pc, 6);
        Assert.Equal(0, Nonlethal.Of(pc));                               // the first round only costs the round
        Assert.Contains(pc.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_STUNNED"]);
        weather.Pass(pc, 6);
        Assert.Equal(1, Nonlethal.Of(pc));                               // the second in a row hurts (d6 rolled as 1)
        area.Locals.Ints.Remove("OW_SMOKE");
        weather.Pass(pc, 6);
        weather.Pass(pc, 6);
        Assert.Equal(1, Nonlethal.Of(pc));
    }

    [DataFact]
    public void QuicksandPullsDownWhoMissTheSwimCheckByFive()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_QUICKSAND"] = 1;
        weather.Dice = _ => 20;                                          // swims clear
        for (int i = 0; i < 3; i++) weather.Pass(pc, 6);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NO_AIR_UNTIL"));
        weather.Dice = _ => 1;
        int bonus = CreatureRules.SwimBonus(w, pc);
        weather.Pass(pc, 6);
        Assert.Equal(CreatureRules.SwimOutcome(1, bonus, 10) == 2, pc.Locals.Ints.GetValueOrDefault("OW_NO_AIR_UNTIL") > 0);
        pc.Locals.Ints.Remove("OW_NO_AIR_UNTIL");
        pc.Area.Locals.Ints.Remove("OW_QUICKSAND");
        weather.Pass(pc, 6);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_NO_AIR_UNTIL"));
    }

    [DataFact]
    public void MarkedLavaBurnsOnceAndNotThoseFloatingAboveIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        weather.Dice = _ => 3;
        var lava = w.System<ForkLava>();
        lava.Dice = _ => 1;
        pc.MaxHitPoints = pc.CurrentHitPoints = 500;
        pc.Area!.Locals.Ints["OW_LAVA"] = 1;
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, 6);
        Assert.Equal(hp, HitPoints.Current(pc));                          // the weather leaves lava to ForkLava
        Assert.Equal(2, lava.Tick(pc));
        pc.Locals.Ints.Remove(ForkLava.AfterLocal);
        pc.Area.Locals.Ints["OW_GRAVITY"] = 3;                             // no gravity: it floats above
        Assert.Equal(0, lava.Tick(pc));
        ForkLava.Touch(pc, 1);                                            // a script's word counts all the same
        Assert.Equal(2, lava.Tick(pc));
    }

    [DataFact]
    public void SleepingInMediumOrHeavyArmourLeavesYouFatigued()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, _) = Start(f);
        var source = new MemorySource("armour kinds");
        source.Set(ResKey.Of(ForkArmor.Table, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n   Label Name AC MaxDex CheckPenalty SpellFailure Weight Cost Kind Part\n0 shirt Shirt 4 4 -2 20 250 100 light ****\n1 scale Scale 4 3 -4 25 300 50 medium ****\n"));
        w.Resources.AddFirst(source);
        Item Armour(string kind) => new() { BaseItem = 16, Template = new GffStruct(0).SetString(ForkArmor.KindField, kind) };
        pc.Equipment[EquipSlot.Chest] = Armour("shirt");
        ForkFatigue.SleptInArmour(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));                       // light armour lets you sleep
        pc.Equipment[EquipSlot.Chest] = Armour("scale");
        ForkFatigue.SleptInArmour(w, pc);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        ForkFatigue.Cure(w, pc);
        ForkFatigue.SleptInArmour(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));                       // the classic rules leave it
    }

    [DataFact]
    public void AForcedMarchCostsAConstitutionCheckForEachHourPastEight()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        double hour = w.Clock.HourMs / 1000.0;
        weather.Dice = _ => 1;                                           // fails every check; a d6 of 1
        pc.Locals.Ints["OW_WALKED_SECONDS"] = (int)(8 * hour);
        weather.Pass(pc, 1);
        Assert.Equal(0, Nonlethal.Of(pc));                               // eight hours are free
        pc.Locals.Ints["OW_WALKED_SECONDS"] = (int)(10.5 * hour);
        weather.Pass(pc, 1);
        Assert.Equal(2, Nonlethal.Of(pc));                               // two more hours, two checks
        weather.Pass(pc, 1);
        Assert.Equal(2, Nonlethal.Of(pc));                               // not again for the same hours
        pc.Locals.Ints.Remove("OW_WALKED_SECONDS");                      // rested
        weather.Pass(pc, 1);
        pc.Locals.Ints["OW_WALKED_SECONDS"] = (int)(9.5 * hour);
        weather.Pass(pc, 1);
        Assert.Equal(3, Nonlethal.Of(pc));                               // a new day starts its count over
    }

    [DataFact]
    public void DustChokesWhenTheBreathIsOutAndAScarfHelps()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Assert.Equal(20, weather.BreathInDust(pc));
        Worn(pc, EquipSlot.Head, "OW_SCARF");
        Assert.Equal(100, weather.BreathInDust(pc));
        pc.Equipment.Remove(EquipSlot.Head);

        var area = pc.Area!;
        area.Locals.Ints["OW_DUST"] = 1;
        int hp = HitPoints.Current(pc);
        for (int i = 0; i < 20; i++) weather.Pass(pc, 6);
        Assert.Equal((20, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        area.Locals.Ints.Remove("OW_DUST");                              // out of it for a moment: a new breath
        weather.Pass(pc, 1);
        area.Locals.Ints["OW_DUST"] = 1;
        for (int i = 0; i < 20; i++) weather.Pass(pc, 6);
        Assert.Equal(hp, HitPoints.Current(pc));
        weather.Dice = _ => 20;                                          // holds on
        weather.Pass(pc, 6);
        Assert.Equal(hp, HitPoints.Current(pc));
        weather.Dice = _ => 1;
        weather.Pass(pc, 6);
        Assert.Equal(0, HitPoints.Current(pc));
    }

    [DataFact]
    public void ThinAirFatiguesUntilTheDescentAndHighPeaksSicken()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_ALTITUDE"] = 1;
        pc.Locals.Ints["OW_ACCLIMATED"] = 1;
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        pc.Locals.Ints.Remove("OW_ACCLIMATED");
        for (int i = 0; i < 3; i++) weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));    // the same air, not a second fatigue
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));    // rest doesn't help up here
        area.Locals.Ints.Remove("OW_ALTITUDE");
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));

        int wis = CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis);
        area.Locals.Ints["OW_ALTITUDE"] = 2;
        weather.Pass(pc, weather.Seconds(360));
        Assert.Equal(wis - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        area.Locals.Ints.Remove("OW_ALTITUDE");
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(wis - 1, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));   // ability damage: rest doesn't take it away
        weather.Pass(pc, weather.Seconds(24 * 60));
        Assert.Equal(wis, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));       // a point a day
    }

    static double Hours(World w, double hours) => hours * w.Clock.HourMs / 1000.0;

    [DataFact]
    public void ThirstHurtsAfterADayAndWaterEndsIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_DRY"] = 1;
        Assert.Equal(34, weather.DryLimit(pc));
        weather.Pass(pc, Hours(w, 34));
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal((1, ForkFatigue.Fatigued), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(1, Nonlethal.Of(pc));                               // nothing heals it but water

        var skin = new Item();
        skin.Locals.Ints["OW_WATER"] = 1;
        skin.Locals.Ints["OW_WATER_MAX"] = 3;
        pc.Inventory.Add(skin);
        weather.Pass(pc, 1);
        Assert.Equal(0, skin.Locals.Ints["OW_WATER"]);
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal((1, true), (Nonlethal.Of(pc), ForkWeatherSystem.Dehydrated(pc)));   // dehydrated: water alone doesn't do it
        var spells = w.System<OpenWinter.Game.Spells.SpellSystem>();
        var table = w.Resources.TwoDA("spells");
        int heal = Enumerable.Range(0, table.RowCount).First(r => table.Get(r, "Label") == "Heal");
        spells.Landed(pc, pc.Id, heal + 1, false);                       // some other spell: nothing
        Assert.False(pc.Locals.Ints.ContainsKey("OW_REHYDRATE"));
        spells.Landed(pc, pc.Id, heal, false);                           // the heal spell rehydrates
        Assert.Equal(1, pc.Locals.Ints["OW_REHYDRATE"]);
        weather.Pass(pc, 1);
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal((0, 0), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));

        area.Locals.Ints["OW_HEAT"] = 1;                                 // sooner in the heat
        Assert.Equal((22, 16, 13, 10, 5), (weather.DryLimit(pc, 1), weather.DryLimit(pc, 2), weather.DryLimit(pc, 3), weather.DryLimit(pc, 4), weather.DryLimit(pc, 5)));
        pc.Locals.Ints["OW_DRINK"] = 1;
        weather.Pass(pc, 1);
        Resist(w, pc, "DAMAGE_IMMUNITY_INCREASE", 256, 100);             // (the heat itself is not the matter)
        weather.Pass(pc, Hours(w, 21.9));                               // not yet
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(1, Nonlethal.Of(pc));
        area.Locals.Ints.Clear();
        weather.Pass(pc, 1);
        Assert.Equal(3, skin.Locals.Ints["OW_WATER"]);                   // filled where there is water
        Assert.False(pc.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
    }

    [DataFact]
    public void DehydrationTakesADayOfCareWithWater()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_DRY"] = 1;
        weather.Pass(pc, Hours(w, 34));
        weather.Pass(pc, weather.Seconds(60));
        Assert.True(ForkWeatherSystem.Dehydrated(pc));
        Assert.Equal(15, weather.TreatmentDc(pc));
        weather.Treat(pc, 14);
        Assert.Equal(15, weather.TreatmentDc(pc));
        area.Locals.Ints.Remove("OW_DRY");                                // where there is water
        pc.CurrentHitPoints = HitPoints.Maximum(pc);
        pc.Skills[SkillIds.Heal] = 100;
        Assert.True(w.System<SkillSystem>().Heal(pc, pc, null));
        Assert.Equal(0, weather.TreatmentDc(pc));                         // being treated
        weather.Pass(pc, Hours(w, 23.9));
        Assert.True(ForkWeatherSystem.Dehydrated(pc));
        weather.Pass(pc, Hours(w, 0.2));
        Assert.False(ForkWeatherSystem.Dehydrated(pc));
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal((0, 0), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));
    }

    [DataFact]
    public void HitPointsLostToThirstDontComeBackUntilTreated()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int max = HitPoints.Maximum(pc);
        pc.Locals.Ints["OW_THIRST_NL"] = 1;                              // dehydrated, and thirst has cost 3 hit points
        pc.Locals.Ints["OW_THIRST_HP"] = 3;
        pc.CurrentHitPoints = max - 3;
        HitPoints.Heal(w, pc, 100);                                      // not even magic
        weather.Pass(pc, 1);
        Assert.Equal(max - 3, pc.CurrentHitPoints);
        Assert.Equal(20, weather.TreatmentDc(pc));
        pc.Locals.Ints["OW_REHYDRATE"] = 1;
        weather.Pass(pc, 1);
        HitPoints.Heal(w, pc, 100);
        weather.Pass(pc, 1);
        Assert.Equal((max, false), (pc.CurrentHitPoints, ForkWeatherSystem.Dehydrated(pc)));
    }

    [DataFact]
    public void HeatThatCostsTheDehydratedHitPointsMakesItHarderToTreat()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_DRY"] = 1;
        weather.Pass(pc, Hours(w, 34));
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(15, weather.TreatmentDc(pc));
        area.Locals.Ints["OW_HEAT"] = 1;
        pc.Locals.Ints["OW_DRINK"] = 1;
        weather.Pass(pc, weather.Seconds(60) + 1);
        Assert.Equal(20, weather.TreatmentDc(pc));
        area.Locals.Ints.Clear();
        weather.Treat(pc, 20);
        weather.Pass(pc, Hours(w, 47.9));
        Assert.True(ForkWeatherSystem.Dehydrated(pc));
        weather.Pass(pc, Hours(w, 0.2));
        Assert.False(ForkWeatherSystem.Dehydrated(pc));
    }

    [DataFact]
    public void GearAndShelterProtectAgainstHeat()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Assert.Equal(0, weather.Protection(pc, cold: false));
        Worn(pc, EquipSlot.Chest, "OW_COOL", 2);
        Worn(pc, EquipSlot.Cloak, "OW_COOL");
        Assert.Equal((3, 0), (weather.Protection(pc, cold: false), weather.Protection(pc, cold: true)));
        pc.Area!.Locals.Ints["OW_SHADE"] = 1;
        pc.Mode = OpenWinter.Net.MovementMode.Stand;
        Assert.Equal(6, weather.Protection(pc, cold: false));
        pc.Mode = OpenWinter.Net.MovementMode.Walk;
        Assert.Equal(3, weather.Protection(pc, cold: false));
    }

    [DataFact]
    public void HeatTakesMoreWaterAndTheDryLoseHitPointsToIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_DRY"] = 1;
        area.Locals.Ints["OW_HEAT"] = 1;
        pc.Locals.Ints["OW_HEAT_SAVE"] = 100;
        weather.Dice = sides => sides == 20 ? 2 : 1;                     // saves against the heat, fails Constitution checks
        var skin = new Item();
        skin.Locals.Ints["OW_WATER"] = 2;
        pc.Inventory.Add(skin);
        weather.Pass(pc, Hours(w, 22.5));
        Assert.Equal(1, skin.Locals.Ints["OW_WATER"]);
        Assert.Equal(11.5, pc.Locals.Floats["OW_DRY_HOURS"], 2);         // half of what it needs
        weather.Pass(pc, Hours(w, 11));
        Assert.Equal((0, 0), (skin.Locals.Ints["OW_WATER"], Nonlethal.Of(pc)));
        weather.Pass(pc, Hours(w, 11));
        Assert.Equal(1, Nonlethal.Of(pc));

        int hp = HitPoints.Current(pc);
        weather.Dice = _ => 1;                                           // dehydrated: what heat does is lethal
        pc.Locals.Ints["OW_DRY_DAYS"] = 9;                               // (and no thirst meanwhile)
        pc.Locals.Ints.Remove("OW_HEAT_SAVE");
        area.Locals.Ints["OW_HEAT"] = 2;
        weather.Pass(pc, 0.1);
        Nonlethal.Add(w, pc, 1);
        pc.Locals.Ints["OW_THIRST_NL"] = 1;
        weather.Pass(pc, weather.Seconds(10));
        Assert.Equal(hp - 1, HitPoints.Current(pc));

        pc.Locals.Ints.Remove("OW_DRY_DAYS");                            // knocked out by thirst
        area.Locals.Ints.Remove("OW_HEAT");
        pc.Locals.Floats["OW_DRY_HOURS"] = 99;
        pc.Locals.Ints["OW_THIRST_NL"] = hp + 10;
        Nonlethal.Add(w, pc, hp + 10);
        int total = Nonlethal.Of(pc);
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal((total, hp - 2), (Nonlethal.Of(pc), HitPoints.Current(pc)));
    }

    [DataTheory]
    [InlineData(3, 1, 1)]                                                // in 10 minutes
    [InlineData(180, 1, 1)]
    [InlineData(181, 1, 1)]                                              // in a round, the 1d4 without a save
    [InlineData(211, 0, 3)]
    public void ExtremeHeatHurtsEveryTenMinutesAndWorseEveryRound(int mark, int worn, int lost)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_HEAT"] = mark;
        if (mark > 180) pc.Locals.Ints["OW_HEAT_SAVE"] = 100;
        double time = mark > 180 ? 6 : weather.Seconds(10);
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, time - 1);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        weather.Pass(pc, 1);
        Assert.Equal((worn, hp - lost), (Nonlethal.Of(pc), HitPoints.Current(pc)));
    }

    [DataFact]
    public void HungerHurtsAfterThreeDaysOnceADayAndFoodEndsIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_BARREN"] = 1;
        weather.Pass(pc, Hours(w, 72));
        weather.Pass(pc, Hours(w, 23));
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, Hours(w, 1));
        Assert.Equal((1, ForkFatigue.Fatigued), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(1, Nonlethal.Of(pc));
        pc.Locals.Ints["OW_DRINK"] = 1;                                  // water is not what it lacks
        weather.Pass(pc, 1);
        Assert.True(pc.Locals.Floats["OW_HUNGER_HOURS"] > 72);
        var bread = new Item();
        bread.Locals.Ints["OW_FOOD"] = 1;
        pc.Inventory.Add(bread);
        weather.Pass(pc, 1);
        Assert.Equal(0, bread.Locals.Ints["OW_FOOD"]);
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal((0, 0), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));
        weather.Pass(pc, Hours(w, 71));
        pc.Locals.Ints["OW_EAT"] = 1;
        weather.Pass(pc, 1);
        Assert.True(pc.Locals.Floats["OW_HUNGER_HOURS"] < 1);
    }

    [DataFact]
    public void SmallCreaturesNeedHalfAsMuch()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_DRY"] = 1;
        pc.Size = 2;
        var skin = new Item();
        skin.Locals.Ints["OW_WATER"] = 1;
        pc.Inventory.Add(skin);
        for (int i = 0; i < 2; i++)
        {
            weather.Pass(pc, Hours(w, weather.DryLimit(pc) + 1));
            Assert.Equal(0, skin.Locals.Ints["OW_WATER"]);
            Assert.Equal(i == 0, skin.Locals.Ints.ContainsKey("OW_WATER_HALF"));
            Assert.False(pc.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
        }
        weather.Pass(pc, Hours(w, weather.DryLimit(pc) + 1));            // nothing left
        Assert.Equal(1, Nonlethal.Of(pc));
    }

    [DataFact]
    public void CreatedWaterAndFoodGoRoundTheBandAndFillTheSkins()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_DRY"] = area.Locals.Ints["OW_BARREN"] = 1;
        var ally = new Creature { Master = pc.Id, Race = pc.Race };
        w.AddToArea(ally, area, pc.Position, 0, exact: true, enterEvent: false);
        ally.Abilities[NwRules.AbilityCon] = 10;
        var skin = new Item();
        skin.Locals.Ints["OW_WATER_MAX"] = 3;
        pc.Inventory.Add(skin);
        void Wait()
        {
            foreach (var c in new[] { pc, ally }) weather.Pass(c, Hours(w, 20));
        }

        Wait();
        pc.Locals.Ints["OW_CREATE_WATER"] = 1;                           // enough for the caster only
        weather.Pass(pc, 1);
        Assert.True(pc.Locals.Floats["OW_DRY_HOURS"] < 1 && ally.Locals.Floats["OW_DRY_HOURS"] > 19);
        Assert.True(pc.Locals.Floats["OW_HUNGER_HOURS"] > 19);
        pc.Locals.Ints["OW_CREATE_WATER"] = 4;                           // both, and two in the skin
        weather.Pass(pc, 1);
        Assert.False(ally.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
        Assert.Equal(2, skin.Locals.Ints["OW_WATER"]);
        Wait();
        pc.Locals.Ints["OW_CREATE_FOOD"] = 2;
        weather.Pass(pc, 1);
        Assert.False(ally.Locals.Floats.ContainsKey("OW_DRY_HOURS") || ally.Locals.Floats.ContainsKey("OW_HUNGER_HOURS"));
        Assert.True(pc.Locals.Floats["OW_HUNGER_HOURS"] < 1);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_CREATE_FOOD") || pc.Locals.Ints.ContainsKey("OW_CREATE_WATER"));
    }

    /// <summary>Changes a row of one of the module's tables.</summary>
    static void Table(World w, string name, int row, params (string Column, string Value)[] cells)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read(name, ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(1, l => l.Trim().Length > 0);
        static List<string> Cells(string line) => Regex.Matches(line, "\"[^\"]*\"|\\S+").Select(m => m.Value).ToList();
        var columns = Cells(lines[header]);
        var missing = cells.Select(x => x.Column).Where(x => !columns.Contains(x)).ToList();
        var rows = lines.Skip(header + 1).Where(l => l.Trim().Length > 0).Select(l => Cells(l).Concat(missing.Select(_ => "****")).ToList()).ToList();
        columns.AddRange(missing);
        while (rows.Count <= row) rows.Add([rows.Count.ToString(), .. columns.Select(_ => "****")]);
        foreach (var (column, value) in cells) rows[row][1 + columns.IndexOf(column)] = value;
        var source = new MemorySource("weather " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.Latin1.GetBytes("2DA V2.0\r\n\r\n " + string.Join(" ", columns) + "\r\n"
            + string.Join("\r\n", rows.Select(r => string.Join(" ", r))) + "\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void TheRaceTableAddsToSavesAndTimeWithoutWater()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int cold = weather.SaveBonus(pc, cold: true), heat = weather.SaveBonus(pc, cold: false), dry = weather.DryLimit(pc);
        Table(w, "racialtypes", pc.Race, ("ForkPnpColdSave", "4"), ("ForkPnpHeatSave", "3"), ("ForkPnpDryDays", "1"));
        Assert.Equal((cold + 4, heat + 3, dry + 24), (weather.SaveBonus(pc, cold: true), weather.SaveBonus(pc, cold: false), weather.DryLimit(pc)));
        pc.Area!.Locals.Ints["OW_DRY"] = 1;
        weather.Pass(pc, Hours(w, dry + 20));
        Assert.Equal(0, Nonlethal.Of(pc));                               // the day more
        weather.Pass(pc, Hours(w, 5));
        Assert.Equal(1, Nonlethal.Of(pc));
        pc.Race = 5;                                                     // another race has none of it
        Assert.Equal((cold, heat), (weather.SaveBonus(pc, cold: true), weather.SaveBonus(pc, cold: false)));
        Assert.Equal(24 + CreatureRules.AbilityScore(w, pc, NwRules.AbilityCon), weather.DryLimit(pc));
    }

    [DataTheory]
    [InlineData(0, "OW_HEAT", 1, 1)]
    [InlineData(0, "OW_HEAT", 90, 0)]                                    // not over 90
    [InlineData(0, "OW_HEAT", 91, 1)]
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_HEAT", 1, 0)]
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_HEAT", 2, 1)]       // in part: each hour
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_HEAT", 120, 0)]
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_HEAT", 121, 1)]
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_COLD", 1, 1)]
    [InlineData(ForkWeatherSystem.ImprovedHeatEndurance, "OW_HEAT", 2, 0)]
    [InlineData(ForkWeatherSystem.HeatEndurance, "OW_HEAT", 3, 1)]
    [InlineData(ForkWeatherSystem.ImprovedHeatEndurance, "OW_HEAT", 3, 0)]
    [InlineData(ForkWeatherSystem.ImprovedHeatEndurance, "OW_HEAT", 160, 0)]
    [InlineData(ForkWeatherSystem.ImprovedHeatEndurance, "OW_HEAT", 180, 0)]
    [InlineData(ForkWeatherSystem.ImprovedHeatEndurance, "OW_HEAT", 181, 1)]   // unearthly: in part
    [InlineData(ForkWeatherSystem.ColdEndurance, "OW_COLD", 1, 0)]
    [InlineData(ForkWeatherSystem.ColdEndurance, "OW_COLD", 2, 1)]
    [InlineData(ForkWeatherSystem.ColdEndurance, "OW_HEAT", 1, 1)]
    public void EnduranceFeatsSpareTheSavesUpToTheirTemperature(int feat, string mark, int value, int hurt)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Table(w, "feat", ForkWeatherSystem.HeatEndurance, ("LABEL", "HeatEndurance"));
        Table(w, "feat", ForkWeatherSystem.ImprovedHeatEndurance, ("LABEL", "ImprovedHeatEndurance"));
        Table(w, "feat", ForkWeatherSystem.ColdEndurance, ("LABEL", "ColdEndurance"));
        if (feat > 0) pc.Feats.Add(feat);
        pc.Area!.Locals.Ints[mark] = value;
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(hurt, Nonlethal.Of(pc));
        Assert.Equal(hurt > 0 && value is 3 or > 180, HitPoints.Current(pc) < hp); // what extreme heat does besides
    }

    [DataTheory]
    [InlineData(0, false)]
    [InlineData(ForkWeatherSystem.LightSensitivityFeat, true)]
    [InlineData(ForkWeatherSystem.LightBlindnessFeat, true)]
    public void TheRacesLightSensitivityFeatsCountAsLightSensitive(int feat, bool sensitive)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Table(w, "feat", ForkWeatherSystem.LightSensitivityFeat, ("LABEL", "Light_Sensitivity"));
        Table(w, "feat", ForkWeatherSystem.LightBlindnessFeat, ("LABEL", "Light_Blindness"));
        if (feat > 0) pc.Feats.Add(feat);
        Assert.Equal(sensitive, weather.LightSensitive(pc));
    }

    /// <summary>Frostburn: what each level of protection does in each kind of cold, and how often the rest hurts (minutes).</summary>
    [DataTheory]
    [InlineData(1, 0, 60)]
    [InlineData(1, 1, 0)]
    [InlineData(2, 0, 10)]
    [InlineData(2, 1, 60)]
    [InlineData(2, 2, 0)]
    [InlineData(3, 0, 10)]
    [InlineData(3, 1, 10)]
    [InlineData(3, 2, 60)]
    [InlineData(3, 3, 0)]
    [InlineData(4, 0, 1)]
    [InlineData(4, 1, 1)]
    [InlineData(4, 2, 10)]
    [InlineData(4, 3, 10)]
    [InlineData(4, 4, 0)]
    public void ProtectionAgainstColdHelpsByItsLevel(int cold, int level, int minutes)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Table(w, "feat", ForkWeatherSystem.ColdEndurance, ("LABEL", "ColdEndurance"));
        if (level >= 3)
        {
            var k = EffectConstants.Of(w);
            w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_ICON"], Creator = pc.Id, SpellId = ForkWeatherSystem.EndureElements, Ints = { [0] = 1 } }, k.Permanent, pc, 0);
        }
        else if (level >= 1) pc.Feats.Add(ForkWeatherSystem.ColdEndurance);
        if (level is 2 or 4) Worn(pc, EquipSlot.Cloak, "OW_FUR");
        Assert.Equal(level, weather.Protection(pc, cold: true));
        if (cold == 4) pc.Locals.Ints["OW_COLD_SAVE"] = 100;             // it allows no save
        pc.Area!.Locals.Ints["OW_COLD"] = cold;
        int hp = HitPoints.Current(pc);
        double time = weather.Seconds(minutes == 0 ? 60 : minutes);
        weather.Pass(pc, time - 1);
        if (minutes > 0) Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        weather.Pass(pc, 1);
        Assert.Equal((minutes > 0 ? 1 : 0, minutes > 0 && cold >= 3 ? hp - 1 : hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
    }

    [DataFact]
    public void HypothermiaWorsensWithEachFailedSaveAndHealMakesItBetter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var locals = pc.Area!.Locals.Ints;
        locals["OW_COLD"] = 1;
        bool Paralyzed() => pc.Effects.Any(e => e.Tag == ForkWeatherSystem.NumbTag);
        (int, int, bool)[] stages = [(1, ForkFatigue.Fatigued, false), (2, ForkFatigue.Exhausted, false), (3, ForkFatigue.Exhausted, true), (3, ForkFatigue.Exhausted, true)];
        foreach (var stage in stages)
        {
            weather.Pass(pc, weather.Seconds(60));
            Assert.Equal(stage, (ForkWeatherSystem.Hypothermia(pc), ForkFatigue.Level(w, pc), Paralyzed()));
        }
        Assert.Equal(1, pc.Effects.Count(e => e.Tag == ForkWeatherSystem.NumbTag));
        Assert.Equal(18, weather.HypothermiaDc(pc));
        locals["OW_FIRE"] = 1;
        Assert.Equal(13, weather.HypothermiaDc(pc));
        weather.Treat(pc, 12);
        Assert.Equal(3, ForkWeatherSystem.Hypothermia(pc));
        // An ordinary Heal check does it, though the patient has all its hit points.
        pc.CurrentHitPoints = HitPoints.Maximum(pc);
        pc.Skills[SkillIds.Heal] = 100;
        Assert.True(w.System<SkillSystem>().Heal(pc, pc, null));
        Assert.Equal((2, false, ForkFatigue.Exhausted), (ForkWeatherSystem.Hypothermia(pc), Paralyzed(), ForkFatigue.Level(w, pc)));
        weather.Treat(pc, 13);
        weather.Treat(pc, 13);
        Assert.Equal((0, 0, 0), (ForkWeatherSystem.Hypothermia(pc), weather.HypothermiaDc(pc), ForkFatigue.Level(w, pc)));
    }

    [DataFact]
    public void WorseHypothermiaStaysTillTreatedAndGoesUnderClassicRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var locals = pc.Area!.Locals.Ints;
        void Freeze()
        {
            locals["OW_COLD"] = 1;
            for (int i = 0; i < 3; i++) weather.Pass(pc, weather.Seconds(60));
            Assert.Equal(3, ForkWeatherSystem.Hypothermia(pc));
            locals["OW_COLD"] = 0;
        }
        Freeze();
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal((3, ForkFatigue.Exhausted), (ForkWeatherSystem.Hypothermia(pc), ForkFatigue.Level(w, pc)));   // not with the damage
        for (int i = 0; i < 3; i++) weather.Treat(pc, 30);
        weather.Pass(pc, 1);
        Assert.Equal((0, 0), (ForkWeatherSystem.Hypothermia(pc), ForkFatigue.Level(w, pc)));
        Freeze();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkWeatherSystem.Hypothermia(pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkWeatherSystem.NumbTag);
    }

    /// <summary>Frostburn: heights, nightfall and strong wind make marked cold worse.</summary>
    [DataTheory]
    [InlineData(1, 0, 0, 12, 0, 1)]
    [InlineData(0, 2, 0, 0, 2, 0)]      // only where cold is marked
    [InlineData(1, 1, 0, 12, 0, 2)]
    [InlineData(1, 2, 0, 12, 0, 3)]
    [InlineData(1, 0, 0, 0, 0, 2)]
    [InlineData(1, 0, 1, 0, 0, 3)]
    [InlineData(1, 0, 0, 12, 1, 1)]
    [InlineData(1, 0, 0, 12, 2, 2)]
    [InlineData(2, 2, 1, 0, 2, 4)]
    public void HeightsNightAndWindMakeColdWorse(int cold, int altitude, int dry, int hour, int wind, int expected)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Are.SetDWord("Flags", 0);
        area.Are.SetByte("DayNightCycle", 1);
        (area.Locals.Ints["OW_COLD"], area.Locals.Ints["OW_ALTITUDE"], area.Locals.Ints["OW_DRY"]) = (cold, altitude, dry);
        w.Clock.Set(hour, 0, 0, 0);
        AreaSettings.Of(w, area).WindPower = wind;
        Assert.Equal(expected, weather.Cold(pc));
        area.Are.SetDWord("Flags", 1);                                  // indoors only the height counts
        Assert.Equal(cold == 0 ? 0 : Math.Min(4, cold + altitude), weather.Cold(pc));
    }

    [DataFact]
    public void ClothesOilAndResistanceProtectAgainstCold()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Assert.Equal(0, weather.Protection(pc, cold: true));
        Worn(pc, EquipSlot.Cloak, "OW_WARM");
        Worn(pc, EquipSlot.Chest, "OW_OIL");
        Assert.Equal(1, weather.Protection(pc, cold: true));             // not both
        Worn(pc, EquipSlot.Head, "OW_FUR");
        Assert.Equal((2, 0), (weather.Protection(pc, cold: true), weather.Protection(pc, cold: false)));
        Resist(w, pc, "DAMAGE_RESISTANCE", 32, 4);
        Assert.Equal(2, weather.Protection(pc, cold: true));
        Resist(w, pc, "DAMAGE_RESISTANCE", 32, 5);
        Assert.Equal(5, weather.Protection(pc, cold: true));
    }

    [DataFact]
    public void HeatEnduranceMakesTheSavesInSevereHeatHourly()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Table(w, "feat", ForkWeatherSystem.HeatEndurance, ("LABEL", "HeatEndurance"));
        pc.Area!.Locals.Ints["OW_HEAT"] = 2;
        double hour = weather.Seconds(60), part = weather.Seconds(10);
        Assert.True(part < hour);
        weather.Pass(pc, part);
        Assert.Equal(1, Nonlethal.Of(pc));
        pc.Feats.Add(ForkWeatherSystem.HeatEndurance);
        weather.Pass(pc, part);
        Assert.Equal(1, Nonlethal.Of(pc));
        weather.Pass(pc, hour - part);
        Assert.Equal(2, Nonlethal.Of(pc));
    }

    [DataFact]
    public void AnotherFeatInTheirPlaceAndClassicRulesMakeNoDifference()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        Table(w, "feat", ForkWeatherSystem.HeatEndurance, ("LABEL", "SomethingElse"));
        pc.Feats.Add(ForkWeatherSystem.HeatEndurance);
        pc.Area!.Locals.Ints["OW_HEAT"] = 100;
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(1, Nonlethal.Of(pc));
        Nonlethal.Clear(w, pc);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        pc.Area.Locals.Ints["OW_HEAT"] = 150;
        int hp = HitPoints.Current(pc);
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
    }

    [DataFact]
    public void NothingHappensInUnmarkedAreasOrUnderClassicRules()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int hp = HitPoints.Current(pc);
        Worn(pc, EquipSlot.Chest, "OW_METAL");
        for (int i = 0; i < 60; i++) weather.Pass(pc, Hours(w, 1));
        Assert.Equal((0, hp, 0), (Nonlethal.Of(pc), HitPoints.Current(pc), ForkFatigue.Level(w, pc)));
        Assert.False(pc.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        foreach (var name in new[] { "OW_COLD", "OW_DUST", "OW_SMOKE", "OW_QUICKSAND", "OW_LAVA", "OW_ALTITUDE", "OW_DRY", "OW_BARREN" }) pc.Area!.Locals.Ints[name] = 3;
        for (int i = 0; i < 60; i++) weather.Pass(pc, Hours(w, 1));
        Assert.Equal((0, hp, 0), (Nonlethal.Of(pc), HitPoints.Current(pc), ForkFatigue.Level(w, pc)));
    }

    [DataFact]
    public void SurvivalLooksAfterAnAllyForEachPointOverTheDc()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        // A table with a Survival, usable untrained, on Wisdom.
        var text = new StringBuilder("2DA V2.0\n\n Label KeyAbility Untrained ArmorCheckPenalty\n");
        for (int i = 0; i < 40; i++) text.Append(i).Append(i == 39 ? " Survival WIS 1 0\n" : " Skill" + i + " WIS 1 0\n");
        var source = new MemorySource("skills with Survival");
        source.Set(ResKey.Of("skills", ResType.TwoDA), Encoding.ASCII.GetBytes(text.ToString()));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        int survival = w.System<SkillSystem>().Added(SkillSystem.SkillSurvival);
        Assert.Equal(39, survival);

        var ally = new Creature { Master = pc.Id, Position = pc.Position, Race = pc.Race };
        w.AddToArea(ally, pc.Area!, pc.Position, 0, exact: true, enterEvent: false);
        foreach (var c in new[] { pc, ally }) c.Abilities[NwRules.AbilityWis] = 10;
        int alone = weather.SaveBonus(ally, cold: true);
        pc.Abilities[NwRules.AbilityWis] = 20;                           // takes 15: enough for itself only
        Assert.Equal(alone, weather.SaveBonus(ally, cold: true));
        pc.Abilities[NwRules.AbilityWis] = 22;                           // 16: one more
        Assert.Equal(alone + 4, weather.SaveBonus(ally, cold: true));
        ally.Position += new System.Numerics.Vector3(50, 0, 0);
        Assert.Equal(alone, weather.SaveBonus(ally, cold: true));        // too far
    }
}
