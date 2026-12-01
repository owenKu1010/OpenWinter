using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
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
        Assert.Equal(wis, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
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
        Assert.Equal((0, 0), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));

        area.Locals.Ints["OW_HEAT"] = 1;                                 // twice as fast in the heat
        pc.Locals.Ints["OW_DRINK"] = 1;
        weather.Pass(pc, 1);
        Resist(w, pc, "DAMAGE_IMMUNITY_INCREASE", 256, 100);             // (the heat itself is not the matter)
        weather.Pass(pc, Hours(w, 16.9));                               // not yet
        weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(1, Nonlethal.Of(pc));
        area.Locals.Ints.Clear();
        weather.Pass(pc, 1);
        Assert.Equal(3, skin.Locals.Ints["OW_WATER"]);                   // filled where there is water
        Assert.False(pc.Locals.Floats.ContainsKey("OW_DRY_HOURS"));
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
        foreach (var name in new[] { "OW_COLD", "OW_DUST", "OW_ALTITUDE", "OW_DRY", "OW_BARREN" }) pc.Area!.Locals.Ints[name] = 3;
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
