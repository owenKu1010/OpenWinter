using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 580, 581, 584: the optional fork_material columns (AtkMod, DmgMod, DmgAdd, DrBypass, AcMod, MasterworkMade, Hardness/HpInch, ColdSave, ColdArcaneFree).</summary>
public class ForkMaterialEffectsTests
{
    const string Materials = """
2DA V2.0

   Label Name Weap Note Hardness HpInch AtkMod DmgMod DmgAdd DrBypass AcMod MasterworkMade ColdSave ColdArcaneFree SaveBonus CritDefense EnergyResist DragonImmune NonMagic
0 bronze 青铜 1 x 9 30 -1 -1 **** **** **** **** **** **** **** **** **** **** ****
1 blue_ice 冰精 1 x 10 20 **** **** slashing:1;fire:1d6 silver+good **** **** 1 1 spell:1;disease:2 **** **** 1 1
2 wildwood 荒木 1 x **** **** **** **** **** **** -1 1 **** **** **** 2 5 **** ****
""";

    static World Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("materialfx");
        source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        w.Register(w.Module);
        return w;
    }

    static Item Made(string label)
    {
        var t = new GffStruct(0);
        t.SetString(ForkMaterial.MaterialField, label);
        return new Item { BaseItem = 1, Template = t };
    }

    [DataFact]
    public void TheColumnsAreRead()
    {
        var w = Make(); using var _ = w.Resources;
        Assert.Equal(-1, ForkMaterial.AtkMod(w, Made("bronze"), 0));
        Assert.Equal(-1, ForkMaterial.DmgMod(w, Made("bronze")));
        Assert.Equal((9, 30), ForkMaterial.Durability(w, Made("bronze")));
        Assert.Null(ForkMaterial.Durability(w, Made("wildwood")));
        Assert.Equal(BlowTraits.Silver | BlowTraits.Good, ForkMaterial.Traits(w, Made("blue_ice")));
        Assert.Equal(BlowTraits.None, ForkMaterial.Traits(w, Made("bronze")));
        Assert.Equal(-1, ForkMaterial.AcMod(w, Made("wildwood")));
        Assert.True(ForkMaterial.AlwaysMasterwork(w, Made("wildwood")));
        Assert.Equal(1, ForkMaterial.AtkMod(w, Made("wildwood"), 0));
        Assert.Equal(0, ForkMaterial.AtkMod(w, Made("wildwood"), 1));   // an enhancement already gives the +1
    }

    [DataFact]
    public void ExtraDamageFollowsTheKindOfTheWeapon()
    {
        var w = Make(); using var _ = w.Resources;
        var slash = ForkMaterial.DmgAdd(w, Made("blue_ice"), CombatK.DamageSlashing).ToList();
        Assert.Equal(2, slash.Count);
        Assert.Contains(slash, e => e.Type == CombatK.DamageSlashing && e.Flat == 1);
        Assert.Contains(slash, e => e.Type == CombatK.DamageFire && e.Dice == 1 && e.Faces == 6);
        var club = ForkMaterial.DmgAdd(w, Made("blue_ice"), CombatK.DamageBludgeoning).ToList();
        Assert.Single(club);
    }

    [DataFact]
    public void TheClassicRulesIgnoreIt()
    {
        var w = Make(classic: true); using var _ = w.Resources;
        Assert.Equal(0, ForkMaterial.DmgMod(w, Made("bronze")));
        Assert.Equal(BlowTraits.None, ForkMaterial.Traits(w, Made("blue_ice")));
        Assert.Empty(ForkMaterial.DmgAdd(w, Made("blue_ice"), CombatK.DamageSlashing));
        Assert.Null(ForkMaterial.Durability(w, Made("bronze")));
    }

    [DataFact]
    public void SaveCritAndEnergyColumnsApply()
    {
        var w = Make(); using var _ = w.Resources;
        var c = new Creature();
        w.Register(c);
        c.Equipment[EquipSlot.Chest] = Made("blue_ice");
        c.Equipment[EquipSlot.LeftHand] = Made("wildwood");
        Assert.Equal(1, ForkMaterial.SaveBonus(w, c, NwRules.SaveWill, NwRules.SaveTypeSpell));
        Assert.Equal(2, ForkMaterial.SaveBonus(w, c, NwRules.SaveFort, NwRules.SaveTypeDisease));
        Assert.Equal(0, ForkMaterial.SaveBonus(w, c, NwRules.SaveFort, NwRules.SaveTypeAll));
        Assert.Equal(2, ForkMaterial.CritDefense(w, c));
        Assert.Equal(5, ForkMaterial.EnergyResist(w, c, CombatK.DamageFire));
        Assert.Equal(0, ForkMaterial.EnergyResist(w, c, CombatK.DamageSlashing));
    }

    [DataFact]
    public void DragonhideImmunityFollowsTheDragonsEnergy()
    {
        var w = Make(); using var _ = w.Resources;
        var c = new Creature();
        w.Register(c);
        var hide = Made("blue_ice");
        c.Equipment[EquipSlot.Chest] = hide;
        Assert.Equal(0, ForkMaterial.DragonImmunityPercent(w, c, CombatK.DamageFire));
        hide.Locals.Strings[ForkDragonParts.EnergyLocal] = "fire";
        Assert.Equal(100, ForkMaterial.DragonImmunityPercent(w, c, CombatK.DamageFire));
        Assert.Equal(0, ForkMaterial.DragonImmunityPercent(w, c, CombatK.DamageCold));
        Assert.True(ForkMaterial.NonMagic(w, hide));
        Assert.Equal(ForkDragonParts.Unavailable, ForkDragonParts.Harvest(w, c, c));   // no fork_dragonpart table
    }

    [DataFact]
    public void AMonsterDragonsAgeComesFromItsVariableOrItsHitDice()                  // request 645
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(TestData.Paths));
        var c = new Creature();
        c.Classes.Add(new OpenWinter.Game.Objects.CreatureClass { Class = 0, Level = 22 });
        w.Register(c);
        Assert.Equal(0, ForkDragonParts.MonsterAge(w, c));
        c.Locals.Strings[ForkDragonParts.KindLocal] = "Red";
        Assert.Equal(5, ForkDragonParts.MonsterAge(w, c));          // red wyrmling 7 HD, adult 22
        c.Locals.Ints[ForkDragonParts.AgeLocal] = 9;
        Assert.Equal(9, ForkDragonParts.MonsterAge(w, c));
    }

    [DataFact]
    public void TheStageRowsOfTheLycanthropeClassAreRead()                            // request 644
    {
        var c = new Creature();
        Assert.Null(ClassPanels.LycanKind(c));
        c.Locals.Strings[ForkTemplates.ListLocal] = "ClWerewolfNat1";
        Assert.Equal(("Wolf", true, 1), ClassPanels.LycanKind(c));
        c.Locals.Strings[ForkTemplates.ListLocal] = "ClWerebearNat1;ClWerebearNat2";
        Assert.Equal(("Bear", true, 2), ClassPanels.LycanKind(c));
        c.Locals.Strings[ForkTemplates.ListLocal] = "ClWereratAcq1;LycanAcqRat";
        Assert.Equal(("Rat", false, 3), ClassPanels.LycanKind(c));
    }

    [DataFact]
    public void DragoncraftItemsGiveTheirDragonsEnergyAndTheElixirItsAbility()          // request 636
    {
        var rm = new OpenWinter.Aurora.Resources.ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var c = new Creature { CurrentHitPoints = 20, MaxHitPoints = 20 };
        for (int a = 0; a < 6; a++) c.Abilities[a] = 10;
        w.Register(c);
        Item Made(string what, string energy, string kind)
        {
            var item = new Item { BaseItem = 1 };
            item.Locals.Strings[ForkDragonCraft.Local] = what;
            item.Locals.Strings[ForkDragonParts.EnergyLocal] = energy;
            item.Locals.Strings[ForkDragonParts.KindLocal] = kind;
            return item;
        }
        c.Equipment[EquipSlot.Cloak] = Made(ForkDragonCraft.Mantle, "fire", "red");
        Assert.Equal(5, ForkDragonCraft.Resist(w, c, CombatK.DamageFire));
        Assert.Equal(0, ForkDragonCraft.Resist(w, c, CombatK.DamageCold));
        Assert.Equal(CombatK.DamageCold, ForkDragonCraft.FangEnergy(w, Made(ForkDragonCraft.Fang, "cold", "white")));
        int str = CreatureRules.AbilityScore(w, c, NwRules.AbilityStr), cha = CreatureRules.AbilityScore(w, c, NwRules.AbilityCha);
        ForkDragonCraft.Drink(w, c, Made(ForkDragonCraft.Elixir, "fire", "red"));
        Assert.Equal(str + 2, CreatureRules.AbilityScore(w, c, NwRules.AbilityStr));
        ForkDragonCraft.Drink(w, c, Made(ForkDragonCraft.Elixir, "electricity", "bronze"));
        Assert.Equal(str, CreatureRules.AbilityScore(w, c, NwRules.AbilityStr));          // the new one replaces the old
        Assert.Equal(cha + 2, CreatureRules.AbilityScore(w, c, NwRules.AbilityCha));
        Assert.True(ForkDragonCraft.BreathesWater(c));
        var flask = Made(ForkDragonCraft.Elixir, "fire", "red");
        ForkDragonCraft.EnsureUse(w, flask);
        ForkDragonCraft.EnsureUse(w, flask);
        Assert.Single(flask.Properties);
    }
}
