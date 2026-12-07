using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 516: the numeric columns of fork_gear (AcCheck, ArcaneFail, MaxDex, Spikes, SkillBonus).</summary>
public class ForkGearStatsTests
{
    const string Gear = """
2DA V2.0

   Label Name Weight Cost Note AcCheck ArcaneFail MaxDex Spikes SkillBonus
0 buoyancy 浮力 50 50 **** 1 **** **** **** ****
1 weights 配重 300 160 **** **** 10 -1 **** ****
2 camouflage 迷彩 20 300 **** **** **** **** **** hide:2
3 razors 甲刃 100 50 **** **** **** **** 1 ****
4 thistle 薊毛 0 250 **** 1 -5 **** **** ****
""";

    static (World W, Creature Pc, Item Armour) Make(string gear, bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("gear");
        source.Set(ResKey.Of(ForkGear.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Gear));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 10;
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        var template = new GffStruct(0);
        if (gear.Length > 0) template.SetString(ForkGear.GearField, gear);
        var armour = new Item { BaseItem = 16, Template = template };
        pc.Equipment[EquipSlot.Chest] = armour;
        return (w, pc, armour);
    }

    [DataFact]
    public void TheColumnsChangeTheArmourNumbersAndTheSkill()
    {
        var (w, _, plain) = Make("");
        int check = CreatureRules.ArmourCheck(w, plain), asf = CreatureRules.ArmourFailure(w, plain);
        var (w1, _, buoy) = Make("buoyancy");
        Assert.Equal(check + 1, CreatureRules.ArmourCheck(w1, buoy));
        var (w2, _, weights) = Make("weights");
        Assert.Equal(asf + 10, CreatureRules.ArmourFailure(w2, weights));
        Assert.Equal(1, ForkGear.CheckAdd(w1, buoy));
        Assert.Equal(-1, ForkGear.DexAdd(w2, weights));
        var (w3, pc, _) = Make("camouflage");
        Assert.Equal(2, ForkGear.SkillBonus(w3, pc, SkillIds.Hide));
        Assert.Equal(0, ForkGear.SkillBonus(w3, pc, SkillIds.Listen));
        var (w4, pc4, razors) = Make("razors");
        Assert.True(ForkGear.WearingArmourSpikes(w4, pc4));
        Assert.False(ForkGear.WearingArmourSpikes(pc4));
        var (w5, _, thistle) = Make("thistle");
        Assert.Equal(Math.Max(0, asf - 5), CreatureRules.ArmourFailure(w5, thistle));
    }

    [DataFact]
    public void TheClassicRulesIgnoreTheColumns()
    {
        var (w, pc, buoy) = Make("buoyancy", classic: true);
        Assert.Equal(0, ForkGear.CheckAdd(w, buoy));
        Assert.Equal(0, ForkGear.SkillBonus(w, pc, SkillIds.Hide));
    }
}
