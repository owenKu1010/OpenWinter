using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The rulebook's shields, the supplements' shields, and the things bolted onto gear. The original engine knows a shield
/// only by its base item (small, large, tower), so its light and heavy shields are neither wooden nor steel and its tower
/// shield gives +3 where the book says +4; this table gives each kind a name, and a shield that names none keeps the base
/// item's numbers.
/// </summary>
public class ForkShieldTests
{
    /// <summary The six shield kinds, with the two base items that cover a wooden and a steel version of one size. </summary>
    const string Kinds = """
2DA V2.0

   Label Name BaseItem Material AC CheckPenalty SpellFailure Weight Cost Kind Druid
0 light_steel 輕鋼盾 14 steel 1 -1 5 60 9 light 0
1 light_wood Light_Wooden_Shield 14 wood 1 -1 5 50 3 light 1
2 buckler 小圓盾 14 **** 1 -1 5 50 15 buckler 0
3 heavy_steel Heavy_Steel_Shield 56 steel 2 -2 15 150 20 heavy 0
4 heavy_wood Heavy_Wooden_Shield 56 wood 2 -2 15 100 7 heavy 1
5 tower Tower_Shield 57 **** 4 -10 50 450 30 tower 1
6 dastana 達斯塔那小盾 14 **** 1 -1 5 50 25 light 0
7 shield_hide 獸皮大盾 56 hide 3 -3 30 300 50 heavy 1
""";

    /// <summary>The supplements' bolt-on gear: only its weight and price are applied so far.</summary>
    const string Gear = """
2DA V2.0

   Label Name Weight Cost Note
0 camouflage 迷彩 20 300 野外隱藏＋4
1 stability_weights 配重 300 160 對抗推撞與摔絆的檢定＋4，秘法失敗＋10%
""";

    /// <summary>A world of loose tables only: no game data, and the tables are the ones under test.</summary>
    static World Make(bool withTable = true, bool withGear = true)
    {
        string root = Path.GetTempPath();
        var rm = new ResMan(new GamePaths(root, root, "en"));
        var source = new MemorySource("shield kinds");
        if (withTable) source.Set(ResKey.Of(ForkShield.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Kinds));
        if (withGear) source.Set(ResKey.Of(ForkGear.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Gear));
        rm.AddFirst(source);
        return new World(rm);
    }

    /// <summary>A shield made as some base item, optionally saying which kind and material it is.</summary>
    static Item Shield(int baseItem = 14, string? kind = null, string? material = null)
    {
        var template = new GffStruct(0);
        if (kind != null) template.SetString(ForkShield.KindField, kind);
        if (material != null) template.SetString(ForkShield.MaterialField, material);
        return new Item { BaseItem = baseItem, Template = template };
    }

    [Fact]
    public void WoodenAndSteelShieldsOfOneSizeKeepTheirOwnNumbers()
    {
        var w = Make();
        var steel = Shield(material: "steel");
        var wood = Shield(material: "wood");

        // The same AC, which is all the base item had to say.
        Assert.Equal(1, ForkShield.Ac(w, steel));
        Assert.Equal(1, ForkShield.Ac(w, wood));

        // The book's difference is weight and price, not AC.
        Assert.Equal(60, ForkShield.WeightTenths(w, steel));
        Assert.Equal(50, ForkShield.WeightTenths(w, wood));
        Assert.Equal(9, ForkShield.Cost(w, steel));
        Assert.Equal(3, ForkShield.Cost(w, wood));
    }

    [Fact]
    public void TheBookShieldsTheOriginalLeftOutAreThere()
    {
        var w = Make();
        // A buckler the original has no base item for, and a tower shield worth the book's +4.
        Assert.Equal("小圓盾", ForkShield.Name(w, Shield(kind: "buckler")));
        Assert.Equal(1, CreatureRules.ShieldBaseAC(w, Shield(kind: "buckler")));
        Assert.Equal(4, CreatureRules.ShieldBaseAC(w, Shield(57, kind: "tower")));
        Assert.Equal(-10, CreatureRules.ShieldCheckPenalty(w, Shield(57, kind: "tower")));
        Assert.Equal(50, CreatureRules.ShieldSpellFailure(w, Shield(57, kind: "tower")));
        Assert.Equal("tower", ForkShield.Kind(w, Shield(57, kind: "tower")));
    }

    [Fact]
    public void TheSupplementsShieldsAreInTheTable()
    {
        var w = Make();

        // A dastana is a light shield strapped to the forearm; a hide shield is the only +3 shield in the books.
        Assert.Equal("達斯塔那小盾", ForkShield.Name(w, Shield(kind: "dastana")));
        Assert.Equal(1, CreatureRules.ShieldBaseAC(w, Shield(kind: "dastana")));
        Assert.Equal(25, ForkShield.Cost(w, Shield(kind: "dastana")));

        Assert.Equal(3, CreatureRules.ShieldBaseAC(w, Shield(56, kind: "shield_hide")));
        Assert.Equal(-3, CreatureRules.ShieldCheckPenalty(w, Shield(56, kind: "shield_hide")));
        Assert.Equal(300, ForkShield.WeightTenths(w, Shield(56, kind: "shield_hide")));
    }

    [Fact]
    public void TheDruidColumnSaysWhichShieldsADruidMayCarry()
    {
        var w = Make();

        // Wood and hide are not metal; steel is.
        Assert.True(ForkShield.Druid(w, Shield(material: "wood")));
        Assert.False(ForkShield.Druid(w, Shield(material: "steel")));
        Assert.True(ForkShield.Druid(w, Shield(56, kind: "shield_hide")));
        Assert.False(ForkShield.Druid(w, Shield(kind: "buckler")));
    }

    [Fact]
    public void AShieldThatNamesNoKindIsFoundByItsBaseItemAndMaterial()
    {
        var w = Make();
        // A large shield with no material said is the steel one; saying wood picks the other row.
        Assert.Equal(3, ForkShield.Row(w, Shield(56)));
        Assert.Equal(4, ForkShield.Row(w, Shield(56, material: "wood")));
        Assert.Equal(2, CreatureRules.ShieldBaseAC(w, Shield(56, material: "wood")));
        Assert.Equal(-2, CreatureRules.ShieldCheckPenalty(w, Shield(56, material: "wood")));
    }

    [Fact]
    public void AShieldThatNamesNothingAtAllKeepsTheBaseItemsNumbers()
    {
        var w = Make(withTable: false);
        var shield = Shield(56);

        Assert.Null(ForkShield.Sheet(w));
        Assert.Equal(ForkShield.Unknown, ForkShield.Row(w, shield));
        // Nothing in baseitems either (a loose world), so the base item answers 0 for everything and nothing throws.
        Assert.Equal(0, CreatureRules.ShieldBaseAC(w, shield));
        Assert.Equal(0, CreatureRules.ShieldCheckPenalty(w, shield));
        Assert.False(ForkShield.Druid(w, shield));
    }

    [Fact]
    public void TheKindMayBeGivenAsARowNumber()
    {
        var w = Make();
        var shield = new Item { BaseItem = 14, Template = new GffStruct(0).SetInt(ForkShield.KindField, 2) };

        Assert.Equal(2, ForkShield.Row(w, shield));
        Assert.Equal("buckler", ForkShield.Label(w, 2));
        Assert.Equal(15, ForkShield.Cost(w, shield));
    }

    [Fact]
    public void SpikesWeighFiveMorePoundsAndALockedGauntletSaysSo()
    {
        var w = Make();
        var plain = Shield();
        var spiked = Shield();
        spiked.Template.SetInt(ForkGear.SpikesField, 1);

        Assert.True(ForkGear.Spiked(spiked));
        Assert.False(ForkGear.Spiked(plain));
        // The spikes are five pounds on top of whatever the shield weighs (nothing here: no baseitems table).
        Assert.Equal(ForkGear.SpikesTenths,
            w.Inventory.Rules.WeightTenths(spiked) - w.Inventory.Rules.WeightTenths(plain));

        var gauntlet = new Item { BaseItem = 36, Template = new GffStruct(0).SetInt(ForkGear.LockedField, 1) };
        Assert.True(ForkGear.Locked(gauntlet));
        Assert.False(ForkGear.Locked(plain));
    }

    [Fact]
    public void GearFromTheTableAddsItsWeightAndItsPrice()
    {
        var w = Make();
        var plain = Shield();
        var armoured = Shield();
        armoured.Template.SetString(ForkGear.GearField, "stability_weights");

        Assert.Equal("配重", ForkGear.Name(w, armoured.Template));
        // Thirty pounds, and 160 gold on top of the shield.
        Assert.Equal(300, ForkGear.ExtraWeightTenths(w, armoured.Template));
        Assert.Equal(300, w.Inventory.Rules.WeightTenths(armoured) - w.Inventory.Rules.WeightTenths(plain));
        Assert.Equal(160, ForkGear.ExtraCost(w, armoured.Template));

        // An item carrying nothing, or naming something the table does not list, is unchanged.
        Assert.Equal(0, ForkGear.ExtraWeightTenths(w, plain.Template));
        var unknown = Shield();
        unknown.Template.SetString(ForkGear.GearField, "no_such_gear");
        Assert.Equal(0, ForkGear.ExtraWeightTenths(w, unknown.Template));
        Assert.Equal(ForkShield.Unknown, ForkGear.Row(w, unknown.Template));
    }
}
