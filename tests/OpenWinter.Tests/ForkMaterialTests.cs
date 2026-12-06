using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The special-material table and the supplements' weapon table (fork_material.2da, fork_weapons.2da).</summary>
public class ForkMaterialTests
{
    const string Materials = """
2DA V2.0

   Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note
0 mithral 秘銀 1000 4000 9000 1000 500 **** 15 30 50 10 3 2 1 0 1 1 ****
1 darkwood 黑木 **** **** **** **** **** 10 5 10 50 **** **** **** **** 1 0 0 ****
2 dragonhide 龍皮 **** **** **** **** **** **** **** **** **** **** **** **** **** 1 1 0 ****
""";

    const string Weapons = """
2DA V2.0

   Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note
0 dwarven_urgrosh 矮人雙頭矛 220 Exotic TwoHanded 1d6/1d6 1d8/1d6 20 3 0 120 50 P/S **** RoS ****
1 mystery 神秘 220 **** **** **** **** **** **** **** **** **** **** **** **** ****
""";

    static World Make(bool materials = true, bool classic = false)
    {
        string root = Path.GetTempPath();
        var rm = new ResMan(new GamePaths(root, root, "en"));
        var source = new MemorySource("materials");
        if (materials) source.Set(ResKey.Of(ForkMaterial.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Materials));
        source.Set(ResKey.Of(ForkWeaponKind.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Weapons));
        rm.AddFirst(source);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Item Made(string? material, string? weapon = null, bool mithralLocal = false)
    {
        var template = new GffStruct(0);
        if (material != null) template.SetString(ForkMaterial.MaterialField, material);
        if (weapon != null) template.SetString(ForkWeaponKind.KindField, weapon);
        var item = new Item { BaseItem = 16, Template = template };
        if (mithralLocal) item.Locals.Ints[ForkMithral.Local] = 1;
        return item;
    }

    [Fact]
    public void AMaterialRowGivesTheCutsAndTheWeight()
    {
        var w = Make();
        var mithral = Made("mithral");
        Assert.Equal(7, ForkMithral.Failure(w, mithral, 17));
        Assert.Equal(1, ForkMithral.Check(w, mithral, 4));
        Assert.Equal(5, ForkMithral.MaxDex(w, mithral, 3));
        Assert.Equal(100, ForkMithral.MaxDex(w, mithral, 100));
        Assert.Equal(50, ForkMithral.WeightPct(w, mithral));
        Assert.Equal(5, ForkMithral.LighterAC(w, mithral, 8));
        Assert.Equal(3, ForkMithral.LighterAC(w, mithral, 5));
    }

    [Fact]
    public void AMaterialThatCutsNothingChangesNothingButWhatItSays()
    {
        var w = Make();
        var darkwood = Made("darkwood");
        Assert.Equal(17, ForkMithral.Failure(w, darkwood, 17));
        Assert.Equal(4, ForkMithral.Check(w, darkwood, 4));
        Assert.Equal(50, ForkMithral.WeightPct(w, darkwood));
        Assert.Equal(8, ForkMithral.LighterAC(w, darkwood, 8));
        Assert.Equal(100, ForkMithral.WeightPct(w, Made("dragonhide")));
    }

    [Fact]
    public void TheOldLocalStillMeansMithralWithOrWithoutATable()
    {
        foreach (var withTable in new[] { true, false })
        {
            var w = Make(withTable);
            var item = Made(null, mithralLocal: true);
            Assert.Equal(7, ForkMithral.Failure(w, item, 17));
            Assert.Equal(50, ForkMithral.WeightPct(w, item));
        }
    }

    [Fact]
    public void ClassicRulesAndPlainItemsIgnoreMaterials()
    {
        Assert.Equal(17, ForkMithral.Failure(Make(classic: true), Made("mithral"), 17));
        Assert.Equal(17, ForkMithral.Failure(Make(), Made(null), 17));
        Assert.Equal(17, ForkMithral.Failure(Make(), Made("no_such_material"), 17));
    }

    [Fact]
    public void ADruidMayWearWhatIsNotMetal()
    {
        var w = Make();
        Assert.False(ForkArmor.Metal(w, Made("darkwood")) ?? true);
    }

    [Fact]
    public void AWeaponKindAnswersWeightPriceAndDamage()
    {
        var w = Make();
        var urgrosh = Made(null, "dwarven_urgrosh");
        Assert.Equal(120, ForkWeaponKind.WeightTenths(w, urgrosh));
        Assert.Equal(50, ForkWeaponKind.Cost(w, urgrosh));
        Assert.Equal(220, ForkWeaponKind.Borrow(w, urgrosh));
        Assert.Equal(3, ForkWeaponKind.CritMult(w, urgrosh));
        Assert.Equal("1d8/1d6", ForkWeaponKind.Damage(w, urgrosh));
        Assert.Equal("1d6/1d6", ForkWeaponKind.Damage(w, urgrosh, small: true));
        // A book that gave no figure leaves the borrowed base item to answer.
        var mystery = Made(null, "mystery");
        Assert.Equal(ForkWeaponKind.Unknown, ForkWeaponKind.WeightTenths(w, mystery));
        Assert.Equal("", ForkWeaponKind.Damage(w, mystery));
        Assert.Equal(ForkWeaponKind.Unknown, ForkWeaponKind.Row(w, Made(null)));
    }

    /// <summary>The real tables the project ships (skipped unless OW_SHIPPED_TABLES names the folder): every row has a cell for every column.</summary>
    [Theory]
    [InlineData("fork_armor")]
    [InlineData("fork_shield")]
    [InlineData("fork_gear")]
    [InlineData("fork_material")]
    [InlineData("fork_weapons")]
    public void TheShippedTablesParseAndAreRectangular(string name)
    {
        string? dir = Environment.GetEnvironmentVariable("OW_SHIPPED_TABLES");   // the folder the project ships its fork_* tables in
        if (string.IsNullOrEmpty(dir)) return;
        string path = Path.Combine(dir, name + ".2da");
        if (!File.Exists(path)) return;
        var table = TwoDA.Parse(File.ReadAllBytes(path));
        Assert.True(table.RowCount > 0);
        foreach (string column in table.Columns)
            for (int row = 0; row < table.RowCount; row++)
                Assert.NotNull(table.Get(row, column));
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int row = 0; row < table.RowCount; row++)
            Assert.True(labels.Add(table.Get(row, "Label")), $"{name}: label {table.Get(row, "Label")} twice");
    }
}
