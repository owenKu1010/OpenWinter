using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 481: fork_material's PriceMult (a multiple of the normal price), Masterwork (the multiple covers the masterwork surcharge) and AmmoAdd (gold a piece).</summary>
public class ForkMaterialPriceTests
{
    const int Longsword = 1, Arrow = 20, Armor = 16;

    const string Materials = """
2DA V2.0

   Label Name Light Medium Heavy Shield Weapon PerLb PriceMult Masterwork AmmoAdd MagicAdd
0 cold_iron 寒鐵 **** **** **** **** **** **** 200 **** **** 2000
1 dragonhide 龍皮 **** **** **** **** **** **** 200 1 **** ****
2 adamantine 精金 5000 10000 15000 **** 3000 **** **** **** 60 ****
3 plain 普通 **** **** **** **** **** **** **** **** **** ****
""";

    static World Make(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("material price");
        source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Item Made(int baseItem, string? material)
    {
        var template = new GffStruct(0);
        if (material != null) template.SetString(ForkMaterial.MaterialField, material);
        return new Item { BaseItem = baseItem, Template = template };
    }

    static double Value(World w, Item item) => w.Inventory.Rules.UnitValue(item, true);

    [DataFact]
    public void AMultipleOfThePriceDoublesTheBasePriceAndAnEmptyCellChangesNothing()
    {
        var w = Make();
        double plain = Value(w, Made(Longsword, null));
        Assert.True(plain > 0);
        Assert.Equal(plain * 2, Value(w, Made(Longsword, "cold_iron")));
        Assert.Equal(plain, Value(w, Made(Longsword, "plain")));                       // **** in the column: no change
    }

    [DataFact]
    public void TheMasterworkSurchargeIsMultipliedOnlyWhereTheBookSaysSo()
    {
        var w = Make();
        double plain = Value(w, Made(Armor, null));
        Assert.Equal(2 * (plain + ForkMaterial.MasterworkArmour), Value(w, Made(Armor, "dragonhide")));
        var withQuality = Made(Armor, "dragonhide");                                    // the quality property prices the masterwork itself
        withQuality.Properties.Add(new ItemProperty { Type = 86, DurationType = OpenWinter.Game.Inventory.ItemRules.DurationPermanent });
        Assert.True(Value(w, withQuality) >= 2 * plain);
        Assert.True(Value(w, withQuality) < 2 * (plain + ForkMaterial.MasterworkArmour) + 1000);
    }

    [DataFact]
    public void AmmunitionPaysTheTablesSumAPieceAndOnlyAmmunitionDoes()
    {
        var w = Make();
        double plain = Value(w, Made(Arrow, null));
        Assert.Equal(plain + 60, Value(w, Made(Arrow, "adamantine")));
        double sword = Value(w, Made(Longsword, null));
        Assert.Equal(sword + 3000, Value(w, Made(Longsword, "adamantine")));           // a weapon pays the Weapon column as the book gives it (not times the base item's multiplier), not AmmoAdd
    }

    [DataFact]
    public void TheClassicRulesPriceItAsBefore()
    {
        var w = Make(classic: true);
        Assert.Equal(Value(w, Made(Longsword, null)), Value(w, Made(Longsword, "cold_iron")));
        Assert.Equal(Value(w, Made(Arrow, null)), Value(w, Made(Arrow, "adamantine")));
        Assert.Equal(Value(w, Made(Armor, null)), Value(w, Made(Armor, "dragonhide")));
    }

    [DataFact]
    public void AnEnchantmentOnColdIronCostsTheTablesSumMoreAndOnlyWhenItIsThere()
    {
        var w = Make();
        var plain = Made(Longsword, "cold_iron");
        double doubled = Value(w, plain);
        var magic = Made(Longsword, "cold_iron");
        magic.Properties.Add(new ItemProperty { Type = 1, SubType = 0, CostTableValue = 1, DurationType = OpenWinter.Game.Inventory.ItemRules.DurationPermanent });   // an enhancement bonus
        var ordinary = Made(Longsword, null);
        ordinary.Properties.AddRange(magic.Properties);
        Assert.Equal(Value(w, ordinary) * 1 + (doubled - Value(w, Made(Longsword, null))) + 2000, Value(w, magic));
        Assert.Equal(doubled, Value(w, plain));                                         // nothing enchanted on it: no sum
    }
}
