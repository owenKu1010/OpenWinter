using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Fatigue, and the dangers of heat, cold and dust.</summary>
public class ForkWeatherTests
{
    static (World W, Creature Pc, ForkWeatherSystem Weather) Start(ModuleTransitionTests.Fixture f)
    {
        var (session, _) = f.Join("Traveller");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.BaseHitPoints = 1000;
        pc.MaxHitPoints = pc.CurrentHitPoints = 1000;
        pc.Abilities[NwRules.AbilityStr] = pc.Abilities[NwRules.AbilityDex] = 14;
        CreatureRules.SyncHitPoints(w, pc);
        ForkSurroundingsTests.Steady(w, pc);
        var weather = w.System<ForkWeatherSystem>();
        weather.Dice = _ => 1;                                  // a save of 1 always fails, and damage is 1
        return (w, pc, weather);
    }

    static int Str(World w, Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityStr);
    static int Dex(World w, Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityDex);
    static void Classic(World w) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;

    [DataFact]
    public void TiringTwiceExhaustsAndEachRestTakesOneStepOff()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int str = Str(w, pc), dex = Dex(w, pc);
        float open = Movement.MaxSpeed(w, pc, out _);
        pc.WalkRequested = true;
        float walk = Movement.MaxSpeed(w, pc, out _);
        pc.WalkRequested = false;
        Assert.True(walk < open);

        ForkFatigue.Tire(w, pc);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        Assert.True(ForkFatigue.BlocksCharge(w, pc));
        Assert.Equal((str - 2, dex - 2), (Str(w, pc), Dex(w, pc)));
        Assert.Equal(walk, Movement.MaxSpeed(w, pc, out _), 3);      // fatigue doesn't slow, but there is no running (request 177)
        ForkFatigue.Tire(w, pc);
        ForkFatigue.Tire(w, pc);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));
        Assert.Equal((str - 6, dex - 6), (Str(w, pc), Dex(w, pc)));
        Assert.Equal(walk / 2, Movement.MaxSpeed(w, pc, out _), 3);

        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        Assert.Equal(str - 2, Str(w, pc));
        CreatureRules.Rest(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        Assert.Equal((str, dex), (Str(w, pc), Dex(w, pc)));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkFatigue.Tag);
    }

    [DataFact]
    public void ACureEndsItAndPrcFatigueCounts()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int str = Str(w, pc);
        ForkFatigue.Exhaust(w, pc);
        w.System<EffectSystem>().RemoveWhere(pc, e => e.Tag == ForkFatigue.Tag);
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));

        var k = EffectConstants.Of(w);
        var prc = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], Creator = pc.Id, SubType = k.Extraordinary, Tag = ForkFatigue.PrcFatigue };
        prc.Ints[0] = NwRules.AbilityStr;
        prc.Ints[1] = 2;
        w.System<EffectSystem>().Apply(prc, k.Permanent, pc, 0);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        Assert.Equal(str - 2, Str(w, pc));                           // nothing on top of it
        ForkFatigue.Tire(w, pc);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));
        Assert.Equal(str - 6, Str(w, pc));                           // six in all
    }

    [DataFact]
    public void ConstructsDontTireAndClassicRulesHaveNoFatigue()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var race = pc.Race;
        int str = Str(w, pc);
        pc.Race = 10;
        ForkFatigue.Exhaust(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        pc.Race = race;
        ForkFatigue.Exhaust(w, pc);
        Classic(w);
        weather.Pass(pc, 1);
        Assert.Equal(str, Str(w, pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkFatigue.Tag);
        ForkFatigue.Tire(w, pc);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
    }

    [DataFact]
    public void UnmarkedAreasAndClassicRulesHurtNobody()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        int hp = HitPoints.Current(pc);
        for (int i = 0; i < 10; i++) weather.Pass(pc, 1000);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        Classic(w);
        pc.Area!.Locals.Ints["OW_COLD"] = 3;
        pc.Area.Locals.Ints["OW_DUST"] = 1;
        for (int i = 0; i < 10; i++) weather.Pass(pc, 1000);
        Assert.Equal((0, hp, 0), (Nonlethal.Of(pc), HitPoints.Current(pc), ForkFatigue.Level(w, pc)));
    }

    [DataFact]
    public void ColdFatiguesUntilItsDamageIsGoneAndItDoesNotHealInTheCold()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        pc.Area!.Locals.Ints["OW_COLD"] = 2;
        double interval = weather.Seconds(10);
        Assert.True(interval >= 60);
        weather.Pass(pc, interval - 1);
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, 1);
        Assert.Equal(1, Nonlethal.Of(pc));
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));
        weather.Pass(pc, interval);
        Assert.Equal(2, Nonlethal.Of(pc));
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));  // a save failed while hypothermic: moderate (Frostburn)
        Nonlethal.Clear(w, pc);
        weather.Pass(pc, 1);
        Assert.Equal(2, Nonlethal.Of(pc));
        ForkFatigue.Tire(w, pc);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));

        pc.Area.Locals.Ints.Remove("OW_COLD");
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));  // still numb
        Nonlethal.Reduce(w, pc, 1);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));
        Nonlethal.Reduce(w, pc, 1);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, pc));  // moderate hypothermia stays until treated (Frostburn)
        weather.Treat(pc, 30);
        weather.Pass(pc, 1);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, pc));   // only the other kind is left
    }

    [DataFact]
    public void SavesWinterClothesShelterAndEndureElementsProtect()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        area.Locals.Ints["OW_COLD"] = 2;
        double interval = weather.Seconds(10);

        weather.Dice = sides => sides;                                   // a 20 always saves
        weather.Pass(pc, interval);
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Dice = _ => 1;

        int bare = weather.SaveBonus(pc, cold: true), heat = weather.SaveBonus(pc, cold: false);
        var coat = new Item();
        coat.Locals.Ints["OW_WARM"] = 1;
        pc.Equipment[EquipSlot.Cloak] = coat;
        Assert.Equal(bare + 5, weather.SaveBonus(pc, cold: true));
        Assert.Equal(heat - 4, weather.SaveBonus(pc, cold: false));
        pc.Locals.Ints["OW_COLD_SAVE"] = 4;
        Assert.Equal(bare + 9, weather.SaveBonus(pc, cold: true));
        area.Locals.Ints["OW_COLD"] = 1;
        for (int i = 0; i < 5; i++) weather.Pass(pc, weather.Seconds(60));
        Assert.Equal(0, Nonlethal.Of(pc));                               // mere cold doesn't touch the warmly dressed
        pc.Equipment.Remove(EquipSlot.Cloak);

        area.Locals.Ints["OW_COLD"] = 3;
        var shelter = new Trigger { Geometry = [new(-99, -99, 0), new(99, -99, 0), new(99, 99, 0), new(-99, 99, 0)] };
        shelter.Locals.Ints["OW_COLD"] = -1;
        area.Objects.Add(shelter);
        area.TriggerCache = null;
        int hp = HitPoints.Current(pc);
        for (int i = 0; i < 5; i++) weather.Pass(pc, 100);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        area.Objects.Remove(shelter);
        area.TriggerCache = null;

        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_ICON"], Creator = pc.Id, SpellId = ForkWeatherSystem.EndureElements, Ints = { [0] = 1 } }, k.Permanent, pc, 0);
        for (int i = 0; i < 5; i++) weather.Pass(pc, 100);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        area.Locals.Ints.Remove("OW_COLD");
        area.Locals.Ints["OW_HEAT"] = 3;                                 // level 3: not too hot for it (Sandstorm)
        for (int i = 0; i < 3; i++) weather.Pass(pc, weather.Seconds(60));
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        area.Locals.Ints["OW_HEAT"] = 200;                               // unearthly: in part
        weather.Pass(pc, weather.Seconds(10) - 1);
        Assert.Equal(hp, HitPoints.Current(pc));
        weather.Pass(pc, 1);
        Assert.Equal((1, hp - 1), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        Nonlethal.Clear(w, pc);
        area.Locals.Ints["OW_HEAT"] = 3;                                 // cooled: it can heal
        weather.Pass(pc, 1);
        Assert.Equal((0, 0), (Nonlethal.Of(pc), ForkFatigue.Level(w, pc)));
    }

    [DataFact]
    public void ExtremeWeatherAndTheUnconsciousLoseHitPointsAndDustIsNonlethal()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (w, pc, weather) = Start(f);
        var area = pc.Area!;
        int hp = HitPoints.Current(pc);
        area.Locals.Ints["OW_COLD"] = 3;
        weather.Pass(pc, weather.Seconds(10) - 1);
        Assert.Equal((0, hp), (Nonlethal.Of(pc), HitPoints.Current(pc)));
        weather.Pass(pc, 1);
        Assert.Equal((1, hp - 1), (Nonlethal.Of(pc), HitPoints.Current(pc)));

        area.Locals.Ints["OW_COLD"] = 2;
        Nonlethal.Add(w, pc, hp + 10);                                   // knocked out
        int before = Nonlethal.Of(pc), now = HitPoints.Current(pc);
        weather.Pass(pc, weather.Seconds(10));
        Assert.Equal((before, now - 1), (Nonlethal.Of(pc), HitPoints.Current(pc)));

        area.Locals.Ints.Remove("OW_COLD");
        Nonlethal.Clear(w, pc);
        Assert.Equal(2, ForkWeatherSystem.Hypothermia(pc));             // the cold while knocked out made it worse: it needs treating
        weather.Treat(pc, 30);
        weather.Pass(pc, 1);
        Assert.Equal(0, ForkFatigue.Level(w, pc));
        area.Locals.Ints["OW_DUST"] = 1;
        weather.Pass(pc, 5);
        Assert.Equal(0, Nonlethal.Of(pc));
        weather.Pass(pc, 1);
        Assert.Equal(1, Nonlethal.Of(pc));
        Assert.Equal(0, ForkFatigue.Level(w, pc));                       // dust doesn't tire
    }
}
