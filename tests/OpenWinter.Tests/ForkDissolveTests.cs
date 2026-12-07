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

/// <summary>Request 514: the acid of an ooze eats the armour of who it hurts and the weapons that hit it (ForkDissolve).</summary>
public class ForkDissolveTests
{
    const string Materials = """
2DA V2.0

   Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note
0 ironplate 鐵 **** **** **** **** **** **** **** **** **** **** **** **** **** 0 1 1 ****
1 stonewall 石 **** **** **** **** **** **** **** **** **** **** **** **** **** 1 1 1 ****
""";

    static Item Thing(World w, int baseItem, string? material = null)
    {
        var template = new GffStruct(0);
        if (material != null) template.SetString(ForkMaterial.MaterialField, material);
        var item = new Item { BaseItem = baseItem, Template = template };
        w.Register(item);
        return item;
    }

    static (World W, Creature Ooze, Creature Hero) Make(bool classic = false)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("dissolve");
        source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
        rm.AddFirst(source);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature Person(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        var ooze = Person(30);
        var hero = Person(31);
        ooze.Locals.Ints[ForkDissolve.DcLocal] = 1000;                                   // a save that can't be made
        return (w, ooze, hero);
    }

    [DataFact]
    public void TheAcidDestroysTheArmourItEatsAndLeavesTheRest()
    {
        var (w, ooze, hero) = Make();
        var plate = Thing(w, 16, "ironplate");
        var shield = Thing(w, 14);                                                       // wood
        hero.Equipment[EquipSlot.Chest] = plate;
        hero.Equipment[EquipSlot.LeftHand] = shield;
        ooze.Locals.Ints[ForkDissolve.MaterialsLocal] = ForkDissolve.Wood;               // a wood-eater
        Assert.Equal(1, ForkDissolve.Armour(w, ooze, hero, held: false));
        Assert.True(shield.IsDestroyed || shield.Destroying);
        Assert.False(plate.IsDestroyed || plate.Destroying);
        ooze.Locals.Ints[ForkDissolve.MaterialsLocal] = ForkDissolve.Metal;
        Assert.Equal(1, ForkDissolve.Armour(w, ooze, hero, held: true));
        Assert.True(plate.IsDestroyed || plate.Destroying);
        var stone = Thing(w, 16, "stonewall");                                           // never eaten
        hero.Equipment[EquipSlot.Chest] = stone;
        ooze.Locals.Ints.Remove(ForkDissolve.MaterialsLocal);
        Assert.Equal(0, ForkDissolve.Armour(w, ooze, hero, held: false));
        Assert.False(stone.IsDestroyed || stone.Destroying);
    }

    [DataFact]
    public void ASaveThatIsMadeSavesTheArmourAndAPlainCreatureEatsNothing()
    {
        var (w, ooze, hero) = Make();
        var plate = Thing(w, 16, "ironplate");
        hero.Equipment[EquipSlot.Chest] = plate;
        ooze.Locals.Ints[ForkDissolve.DcLocal] = -100;                                   // not an acid ooze
        Assert.Equal(0, ForkDissolve.Armour(w, ooze, hero, held: false));
        ooze.Locals.Ints.Remove(ForkDissolve.DcLocal);
        Assert.Equal(0, ForkDissolve.Armour(w, ooze, hero, held: false));
        Assert.False(plate.IsDestroyed || plate.Destroying);
    }

    [DataFact]
    public void AWeaponThatHitsTheOozeMayDissolveButNaturalWeaponsDont()
    {
        var (w, ooze, hero) = Make();
        var sword = Thing(w, 1);                                                         // a long sword: a blade
        var a = new AttackContext { World = w, Attacker = hero, Target = ooze, Dice = w.System<CombatSystem>().Dice, Weapon = sword };
        ForkDissolve.Struck(w, a);
        Assert.True(sword.IsDestroyed || sword.Destroying);
        var claw = Thing(w, 1);
        var natural = new AttackContext { World = w, Attacker = hero, Target = ooze, Dice = w.System<CombatSystem>().Dice, Weapon = claw, CreatureWeapon = true };
        ForkDissolve.Struck(w, natural);
        Assert.False(claw.IsDestroyed || claw.Destroying);
        ooze.Locals.Ints[ForkDissolve.MaterialsLocal] = ForkDissolve.Organic;           // eats no metal
        var again = Thing(w, 1);
        ForkDissolve.Struck(w, new AttackContext { World = w, Attacker = hero, Target = ooze, Dice = w.System<CombatSystem>().Dice, Weapon = again });
        Assert.False(again.IsDestroyed || again.Destroying);
    }

    [DataFact]
    public void TheClassicRulesLeaveTheGearAlone()
    {
        var (w, ooze, hero) = Make(classic: true);
        var plate = Thing(w, 16, "ironplate");
        hero.Equipment[EquipSlot.Chest] = plate;
        Assert.Equal(0, ForkDissolve.Armour(w, ooze, hero, held: false));
        Assert.False(plate.IsDestroyed || plate.Destroying);
    }
}
