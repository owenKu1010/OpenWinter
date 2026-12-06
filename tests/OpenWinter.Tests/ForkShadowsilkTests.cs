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

/// <summary>Request 508: shadowsilk - fork_material DimAsfCut, SkillBonus and DimRegen, and the light level of the place a creature stands.</summary>
public class ForkShadowsilkTests
{
    const string Materials = """
2DA V2.0

   Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note DimAsfCut SkillBonus DimRegen
0 shadowsilk 影綢 **** **** **** **** **** **** **** **** **** **** **** **** **** **** 1 0 **** 15 hide:2;MoveSilently:2 1
""";

    static (World W, Creature Pc, Item Armour) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("shadowsilk");
        source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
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
        template.SetString(ForkMaterial.MaterialField, "shadowsilk");
        var armour = new Item { BaseItem = 16, Template = template };
        pc.Equipment[EquipSlot.Chest] = armour;
        return (w, pc, armour);
    }

    [DataFact]
    public void TheLightLevelIsTheAreasOrTheClocksAndAZoneOrALightChangesIt()
    {
        var (w, pc, _) = Make();
        var area = pc.Area!;
        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        Assert.Equal(ForkLightLevel.Bright, ForkLightLevel.Of(w, pc));
        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dim;
        Assert.Equal(ForkLightLevel.Dim, ForkLightLevel.Of(w, pc));
        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dark;
        Assert.Equal(ForkLightLevel.Dark, ForkLightLevel.Of(w, pc));
        ForkLight.Set(w, pc, 20, 20, 0, "torch");                                       // a light of its own
        Assert.Equal(ForkLightLevel.Bright, ForkLightLevel.Of(w, pc));
        ForkLight.Set(w, pc, 0, 0, 0, "torch");
        Assert.True(ForkLightLevel.Dimly(w, pc));
    }

    [DataFact]
    public void ShadowsilkCutsArcaneFailureSkillsAndHealsOnlyInTheDim()
    {
        var (w, pc, armour) = Make();
        var area = pc.Area!;
        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        Assert.Equal(0, ForkMaterial.DimAsfCut(w, pc, armour));
        Assert.Equal(2, ForkMaterial.SkillBonus(w, pc, SkillIds.Hide));                  // unnamed, worn: in the light too
        Assert.Equal(2, ForkMaterial.SkillBonus(w, pc, SkillIds.MoveSilently));
        Assert.Equal(0, ForkMaterial.SkillBonus(w, pc, SkillIds.Listen));
        Assert.Equal(0, ForkMaterial.DimRegen(w, pc));
        int lit = CreatureRules.ArcaneSpellFailure(w, pc);

        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dim;
        Assert.Equal(15, ForkMaterial.DimAsfCut(w, pc, armour));
        Assert.Equal(Math.Max(0, lit - 15), CreatureRules.ArcaneSpellFailure(w, pc));
        Assert.Equal(1, ForkMaterial.DimRegen(w, pc));
        for (int i = 0; i < 7; i++) w.Step(1f);
        Assert.Equal(11, pc.CurrentHitPoints);                                            // once a round

        area.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Bright;
        for (int i = 0; i < 13; i++) w.Step(1f);
        Assert.Equal(11, pc.CurrentHitPoints);
    }

    [DataFact]
    public void TheClassicRulesIgnoreIt()
    {
        var (w, pc, armour) = Make(classic: true);
        pc.Area!.Locals.Ints[ForkLightLevel.AreaLocal] = ForkLightLevel.Dark;
        Assert.Equal(0, ForkMaterial.DimAsfCut(w, pc, armour));
        Assert.Equal(0, ForkMaterial.SkillBonus(w, pc, SkillIds.Hide));
        Assert.Equal(0, ForkMaterial.DimRegen(w, pc));
    }
}
