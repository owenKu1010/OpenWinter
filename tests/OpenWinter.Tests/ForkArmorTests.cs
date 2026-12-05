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
/// The twelve armour kinds of the rulebook. The original engine knows an armour only by its AC, so hide, scale mail,
/// breastplate and banded mail have no way to exist and two armours of one AC cannot differ; this table gives a kind a
/// name, and an item that names none keeps the old AC-indexed numbers.
/// </summary>
public class ForkArmorTests
{
    /// <summary>Two pairs of armours that share an AC but not their numbers, and one the original does have.</summary>
    const string Kinds = """
2DA V2.0

   Label Name AC MaxDex CheckPenalty SpellFailure Weight Cost Kind Part
0 chain_shirt Chain_Shirt 4 4 -2 20 250 100 light ****
1 scale Scale_Mail 4 3 -4 25 300 50 medium ****
2 hide Hide 3 4 -3 20 250 15 medium ****
3 breastplate Breastplate 5 3 -4 25 300 200 medium ****
4 chainmail Chainmail 5 2 -5 30 400 150 medium ****
5 banded Banded_Mail 6 1 -6 35 350 250 heavy ****
6 full_plate Full_Plate 8 1 -6 35 500 1500 heavy ****
""";

    /// <summary>The torso part an armour is built from: part 14 is the original's eight-point armour.</summary>
    const string PartsChest = """
2DA V2.0

   COSTMODIFIER ACBONUS
0 0 ****
1 0 0.00
2 0 ****
3 0 0.00
4 0 4.00
5 0 0.00
6 0 0.00
7 0 0.00
8 0 0.00
9 0 0.00
10 0 2.00
11 0 6.00
12 0 0.00
13 0 0.00
14 1.0 8
""";

    /// <summary>What the original reads an armour's numbers out of, by the AC of its torso part.</summary>
    const string ArmorTable = """
2DA V2.0

   ACBONUS DEXBONUS ACCHECK ARCANEFAILURE% WEIGHT COST DESCRIPTIONS BASEITEMSTATREF
0 0 100 0 0 10 1 **** ****
1 1 8 0 5 50 5 **** ****
2 2 6 0 10 100 10 **** ****
3 3 4 -1 20 150 15 **** ****
4 4 4 -2 20 300 100 **** ****
5 5 2 -5 30 400 150 **** ****
6 6 1 -7 40 450 200 **** ****
7 7 1 -7 40 500 600 **** ****
8 8 1 -8 45 500 1500 **** ****
""";

    /// <summary>A world of loose tables only: no game data, and the armour table is the one under test.</summary>
    static World Make(bool withTable = true)
    {
        string root = Path.GetTempPath();
        var rm = new ResMan(new GamePaths(root, root, "en"));
        var source = new MemorySource("armour kinds");
        source.Set(ResKey.Of("parts_chest", ResType.TwoDA), Encoding.UTF8.GetBytes(PartsChest));
        source.Set(ResKey.Of("armor", ResType.TwoDA), Encoding.UTF8.GetBytes(ArmorTable));
        if (withTable) source.Set(ResKey.Of(ForkArmor.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(Kinds));
        rm.AddFirst(source);
        return new World(rm);
    }

    /// <summary>An armour made from some torso part, optionally saying which rulebook kind it is.</summary>
    static Item Armour(string? kind, int torso = 14)
    {
        var template = new GffStruct(0).SetByte("ArmorPart_Torso", torso);
        if (kind != null) template.SetString(ForkArmor.KindField, kind);
        return new Item { BaseItem = 16, Template = template };
    }

    [Fact]
    public void TwoArmoursThatShareAnAcKeepTheirOwnNumbers()
    {
        var w = Make();
        var shirt = Armour("chain_shirt");
        var scale = Armour("scale");

        // Same base AC, which is all the original had to tell them apart.
        Assert.Equal(4, CreatureRules.ArmourItemAC(w, shirt));
        Assert.Equal(4, CreatureRules.ArmourItemAC(w, scale));

        // And yet they differ where the book says they do.
        Assert.Equal(-2, CreatureRules.ArmourCheckPenaltyOf(w, shirt));
        Assert.Equal(-4, CreatureRules.ArmourCheckPenaltyOf(w, scale));
        Assert.Equal(4, ForkArmor.MaxDex(w, shirt));
        Assert.Equal(3, ForkArmor.MaxDex(w, scale));
        Assert.Equal(20, ForkArmor.SpellFailure(w, shirt));
        Assert.Equal(25, ForkArmor.SpellFailure(w, scale));
        Assert.Equal("light", ForkArmor.Kind(w, shirt));
        Assert.Equal("medium", ForkArmor.Kind(w, scale));
    }

    [Fact]
    public void TheArmoursTheOriginalLeftOutAreThere()
    {
        var w = Make();
        Assert.Equal(3, CreatureRules.ArmourItemAC(w, Armour("hide")));
        Assert.Equal(5, CreatureRules.ArmourItemAC(w, Armour("breastplate")));
        Assert.Equal(6, CreatureRules.ArmourItemAC(w, Armour("banded")));
        Assert.Equal(-6, CreatureRules.ArmourCheckPenaltyOf(w, Armour("banded")));
        Assert.Equal("Banded_Mail", ForkArmor.Name(w, Armour("banded")));
    }

    [Fact]
    public void AnArmourThatNamesNoKindIsStillReadByItsAc()
    {
        var w = Make();
        var plain = Armour(null);

        // No row, and the AC still comes from the torso part, as before.
        Assert.Equal(ForkArmor.Unknown, ForkArmor.Row(w, plain));
        Assert.Equal(8, CreatureRules.ArmourItemAC(w, plain));

        // So does the check penalty, out of armor.2da by that AC.
        Assert.Equal(-8, CreatureRules.ArmourCheckPenaltyOf(w, plain));
        Assert.Equal(ForkArmor.Unknown, ForkArmor.MaxDex(w, plain));
    }

    [Fact]
    public void AWorldWithoutTheTableChangesNothing()
    {
        var w = Make(withTable: false);
        var shirt = Armour("chain_shirt");

        Assert.Null(ForkArmor.Sheet(w));
        Assert.Equal(ForkArmor.Unknown, ForkArmor.Row(w, shirt));
        Assert.Equal(8, CreatureRules.ArmourItemAC(w, shirt));
    }

    [Fact]
    public void TheKindMayBeGivenAsARowNumber()
    {
        var w = Make();
        var armour = new Item { BaseItem = 16, Template = new GffStruct(0).SetInt(ForkArmor.KindField, 5) };

        Assert.Equal(5, ForkArmor.Row(w, armour));
        Assert.Equal("banded", ForkArmor.Label(w, 5));
        Assert.Equal(6, CreatureRules.ArmourItemAC(w, armour));
    }
}
